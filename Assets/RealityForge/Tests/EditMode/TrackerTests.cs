using System;
using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>
    /// Runs a scripted scene through the tracker at a realistic rate: the detector answers at 10 Hz with a small
    /// delay, and the tracker is advanced at 60 Hz in between. Records ground-truth to track-ID assignments.
    /// </summary>
    /// <summary>Event fields copied at the moment it fired. Tracks are pooled, so a stored reference would change later.</summary>
    readonly struct LoggedEvent
    {
        public readonly TrackChange Change;
        public readonly int TrackId;
        public readonly string Label;
        public readonly double Timestamp;

        public LoggedEvent(TrackChange change, int trackId, string label, double timestamp)
        {
            Change = change;
            TrackId = trackId;
            Label = label;
            Timestamp = timestamp;
        }
    }

    sealed class TrackerHarness
    {
        public readonly ObjectTracker Tracker;
        public readonly SyntheticScene Scene;
        public double Now;
        public readonly List<LoggedEvent> Events = new List<LoggedEvent>();
        public readonly List<string> EventLog = new List<string>();

        readonly List<ObjectObservation2D> _detections = new List<ObjectObservation2D>(32);
        readonly Dictionary<int, int> _lastIdForTruth = new Dictionary<int, int>();

        public int IdSwitches;
        public int ObservedTruthSamples;

        public TrackerHarness(SyntheticScene scene, TrackerSettings settings = null)
        {
            Scene = scene;
            Tracker = new ObjectTracker(settings);
            Tracker.Changed += e =>
            {
                Events.Add(new LoggedEvent(e.Change, e.Track.TrackId, e.Track.Label, e.Timestamp));
                EventLog.Add($"{e.Change}:{e.Track.TrackId}:{e.Track.Label}");
            };
        }

        /// <summary>Advances the clock in 1/60 s steps. A detection with 60 ms latency arrives every 100 ms.</summary>
        public void Run(double seconds, double detectionHz = 10.0, double latency = 0.06)
        {
            var end = Now + seconds;
            var step = 1.0 / 60.0;
            var period = 1.0 / detectionHz;
            var nextCapture = Now;
            var pending = new Queue<(double capture, double ready)>();

            while (Now < end)
            {
                if (Now >= nextCapture)
                {
                    pending.Enqueue((Now, Now + latency));
                    nextCapture += period;
                }

                while (pending.Count > 0 && pending.Peek().ready <= Now)
                {
                    var (capture, _) = pending.Dequeue();
                    _detections.Clear();
                    Scene.Generate(capture, 0, _detections);
                    Tracker.Update(_detections, capture);
                    AssignTruthToTracks();
                }

                Tracker.Advance(Now);
                Now += step;
            }
        }

        void AssignTruthToTracks()
        {
            for (var i = 0; i < Scene.Objects.Count; i++)
            {
                if (!Scene.Objects[i].IsVisible(Now)) continue;
                var truth = Scene.TruthCenter(i, Now);
                TrackedObject2D best = null;
                var bestDist = 0.08f;
                foreach (var t in Tracker.Tracks)
                {
                    if (t.State != TrackState.Tracked && t.State != TrackState.Occluded) continue;
                    if (t.ClassId != Scene.Objects[i].ClassId) continue;
                    var d = (t.Center - truth).magnitude;
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = t;
                    }
                }

                if (best == null) continue;
                ObservedTruthSamples++;
                if (_lastIdForTruth.TryGetValue(i, out var last) && last != best.TrackId) IdSwitches++;
                _lastIdForTruth[i] = best.TrackId;
            }
        }

        public int Count(TrackChange change, string label = null)
        {
            var n = 0;
            foreach (var e in Events)
                if (e.Change == change && (label == null || e.Label == label)) n++;
            return n;
        }
    }

    public class TrackerTests
    {
        static SyntheticScene Quiet(int seed = 7)
        {
            var s = new SyntheticScene(seed) { MissProbability = 0f, PositionNoise = 0f, SizeNoise = 0f, ConfidenceNoise = 0f };
            return s;
        }

        [Test]
        public void CandidateNeedsSeveralHitsBeforeItIsTracked()
        {
            var scene = Quiet();
            scene.Add(0, "bottle", new Vector2(0.1f, 0.2f), _ => new Vector2(0.5f, 0.5f));
            var h = new TrackerHarness(scene);

            h.Run(0.15); // two detections
            Assert.That(h.Tracker.Tracks.Count, Is.EqualTo(1));
            Assert.That(h.Tracker.Tracks[0].State, Is.EqualTo(TrackState.Candidate));
            Assert.That(h.Count(TrackChange.Confirmed), Is.EqualTo(0));

            h.Run(0.3);
            Assert.That(h.Tracker.Tracks[0].State, Is.EqualTo(TrackState.Tracked));
            Assert.That(h.Count(TrackChange.Confirmed), Is.EqualTo(1));
        }

        [Test]
        public void MovingObjectKeepsTheSameIdAndFollowsTheTruth()
        {
            var scene = Quiet();
            scene.Add(0, "bottle", new Vector2(0.08f, 0.2f), t => new Vector2(0.2f + 0.1f * (float)t, 0.5f));
            var h = new TrackerHarness(scene);

            h.Run(5.0);
            Assert.That(h.Tracker.TracksCreated, Is.EqualTo(1));
            Assert.That(h.IdSwitches, Is.EqualTo(0));
            var t = h.Tracker.Tracks[0];
            Assert.That(t.State, Is.EqualTo(TrackState.Tracked));
            var truth = scene.TruthCenter(0, h.Now);
            Assert.That((t.Center - truth).magnitude, Is.LessThan(0.03f), "smoothed box stays close to the moving object");
            Assert.That(t.Velocity.x, Is.EqualTo(0.1f).Within(0.03f), "velocity estimate");
        }

        [Test]
        public void DemoSceneWithNoiseAndMissesGivesThreeStableTracks()
        {
            var h = new TrackerHarness(SyntheticScene.CreateDemo(42));
            h.Run(20.0);

            Assert.That(h.Tracker.TracksCreated, Is.EqualTo(3), "one track per object, no ID churn");
            Assert.That(h.IdSwitches, Is.EqualTo(0));
            Assert.That(h.Tracker.ConfirmedCount, Is.EqualTo(3));
            Assert.That(h.Count(TrackChange.Lost), Is.EqualTo(0));
        }

        [Test]
        public void ShortHiddenIntervalKeepsTheIdThroughOccludedAndReacquired()
        {
            var scene = Quiet();
            var book = scene.Add(2, "book", new Vector2(0.2f, 0.14f), _ => new Vector2(0.3f, 0.7f));
            book.Hidden.Add(new Vector2Double(3.0, 3.7)); // longer than the occlude timeout, shorter than the grace period
            var h = new TrackerHarness(scene);

            h.Run(6.0);
            Assert.That(h.Tracker.TracksCreated, Is.EqualTo(1));
            Assert.That(h.Count(TrackChange.Occluded), Is.EqualTo(1));
            Assert.That(h.Count(TrackChange.Reacquired), Is.EqualTo(1));
            Assert.That(h.Count(TrackChange.Lost), Is.EqualTo(0));
            Assert.That(h.Tracker.Tracks[0].State, Is.EqualTo(TrackState.Tracked));
            Assert.That(h.IdSwitches, Is.EqualTo(0));
        }

        [Test]
        public void HiddenLongerThanTheGracePeriodIsLostAndReturnsWithANewId()
        {
            var scene = Quiet();
            var cup = scene.Add(1, "cup", new Vector2(0.1f, 0.1f), _ => new Vector2(0.6f, 0.4f));
            cup.Hidden.Add(new Vector2Double(3.0, 5.0));
            var h = new TrackerHarness(scene);

            h.Run(4.6); // hidden from 3.0, and the grace period is 1.2 s
            Assert.That(h.Count(TrackChange.Lost, "cup"), Is.EqualTo(1));
            Assert.That(h.Tracker.Tracks.Count, Is.EqualTo(0), "lost tracks are removed");

            h.Run(3.0);
            Assert.That(h.Tracker.TracksCreated, Is.EqualTo(2));
            Assert.That(h.Tracker.Tracks[0].TrackId, Is.EqualTo(2));
        }

        [Test]
        public void SlowDetectorStillKeepsIdsBecauseBoxesCoastBetweenUpdates()
        {
            var scene = Quiet();
            scene.Add(0, "bottle", new Vector2(0.08f, 0.2f), t => new Vector2(0.15f + 0.15f * (float)t, 0.5f));
            var h = new TrackerHarness(scene);

            h.Run(4.0, detectionHz: 4.0, latency: 0.15);
            Assert.That(h.Tracker.TracksCreated, Is.EqualTo(1));
            Assert.That(h.IdSwitches, Is.EqualTo(0));
        }

        [Test]
        public void TwoSameClassObjectsCrossingKeepTheirOwnIds()
        {
            var scene = Quiet();
            scene.Add(0, "bottle", new Vector2(0.08f, 0.2f), t => new Vector2(0.15f + 0.14f * (float)t, 0.42f));
            scene.Add(0, "bottle", new Vector2(0.08f, 0.2f), t => new Vector2(0.85f - 0.14f * (float)t, 0.5f));
            var h = new TrackerHarness(scene);

            h.Run(5.0);
            Assert.That(h.Tracker.TracksCreated, Is.EqualTo(2));
            Assert.That(h.IdSwitches, Is.EqualTo(0), "IDs must not swap when the objects pass each other");
        }

        [Test]
        public void SingleFrameFalseDetectionNeverBecomesATrackedObject()
        {
            var scene = Quiet();
            scene.FalsePositiveProbability = 0.15f;
            scene.Add(0, "bottle", new Vector2(0.08f, 0.2f), _ => new Vector2(0.5f, 0.5f));
            var h = new TrackerHarness(scene);

            h.Run(15.0);
            Assert.That(h.Count(TrackChange.Confirmed, "noise"), Is.EqualTo(0));
            Assert.That(h.Count(TrackChange.Confirmed, "bottle"), Is.EqualTo(1));
        }

        [Test]
        public void LowConfidenceObjectNeverConfirmsButHighConfidenceOneDoes()
        {
            var weak = Quiet();
            weak.BaseConfidence = 0.3f;
            weak.Add(0, "bottle", new Vector2(0.1f, 0.2f), _ => new Vector2(0.5f, 0.5f));
            var hw = new TrackerHarness(weak);
            hw.Run(3.0);
            Assert.That(hw.Count(TrackChange.Confirmed), Is.EqualTo(0), "confidence hysteresis: needs the high threshold to confirm");

            var strong = Quiet();
            strong.BaseConfidence = 0.7f;
            strong.Add(0, "bottle", new Vector2(0.1f, 0.2f), _ => new Vector2(0.5f, 0.5f));
            var hs = new TrackerHarness(strong);
            hs.Run(3.0);
            Assert.That(hs.Count(TrackChange.Confirmed), Is.EqualTo(1));
        }

        [Test]
        public void DetectionsBelowTheLowThresholdAreIgnored()
        {
            var tracker = new ObjectTracker();
            var list = new List<ObjectObservation2D>
            {
                new ObjectObservation2D { ClassId = 0, Label = "x", Confidence = 0.1f, Box = new Rect(0.4f, 0.4f, 0.1f, 0.1f) },
            };
            tracker.Update(list, 0.0);
            Assert.That(tracker.Tracks.Count, Is.EqualTo(0));
        }

        [Test]
        public void DuplicateDetectionsOfOneObjectDoNotCreateTwoTracks()
        {
            var tracker = new ObjectTracker();
            var list = new List<ObjectObservation2D>();
            for (var i = 0; i < 6; i++)
            {
                list.Clear();
                list.Add(new ObjectObservation2D { ClassId = 0, Label = "cup", Confidence = 0.9f, Box = new Rect(0.40f, 0.40f, 0.10f, 0.10f) });
                list.Add(new ObjectObservation2D { ClassId = 0, Label = "cup", Confidence = 0.7f, Box = new Rect(0.41f, 0.40f, 0.10f, 0.10f) });
                tracker.Update(list, i * 0.1);
            }

            Assert.That(tracker.TracksCreated, Is.EqualTo(1));
        }

        [Test]
        public void DifferentClassesAtTheSamePlaceKeepSeparateTracks()
        {
            var tracker = new ObjectTracker();
            var list = new List<ObjectObservation2D>();
            for (var i = 0; i < 5; i++)
            {
                list.Clear();
                list.Add(new ObjectObservation2D { ClassId = 0, Label = "cup", Confidence = 0.9f, Box = new Rect(0.4f, 0.4f, 0.1f, 0.1f) });
                list.Add(new ObjectObservation2D { ClassId = 3, Label = "book", Confidence = 0.9f, Box = new Rect(0.4f, 0.4f, 0.1f, 0.1f) });
                tracker.Update(list, i * 0.1);
            }

            Assert.That(tracker.TracksCreated, Is.EqualTo(2));
            Assert.That(tracker.ConfirmedCount, Is.EqualTo(2));
        }

        [Test]
        public void EventsFireExactlyOncePerTransitionWithTimestamps()
        {
            var scene = Quiet();
            var book = scene.Add(2, "book", new Vector2(0.2f, 0.14f), _ => new Vector2(0.3f, 0.7f));
            book.Hidden.Add(new Vector2Double(3.0, 3.7));
            var h = new TrackerHarness(scene);
            h.Run(6.0);

            var kinds = new List<TrackChange>();
            foreach (var e in h.Events)
                if (e.Change != TrackChange.Updated) kinds.Add(e.Change);
            Assert.That(kinds, Is.EqualTo(new[] { TrackChange.Confirmed, TrackChange.Occluded, TrackChange.Reacquired }));

            double previous = -1;
            foreach (var e in h.Events)
            {
                Assert.That(e.Timestamp, Is.GreaterThanOrEqualTo(previous));
                previous = e.Timestamp;
            }
        }

        [Test]
        public void SameSeedGivesIdenticalEventSequences()
        {
            var a = new TrackerHarness(SyntheticScene.CreateDemo(5));
            var b = new TrackerHarness(SyntheticScene.CreateDemo(5));
            a.Run(12.0);
            b.Run(12.0);
            Assert.That(a.EventLog, Is.EqualTo(b.EventLog));
        }

        [Test]
        public void TrackCountIsCapped()
        {
            var tracker = new ObjectTracker(new TrackerSettings { MaxTracks = 5 });
            var list = new List<ObjectObservation2D>();
            for (var i = 0; i < 12; i++)
                list.Add(new ObjectObservation2D { ClassId = i, Label = "o" + i, Confidence = 0.9f, Box = new Rect(i * 0.07f, 0.1f, 0.05f, 0.05f) });
            tracker.Update(list, 0.0);
            Assert.That(tracker.Tracks.Count, Is.EqualTo(5));
        }

        [Test]
        public void ResetClearsTracksAndRestartsIds()
        {
            var scene = Quiet();
            scene.Add(0, "cup", new Vector2(0.1f, 0.1f), _ => new Vector2(0.5f, 0.5f));
            var h = new TrackerHarness(scene);
            h.Run(1.0);
            h.Tracker.Reset();
            Assert.That(h.Tracker.Tracks.Count, Is.EqualTo(0));
            Assert.That(h.Tracker.TracksCreated, Is.EqualTo(0));
            h.Run(1.0);
            Assert.That(h.Tracker.Tracks[0].TrackId, Is.EqualTo(1));
        }

        [Test]
        public void SteadyStateAllocatesNothing()
        {
            var h = new TrackerHarness(SyntheticScene.CreateDemo(3));
            h.Events.Capacity = 100000;
            h.Run(10.0); // warm up: pools, lists and the harness queues reach their working size

            // Measure a tracker with no subscribers: the harness logs every event as a string, which is test code.
            var tracker = new ObjectTracker();
            var list = new List<ObjectObservation2D>(16);
            var scene = h.Scene;
            var now = h.Now;
            for (var i = 0; i < 200; i++)
            {
                list.Clear();
                scene.Generate(now, 0, list);
                tracker.Update(list, now);
                tracker.Advance(now);
                now += 0.1;
            }

            AllocationAssert.None(() =>
            {
                for (var i = 0; i < 2000; i++)
                {
                    list.Clear();
                    scene.Generate(now, 0, list);
                    tracker.Update(list, now);
                    for (var k = 0; k < 6; k++) tracker.Advance(now + k / 60.0);
                    now += 0.1;
                }
            }, "tracker update path must not allocate");
        }

        [Test]
        public void IouMatchesTheGeometry()
        {
            Assert.That(ObjectTracker.Iou(new Rect(0, 0, 1, 1), new Rect(0, 0, 1, 1)), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(ObjectTracker.Iou(new Rect(0, 0, 1, 1), new Rect(2, 2, 1, 1)), Is.EqualTo(0f));
            Assert.That(ObjectTracker.Iou(new Rect(0, 0, 2, 1), new Rect(1, 0, 2, 1)), Is.EqualTo(1f / 3f).Within(1e-5f));
        }

        [Test]
        public void FastObjectThatLeavesTheOverlapGateStillMatchesByDistance()
        {
            var tracker = new ObjectTracker();
            var list = new List<ObjectObservation2D>();
            for (var i = 0; i < 4; i++)
            {
                list.Clear();
                list.Add(new ObjectObservation2D { ClassId = 0, Label = "ball", Confidence = 0.9f, Box = new Rect(0.30f + i * 0.07f, 0.4f, 0.08f, 0.08f) });
                tracker.Update(list, i * 0.1);
            }

            Assert.That(tracker.TracksCreated, Is.EqualTo(1), "a box that barely overlaps its previous position is still one object");
        }
    }
}
