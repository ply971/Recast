using System;
using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>The surprise gate (PERCEPTION_METHOD.md, section 4.5). Each test compares one situation with a still desk.</summary>
    public class SurpriseGateTests
    {
        const double Frame = 1.0 / 60.0;
        const double Seconds = 10.0;

        sealed class FakeTracker : IObjectTracker
        {
            public readonly List<TrackedObject2D> Live = new List<TrackedObject2D>();
            public IReadOnlyList<TrackedObject2D> Tracks => Live;
            public event Action<TrackEvent> Changed;
            public long TracksCreated => 0;
            public long TracksConfirmed => 0;
            public long TracksLost => 0;
            public int ConfirmedCount => Live.Count;

            public void Update(IReadOnlyList<ObjectObservation2D> detections, double timestamp)
            {
            }

            public void Advance(double now)
            {
            }

            public void Reset() => Live.Clear();
        }

        FakeTracker _tracker;
        ObservationStore _store;
        PoseHistory _poses;
        SurpriseGate _gate;

        [SetUp]
        public void SetUp()
        {
            _tracker = new FakeTracker();
            _store = new ObservationStore();
            _poses = new PoseHistory(120);
            _gate = new SurpriseGate(_tracker, _store, _poses);
        }

        void AddTrack(int id, string label, TrackState state = TrackState.Tracked, Vector3? position = null)
        {
            _tracker.Live.Add(new TrackedObject2D { TrackId = id, Label = label, State = state });
            _store.Set(new ObjectObservation3D { TrackId = id, Label = label, Position = position ?? new Vector3(id * 0.3f, 0f, 1f), Timestamp = 0 });
        }

        /// <summary>Runs the gate at 60 frames a second and counts detections. Hooks let a test move the camera or an object.</summary>
        int Count(Func<double, Quaternion> camera = null, Action<double> perFrame = null, double costMs = 150)
        {
            var runs = 0;
            for (var t = 0.0; t < Seconds; t += Frame)
            {
                _poses.Record(t, Vector3.zero, camera?.Invoke(t) ?? Quaternion.identity);
                perFrame?.Invoke(t);
                if (!_gate.ShouldRun(t)) continue;
                runs++;
                _gate.OnSubmitted(t);
                _gate.OnCollected(t, costMs);
            }

            return runs;
        }

        int StillDeskRuns()
        {
            var runs = 0;
            var poses = new PoseHistory(120);
            var gate = new SurpriseGate(_tracker, _store, poses);
            for (var t = 0.0; t < Seconds; t += Frame)
            {
                poses.Record(t, Vector3.zero, Quaternion.identity);
                if (!gate.ShouldRun(t)) continue;
                runs++;
                gate.OnSubmitted(t);
                gate.OnCollected(t, 150);
            }

            return runs;
        }

        [Test]
        public void AStillDeskNeedsFewDetections()
        {
            AddTrack(1, "book");
            AddTrack(2, "laptop");
            AddTrack(3, "cup");
            var runs = Count();
            TestContext.WriteLine("still desk runs in 10 s: " + runs + " (a fixed 7 Hz detector would run 70)");

            Assert.LessOrEqual(runs, 12, "About one detection every second or two.");
            Assert.GreaterOrEqual(runs, 5, "Never less than the discovery floor.");
        }

        [Test]
        public void AnEmptyStillViewStillSearchesAtTheFloorRate()
        {
            var runs = Count();
            Assert.AreEqual(Seconds / _gate.Settings.MaxIntervalSeconds, runs, 1);
        }

        [Test]
        public void TurningThePhoneRaisesTheRate()
        {
            AddTrack(1, "book");
            AddTrack(2, "laptop");
            AddTrack(3, "cup");
            var still = StillDeskRuns();
            var panning = Count(t => Quaternion.Euler(0f, 30f * Mathf.Sin((float)t), 0f));
            TestContext.WriteLine($"still={still} panning={panning}");
            Assert.GreaterOrEqual(panning, still * 2);
        }

        [Test]
        public void AMovingObjectRaisesTheRate()
        {
            AddTrack(1, "book");
            AddTrack(2, "cup");
            var still = StillDeskRuns();
            var moving = Count(perFrame: t =>
            {
                if ((int)(t * 60) % 6 != 0) return;
                _store.Set(new ObjectObservation3D { TrackId = 2, Label = "cup", Position = new Vector3(0.6f + 0.3f * (float)t, 0f, 1f), Timestamp = t });
            });
            TestContext.WriteLine($"still={still} moving={moving}");
            Assert.GreaterOrEqual(moving, still * 3, "A hand moving a cup gets a detection several times a second.");
        }

        [Test]
        public void AnUnconfirmedCandidateIsConfirmedQuickly()
        {
            AddTrack(1, "book");
            var still = StillDeskRuns();
            _tracker.Live.Clear();
            AddTrack(1, "book");
            AddTrack(9, "bottle", TrackState.Candidate);
            var withCandidate = Count();
            TestContext.WriteLine($"still={still} candidate={withCandidate}");
            Assert.GreaterOrEqual(withCandidate, still * 2);
        }

        [Test]
        public void ACheaperDetectorRunsMoreOften()
        {
            AddTrack(1, "book");
            AddTrack(2, "cup");
            var slow = Count(costMs: 150);
            SetUp();
            AddTrack(1, "book");
            AddTrack(2, "cup");
            var fast = Count(costMs: 30);
            TestContext.WriteLine($"150 ms: {slow}, 30 ms: {fast}");
            Assert.Greater(fast, slow);
        }

        [Test]
        public void MovablePriorsRankSmallThingsAboveFurniture()
        {
            Assert.Greater(SurpriseGate.DefaultPrior("cup"), SurpriseGate.DefaultPrior("book"));
            Assert.Greater(SurpriseGate.DefaultPrior("book"), SurpriseGate.DefaultPrior("laptop"));
            Assert.Greater(SurpriseGate.DefaultPrior("laptop"), SurpriseGate.DefaultPrior("chair"));
            Assert.AreEqual(1f, SurpriseGate.DefaultPrior("something else"));
        }

        [Test]
        public void DecidingAllocatesNothingInSteadyState()
        {
            AddTrack(1, "book");
            AddTrack(2, "cup");
            Count();

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++) _gate.ShouldRun(Seconds + i * Frame);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, allocated);
        }

        [Test]
        public void ThePipelineRespectsTheGateAndItsMaximumRate()
        {
            var frames = new SyntheticFrameSourceStub();
            var detector = new InstantDetector();
            var tracker = new ObjectTracker();
            var pipeline = new PerceptionPipeline(frames, detector, tracker, null) { DetectorHz = 10f };
            var gate = new CountingGate { Answer = false };
            pipeline.Gate = gate;

            for (var t = 0.0; t < 2.0; t += Frame) pipeline.Tick(t);
            Assert.AreEqual(0, pipeline.FramesSubmitted, "A closed gate submits nothing.");

            gate.Answer = true;
            for (var t = 2.0; t < 4.0; t += Frame) pipeline.Tick(t);
            Assert.LessOrEqual(pipeline.FramesSubmitted, 21, "An open gate is still capped at DetectorHz.");
            Assert.AreEqual(pipeline.FramesSubmitted, gate.Submitted);
        }

        [TestCase("book")]
        [TestCase("chair")]
        [TestCase("cup")]
        public void MeasuredPhoneDelayDoesNotExpireAContinuouslyVisibleObject(string label)
        {
            // Use the real tracker: a fake that never ages tracks cannot expose a scheduling deadline bug.
            var settings = new TrackerSettings { OccludeAfterSeconds = 0.5f };
            var tracker = new ObjectTracker(settings);
            var detector = new DelayedVisibleObject(label);
            var gate = new SurpriseGate(tracker, new ObservationStore(), null, tracking: settings);
            var pipeline = new PerceptionPipeline(detector, detector, tracker) { Gate = gate, DetectorHz = 10f };
            var occlusions = 0;
            Action<TrackEvent> changed = e =>
            {
                if (e.Change == TrackChange.Occluded) occlusions++;
            };
            tracker.Changed += changed;
            try
            {
                for (var frame = 0; frame < 300; frame++)
                {
                    detector.Now = frame / 30.0;
                    pipeline.Tick(detector.Now);
                }

                Assert.That(tracker.TracksConfirmed, Is.EqualTo(1), "The same visible object must confirm once.");
                Assert.That(tracker.TracksCreated, Is.EqualTo(1), "Scheduling alone must not destroy its ID.");
                Assert.That(tracker.TracksLost, Is.Zero);
                Assert.That(tracker.ConfirmedCount, Is.EqualTo(1));
                Assert.That(occlusions, Is.Zero, "Do not manufacture occlusion by withholding detections.");
                Assert.That(pipeline.FramesSubmitted, Is.LessThanOrEqualTo(100), "Preserve the preset ceiling.");

                // Real disappearance must still expire normally; scheduling must not keep stale objects alive.
                detector.Visible = false;
                for (var frame = 300; frame < 360; frame++)
                {
                    detector.Now = frame / 30.0;
                    pipeline.Tick(detector.Now);
                }

                Assert.That(tracker.ConfirmedCount, Is.Zero);
                Assert.That(tracker.TracksLost, Is.EqualTo(1));
            }
            finally
            {
                tracker.Changed -= changed;
                detector.Dispose();
            }
        }

        sealed class DelayedVisibleObject : IFrameSource, IObjectDetector
        {
            readonly string _label;
            FrameInput _pending;
            long _id;
            public double Now;
            public bool Visible = true;
            public string Description => "timestamped phone-delay fixture";
            public string ModelName => "phone-delay fixture";
            public DetectorState State => DetectorState.Ready;
            public string FailureMessage => string.Empty;
            public bool Busy { get; private set; }

            public DelayedVisibleObject(string label) => _label = label;

            public bool TryAcquire(out FrameInput frame)
            {
                frame = new FrameInput { FrameId = ++_id, Timestamp = Now, Width = 416, Height = 416 };
                return true;
            }

            public bool TrySubmit(in FrameInput frame)
            {
                _pending = frame;
                Busy = true;
                return true;
            }

            public bool TryCollect(List<ObjectObservation2D> results, out DetectionStats stats)
            {
                stats = default;
                if (!Busy || Now - _pending.Timestamp < 0.1701) return false;
                Busy = false;
                if (Visible) results.Add(new ObjectObservation2D
                {
                    ClassId = 1, Label = _label, Confidence = 0.9f,
                    Box = new Rect(0.3f, 0.3f, 0.2f, 0.2f),
                });
                stats = new DetectionStats { CaptureTimestamp = _pending.Timestamp, InferenceMs = 170.1 };
                return true;
            }

            public void Cancel() => Busy = false;
            public void Dispose() => Busy = false;
        }

        sealed class CountingGate : IDetectionGate
        {
            public bool Answer;
            public int Submitted;

            public bool ShouldRun(double now) => Answer;

            public void OnSubmitted(double now) => Submitted++;

            public void OnCollected(double now, double inferenceMs)
            {
            }
        }

        sealed class SyntheticFrameSourceStub : IFrameSource
        {
            long _id;
            public string Description => "stub";

            public bool TryAcquire(out FrameInput frame)
            {
                frame = new FrameInput { FrameId = ++_id, Width = 416, Height = 416 };
                return true;
            }
        }

        sealed class InstantDetector : IObjectDetector
        {
            bool _busy;
            public string ModelName => "instant";
            public DetectorState State => DetectorState.Ready;
            public string FailureMessage => string.Empty;
            public bool Busy => _busy;

            public bool TrySubmit(in FrameInput frame)
            {
                _busy = true;
                return true;
            }

            public bool TryCollect(List<ObjectObservation2D> results, out DetectionStats stats)
            {
                stats = new DetectionStats { InferenceMs = 5 };
                if (!_busy) return false;
                _busy = false;
                return true;
            }

            public void Cancel() => _busy = false;

            public void Dispose()
            {
            }
        }
    }
}
