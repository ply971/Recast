using System;
using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>S3-T03: detections go through the real tracker into the world model. No camera and no ML model.</summary>
    public class PerceptionWorldFeederTests
    {
        const int Book = 73;

        sealed class FakeTracker : IObjectTracker
        {
            public readonly List<TrackedObject2D> Live = new List<TrackedObject2D>();
            public IReadOnlyList<TrackedObject2D> Tracks => Live;
            public event Action<TrackEvent> Changed;
            public long TracksCreated => 0;
            public long TracksConfirmed => 0;
            public long TracksLost => 0;
            public int ConfirmedCount => 0;
            public int SubscriberCount => Changed?.GetInvocationList().Length ?? 0;

            public void Update(IReadOnlyList<ObjectObservation2D> detections, double timestamp)
            {
            }

            public void Advance(double now)
            {
            }

            public void Reset() => Live.Clear();

            public void Raise(TrackedObject2D track, TrackChange change, double time) => Changed?.Invoke(new TrackEvent(track, change, time));
        }

        /// <summary>The real tracker and the real world, connected the way the app connects them.</summary>
        sealed class Rig
        {
            public readonly ObjectTracker Tracker = new ObjectTracker();
            public readonly ObservationStore Store = new ObservationStore();
            public readonly ObjectRegistry World = new ObjectRegistry();
            public readonly PerceptionWorldFeeder Feeder;
            public readonly List<string> Events = new List<string>();
            public double Now;

            readonly List<ObjectObservation2D> _detections = new List<ObjectObservation2D>();

            public Rig()
            {
                Feeder = new PerceptionWorldFeeder(World);
                Feeder.Attach(Tracker, Store);
                World.ObjectAdded += e => Events.Add("added " + e.StableId);
                World.ObjectOccluded += e => Events.Add("occluded " + e.StableId);
                World.ObjectReacquired += e => Events.Add("reacquired " + e.StableId);
                World.ObjectLost += e => Events.Add("lost " + e.StableId);
                World.ObjectMoveStarted += m => Events.Add("move-start " + m.Entity.StableId);
                World.ObjectMoveEnded += m => Events.Add("move-end " + m.Entity.StableId);
            }

            static Vector3 WorldOf(Rect box) => new Vector3(box.center.x * 2f, 0.03f, (1f - box.center.y) * 2f);

            /// <summary>One detector update at the current time. Pass null for a frame where the object is not detected.</summary>
            public void Step(Rect? box, double dt = 0.1, int classId = Book)
            {
                Now += dt;
                _detections.Clear();
                if (box.HasValue)
                {
                    _detections.Add(new ObjectObservation2D
                    {
                        FrameId = (long)(Now * 100),
                        Timestamp = Now,
                        ClassId = classId,
                        Label = "book",
                        Confidence = 0.9f,
                        Box = box.Value,
                    });
                }

                Tracker.Update(_detections, Now);
                Tracker.Advance(Now);

                // What perception does after tracking: place every confirmed, seen track in 3D.
                var tracks = Tracker.Tracks;
                for (var i = 0; i < tracks.Count; i++)
                {
                    var t = tracks[i];
                    if (t.State != TrackState.Tracked) continue;
                    Store.Set(new ObjectObservation3D
                    {
                        TrackId = t.TrackId,
                        ClassId = t.ClassId,
                        Label = t.Label,
                        Timestamp = Now,
                        Position = WorldOf(t.Box),
                        Orientation = Quaternion.identity,
                        Extents = new Vector3(0.2f, 0.04f, 0.15f),
                        Confidence3D = 0.9f,
                        DepthQuality = DepthQuality.Good,
                        UsedDepth = true,
                        ValidDepthSamples = 60,
                    });
                }

                Feeder.Feed();
                World.Tick(Now);
            }

            public void Hold(int steps, Rect box)
            {
                for (var i = 0; i < steps; i++) Step(box);
            }

            public List<RealWorldObjectEntity> Active()
            {
                var list = new List<RealWorldObjectEntity>();
                World.GetObjects(list, ObjectQuery.Active);
                return list;
            }
        }

        static readonly Rect Still = new Rect(0.4f, 0.4f, 0.12f, 0.1f);

        // ---- The real tracker feeding the real world ----

        [Test]
        public void FeederRetainsCaptureTimeSeparatelyFromFusionTime()
        {
            var tracker = new FakeTracker();
            tracker.Live.Add(new TrackedObject2D { TrackId = 1, State = TrackState.Tracked, LastSeen = 0.8 });
            var store = new ObservationStore();
            store.Set(new ObjectObservation3D { TrackId = 1, Timestamp = 1.0, Orientation = Quaternion.identity });
            var world = new ObjectRegistry();
            var feeder = new PerceptionWorldFeeder(world);
            feeder.Attach(tracker, store);
            feeder.Feed();
            Assert.AreEqual(0.8, world.Objects[0].CaptureTimestamp);
            Assert.AreEqual(1.0, world.Objects[0].LastSeen);
            feeder.Detach();
        }

        [Test]
        public void AStationaryObjectBecomesOneEntityWithAStableId()
        {
            var rig = new Rig();
            rig.Hold(40, Still);

            var active = rig.Active();
            Assert.AreEqual(1, active.Count);
            var id = active[0].StableId;
            rig.Hold(40, Still);

            Assert.AreEqual(1, rig.Active().Count);
            Assert.AreEqual(id, rig.Active()[0].StableId);
            Assert.AreEqual(1, rig.Events.FindAll(e => e.StartsWith("added ")).Count);
            Assert.AreEqual(ObjectState.TrackedStatic, active[0].State);
        }

        [Test]
        public void NothingReachesTheWorldBeforeTheTrackerConfirms()
        {
            var rig = new Rig();
            rig.Step(Still);
            rig.Step(Still);
            Assert.AreEqual(0, rig.World.Objects.Count);
        }

        [Test]
        public void AMovingObjectMovesTheSameEntity()
        {
            var rig = new Rig();
            rig.Hold(20, Still);
            var id = rig.Active()[0].StableId;
            var startX = rig.Active()[0].Position.x;

            for (var i = 0; i < 25; i++) rig.Step(new Rect(0.4f + 0.012f * i, 0.4f, 0.12f, 0.1f));
            rig.Hold(25, new Rect(0.4f + 0.012f * 24, 0.4f, 0.12f, 0.1f));

            var active = rig.Active();
            Assert.AreEqual(1, active.Count, "One object moved, so there is still one entity.");
            Assert.AreEqual(id, active[0].StableId);
            Assert.Greater(active[0].Position.x, startX + 0.3f);
            CollectionAssert.Contains(rig.Events, "move-start " + id);
            CollectionAssert.Contains(rig.Events, "move-end " + id);
            Assert.AreEqual(ObjectState.TrackedStatic, active[0].State);
        }

        [Test]
        public void AShortHandOcclusionKeepsTheSameEntityAndItComesBack()
        {
            var rig = new Rig();
            rig.Hold(20, Still);
            var id = rig.Active()[0].StableId;

            for (var i = 0; i < 6; i++) rig.Step(null);
            Assert.AreEqual(ObjectState.Occluded, rig.Active()[0].State);
            CollectionAssert.Contains(rig.Events, "occluded " + id);

            rig.Hold(10, Still);

            var active = rig.Active();
            Assert.AreEqual(1, active.Count);
            Assert.AreEqual(id, active[0].StableId);
            Assert.AreEqual(ObjectState.TrackedStatic, active[0].State);
            CollectionAssert.Contains(rig.Events, "reacquired " + id);
        }

        [Test]
        public void AnObjectGoneForLongIsLostAndTheProxyStateSaysSo()
        {
            var rig = new Rig();
            rig.Hold(20, Still);
            var id = rig.Active()[0].StableId;

            for (var i = 0; i < 25; i++) rig.Step(null);

            Assert.AreEqual(0, rig.Active().Count);
            CollectionAssert.Contains(rig.Events, "lost " + id);
        }

        [Test]
        public void ANewTrackAtTheSameSpotAfterALossGetsTheOldEntityBack()
        {
            var rig = new Rig();
            rig.Hold(20, Still);
            var id = rig.Active()[0].StableId;
            for (var i = 0; i < 25; i++) rig.Step(null);
            Assert.AreEqual(0, rig.Active().Count);

            rig.Hold(20, Still);

            var active = rig.Active();
            Assert.AreEqual(1, active.Count, "Same book, same place: not a second entity.");
            Assert.AreEqual(id, active[0].StableId);
            CollectionAssert.Contains(rig.Events, "reacquired " + id);
        }

        [Test]
        public void ADifferentObjectFarAwayAfterALossIsANewEntity()
        {
            var rig = new Rig();
            rig.Hold(20, Still);
            var id = rig.Active()[0].StableId;
            for (var i = 0; i < 25; i++) rig.Step(null);

            rig.Hold(20, new Rect(0.05f, 0.05f, 0.12f, 0.1f));

            var active = rig.Active();
            Assert.AreEqual(1, active.Count);
            Assert.AreNotEqual(id, active[0].StableId);
        }

        [Test]
        public void EveryObservationIsAppliedOnlyOnce()
        {
            var rig = new Rig();
            rig.Hold(20, Still);
            var applied = rig.Feeder.Applied;
            rig.Feeder.Feed();
            rig.Feeder.Feed();
            Assert.AreEqual(applied, rig.Feeder.Applied);
        }

        // ---- Attaching and detaching ----

        [Test]
        public void AttachingTwiceDoesNotSubscribeTwiceAndDetachRemovesTheSubscription()
        {
            var tracker = new FakeTracker();
            var store = new ObservationStore();
            var feeder = new PerceptionWorldFeeder(new ObjectRegistry());

            feeder.Attach(tracker, store);
            feeder.Attach(tracker, store);
            Assert.AreEqual(1, tracker.SubscriberCount);
            Assert.IsTrue(feeder.IsAttached);

            feeder.Detach();
            Assert.AreEqual(0, tracker.SubscriberCount);
            Assert.IsFalse(feeder.IsAttached);
        }

        [Test]
        public void SwitchingToANewTrackerDropsTheOldSubscription()
        {
            var first = new FakeTracker();
            var second = new FakeTracker();
            var store = new ObservationStore();
            var feeder = new PerceptionWorldFeeder(new ObjectRegistry());

            feeder.Attach(first, store);
            feeder.Attach(second, store);

            Assert.AreEqual(0, first.SubscriberCount);
            Assert.AreEqual(1, second.SubscriberCount);
        }

        [Test]
        public void OnlyTrackedTracksAreFed()
        {
            var tracker = new FakeTracker();
            var store = new ObservationStore();
            var world = new ObjectRegistry(new WorldSettings { CandidateObservations = 1 });
            var feeder = new PerceptionWorldFeeder(world);
            feeder.Attach(tracker, store);

            foreach (var state in new[] { TrackState.Candidate, TrackState.Occluded, TrackState.Lost })
            {
                tracker.Live.Add(new TrackedObject2D { TrackId = (int)state + 1, State = state, ClassId = Book, Label = "book" });
                store.Set(new ObjectObservation3D { TrackId = (int)state + 1, ClassId = Book, Label = "book", Timestamp = 1.0, Extents = Vector3.one * 0.1f, Confidence3D = 0.9f });
            }

            feeder.Feed();
            Assert.AreEqual(0, world.Objects.Count);

            tracker.Live.Add(new TrackedObject2D { TrackId = 9, State = TrackState.Tracked, ClassId = Book, Label = "book" });
            store.Set(new ObjectObservation3D { TrackId = 9, ClassId = Book, Label = "book", Timestamp = 1.0, Extents = Vector3.one * 0.1f, Confidence3D = 0.9f });
            feeder.Feed();
            Assert.AreEqual(1, world.Objects.Count);
        }

        [Test]
        public void FeedingWithNothingAttachedDoesNothing()
        {
            var feeder = new PerceptionWorldFeeder(new ObjectRegistry());
            Assert.DoesNotThrow(() => feeder.Feed());
            Assert.AreEqual(0, feeder.Applied);
        }

        [Test]
        public void FeedingAllocatesNothingInSteadyState()
        {
            var rig = new Rig();
            rig.Hold(30, Still);
            rig.Feeder.Feed();

            AllocationAssert.None(() =>
            {
                for (var i = 0; i < 200; i++) rig.Feeder.Feed();
            });
        }
    }
}
