using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>
    /// S3-T09 WorldSpace existence in the tracker: belief changes only with what the detector could have seen, and loss
    /// needs evidence of absence or the long unseen timeout. Passes run at the A73's 7 Hz.
    /// </summary>
    public class TrackerExistenceTests
    {
        const int Cup = 41;
        const double Pass = 1.0 / 7.0;
        static readonly Rect Box = new Rect(0.4f, 0.4f, 0.12f, 0.15f);

        ObjectTracker _tracker;
        TrackerSettings _settings;
        readonly List<ObjectObservation2D> _dets = new List<ObjectObservation2D>();
        double _t;

        /// <summary>Moves every prediction to a fixed box, standing in for the camera turning away.</summary>
        sealed class FixedPredictor : ITrackPredictor
        {
            public Rect? Box;

            public bool TryPredict(TrackedObject2D track, double timestamp, out Rect box)
            {
                box = Box ?? default;
                return Box.HasValue;
            }
        }

        [SetUp]
        public void SetUp()
        {
            _settings = new TrackerSettings { Model = TrackingModel.WorldSpace };
            _tracker = new ObjectTracker(_settings);
            _t = 0;
        }

        static ObjectObservation2D Det(float confidence = 0.8f, Rect? box = null, int classId = Cup) =>
            new ObjectObservation2D { ClassId = classId, Label = "cup", Confidence = confidence, Box = box ?? Box };

        void Step(params ObjectObservation2D[] detections)
        {
            _t += Pass;
            _dets.Clear();
            _dets.AddRange(detections);
            _tracker.Update(_dets, _t);
            _tracker.Advance(_t);
        }

        /// <summary>Detector passes with no detections for this long.</summary>
        void Miss(double seconds)
        {
            var end = _t + seconds;
            while (_t < end - 1e-6) Step();
        }

        TrackedObject2D Confirm()
        {
            for (var i = 0; i < 8; i++) Step(Det());
            Assert.AreEqual(1, _tracker.ConfirmedCount, "Setup: one confirmed track.");
            return _tracker.Tracks[0];
        }

        [Test]
        public void ConfidenceIsTheExistenceProbability()
        {
            var t = Confirm();
            Assert.That(t.Confidence, Is.EqualTo(t.Existence).Within(1e-6f));
            Assert.That(t.Existence, Is.GreaterThan(0.99f));
        }

        [Test]
        public void AShortOcclusionKeepsTheTrackAndEnoughBeliefForAProxy()
        {
            var t = Confirm();
            Miss(1.5);
            Assert.That(_tracker.Tracks, Has.Member(t));
            Assert.That(t.State, Is.Not.EqualTo(TrackState.Lost));
            Assert.That(t.Existence, Is.GreaterThan(0.3f), "S3: a 1.5 s occlusion must not drop the proxy (destroy at 0.3).");
        }

        [Test]
        public void AnObjectTakenAwayInViewLosesItsBeliefWithinTwoSeconds()
        {
            var t = Confirm();
            Miss(1.9);
            Assert.That(t.Existence, Is.LessThan(0.3f), "S5: below the proxy destroy threshold within 2 s.");
        }

        [Test]
        public void EvidenceOfAbsenceEventuallyLosesTheTrack()
        {
            var t = Confirm();
            var id = t.TrackId;
            Miss(4.0);
            Assert.That(_tracker.Tracks.Count == 0 || _tracker.Tracks[0].TrackId != id, "lost and removed");
        }

        [Test]
        public void LookingAwayForTenSecondsKeepsTheTrackAndItsBelief()
        {
            var t = Confirm();
            var before = t.ExistenceLogOdds;
            var predictor = new FixedPredictor { Box = new Rect(1.6f, 0.4f, 0.12f, 0.15f) };
            _tracker.Predictor = predictor;
            Miss(10.0);
            Assert.That(_tracker.Tracks, Has.Member(t));
            Assert.That(t.ExistenceLogOdds, Is.EqualTo(before), "out of view is no evidence");

            predictor.Box = null;
            Step(Det());
            Assert.That(t.State, Is.EqualTo(TrackState.Tracked), "reacquired with its ID");
        }

        [Test]
        public void ThePassDidNotCoverTheObjectSoNothingChanges()
        {
            var t = Confirm();
            var before = t.ExistenceLogOdds;
            for (var i = 0; i < 20; i++)
            {
                _tracker.SetPassCoverage(new Rect(0f, 0f, 0.3f, 0.3f), 416f, 416f);
                Step();
            }

            Assert.That(t.ExistenceLogOdds, Is.EqualTo(before));
        }

        [Test]
        public void TilePassesThatSkipTheObjectDoNotSlowItsRemoval()
        {
            // Half the passes look at another tile. The object is looked at for the same time, so it loses the same
            // belief as with only full passes (SimLab S5 removal was slow when tiles were frequent).
            var t = Confirm();
            for (var i = 0; i < 10; i++)
            {
                if (i % 2 == 0) _tracker.SetPassCoverage(new Rect(0f, 0f, 0.3f, 0.3f), 416f, 416f);
                Step();
            }

            var withTiles = t.ExistenceLogOdds;

            var reference = new ObjectTracker(new TrackerSettings { Model = TrackingModel.WorldSpace });
            var time = 0.0;
            for (var i = 0; i < 8; i++)
            {
                time += Pass;
                reference.Update(new List<ObjectObservation2D> { Det() }, time);
                reference.Advance(time);
            }

            for (var i = 0; i < 10; i++)
            {
                time += Pass;
                reference.Update(new List<ObjectObservation2D>(), time);
                reference.Advance(time);
            }

            Assert.That(withTiles, Is.EqualTo(reference.Tracks[0].ExistenceLogOdds).Within(0.01f));
        }

        [Test]
        public void AnObjectBehindANearerTrackLosesBeliefMoreSlowly()
        {
            var hiddenTracker = new ObjectTracker(new TrackerSettings { Model = TrackingModel.WorldSpace });
            var back = new Rect(0.4f, 0.3f, 0.12f, 0.15f);
            var front = new Rect(0.38f, 0.32f, 0.16f, 0.2f);
            var t = 0.0;
            for (var i = 0; i < 8; i++)
            {
                t += Pass;
                hiddenTracker.Update(new List<ObjectObservation2D> { Det(0.8f, back), Det(0.8f, front, 39) }, t);
                hiddenTracker.Advance(t);
            }

            var behind = hiddenTracker.Tracks[0];
            for (var i = 0; i < 7; i++)
            {
                t += Pass;
                hiddenTracker.Update(new List<ObjectObservation2D> { Det(0.8f, front, 39) }, t);
                hiddenTracker.Advance(t);
            }

            var open = Confirm();
            Miss(1.0);
            Assert.That(behind.ExistenceLogOdds, Is.GreaterThan(open.ExistenceLogOdds));
        }

        [Test]
        public void TheLongUnseenTimeoutEndsATrackLookedAwayFrom()
        {
            var t = Confirm();
            var id = t.TrackId;
            _tracker.Predictor = new FixedPredictor { Box = new Rect(1.6f, 0.4f, 0.12f, 0.15f) };
            Miss(_settings.LongUnseenSeconds + 1.0);
            Assert.That(_tracker.Tracks.Count == 0 || _tracker.Tracks[0].TrackId != id);
        }

        [Test]
        public void AWeakDetectionAloneNeverCreatesATrack()
        {
            for (var i = 0; i < 10; i++) Step(Det(0.3f));
            Assert.That(_tracker.Tracks, Is.Empty);
        }

        [Test]
        public void LegacyStillLosesATrackAfterTheShortGracePeriod()
        {
            _settings.Model = TrackingModel.Legacy;
            var t = Confirm();
            var id = t.TrackId;
            Miss(_settings.LostAfterSeconds + 0.5);
            Assert.That(_tracker.Tracks.Count == 0 || _tracker.Tracks[0].TrackId != id);
        }
    }
}
