using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>
    /// Tracker behaviour against what the A73 showed: many candidates that never confirm (A73 retest, 2026-09-30,
    /// created 2 -> 64 in 130 s with almost no confirmed tracks). Two-stage association and class voting.
    /// </summary>
    public class TrackerRobustnessTests
    {
        const int Cup = 41;
        const int Bowl = 45;
        const int Book = 73;
        static readonly Rect Box = new Rect(0.4f, 0.4f, 0.12f, 0.15f);

        ObjectTracker _tracker;
        readonly List<ObjectObservation2D> _dets = new List<ObjectObservation2D>();
        double _t;

        [SetUp]
        public void SetUp()
        {
            _tracker = new ObjectTracker();
            _t = 0;
        }

        static ObjectObservation2D Det(int classId, string label, float confidence, Rect? box = null) =>
            new ObjectObservation2D { ClassId = classId, Label = label, Confidence = confidence, Box = box ?? Box };

        void Step(params ObjectObservation2D[] detections)
        {
            _t += 0.3;
            _dets.Clear();
            _dets.AddRange(detections);
            _tracker.Update(_dets, _t);
            _tracker.Advance(_t);
        }

        void StepList(List<ObjectObservation2D> detections)
        {
            _t += 0.3;
            _tracker.Update(detections, _t);
            _tracker.Advance(_t);
        }

        void Confirm(int classId = Cup, string label = "cup")
        {
            for (var i = 0; i < 4; i++) Step(Det(classId, label, 0.8f));
            Assert.AreEqual(1, _tracker.ConfirmedCount, "Setup: one confirmed track.");
        }

        [Test]
        public void WeakDetectionsKeepAConfirmedObjectAlive()
        {
            Confirm();
            var id = _tracker.Tracks[0].TrackId;
            for (var i = 0; i < 20; i++) Step(Det(Cup, "cup", 0.33f));

            Assert.AreEqual(1, _tracker.Tracks.Count);
            Assert.AreEqual(id, _tracker.Tracks[0].TrackId);
            Assert.AreEqual(TrackState.Tracked, _tracker.Tracks[0].State);
            Assert.AreEqual(0, _tracker.TracksLost);
            Assert.AreEqual(20, _tracker.LowConfidenceMatches);
        }

        [Test]
        public void WeakDetectionsNeverStartTracks()
        {
            for (var i = 0; i < 20; i++) Step(Det(Cup, "cup", 0.35f));
            Assert.AreEqual(0, _tracker.TracksCreated, "Weak detections were the source of never-confirmed candidates on the A73.");
        }

        [Test]
        public void BelowFloorDetectionsCannotKeepAnAbsentObjectAlive()
        {
            Confirm();
            for (var i = 0; i < 10; i++) Step(Det(Cup, "cup", 0.1f));
            Assert.That(_tracker.LowConfidenceMatches, Is.Zero);
            Assert.That(_tracker.ConfirmedCount, Is.Zero);
            Assert.That(_tracker.TracksLost, Is.EqualTo(1));
        }

        [Test]
        public void ClassFlickerStaysOneTrackWithAStableLabel()
        {
            Confirm();
            var id = _tracker.Tracks[0].TrackId;
            for (var i = 0; i < 20; i++) Step(i % 3 == 0 ? Det(Bowl, "bowl", 0.6f) : Det(Cup, "cup", 0.7f));

            Assert.AreEqual(1, _tracker.TracksCreated);
            Assert.AreEqual(id, _tracker.Tracks[0].TrackId);
            Assert.AreEqual("cup", _tracker.Tracks[0].Label, "The majority class wins.");
            Assert.AreEqual(Cup, _tracker.Tracks[0].ClassId);
            Assert.Greater(_tracker.CrossClassMatches, 0);
            Assert.AreEqual(0, _tracker.ClassSwitches);
        }

        [Test]
        public void ALastingClassChangeEventuallyWins()
        {
            Confirm();
            for (var i = 0; i < 20; i++) Step(Det(Bowl, "bowl", 0.8f));

            Assert.AreEqual(1, _tracker.TracksCreated);
            Assert.AreEqual(Bowl, _tracker.Tracks[0].ClassId);
            Assert.AreEqual("bowl", _tracker.Tracks[0].Label);
            Assert.AreEqual(1, _tracker.ClassSwitches, "It switches once, not back and forth.");
        }

        [Test]
        public void ADifferentObjectBesideItIsStillSeparate()
        {
            Confirm();
            var beside = new Rect(0.58f, 0.4f, 0.15f, 0.2f);
            for (var i = 0; i < 5; i++) Step(Det(Cup, "cup", 0.8f), Det(Book, "book", 0.8f, beside));

            Assert.AreEqual(2, _tracker.ConfirmedCount);
            Assert.AreEqual(0, _tracker.CrossClassMatches, "Low overlap must not merge a book into the cup.");
        }

        [Test]
        public void AFlickeringFalsePositiveIsDroppedAndCounted()
        {
            Step(Det(Book, "book", 0.5f, new Rect(0.1f, 0.1f, 0.1f, 0.1f)));
            Step();
            Step();
            Step();
            Assert.AreEqual(1, _tracker.CandidatesDropped);
            Assert.AreEqual(0, _tracker.Tracks.Count);
        }

        [Test]
        public void ResetClearsTheNewCounters()
        {
            Confirm();
            Step(Det(Bowl, "bowl", 0.6f));
            _tracker.Reset();
            Assert.AreEqual(0, _tracker.CrossClassMatches);
            Assert.AreEqual(0, _tracker.LowConfidenceMatches);
            Assert.AreEqual(0, _tracker.CandidatesDropped);
        }

        [Test]
        public void SteadyStateUpdatesAllocateNothing()
        {
            Confirm();
            var strong = new List<ObjectObservation2D> { Det(Cup, "cup", 0.7f) };
            var weak = new List<ObjectObservation2D> { Det(Bowl, "bowl", 0.35f) };
            for (var i = 0; i < 50; i++) StepList(i % 2 == 0 ? strong : weak);

            AllocationAssert.None(() =>
            {
                for (var i = 0; i < 200; i++) StepList(i % 2 == 0 ? strong : weak);
            });
        }
    }
}
