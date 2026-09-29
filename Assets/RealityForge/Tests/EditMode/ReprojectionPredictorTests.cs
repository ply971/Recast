using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>
    /// Ego-motion aware tracking (PERCEPTION_METHOD.md, step 3). A still object and a phone that pans back and forth,
    /// the way people scan a desk. The detector answers a few times a second; the tracker runs every frame.
    /// </summary>
    public class ReprojectionPredictorTests
    {
        const double Frame = 1.0 / 60.0;
        const double DetectorPeriod = 0.25;

        static readonly Vector3 ObjectCenter = new Vector3(0f, 0f, 1.5f);
        static readonly Vector3 ObjectSize = new Vector3(0.20f, 0.15f, 0.20f);

        static Quaternion CameraAt(double t) => Quaternion.Euler(0f, 22f * Mathf.Sin((float)(t * 2.0 * System.Math.PI / 1.3)), 0f);

        sealed class Run
        {
            public long Created;
            public int IdSwitches;
            public int FramesTracked;
            public float WorstCenterError;
        }

        static Run Simulate(bool usePredictor, double seconds = 6.0)
        {
            var poses = new PoseHistory(600);
            var projector = new PinholeProjector(poses, 60f, 16f / 9f);
            var store = new ObservationStore();
            var tracker = new ObjectTracker();
            var predictor = new ReprojectionPredictor(store, projector);
            if (usePredictor) tracker.Predictor = predictor;

            var truth = new ObjectObservation3D
            {
                ClassId = 73,
                Label = "book",
                Position = ObjectCenter,
                Orientation = Quaternion.identity,
                Extents = ObjectSize,
                Confidence3D = 0.9f,
            };

            var detections = new List<ObjectObservation2D>(1);
            var run = new Run();
            var lastId = -1;
            var nextDetection = 0.0;
            for (var t = 0.0; t < seconds; t += Frame)
            {
                poses.Record(t, Vector3.zero, CameraAt(t));

                if (t >= nextDetection)
                {
                    nextDetection += DetectorPeriod;
                    detections.Clear();
                    if (predictor.TryProjectBox(truth, t, out var box))
                        detections.Add(new ObjectObservation2D { FrameId = (long)(t * 1000), Timestamp = t, ClassId = 73, Label = "book", Confidence = 0.9f, Box = box });
                    tracker.Update(detections, t);

                    // What fusion does after a match: place confirmed tracks in 3D. Here the placement is exact.
                    foreach (var track in tracker.Tracks)
                    {
                        if (track.State != TrackState.Tracked) continue;
                        var obs = truth;
                        obs.TrackId = track.TrackId;
                        obs.Timestamp = t;
                        store.Set(obs);
                    }
                }

                tracker.Advance(t);

                foreach (var track in tracker.Tracks)
                {
                    if (track.State != TrackState.Tracked && track.State != TrackState.Occluded) continue;
                    run.FramesTracked++;
                    if (lastId >= 0 && track.TrackId != lastId) run.IdSwitches++;
                    lastId = track.TrackId;
                    if (predictor.TryProjectBox(truth, t, out var actual))
                        run.WorstCenterError = Mathf.Max(run.WorstCenterError, Vector2.Distance(actual.center, track.Box.center));
                }
            }

            run.Created = tracker.TracksCreated;
            return run;
        }

        [Test]
        public void APanningCameraKeepsOneTrackWithReprojection()
        {
            var withPrediction = Simulate(true);
            var without = Simulate(false);
            var frames = (int)(6.0 / Frame);
            TestContext.WriteLine($"with: created={withPrediction.Created} switches={withPrediction.IdSwitches} tracked_frames={withPrediction.FramesTracked}/{frames} worst_center_error={withPrediction.WorstCenterError:F4}");
            TestContext.WriteLine($"without: created={without.Created} switches={without.IdSwitches} tracked_frames={without.FramesTracked}/{frames} worst_center_error={without.WorstCenterError:F4}");

            Assert.AreEqual(1, withPrediction.Created, "One still object, one track.");
            Assert.AreEqual(0, withPrediction.IdSwitches);
            Assert.Greater(withPrediction.FramesTracked, frames * 0.8, "Confirmed within the first second and kept.");
            Assert.Less(withPrediction.WorstCenterError, 0.02f, "Between detections the box stays on the object.");
            Assert.Greater(without.Created, 3, "The old 2D model fragments under the same motion, so this test is meaningful.");
        }

        [Test]
        public void WithoutA3DObservationTheCameraRotationIsStillCompensated()
        {
            var poses = new PoseHistory();
            poses.Record(0, Vector3.zero, Quaternion.identity);
            poses.Record(1, Vector3.zero, Quaternion.Euler(0f, 10f, 0f));
            var predictor = new ReprojectionPredictor(new ObservationStore(), new PinholeProjector(poses));
            var track = new TrackedObject2D { TrackId = 5, LastUpdate = 0, MeasuredBox = new Rect(0.45f, 0.45f, 0.1f, 0.1f) };

            Assert.IsTrue(predictor.TryPredict(track, 1.0, out var box));
            Assert.AreEqual(1, predictor.RotationCompensated);
            Assert.Less(box.center.x, 0.5f, "Turning right moves a still object left in the picture.");
            Assert.AreEqual(0.1f, box.width, 1e-5f);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MovingObjectKeepsItsIdThroughBriefOcclusionWithCameraPrediction(bool hasDepth)
        {
            var poses = new PoseHistory(600);
            var projector = new PinholeProjector(poses, 60f, 1f);
            var store = new ObservationStore();
            var predictor = new ReprojectionPredictor(store, projector);
            var tracker = new ObjectTracker { Predictor = predictor };
            var detections = new List<ObjectObservation2D>(1);
            var pending = new Queue<(double capture, double ready, ObjectObservation3D truth, Rect box)>();
            var nextCapture = 0.0;
            var lastId = -1;
            var switches = 0;
            for (var frame = 0; frame < 120; frame++)
            {
                var now = frame / 30.0;
                poses.Record(now, Vector3.zero, Quaternion.Euler(0f, 3f * Mathf.Sin((float)now), 0f));
                if (now + 1e-6 >= nextCapture)
                {
                    nextCapture += 0.2;
                    var truth = new ObjectObservation3D
                    {
                        ClassId = 41, Label = "cup", Timestamp = now,
                        Position = new Vector3(-0.5f + 0.3f * (float)now, 0f, 1.5f),
                        Orientation = Quaternion.identity, Extents = new Vector3(0.07f, 0.1f, 0.07f),
                    };
                    Assert.IsTrue(predictor.TryProjectBox(truth, now, out var box));
                    pending.Enqueue((now, now + 0.1701, truth, box));
                }

                while (pending.Count > 0 && pending.Peek().ready <= now)
                {
                    var sample = pending.Dequeue();
                    detections.Clear();
                    // The cup continues moving behind the hand; visibility belongs to the captured frame.
                    if (sample.capture < 1.2 - 1e-6 || sample.capture >= 1.8 - 1e-6)
                        detections.Add(new ObjectObservation2D
                        {
                            ClassId = 41, Label = "cup", Confidence = 0.9f,
                            Timestamp = sample.capture, Box = sample.box,
                        });
                    tracker.Update(detections, sample.capture);
                    foreach (var track in tracker.Tracks)
                    {
                        if (track.State != TrackState.Tracked) continue;
                        if (lastId >= 0 && lastId != track.TrackId) switches++;
                        lastId = track.TrackId;
                        if (!hasDepth) continue;
                        var obs = sample.truth;
                        obs.TrackId = track.TrackId;
                        store.Set(obs);
                    }
                }

                tracker.Advance(now);
            }

            TestContext.WriteLine($"depth={hasDepth} created={tracker.TracksCreated} switches={switches} lost={tracker.TracksLost}");
            Assert.That(tracker.TracksCreated, Is.EqualTo(1), "Moving through a short occlusion must not create a new candidate.");
            Assert.That(switches, Is.Zero);
            Assert.That(tracker.TracksLost, Is.Zero);
            Assert.That(tracker.ConfirmedCount, Is.EqualTo(1));
            tracker.Advance(6.0);
            Assert.That(tracker.ConfirmedCount, Is.Zero, "A genuinely absent object must still expire.");
        }

        [Test]
        public void WithNoCameraPoseTheTrackerFallsBackTo2DMotion()
        {
            var predictor = new ReprojectionPredictor(new ObservationStore(), new PinholeProjector(new PoseHistory()));
            var track = new TrackedObject2D { TrackId = 5, MeasuredBox = new Rect(0.4f, 0.4f, 0.1f, 0.1f) };

            Assert.IsFalse(predictor.TryPredict(track, 0.1, out _));
            Assert.AreEqual(1, predictor.Fallbacks);
        }

        [Test]
        public void CameraCompensatedTrackingAllocatesNothingAfterWarmup()
        {
            var poses = new PoseHistory();
            var predictor = new ReprojectionPredictor(new ObservationStore(), new PinholeProjector(poses));
            var tracker = new ObjectTracker { Predictor = predictor };
            var detections = new[] { new ObjectObservation2D { ClassId = 41, Label = "cup", Confidence = 0.9f } };
            for (var i = 0; i < 100; i++) StepCompensatedTracker(tracker, poses, detections, i);
            var before = System.GC.GetAllocatedBytesForCurrentThread();
            for (var i = 100; i < 2100; i++) StepCompensatedTracker(tracker, poses, detections, i);
            var allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero);
            Assert.That(tracker.TracksCreated, Is.EqualTo(1));
        }

        static void StepCompensatedTracker(ObjectTracker tracker, PoseHistory poses, ObjectObservation2D[] detections, int step)
        {
            var now = step * 0.2;
            poses.Record(now, Vector3.zero, Quaternion.identity);
            detections[0].Box = new Rect(0.4f + 0.1f * Mathf.Sin((float)now), 0.4f, 0.1f, 0.1f);
            tracker.Update(detections, now);
            tracker.Advance(now + 0.1);
        }

        [Test]
        public void AnObjectBehindTheCameraIsNotPredicted()
        {
            var poses = new PoseHistory();
            poses.Record(0, Vector3.zero, Quaternion.identity);
            poses.Record(1, Vector3.zero, Quaternion.Euler(0f, 180f, 0f));
            var store = new ObservationStore();
            store.Set(new ObjectObservation3D { TrackId = 1, Position = new Vector3(0f, 0f, 1.5f), Orientation = Quaternion.identity, Extents = ObjectSize });
            var predictor = new ReprojectionPredictor(store, new PinholeProjector(poses));
            var track = new TrackedObject2D { TrackId = 1, LastUpdate = 0, MeasuredBox = new Rect(0.45f, 0.45f, 0.1f, 0.1f) };

            Assert.IsFalse(predictor.TryPredict(track, 1.0, out _));
        }

        [Test]
        public void WorldToImageIsTheInverseOfImageToRay()
        {
            var poses = new PoseHistory();
            poses.Record(0, new Vector3(0.3f, 1.2f, -0.4f), Quaternion.Euler(20f, 35f, 0f));
            var projector = new PinholeProjector(poses, 60f, 16f / 9f);

            foreach (var uv in new[] { new Vector2(0.5f, 0.5f), new Vector2(0.1f, 0.8f), new Vector2(0.9f, 0.2f) })
            {
                Assert.IsTrue(projector.TryImageUvToRay(uv, 0, out var ray, out _));
                Assert.IsTrue(projector.TryWorldToImageUv(ray.GetPoint(1.7f), 0, out var back));
                Assert.AreEqual(uv.x, back.x, 1e-4f);
                Assert.AreEqual(uv.y, back.y, 1e-4f);
            }
        }

        [Test]
        public void DeviceProjectorRoundTripsWithRealMatrices()
        {
            var poses = new PoseHistory();
            poses.Record(0, new Vector3(0.1f, 1.4f, 0.2f), Quaternion.Euler(30f, -20f, 5f));
            var projector = new DeviceViewProjector(poses);
            var display = Matrix4x4.TRS(new Vector3(1f, 0f, 0f), Quaternion.Euler(0f, 0f, 90f), Vector3.one);
            projector.SetMatrices(display, Matrix4x4.Perspective(55f, 2.22f, 0.1f, 20f));

            foreach (var uv in new[] { new Vector2(0.5f, 0.5f), new Vector2(0.2f, 0.7f), new Vector2(0.85f, 0.15f) })
            {
                Assert.IsTrue(projector.TryImageUvToRay(uv, 0, out var ray, out _));
                Assert.IsTrue(projector.TryWorldToImageUv(ray.GetPoint(2.3f), 0, out var back));
                Assert.AreEqual(uv.x, back.x, 1e-3f);
                Assert.AreEqual(uv.y, back.y, 1e-3f);
            }
        }
    }
}
