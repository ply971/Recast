using System;
using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>S3-T01: entity lifecycle, IDs, queries, movement detection and the scripted mock world. No camera, no ML.</summary>
    public class WorldModelTests
    {
        const int Cup = 1;
        const int Book = 2;
        static readonly Vector3 Small = new Vector3(0.08f, 0.10f, 0.08f);

        ObjectRegistry _world;
        Log _log;

        [SetUp]
        public void SetUp()
        {
            _world = new ObjectRegistry(new WorldSettings(), Classes());
            _log = new Log(_world);
        }

        static ClassMap Classes() => ClassMap.Parse(
            "{\"version\":1,\"classes\":[" +
            "{\"id\":1,\"label\":\"cup\",\"roles\":[\"obstacle\",\"cover\"]}," +
            "{\"id\":2,\"label\":\"book\",\"roles\":[\"platform-anchor\"]}]}");

        static ObjectObservation3D Obs(int track, int classId, string label, Vector3 position, float confidence = 0.9f) => new ObjectObservation3D
        {
            TrackId = track,
            ClassId = classId,
            Label = label,
            Position = position,
            Orientation = Quaternion.identity,
            Extents = Small,
            Confidence3D = confidence,
            DepthQuality = DepthQuality.Good,
            UsedDepth = true,
            ValidDepthSamples = 50,
        };

        RealWorldObjectEntity Confirm(int track, int classId, string label, Vector3 position, double t)
        {
            var e = _world.Apply(Obs(track, classId, label, position), t);
            _world.Apply(Obs(track, classId, label, position), t + 0.05);
            return e;
        }

        /// <summary>Counts and records every event the world raises.</summary>
        sealed class Log
        {
            public readonly List<string> Events = new List<string>();
            public int Added, Updated, Occluded, Lost, Reacquired, Removed, MoveStarted, PoseUpdated, MoveEnded, NavDirty;

            public Log(ObjectRegistry w)
            {
                w.ObjectAdded += e => { Added++; Events.Add("added " + e.StableId); };
                w.ObjectUpdated += e => Updated++;
                w.ObjectOccluded += e => { Occluded++; Events.Add("occluded " + e.StableId); };
                w.ObjectLost += e => { Lost++; Events.Add("lost " + e.StableId); };
                w.ObjectReacquired += e => { Reacquired++; Events.Add("reacquired " + e.StableId); };
                w.ObjectRemoved += e => { Removed++; Events.Add("removed " + e.StableId); };
                w.ObjectMoveStarted += m => { MoveStarted++; Events.Add("move-start " + m.Entity.StableId); };
                w.ObjectPoseUpdated += m => PoseUpdated++;
                w.ObjectMoveEnded += m => { MoveEnded++; Events.Add("move-end " + m.Entity.StableId); };
                w.NavigationDirty += n => NavDirty++;
            }
        }

        // ---- Candidate and tracked ----

        [Test]
        public void FirstObservationIsAHiddenCandidate()
        {
            var e = _world.Apply(Obs(1, Cup, "cup", Vector3.zero), 0);

            Assert.AreEqual(ObjectState.Candidate, e.State);
            Assert.AreEqual(0, _log.Added, "Games are not told about candidates.");
            var found = new List<RealWorldObjectEntity>();
            _world.GetObjects(found, ObjectQuery.Active);
            Assert.AreEqual(0, found.Count);
        }

        [Test]
        public void SecondConsistentObservationPromotesTheCandidate()
        {
            var e = _world.Apply(Obs(1, Cup, "cup", Vector3.zero), 0);
            _world.Apply(Obs(1, Cup, "cup", Vector3.zero), 0.1);

            Assert.AreEqual(ObjectState.TrackedStatic, e.State);
            Assert.AreEqual(1, _log.Added);
            var found = new List<RealWorldObjectEntity>();
            _world.GetObjects(found, ObjectQuery.Active);
            Assert.AreEqual(1, found.Count);
        }

        [Test]
        public void ACandidateThatIsLostLeavesWithoutEvents()
        {
            _world.Apply(Obs(1, Cup, "cup", Vector3.zero), 0);
            _world.MarkLost(1, 0.2);

            Assert.AreEqual(0, _world.Objects.Count);
            Assert.AreEqual(0, _log.Events.Count);
        }

        [Test]
        public void AStaleCandidateTimesOutWithoutEvents()
        {
            _world.Apply(Obs(1, Cup, "cup", Vector3.zero), 0);
            _world.Tick(0.5);
            Assert.AreEqual(1, _world.Objects.Count);
            _world.Tick(1.5);

            Assert.AreEqual(0, _world.Objects.Count);
            Assert.AreEqual(0, _log.Events.Count);
        }

        [Test]
        public void ASingleObservationPromotesWhenTheSettingIsOne()
        {
            var world = new ObjectRegistry(new WorldSettings { CandidateObservations = 1 });
            var e = world.Apply(Obs(1, Cup, "cup", Vector3.zero), 0);
            Assert.AreEqual(ObjectState.TrackedStatic, e.State);
        }

        // ---- Stable IDs ----

        [Test]
        public void RepeatedOrOlderObservationsCannotPromoteACandidate()
        {
            var e = _world.Apply(Obs(1, Cup, "cup", Vector3.zero), 1);
            _world.Apply(Obs(1, Cup, "cup", Vector3.one), 1);
            _world.Apply(Obs(1, Cup, "cup", Vector3.one), 0.5);
            Assert.AreEqual(ObjectState.Candidate, e.State);
            Assert.AreEqual(1, e.Observations);
            Assert.AreEqual(Vector3.zero, e.Position);
            Assert.AreEqual(1, e.LastSeen);
            Assert.AreEqual(0, _log.Added);
        }

        [Test]
        public void StaleObservationsCannotRewindAnActiveEntityOrEmitUpdates()
        {
            var e = Confirm(1, Cup, "cup", Vector3.zero, 1);
            var observed = e.Observations;
            var updates = _log.Updated;
            _world.Apply(Obs(1, Cup, "cup", Vector3.one), 1.05);
            _world.Apply(Obs(1, Cup, "cup", Vector3.one), 0.5);
            Assert.AreEqual(observed, e.Observations);
            Assert.AreEqual(updates, _log.Updated);
            Assert.AreEqual(1.05, e.LastSeen);
            Assert.AreEqual(Vector3.zero, e.Position);
        }

        [Test]
        public void TheStableIdSurvivesManyDetectorCycles()
        {
            var e = _world.Apply(Obs(7, Cup, "cup", Vector3.zero), 0);
            var id = e.StableId;
            for (var i = 1; i < 60; i++) _world.Apply(Obs(7, Cup, "cup", new Vector3(0.001f * (i % 3), 0, 0)), i * 0.1);

            Assert.AreEqual(1, _world.Objects.Count);
            Assert.AreEqual(id, _world.Objects[0].StableId);
            Assert.AreEqual(1, _log.Added);
        }

        [Test]
        public void TwoTracksGetDifferentStableIds()
        {
            var a = Confirm(1, Cup, "cup", Vector3.zero, 0);
            var b = Confirm(2, Book, "book", new Vector3(1, 0, 0), 0);
            Assert.AreNotEqual(a.StableId, b.StableId);
        }

        [Test]
        public void ADuplicateObservationAtTheSameTimeChangesNothingVisible()
        {
            var e = Confirm(1, Cup, "cup", new Vector3(0.5f, 0, 0), 0);
            var position = e.Position;
            var added = _log.Added;

            _world.Apply(Obs(1, Cup, "cup", new Vector3(0.5f, 0, 0)), 0.05);
            _world.Apply(Obs(1, Cup, "cup", new Vector3(0.5f, 0, 0)), 0.05);

            Assert.AreEqual(position, e.Position);
            Assert.AreEqual(added, _log.Added);
            Assert.AreEqual(1, _world.Objects.Count);
            Assert.AreEqual(ObjectState.TrackedStatic, e.State);
        }

        // ---- Movement state machine ----

        [Test]
        public void ALongObservationGapStillHonorsTheAbsoluteJumpLimit()
        {
            var e = Confirm(1, Cup, "cup", Vector3.zero, 0);
            _world.Apply(Obs(1, Cup, "cup", Vector3.one * 10f), 3);
            Assert.That(e.Position.magnitude, Is.LessThanOrEqualTo(_world.Settings.MaxJumpPerUpdate + 0.0001f));
            Assert.AreEqual(1, e.ClampedJumps);
        }

        [Test]
        public void AHighObservationRateDoesNotLeaveAMovingObjectBehind()
        {
            // 240 observations per second: the speed clamp alone would allow under 2 cm per update, which smoothing
            // then shrinks further, so the entity would trail a hand-moved object forever.
            var e = Confirm(1, Book, "book", Vector3.zero, 0);
            var t = 0.05;
            const double step = 1.0 / 240.0;
            for (var i = 1; i <= 240; i++) _world.Apply(Obs(1, Book, "book", Vector3.right * (0.5f * i / 240f)), t += step);
            for (var i = 0; i < 240; i++) _world.Apply(Obs(1, Book, "book", Vector3.right * 0.5f), t += step);

            Assert.AreEqual(0.5f, e.Position.x, 0.03f);
        }

        [Test]
        public void ASparseReacquisitionCannotSkipTheJumpLimit()
        {
            var e = Confirm(1, Cup, "cup", Vector3.zero, 0);
            _world.MarkOccluded(1, 1);
            _world.Apply(Obs(1, Cup, "cup", Vector3.right * 10f), 2);
            var previous = e.Position;
            _world.Apply(Obs(1, Cup, "cup", Vector3.right * 10f), 3);
            Assert.That(Vector3.Distance(previous, e.Position), Is.LessThanOrEqualTo(_world.Settings.MaxJumpPerUpdate + 0.0001f));
        }

        [Test]
        public void ARealMovementStartsOnceAndEndsWhenTheObjectSettles()
        {
            var e = Confirm(1, Book, "book", Vector3.zero, 0);
            var t = 0.1;
            for (var i = 0; i < 10; i++)
            {
                t += 0.1;
                _world.Apply(Obs(1, Book, "book", new Vector3(0.05f * (i + 1), 0, 0)), t);
            }

            Assert.AreEqual(ObjectState.TrackedMoving, e.State);
            Assert.AreEqual(1, _log.MoveStarted);
            Assert.Greater(_log.PoseUpdated, 0);

            var settled = new Vector3(0.5f, 0, 0);
            for (var i = 0; i < 30; i++)
            {
                t += 0.1;
                _world.Apply(Obs(1, Book, "book", settled), t);
            }

            Assert.AreEqual(ObjectState.TrackedStatic, e.State);
            Assert.AreEqual(1, _log.MoveEnded);
            Assert.AreEqual(1, _log.MoveStarted, "One movement is one start.");
        }

        [Test]
        public void MovementEndsByTimeoutWhenObservationsStopArriving()
        {
            var e = Confirm(1, Book, "book", Vector3.zero, 0);
            var t = 0.1;
            for (var i = 0; i < 8; i++)
            {
                t += 0.1;
                _world.Apply(Obs(1, Book, "book", new Vector3(0.05f * (i + 1), 0, 0)), t);
            }

            Assert.AreEqual(ObjectState.TrackedMoving, e.State);
            _world.Tick(t + 0.2);
            Assert.AreEqual(ObjectState.TrackedMoving, e.State);
            _world.Tick(t + 1.0);

            Assert.AreEqual(ObjectState.TrackedStatic, e.State);
            Assert.AreEqual(1, _log.MoveEnded);
        }

        [Test]
        public void SmallNoiseNeverStartsAMovementAndNeverMovesTheCollider()
        {
            var e = Confirm(1, Book, "book", new Vector3(1, 0, 1), 0);
            var start = e.Position;
            var t = 0.1;
            for (var i = 0; i < 100; i++)
            {
                t += 0.1;
                var noise = new Vector3((i % 2 == 0 ? 1 : -1) * 0.002f, 0, (i % 3 == 0 ? 1 : -1) * 0.002f);
                _world.Apply(Obs(1, Book, "book", start + noise), t);
            }

            Assert.AreEqual(0, _log.MoveStarted);
            Assert.AreEqual(ObjectState.TrackedStatic, e.State);
            Assert.AreEqual(start, e.Position, "Hysteresis keeps a static object exactly where it settled.");
        }

        [Test]
        public void AnImplausibleJumpIsClampedNotApplied()
        {
            var e = Confirm(1, Cup, "cup", Vector3.zero, 0);
            for (var i = 1; i < 10; i++) _world.Apply(Obs(1, Cup, "cup", Vector3.zero), i * 0.1);

            _world.Apply(Obs(1, Cup, "cup", new Vector3(5, 0, 0)), 1.0);

            Assert.LessOrEqual(e.Position.x, _world.Settings.MaxSpeed * 0.1f + 0.06f);
            Assert.AreEqual(1, e.ClampedJumps);
        }

        // ---- Occlusion, loss, reacquire ----

        [Test]
        public void OcclusionFreezesThePoseAndKeepsTheEntity()
        {
            var e = Confirm(1, Cup, "cup", new Vector3(0.3f, 0, 0), 0);
            var id = e.StableId;
            _world.MarkOccluded(1, 1.0);

            Assert.AreEqual(ObjectState.Occluded, e.State);
            Assert.IsTrue(e.IsActive, "An occluded object still has a proxy.");
            Assert.AreEqual(1, _log.Occluded);
            Assert.AreEqual(id, e.StableId);
            Assert.AreEqual(new Vector3(0.3f, 0, 0), e.Position);

            _world.MarkOccluded(1, 1.1);
            Assert.AreEqual(1, _log.Occluded, "Marking twice is one event.");
        }

        [Test]
        public void AnOccludedObjectComesBackWithASmoothBlendNotATeleport()
        {
            var e = Confirm(1, Cup, "cup", Vector3.zero, 0);
            _world.MarkOccluded(1, 1.0);

            var back = e.Position + new Vector3(0.2f, 0, 0);
            _world.Apply(Obs(1, Cup, "cup", back), 2.0);

            Assert.AreEqual(ObjectState.TrackedStatic, e.State);
            Assert.AreEqual(1, _log.Reacquired);
            Assert.Less(e.Position.x, back.x, "The first pose after a reacquire is blended, not the raw observation.");

            var t = 2.0;
            for (var i = 0; i < 10; i++)
            {
                t += 0.1;
                _world.Apply(Obs(1, Cup, "cup", back), t);
            }

            Assert.AreEqual(back.x, e.Position.x, 0.01f);
        }

        [Test]
        public void LossDisablesTheProxyButRemembersTheEntity()
        {
            var e = Confirm(1, Cup, "cup", Vector3.zero, 0);
            _world.MarkLost(1, 2.0);

            Assert.AreEqual(ObjectState.Lost, e.State);
            Assert.IsFalse(e.IsActive);
            Assert.AreEqual(1, _log.Lost);
            Assert.AreEqual(1, _world.Objects.Count, "Kept in memory so its ID can return.");
            var active = new List<RealWorldObjectEntity>();
            _world.GetObjects(active, ObjectQuery.Active);
            Assert.AreEqual(0, active.Count);
        }

        [Test]
        public void ANewTrackOfTheSameClassNearbyGetsTheLostIdBack()
        {
            var e = Confirm(1, Cup, "cup", new Vector3(0.4f, 0, 0), 0);
            var id = e.StableId;
            _world.MarkLost(1, 2.0);

            var again = _world.Apply(Obs(9, Cup, "cup", new Vector3(0.45f, 0, 0)), 3.0);

            Assert.AreEqual(id, again.StableId);
            Assert.AreEqual(1, _log.Reacquired);
            Assert.AreEqual(1, _world.Objects.Count);
            Assert.AreEqual(ObjectState.TrackedStatic, again.State);
        }

        [Test]
        public void ANewTrackFarAwayIsANewEntity()
        {
            var e = Confirm(1, Cup, "cup", Vector3.zero, 0);
            _world.MarkLost(1, 2.0);

            var other = _world.Apply(Obs(9, Cup, "cup", new Vector3(2f, 0, 0)), 3.0);

            Assert.AreNotEqual(e.StableId, other.StableId);
            Assert.AreEqual(0, _log.Reacquired);
        }

        [Test]
        public void ANewTrackOfAnotherClassNeverTakesTheOldId()
        {
            var e = Confirm(1, Cup, "cup", Vector3.zero, 0);
            _world.MarkLost(1, 2.0);

            var other = _world.Apply(Obs(9, Book, "book", Vector3.zero), 3.0);

            Assert.AreNotEqual(e.StableId, other.StableId);
        }

        [Test]
        public void ALostEntityIsForgottenAfterTheMemoryWindow()
        {
            var e = Confirm(1, Cup, "cup", Vector3.zero, 0);
            var id = e.StableId;
            _world.MarkLost(1, 2.0);

            _world.Tick(2.0 + _world.Settings.LostMemorySeconds - 0.5);
            Assert.IsTrue(_world.TryGetObject(id, out _));
            _world.Tick(2.0 + _world.Settings.LostMemorySeconds + 0.5);

            Assert.IsFalse(_world.TryGetObject(id, out _));
            Assert.AreEqual(1, _log.Removed);
            Assert.AreEqual(0, _world.Objects.Count);
        }

        [Test]
        public void ALostTrackThatReturnsByItsOwnIdIsReacquired()
        {
            var e = Confirm(1, Cup, "cup", Vector3.zero, 0);
            e.State = ObjectState.Lost;
            e.LostAt = 1.0;

            var back = _world.Apply(Obs(1, Cup, "cup", Vector3.zero), 2.0);

            Assert.AreSame(e, back);
            Assert.AreEqual(ObjectState.TrackedStatic, back.State);
            Assert.AreEqual(1, _log.Reacquired);
        }

        // ---- Robustness ----

        [Test]
        public void AReusedTrackIdForAnotherClassIsANewObjectAndTheOldOneIsLost()
        {
            var cup = Confirm(1, Cup, "cup", Vector3.zero, 0);
            var cupId = cup.StableId;

            var book = _world.Apply(Obs(1, Book, "book", new Vector3(1f, 0f, 0f)), 1.0);
            _world.Apply(Obs(1, Book, "book", new Vector3(1f, 0f, 0f)), 1.1);

            Assert.AreNotEqual(cupId, book.StableId, "The cup's identity must not be dragged to the book.");
            Assert.AreEqual("book", book.Label);
            Assert.IsTrue(_world.TryGetObject(cupId, out var oldCup));
            Assert.AreEqual(ObjectState.Lost, oldCup.State);
            Assert.AreEqual("cup", oldCup.Label);
        }

        [Test]
        public void AnObjectNotObservedForLongIsLostEvenWithoutATrackerEvent()
        {
            var e = Confirm(1, Cup, "cup", Vector3.zero, 0);
            _world.Tick(_world.Settings.StaleSeconds - 0.5);
            Assert.IsTrue(e.IsActive);

            _world.Tick(_world.Settings.StaleSeconds + 0.5);

            Assert.AreEqual(ObjectState.Lost, e.State, "A stopped pipeline must not leave invisible colliders behind.");
            Assert.AreEqual(1, _log.Lost);
        }

        [Test]
        public void AStaleObjectThatIsSeenAgainKeepsItsIdentity()
        {
            var e = Confirm(1, Cup, "cup", Vector3.zero, 0);
            var id = e.StableId;
            _world.Tick(_world.Settings.StaleSeconds + 0.5);

            var back = _world.Apply(Obs(1, Cup, "cup", Vector3.zero), _world.Settings.StaleSeconds + 1.0);

            Assert.AreEqual(id, back.StableId);
            Assert.IsTrue(back.IsActive);
        }

        [Test]
        public void ClearReportsEveryVisibleEntityAsRemoved()
        {
            Confirm(1, Cup, "cup", Vector3.zero, 0);
            Confirm(2, Book, "book", new Vector3(1f, 0f, 0f), 0);
            _world.Apply(Obs(3, Cup, "cup", new Vector3(2f, 0f, 0f)), 0.2);

            _world.Clear();

            Assert.AreEqual(2, _log.Removed, "Candidates were never visible, so only the two real entities are reported.");
        }

        [Test]
        public void TurningAnObjectInPlaceMarksNavigationDirty()
        {
            var e = Confirm(1, Book, "book", Vector3.zero, 0);
            var baseline = _log.NavDirty;
            var t = 0.1;
            for (var i = 0; i < 20; i++)
            {
                t += 0.1;
                var o = Obs(1, Book, "book", Vector3.zero);
                o.Orientation = Quaternion.Euler(0f, 90f, 0f);
                _world.Apply(o, t);
            }

            Assert.Greater(Quaternion.Angle(Quaternion.identity, e.Rotation), 45f);
            Assert.Greater(_log.NavDirty, baseline, "A rotated obstacle has a different footprint.");
        }

        // ---- Queries ----

        void Populate()
        {
            _world.SetSurface(1, SurfaceType.HorizontalUp, new Vector3(0, 0, 0), Quaternion.identity, new Vector2(1.2f, 0.8f));
            Confirm(1, Cup, "cup", new Vector3(0.1f, Small.y * 0.5f, 0.1f), 0);
            Confirm(2, Cup, "cup", new Vector3(-0.4f, Small.y * 0.5f, 0.2f), 0);
            Confirm(3, Book, "book", new Vector3(0.3f, Small.y * 0.5f, -0.2f), 0);
            Confirm(4, Cup, "cup", new Vector3(3f, 1.5f, 3f), 0);
            _world.MarkOccluded(2, 1.0);
            _world.Apply(Obs(5, Book, "book", new Vector3(-2f, 0, 0), 0.3f), 1.0);
            _world.Apply(Obs(5, Book, "book", new Vector3(-2f, 0, 0), 0.3f), 1.1);
        }

        static List<RealWorldObjectEntity> Query(IRealityWorld world, in ObjectQuery q)
        {
            var list = new List<RealWorldObjectEntity>();
            world.GetObjects(list, q);
            return list;
        }

        [Test]
        public void QueryByLabel()
        {
            Populate();
            Assert.AreEqual(3, Query(_world, ObjectQuery.Active.WithLabel("cup")).Count);
            Assert.AreEqual(2, Query(_world, ObjectQuery.Active.WithLabel("book")).Count);
            Assert.AreEqual(0, Query(_world, ObjectQuery.Active.WithLabel("laptop")).Count);
        }

        [Test]
        public void QueryByTagUsesTheRolesOfTheClass()
        {
            Populate();
            Assert.AreEqual(3, Query(_world, ObjectQuery.Active.WithTag("cover")).Count);
            Assert.AreEqual(2, Query(_world, ObjectQuery.Active.WithTag("platform-anchor")).Count);
            var cup = Query(_world, ObjectQuery.Active.WithLabel("cup"))[0];
            cup.Tags.Add("goal-marker");
            Assert.AreEqual(1, Query(_world, ObjectQuery.Active.WithTag("goal-marker")).Count);
        }

        [Test]
        public void QueryByState()
        {
            Populate();
            Assert.AreEqual(1, Query(_world, new ObjectQuery { States = StateMask.Occluded }).Count);
            Assert.AreEqual(4, Query(_world, new ObjectQuery { States = StateMask.Static }).Count);
            Assert.AreEqual(0, Query(_world, new ObjectQuery { States = StateMask.Moving }).Count);
            Assert.AreEqual(5, Query(_world, ObjectQuery.Active).Count);
        }

        [Test]
        public void QueryByMovement()
        {
            var e = Confirm(1, Book, "book", Vector3.zero, 0);
            var t = 0.1;
            for (var i = 0; i < 8; i++)
            {
                t += 0.1;
                _world.Apply(Obs(1, Book, "book", new Vector3(0.05f * (i + 1), 0, 0)), t);
            }

            Assert.AreEqual(1, Query(_world, new ObjectQuery { States = StateMask.Moving }).Count);
            Assert.AreEqual(0, Query(_world, new ObjectQuery { States = StateMask.Static }).Count);
            Assert.IsTrue(e.IsMoving);
        }

        [Test]
        public void QueryByDistance()
        {
            Populate();
            var near = Query(_world, ObjectQuery.Active.Near(Vector3.zero, 0.5f));
            Assert.AreEqual(3, near.Count);
            Assert.AreEqual(5, Query(_world, ObjectQuery.Active.Near(Vector3.zero, 5f)).Count);
        }

        [Test]
        public void QueryBySurface()
        {
            Populate();
            var onDesk = Query(_world, ObjectQuery.Active.OnSurface(1));
            Assert.AreEqual(3, onDesk.Count);
            foreach (var e in onDesk) Assert.AreEqual(1, e.SurfaceId);
            Assert.AreEqual(2, Query(_world, ObjectQuery.Active.OnSurface(-1)).Count, "The floating cup and the book far away are on no surface.");
        }

        [Test]
        public void QueryByConfidence()
        {
            Populate();
            Assert.AreEqual(4, Query(_world, ObjectQuery.Active.WithMinConfidence(0.5f)).Count);
        }

        [Test]
        public void QueriesCombine()
        {
            Populate();
            var result = Query(_world, ObjectQuery.Active.WithLabel("cup").OnSurface(1).Near(Vector3.zero, 0.5f));
            Assert.AreEqual(2, result.Count);
        }

        [Test]
        public void AQueryWithNoStatesMeansActive()
        {
            Populate();
            Assert.AreEqual(5, Query(_world, new ObjectQuery()).Count);
        }

        [Test]
        public void LookupsByStableIdAndSurface()
        {
            Populate();
            var cup = Query(_world, ObjectQuery.Active.WithLabel("cup"))[0];
            Assert.IsTrue(_world.TryGetObject(cup.StableId, out var found));
            Assert.AreSame(cup, found);
            Assert.IsFalse(_world.TryGetObject(9999, out _));
            Assert.IsTrue(_world.TryGetSurface(1, out var desk));
            Assert.AreEqual(1, desk.SurfaceId);
            Assert.IsFalse(_world.TryGetSurface(42, out _));
        }

        [Test]
        public void ThePrimarySurfaceIsTheLargestUpwardOne()
        {
            Assert.IsNull(_world.GetPrimarySurface());
            _world.SetSurface(1, SurfaceType.HorizontalUp, Vector3.zero, Quaternion.identity, new Vector2(0.5f, 0.5f));
            _world.SetSurface(2, SurfaceType.HorizontalUp, Vector3.zero, Quaternion.identity, new Vector2(1.5f, 1f));
            _world.SetSurface(3, SurfaceType.HorizontalDown, Vector3.zero, Quaternion.identity, new Vector2(5f, 5f));
            Assert.AreEqual(2, _world.GetPrimarySurface().SurfaceId);
        }

        [Test]
        public void QueriesAllocateNothing()
        {
            Populate();
            var list = new List<RealWorldObjectEntity>(16);
            var q = ObjectQuery.Active.WithLabel("cup").Near(Vector3.zero, 5f);
            _world.GetObjects(list, q);

            AllocationAssert.None(() =>
            {
                for (var i = 0; i < 200; i++) _world.GetObjects(list, q);
            });
        }

        // ---- Navigation dirty events ----

        [Test]
        public void MovingAnObjectMarksNavigationDirtyButNoiseDoesNot()
        {
            Confirm(1, Book, "book", Vector3.zero, 0);
            var baseline = _log.NavDirty;
            var t = 0.1;
            for (var i = 0; i < 20; i++)
            {
                t += 0.1;
                _world.Apply(Obs(1, Book, "book", new Vector3(0.001f * (i % 2), 0, 0)), t);
            }

            Assert.AreEqual(baseline, _log.NavDirty, "Noise on a static object must not rebuild navigation.");

            for (var i = 0; i < 10; i++)
            {
                t += 0.1;
                _world.Apply(Obs(1, Book, "book", new Vector3(0.06f * (i + 1), 0, 0)), t);
            }

            Assert.Greater(_log.NavDirty, baseline);
        }

        // ---- Events and cleanup ----

        [Test]
        public void SubscribersAreCountedSoLeaksAreVisible()
        {
            Assert.AreEqual(10, _world.SubscriberCount);
            var fresh = new ObjectRegistry();
            Assert.AreEqual(0, fresh.SubscriberCount);
        }

        [Test]
        public void ClearForgetsEverythingAndRestartsTheIds()
        {
            Populate();
            _world.Clear();
            Assert.AreEqual(0, _world.Objects.Count);
            Assert.AreEqual(0, _world.Surfaces.Count);
            var e = Confirm(1, Cup, "cup", Vector3.zero, 0);
            Assert.AreEqual(1, e.StableId);
        }

        // ---- Scene graph ----

        [Test]
        public void TheSceneGraphStoresAndFindsRelations()
        {
            var g = new SceneGraph();
            g.Set(new RelationEdge(1, RelationType.On, 2, 0.8f));
            g.Set(new RelationEdge(1, RelationType.Near, 3));
            g.Set(new RelationEdge(4, RelationType.Left, 1));

            Assert.AreEqual(3, g.Count);
            Assert.IsTrue(g.TryGet(1, RelationType.On, 2, out var edge));
            Assert.AreEqual(0.8f, edge.Confidence, 1e-6f);
            Assert.IsFalse(g.TryGet(2, RelationType.On, 1, out _), "Relations are directed.");

            var from = new List<RelationEdge>();
            g.GetFrom(1, from);
            Assert.AreEqual(2, from.Count);
            var to = new List<RelationEdge>();
            g.GetTo(1, to);
            Assert.AreEqual(1, to.Count);
        }

        [Test]
        public void ASetOfTheSameTripleReplacesInsteadOfDuplicating()
        {
            var g = new SceneGraph();
            g.Set(new RelationEdge(1, RelationType.On, 2, 0.5f));
            g.Set(new RelationEdge(1, RelationType.On, 2, 0.9f));
            Assert.AreEqual(1, g.Count);
            g.TryGet(1, RelationType.On, 2, out var edge);
            Assert.AreEqual(0.9f, edge.Confidence, 1e-6f);
        }

        [Test]
        public void RemovingAnEntityRemovesItsEdges()
        {
            var g = new SceneGraph();
            g.Set(new RelationEdge(1, RelationType.On, 2));
            g.Set(new RelationEdge(3, RelationType.Near, 1));
            g.Set(new RelationEdge(3, RelationType.Near, 4));

            Assert.AreEqual(2, g.RemoveEntity(1));
            Assert.AreEqual(1, g.Count);
            Assert.IsTrue(g.Remove(3, RelationType.Near, 4));
            Assert.IsFalse(g.Remove(3, RelationType.Near, 4));
        }

        [Test]
        public void TheWorldExposesRelationsAndDropsThemWhenAnEntityIsForgotten()
        {
            var a = Confirm(1, Cup, "cup", Vector3.zero, 0);
            var b = Confirm(2, Book, "book", new Vector3(1, 0, 0), 0);
            _world.Relations.Set(new RelationEdge(a.StableId, RelationType.Near, b.StableId));
            Assert.IsTrue(_world.TryGetRelation(a.StableId, RelationType.Near, b.StableId, out _));

            _world.MarkLost(1, 1.0);
            _world.Tick(1.0 + _world.Settings.LostMemorySeconds + 1.0);

            Assert.IsFalse(_world.TryGetRelation(a.StableId, RelationType.Near, b.StableId, out _));
        }

        // ---- Mock world provider ----

        static MockWorldProvider Script()
        {
            var mock = new MockWorldProvider(new WorldSettings(), Classes());
            mock.Surface(0, 1, Vector3.zero, new Vector2(1.2f, 0.8f))
                .Hold(0, 2, 1, "cup", new Vector3(0.1f, 0.05f, 0.1f), Small, Cup)
                .Hold(0, 1, 2, "book", new Vector3(0.4f, 0.02f, 0f), new Vector3(0.2f, 0.03f, 0.15f), Book)
                .Slide(1, 2, 2, "book", new Vector3(0.4f, 0.02f, 0f), new Vector3(0.7f, 0.02f, 0f), new Vector3(0.2f, 0.03f, 0.15f), Book)
                .Occlude(2.5, 1)
                .Observe(3.2, 1, "cup", new Vector3(0.1f, 0.05f, 0.1f), Small, Cup)
                .Lose(3.5, 2);
            return mock;
        }

        static List<string> Record(MockWorldProvider mock, double seconds)
        {
            var events = new List<string>();
            var w = mock.World;
            w.ObjectAdded += e => events.Add("added " + e.StableId + " " + e.Label);
            w.ObjectLost += e => events.Add("lost " + e.StableId);
            w.ObjectOccluded += e => events.Add("occluded " + e.StableId);
            w.ObjectReacquired += e => events.Add("reacquired " + e.StableId);
            w.ObjectMoveStarted += m => events.Add("move-start " + m.Entity.StableId);
            w.ObjectMoveEnded += m => events.Add("move-end " + m.Entity.StableId);
            mock.Advance(seconds);
            foreach (var e in w.Objects) events.Add("final " + e.StableId + " " + e.State + " " + e.Position.ToString("F4"));
            return events;
        }

        [Test]
        public void TheMockWorldPlaysAScriptedSequence()
        {
            var mock = Script();
            var events = Record(mock, 4.0);

            CollectionAssert.Contains(events, "added 1 cup");
            CollectionAssert.Contains(events, "added 2 book");
            CollectionAssert.Contains(events, "move-start 2");
            CollectionAssert.Contains(events, "occluded 1");
            CollectionAssert.Contains(events, "reacquired 1");
            CollectionAssert.Contains(events, "lost 2");
        }

        [Test]
        public void TheMockWorldIsDeterministic()
        {
            var first = Record(Script(), 4.0);
            var second = Record(Script(), 4.0);
            CollectionAssert.AreEqual(first, second);
        }

        [Test]
        public void TheMockWorldReplaysTheSameAfterARestart()
        {
            var mock = Script();
            var firstAdded = Record(mock, 4.0).FindAll(e => e.StartsWith("added ")).Count;
            mock.Restart();
            var events = new List<string>();
            mock.World.ObjectAdded += e => events.Add("added " + e.StableId + " " + e.Label);
            mock.Advance(4.0);

            CollectionAssert.Contains(events, "added 1 cup");
            CollectionAssert.Contains(events, "added 2 book");
            Assert.AreEqual(firstAdded, events.Count);
        }

        [Test]
        public void TheMockWorldNeverRunsBackwards()
        {
            var mock = Script();
            mock.Update(2.0);
            var count = mock.World.Objects.Count;
            mock.Update(0.5);
            Assert.AreEqual(2.0, mock.Now);
            Assert.AreEqual(count, mock.World.Objects.Count);
        }

        [Test]
        public void TheMockWorldIsUsableThroughTheGameplayInterfaceOnly()
        {
            IWorldProvider provider = Script();
            provider.Update(1.5);
            IRealityWorld world = provider.World;

            var cups = new List<RealWorldObjectEntity>();
            world.GetObjects(cups, ObjectQuery.Active.WithLabel("cup"));

            Assert.AreEqual(1, cups.Count);
            Assert.IsNotNull(world.GetPrimarySurface());
            Assert.AreEqual(1, cups[0].SurfaceId);
        }
    }
}
