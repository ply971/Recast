using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>
    /// S3-T10 world-space association: where things are on the desk decides which detections a track may take. The
    /// cases come from SimLab S2, where a cup slid in front of a bottle and the detector merged both into one box.
    /// </summary>
    public class TrackerWorldAssociationTests
    {
        const int Bottle = 39;
        const int Cup = 41;
        const double Pass = 1.0 / 7.0;

        static readonly Rect BottleBox = new Rect(0.68f, 0.09f, 0.08f, 0.2f);
        static readonly Rect CupBox = new Rect(0.62f, 0.27f, 0.12f, 0.15f);

        // Bottle 10 cm behind the desk centre line, cup 17 cm in front of it: 27 cm apart.
        static readonly Vector3 BottleAt = new Vector3(0.28f, 0f, 0.10f);
        static readonly Vector3 CupAt = new Vector3(0.20f, 0f, -0.17f);

        /// <summary>Track positions by track ID; optional fixed prediction box.</summary>
        sealed class FakePredictor : ITrackPredictor, ITrackLocation
        {
            public readonly Dictionary<int, Vector3> Positions = new Dictionary<int, Vector3>();
            public Rect? Prediction;

            public bool TryPredict(TrackedObject2D track, double timestamp, out Rect box)
            {
                box = Prediction ?? default;
                return Prediction.HasValue;
            }

            public bool TryGetPosition(TrackedObject2D track, out Vector3 position) => Positions.TryGetValue(track.TrackId, out position);
        }

        /// <summary>Places a detection by its box: whichever known box it overlaps most.</summary>
        sealed class FakeLocator : IDetectionLocator
        {
            public readonly List<(Rect box, Vector3 at)> Places = new List<(Rect, Vector3)>();

            public bool TryLocate(in ObjectObservation2D detection, double timestamp, out Vector3 position)
            {
                position = default;
                var best = 0f;
                foreach (var (box, at) in Places)
                {
                    var iou = ObjectTracker.Iou(box, detection.Box);
                    if (iou <= best) continue;
                    best = iou;
                    position = at;
                }

                return best > 0f;
            }
        }

        ObjectTracker _tracker;
        TrackerSettings _settings;
        FakePredictor _predictor;
        FakeLocator _locator;
        double _t;

        [SetUp]
        public void SetUp()
        {
            _settings = new TrackerSettings { Model = TrackingModel.WorldSpace };
            _predictor = new FakePredictor();
            _locator = new FakeLocator();
            _tracker = new ObjectTracker(_settings) { Predictor = _predictor, Locator = _locator };
            _t = 0;
        }

        static ObjectObservation2D Det(int classId, string label, Rect box, float confidence = 0.8f) =>
            new ObjectObservation2D { ClassId = classId, Label = label, Confidence = confidence, Box = box };

        void Step(params ObjectObservation2D[] detections)
        {
            _t += Pass;
            _tracker.Update(new List<ObjectObservation2D>(detections), _t);
            _tracker.Advance(_t);
        }

        TrackedObject2D TrackOf(int classId)
        {
            foreach (var t in _tracker.Tracks)
                if (t.ClassId == classId && t.State != TrackState.Lost) return t;
            return null;
        }

        /// <summary>A confirmed bottle and cup, each with a 3D position.</summary>
        void BottleAndCup()
        {
            _locator.Places.Add((BottleBox, BottleAt));
            _locator.Places.Add((CupBox, CupAt));
            for (var i = 0; i < 6; i++) Step(Det(Bottle, "bottle", BottleBox), Det(Cup, "cup", CupBox));
            _predictor.Positions[TrackOf(Bottle).TrackId] = BottleAt;
            _predictor.Positions[TrackOf(Cup).TrackId] = CupAt;
        }

        [Test]
        public void AMergedBoxAtTheCupsPlaceFeedsTheCupNotTheBottle()
        {
            BottleAndCup();
            var bottle = TrackOf(Bottle);
            var cup = TrackOf(Cup);
            var bottleHits = bottle.Hits;
            var cupHits = cup.Hits;

            // The detector reports one tall "bottle" box over both; its bottom is the cup's bottom, so it lands at the cup.
            var merged = new Rect(0.62f, 0.09f, 0.14f, 0.33f);
            _locator.Places.Add((merged, CupAt));
            for (var i = 0; i < 4; i++) Step(Det(Bottle, "bottle", merged, 0.4f), Det(Bottle, "bottle", BottleBox, 0.5f));

            Assert.That(_tracker.SupportMatches, Is.GreaterThan(0), "the merged box supports the cup's track");
            Assert.That(cup.MissedUpdates, Is.EqualTo(0), "so the cup is not missed");
            Assert.That(cup.Hits, Is.EqualTo(cupHits), "but it does not measure the cup");
            Assert.That(cup.MeasuredBox, Is.EqualTo(CupBox), "its box keeps the cup's own shape");
            Assert.That(cup.ClassId, Is.EqualTo(Cup), "and it stays a cup");
            Assert.That(bottle.MeasuredBox.yMax, Is.LessThan(0.31f), "the bottle's track is not pulled down onto the cup");
            Assert.That(bottle.Hits, Is.GreaterThan(bottleHits), "the bottle still gets its own box");
        }

        [Test]
        public void AnOverlappingDetectionFarAwayOnTheDeskIsNotTaken()
        {
            BottleAndCup();
            var bottle = TrackOf(Bottle);
            var before = bottle.MeasuredBox;

            // A bottle-class box that overlaps the bottle track's box but stands 27 cm nearer, at the cup.
            var near = new Rect(0.68f, 0.13f, 0.08f, 0.2f);
            _locator.Places.Clear();
            _locator.Places.Add((near, CupAt));
            Step(Det(Bottle, "bottle", near));

            Assert.That(bottle.MeasuredBox, Is.EqualTo(before));
            Assert.That(_tracker.GatedPairs, Is.GreaterThan(0));
        }

        [Test]
        public void AnObjectWhosePredictionDriftedIsFoundAgainByItsPlaceOnTheDesk()
        {
            BottleAndCup();
            var cup = TrackOf(Cup);
            var id = cup.TrackId;

            // The 2D prediction ran off; the cup has not moved.
            _predictor.Prediction = new Rect(0.2f, 0.7f, 0.12f, 0.15f);
            Step(Det(Cup, "cup", CupBox));
            _predictor.Prediction = null;

            Assert.That(TrackOf(Cup).TrackId, Is.EqualTo(id), "same track, no new one");
            Assert.That(cup.LastSeen, Is.EqualTo(_t).Within(1e-9));
        }

        [Test]
        public void ADetectionAtATracksPlaceDoesNotStartADuplicate()
        {
            BottleAndCup();
            var count = _tracker.Tracks.Count;

            // A cut box from a tile edge: too little overlap for the 2D duplicate check, same place on the desk.
            var cut = new Rect(0.68f, 0.24f, 0.08f, 0.06f);
            _locator.Places.Add((cut, BottleAt + new Vector3(0.02f, 0f, 0f)));
            _predictor.Prediction = new Rect(0.1f, 0.7f, 0.08f, 0.2f);
            Step(Det(Bottle, "bottle", cut));
            _predictor.Prediction = null;

            Assert.That(_tracker.Tracks.Count, Is.EqualTo(count));
        }

        [Test]
        public void ATrackFoundAgainAfterMissesTakesTheNewBox()
        {
            BottleAndCup();
            var cup = TrackOf(Cup);
            Step(Det(Bottle, "bottle", BottleBox));
            Step(Det(Bottle, "bottle", BottleBox));
            Assert.That(cup.MissedUpdates, Is.GreaterThan(0));

            var moved = new Rect(0.64f, 0.29f, 0.12f, 0.15f);
            _locator.Places.Add((moved, CupAt + new Vector3(0.03f, 0f, -0.02f)));
            Step(Det(Bottle, "bottle", BottleBox), Det(Cup, "cup", moved));

            Assert.That(cup.MeasuredBox, Is.EqualTo(moved), "re-anchored, not blended with the drifted prediction");
            Assert.That(cup.Velocity, Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void AFaintBoxAtTheTracksPlaceKeepsItAliveAndAFaintBoxElsewhereDoesNot()
        {
            BottleAndCup();
            var cup = TrackOf(Cup);
            var bottle = TrackOf(Bottle);

            // A turned cup in front of the bottle: only a faint merged "bottle" box, at the cup's place.
            var merged = new Rect(0.62f, 0.09f, 0.14f, 0.33f);
            _locator.Places.Add((merged, CupAt));
            var support = _tracker.SupportMatches;
            Step(Det(Bottle, "bottle", merged, 0.2f));
            Assert.That(_tracker.SupportMatches, Is.EqualTo(support + 1), "faint box at the cup's place supports the cup");
            Assert.That(cup.MissedUpdates, Is.EqualTo(0));

            // A faint box far from every track changes nothing and starts nothing.
            var count = _tracker.Tracks.Count;
            var stray = new Rect(0.1f, 0.6f, 0.1f, 0.1f);
            _locator.Places.Add((stray, new Vector3(-0.5f, 0f, 0.3f)));
            var bottleSeen = bottle.LastSeen;
            Step(Det(Bottle, "bottle", stray, 0.2f));
            Assert.That(bottle.LastSeen, Is.EqualTo(bottleSeen));
            Assert.That(_tracker.Tracks.Count, Is.EqualTo(count));
        }

        [Test]
        public void TwoTracksOfOneClassAtTheSamePlaceBecomeOneAndTheOlderStays()
        {
            // Two bottle tracks that started apart in the picture, before either had a 3D position.
            var left = new Rect(0.2f, 0.2f, 0.08f, 0.2f);
            var right = new Rect(0.6f, 0.2f, 0.08f, 0.2f);
            for (var i = 0; i < 6; i++) Step(Det(Bottle, "bottle", left));
            for (var i = 0; i < 4; i++) Step(Det(Bottle, "bottle", left), Det(Bottle, "bottle", right));
            Assert.That(_tracker.ConfirmedCount, Is.EqualTo(2), "Setup: two confirmed bottle tracks.");
            var older = _tracker.Tracks[0].Hits > _tracker.Tracks[1].Hits ? _tracker.Tracks[0] : _tracker.Tracks[1];
            var olderId = older.TrackId;

            // Both turn out to stand at one place on the desk.
            foreach (var t in _tracker.Tracks) _predictor.Positions[t.TrackId] = BottleAt;
            Step(Det(Bottle, "bottle", left), Det(Bottle, "bottle", right));

            Assert.That(_tracker.ConfirmedCount, Is.EqualTo(1));
            Assert.That(_tracker.Tracks[0].TrackId, Is.EqualTo(olderId));
            Assert.That(_tracker.MergedDuplicates, Is.EqualTo(1));
        }

        [Test]
        public void LegacyStillAssociatesIn2DOnly()
        {
            _settings.Model = TrackingModel.Legacy;
            BottleAndCup();
            var bottle = TrackOf(Bottle);
            var near = new Rect(0.68f, 0.13f, 0.08f, 0.2f);
            _locator.Places.Clear();
            _locator.Places.Add((near, CupAt));
            Step(Det(Bottle, "bottle", near));
            Assert.That(bottle.LastSeen, Is.EqualTo(_t).Within(1e-9), "Legacy matches by overlap");
            Assert.That(_tracker.GatedPairs, Is.EqualTo(0));
        }
    }
}
