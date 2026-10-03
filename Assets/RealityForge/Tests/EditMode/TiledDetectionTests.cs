using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>
    /// Tiled detection for small objects (owner report 2026-09-30: with 8 to 15 objects on the desk, the A73 confirmed
    /// only one or two). The simulated detector only sees objects at least MinPixels wide in its 416-pixel input,
    /// which is the failure mode of a small model on a squeezed camera picture.
    /// </summary>
    public class TiledDetectionTests
    {
        const int InputSize = 416;
        const int ImageWidth = 1920;
        const int ImageHeight = 1080;

        /// <summary>Crops the picture like the AR frame source does and remembers the region.</summary>
        sealed class RegionSource : IRegionFrameSource
        {
            long _id;
            public Rect LastRegion;
            public double Now;
            public bool Rotated;
            public string Description => "test regions";

            public bool TryAcquire(out FrameInput frame) => TryAcquire(new Rect(0f, 0f, 1f, 1f), out frame);

            public bool TryAcquire(Rect region, out FrameInput frame)
            {
                LastRegion = region;
                var pw = region.width * ImageWidth;
                var ph = region.height * ImageHeight;
                var scale = Mathf.Min(InputSize / pw, InputSize / ph);
                frame = new FrameInput
                {
                    FrameId = ++_id,
                    Timestamp = Now,
                    Width = Mathf.RoundToInt(pw),
                    Height = Mathf.RoundToInt(ph),
                    ContentWidth = Mathf.RoundToInt(pw * scale),
                    ContentHeight = Mathf.RoundToInt(ph * scale),
                    Region = region,
                    Rotated180 = Rotated,
                };
                return true;
            }
        }

        /// <summary>Sees the objects inside the frame's region that are big enough in model pixels, in region coordinates.</summary>
        sealed class PixelLimitedDetector : IObjectDetector
        {
            readonly List<Rect> _objects;
            readonly float _minPixels;
            FrameInput _frame;
            bool _busy;
            public double Now;
            public double Delay;

            public PixelLimitedDetector(List<Rect> objects, float minPixels)
            {
                _objects = objects;
                _minPixels = minPixels;
            }

            public string ModelName => "pixel-limited";
            public DetectorState State => DetectorState.Ready;
            public string FailureMessage => string.Empty;
            public bool Busy => _busy;

            public bool TrySubmit(in FrameInput frame)
            {
                _frame = frame;
                _busy = true;
                return true;
            }

            public bool TryCollect(List<ObjectObservation2D> results, out DetectionStats stats)
            {
                stats = new DetectionStats { InferenceMs = 150, FrameId = _frame.FrameId, CaptureTimestamp = _frame.Timestamp };
                if (!_busy || (Delay > 0 && Now - _frame.Timestamp < Delay)) return false;
                _busy = false;
                var r = _frame.Region.width > 0f ? _frame.Region : new Rect(0f, 0f, 1f, 1f);
                var ppx = _frame.ContentWidth / r.width;
                foreach (var o in _objects)
                {
                    if (o.xMin < r.xMin || o.xMax > r.xMax || o.yMin < r.yMin || o.yMax > r.yMax) continue;
                    if (o.width * ppx < _minPixels) continue;
                    var box = new Rect((o.x - r.x) / r.width, (o.y - r.y) / r.height, o.width / r.width, o.height / r.height);
                    if (_frame.Rotated180) box = new Rect(1f - box.xMax, 1f - box.yMax, box.width, box.height);
                    results.Add(new ObjectObservation2D
                    {
                        ClassId = 41,
                        Label = "cup",
                        Confidence = 0.8f,
                        Box = box,
                    });
                }

                return true;
            }

            public void Cancel() => _busy = false;

            public void Dispose()
            {
            }
        }

        static List<Rect> SmallObjects()
        {
            // Twelve small objects spread over the picture: 3% of the width each, like cups a metre and a half away.
            var list = new List<Rect>();
            for (var i = 0; i < 12; i++)
            {
                var x = 0.06f + (i % 4) * 0.25f;
                var y = 0.12f + (i / 4) * 0.3f;
                list.Add(new Rect(x, y, 0.03f, 0.05f));
            }

            return list;
        }

        static int ConfirmedAfter(bool tiles, float seconds = 8f)
        {
            var objects = SmallObjects();
            var tracker = new ObjectTracker();
            var source = new RegionSource();
            var pipeline = new PerceptionPipeline(source, new PixelLimitedDetector(objects, 20f), tracker) { DetectorHz = 6f };
            if (tiles) pipeline.Tiles = new TilePlanner();
            for (var t = 0.0; t < seconds; t += 1.0 / 30.0)
            {
                source.Now = t;
                pipeline.Tick(t);
            }

            return tracker.ConfirmedCount;
        }

        [Test]
        public void TilesFindSmallObjectsThatTheWholeFrameMisses()
        {
            var whole = ConfirmedAfter(false);
            var tiled = ConfirmedAfter(true);
            TestContext.WriteLine($"small objects confirmed: whole frame {whole} of 12, tiled {tiled} of 12");
            Assert.AreEqual(0, whole, "At 3% of a 1920-pixel picture, an object is 12 model pixels in a whole-frame pass.");
            Assert.AreEqual(12, tiled, "Every small object is found and kept.");
        }

        [Test]
        public void TiledTracksAreNotLostWhileOtherTilesAreBeingLookedAt()
        {
            var objects = SmallObjects();
            var tracker = new ObjectTracker();
            var source = new RegionSource();
            var pipeline = new PerceptionPipeline(source, new PixelLimitedDetector(objects, 20f), tracker) { DetectorHz = 6f, Tiles = new TilePlanner() };
            for (var t = 0.0; t < 20.0; t += 1.0 / 30.0)
            {
                source.Now = t;
                pipeline.Tick(t);
            }


            Assert.AreEqual(12, tracker.ConfirmedCount);
            Assert.AreEqual(12, tracker.TracksCreated, "No object was lost and found again.");
            Assert.AreEqual(0, tracker.TracksLost);
            Assert.Greater(tracker.ExcusedMisses, 0, "Passes that could not see an object were excused.");
        }

        [Test]
        public void GateAndDelayedTilesStillConfirmSmallObjects()
        {
            var settings = new TrackerSettings { OccludeAfterSeconds = 0.5f };
            var tracker = new ObjectTracker(settings);
            var source = new RegionSource();
            var detector = new PixelLimitedDetector(SmallObjects(), 20f) { Delay = 0.1701 };
            var gate = new SurpriseGate(tracker, new ObservationStore(), null, tracking: settings);
            var pipeline = new PerceptionPipeline(source, detector, tracker)
            {
                DetectorHz = 10f, Tiles = new TilePlanner(), Gate = gate,
            };
            for (var frame = 0; frame < 900; frame++)
            {
                source.Now = detector.Now = frame / 30.0;
                pipeline.Tick(source.Now);
            }

            TestContext.WriteLine($"confirmed={tracker.ConfirmedCount} created={tracker.TracksCreated} tiles={pipeline.TilePasses} runs={gate.Runs}");
            Assert.That(tracker.ConfirmedCount, Is.EqualTo(12), "Use the same gate and asynchronous latency as the runtime.");
            Assert.That(tracker.TracksLost, Is.Zero);
        }

        [Test]
        public void ThePlannerAlternatesWholeFramesWithEveryTile()
        {
            var planner = new TilePlanner(2, 2, 0.2f, 2);
            var seen = new List<Rect>();
            for (var i = 0; i < 12; i++) seen.Add(planner.Next(false));

            Assert.AreEqual(TilePlanner.Full, seen[0]);
            Assert.AreNotEqual(TilePlanner.Full, seen[1]);
            Assert.AreNotEqual(TilePlanner.Full, seen[2]);
            Assert.AreEqual(TilePlanner.Full, seen[3]);
            var tiles = new HashSet<Rect>();
            foreach (var r in seen)
                if (r != TilePlanner.Full) tiles.Add(r);
            Assert.AreEqual(4, tiles.Count, "All four tiles come round.");
            Assert.AreEqual(TilePlanner.Full, planner.Next(true), "A forced pass is always the whole frame.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RotatedInputMapsBoxesBackToTheSameImagePositions(bool tiled)
        {
            var objects = new List<Rect> { new Rect(0.12f, 0.18f, 0.08f, 0.1f) };
            var tracker = new ObjectTracker();
            var source = new RegionSource { Rotated = true };
            var pipeline = new PerceptionPipeline(source, new PixelLimitedDetector(objects, 1f), tracker)
            {
                DetectorHz = 10f, Tiles = tiled ? new TilePlanner() : null,
            };
            for (var frame = 0; frame < 120; frame++)
            {
                source.Now = frame / 30.0;
                pipeline.Tick(source.Now);
            }

            Assert.That(tracker.ConfirmedCount, Is.EqualTo(1));
            Assert.That(tracker.TracksCreated, Is.EqualTo(1));
            Assert.That(Vector2.Distance(tracker.Tracks[0].MeasuredBox.center, objects[0].center), Is.LessThan(1e-5f));
            Assert.That(Vector2.Distance(tracker.Tracks[0].MeasuredBox.size, objects[0].size), Is.LessThan(1e-5f));
        }

        [Test]
        public void TilesCoverThePictureWithOverlap()
        {
            var planner = new TilePlanner(2, 2, 0.2f);
            Assert.AreEqual(0f, planner.Tile(0).xMin, 1e-5f);
            Assert.AreEqual(1f, planner.Tile(3).xMax, 1e-5f);
            Assert.AreEqual(1f, planner.Tile(3).yMax, 1e-5f);
            Assert.Greater(planner.Tile(0).xMax, planner.Tile(1).xMin, "Neighbouring tiles overlap.");
            Assert.Greater(planner.Tile(0).yMax, planner.Tile(2).yMin);
        }

        [Test]
        public void AnObjectThatLeftThePictureStillExpires()
        {
            var tracker = new ObjectTracker();
            var dets = new List<ObjectObservation2D> { new ObjectObservation2D { ClassId = 41, Label = "cup", Confidence = 0.8f, Box = new Rect(0.9f, 0.4f, 0.08f, 0.1f) } };
            for (var i = 0; i < 4; i++) tracker.Update(dets, i * 0.2);
            Assert.AreEqual(1, tracker.ConfirmedCount);

            // The phone turned: the predicted box is now off the right edge. Tile passes elsewhere must not keep it alive.
            tracker.Tracks[0].MeasuredBox = new Rect(1.2f, 0.4f, 0.08f, 0.1f);
            tracker.Tracks[0].Velocity = Vector2.zero;
            var none = new List<ObjectObservation2D>();
            // Excused time is capped at MaxExcusedSeconds (3 s); after that the normal 1.2 s loss timeout applies.
            for (var i = 4; i < 40; i++)
            {
                tracker.SetPassCoverage(new Rect(0f, 0f, 0.6f, 0.6f), 700f, 700f);
                tracker.Update(none, i * 0.2);
                tracker.Advance(i * 0.2);
            }

            Assert.AreEqual(0, tracker.ConfirmedCount);
            Assert.AreEqual(1, tracker.TracksLost);
        }
    }
}
