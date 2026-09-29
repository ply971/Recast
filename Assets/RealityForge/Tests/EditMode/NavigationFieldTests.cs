using System;
using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Navigation;
using RealityForge.WorldModel;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.EditMode
{
    /// <summary>S3-T06: the navigation field fed by the scripted mock world. No camera, no ML.</summary>
    public class NavigationFieldTests
    {
        const int Book = 73;
        const int Phone = 67;
        const int Scissors = 76;
        static readonly Vector3 BookSize = new Vector3(0.15f, 0.04f, 0.22f);
        static readonly Vector3 Start = new Vector3(-0.5f, 0f, 0f);
        static readonly Vector3 Goal = new Vector3(0.5f, 0f, 0f);

        GameObject _host;
        NavigationField _field;
        MockWorldProvider _mock;
        readonly List<Vector3> _path = new List<Vector3>(64);
        readonly List<NavigationChange> _changes = new List<NavigationChange>();

        static ClassMap Classes() => ClassMap.Parse(
            "{\"version\":1,\"classes\":[" +
            "{\"id\":73,\"label\":\"book\",\"roles\":[\"obstacle\",\"platform-anchor\"]}," +
            "{\"id\":67,\"label\":\"cell phone\",\"roles\":[\"obstacle\"]}," +
            "{\"id\":76,\"label\":\"scissors\",\"roles\":[\"puzzle-object\"]}]}");

        [SetUp]
        public void SetUp()
        {
            _mock = new MockWorldProvider(new WorldSettings(), Classes());
            _mock.Surface(0, 1, Vector3.zero, new Vector2(1.2f, 0.8f));
            _host = new GameObject("Navigation");
            _field = _host.AddComponent<NavigationField>();
            _field.Bind(_mock.World);
            _field.ObstaclesChanged += c => _changes.Add(c);
            _changes.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            _field.Bind(null);
            Object.DestroyImmediate(_host);
        }

        void Run(double until)
        {
            while (_mock.Now < until - 1e-9)
            {
                _mock.Update(Math.Min(until, _mock.Now + 0.05));
                _field.Step();
            }
        }

        /// <summary>A long object across the whole route, from one desk edge to the other.</summary>
        static readonly Vector3 WallSize = new Vector3(0.06f, 0.05f, 0.9f);

        // ---- Setup and surface ----

        [Test]
        public void TheFieldIsEmptyUntilASurfaceExistsAndThenBuildsAGrid()
        {
            var fresh = new MockWorldProvider();
            var go = new GameObject("Empty");
            var field = go.AddComponent<NavigationField>();
            field.Bind(fresh.World);
            field.Step();

            Assert.IsFalse(field.IsReady);
            Assert.AreEqual(PathResult.NoSurface, field.RequestPath(Start, Goal, _path));
            Assert.IsFalse(field.HasPath(Start, Goal));

            field.Bind(null);
            Object.DestroyImmediate(go);

            Run(0.1);
            Assert.IsTrue(_field.IsReady);
            Assert.AreEqual(48, _field.Grid.Width);
            Assert.IsTrue(_field.HasPath(Start, Goal));
        }

        [Test]
        public void AnOpenDeskGivesAStraightPathOnTheSurface()
        {
            Run(0.1);
            Assert.AreEqual(PathResult.Found, _field.RequestPath(Start, Goal, _path));
            Assert.AreEqual(2, _path.Count);
            Assert.AreEqual(0f, _path[0].y, 1e-5f);
        }

        [Test]
        public void ObstacleRolesBlockAndOtherRolesDoNot()
        {
            _mock.Hold(0, 0.5, 1, "book", Vector3.zero, BookSize, Book);
            _mock.Hold(0, 0.5, 2, "scissors", new Vector3(0.3f, 0f, 0.2f), new Vector3(0.1f, 0.02f, 0.2f), Scissors);
            Run(0.5);

            Assert.AreEqual(1, _field.ObstacleCount, "Only the book has an obstacle role.");
            Assert.IsFalse(_field.IsWalkable(Vector3.zero));
            Assert.IsTrue(_field.IsWalkable(new Vector3(0.3f, 0f, 0.2f)));
        }

        [Test]
        public void TheRouteGoesAroundARealObstacle()
        {
            _mock.Hold(0, 0.5, 1, "book", Vector3.zero, BookSize, Book);
            Run(0.5);

            Assert.AreEqual(PathResult.Found, _field.RequestPath(Start, Goal, _path));
            Assert.Greater(_path.Count, 2);
            for (var i = 0; i < _path.Count; i++) Assert.IsTrue(_field.IsWalkable(_path[i]), "Waypoint " + i + " is inside an obstacle.");
        }

        [Test]
        public void AFullyBlockedRouteReportsNoPath()
        {
            _mock.Hold(0, 0.5, 1, "book", Vector3.zero, WallSize, Book);
            Run(0.5);

            Assert.AreEqual(PathResult.NoPath, _field.RequestPath(Start, Goal, _path));
            Assert.IsFalse(_field.HasPath(Start, Goal));
        }

        [Test]
        public void MovingTheBlockerAwayReopensTheRouteWithoutARebuild()
        {
            _mock.Hold(0, 1.0, 1, "book", Vector3.zero, WallSize, Book)
                .Slide(1.0, 2.0, 1, "book", Vector3.zero, new Vector3(0f, 0f, 0.6f), WallSize, Book)
                .Hold(2.0, 3.5, 1, "book", new Vector3(0f, 0f, 0.6f), WallSize, Book);
            Run(1.0);
            Assert.IsFalse(_field.HasPath(Start, Goal));
            var surfaceRebuilds = _changes.FindAll(c => c.SurfaceChanged).Count;

            Run(3.5);

            Assert.IsTrue(_field.HasPath(Start, Goal), "The wall moved off the route.");
            Assert.AreEqual(surfaceRebuilds, _changes.FindAll(c => c.SurfaceChanged).Count, "Moving an object must not rebuild the whole field.");
        }

        [Test]
        public void MovingOneObstacleLeavesTheOtherStampedExactlyAsBefore()
        {
            _mock.Hold(0, 3.0, 1, "book", new Vector3(-0.3f, 0f, 0.2f), BookSize, Book)
                .Hold(0, 1.0, 2, "cell phone", new Vector3(0.2f, 0f, -0.2f), new Vector3(0.07f, 0.01f, 0.15f), Phone)
                .Slide(1.0, 2.0, 2, "cell phone", new Vector3(0.2f, 0f, -0.2f), new Vector3(0.4f, 0f, -0.2f), new Vector3(0.07f, 0.01f, 0.15f), Phone)
                .Hold(2.0, 3.0, 2, "cell phone", new Vector3(0.4f, 0f, -0.2f), new Vector3(0.07f, 0.01f, 0.15f), Phone);
            Run(1.0);

            var book = _mock.World.Objects[0].Label == "book" ? _mock.World.Objects[0] : _mock.World.Objects[1];
            Assert.IsTrue(_field.TryGetFootprint(book.StableId, out var before));
            var version = _field.Version;

            Run(3.0);

            Assert.IsTrue(_field.TryGetFootprint(book.StableId, out var after));
            Assert.AreEqual(before.Center, after.Center);
            Assert.Greater(_field.Version, version);
            Assert.IsFalse(_field.IsWalkable(new Vector3(0.4f, 0f, -0.2f)), "The phone is stamped at its new place.");
            Assert.IsTrue(_field.IsWalkable(new Vector3(0.2f, 0f, -0.3f)), "Its old place is free again.");
        }

        [Test]
        public void AnObjectHeldInTheAirDoesNotBlock()
        {
            _mock.Hold(0, 0.5, 1, "book", new Vector3(0f, 0.4f, 0f), BookSize, Book);
            Run(0.5);
            Assert.AreEqual(0, _field.ObstacleCount);
        }

        [Test]
        public void ALostObjectStopsBlocking()
        {
            _mock.Hold(0, 1.0, 1, "book", Vector3.zero, WallSize, Book).Lose(1.2, 1);
            Run(1.0);
            Assert.IsFalse(_field.HasPath(Start, Goal));

            Run(1.3);
            Assert.AreEqual(0, _field.ObstacleCount);
            Assert.IsTrue(_field.HasPath(Start, Goal));
        }

        [Test]
        public void AnOccludedObjectKeepsBlocking()
        {
            _mock.Hold(0, 1.0, 1, "book", Vector3.zero, WallSize, Book).Occlude(1.2, 1);
            Run(1.5);
            Assert.AreEqual(1, _field.ObstacleCount);
            Assert.IsFalse(_field.HasPath(Start, Goal));
        }

        [Test]
        public void LosingTheSurfaceEmptiesTheFieldAndFindingItAgainRestoresObstacles()
        {
            _mock.Hold(0, 3.0, 1, "book", Vector3.zero, BookSize, Book)
                .RemoveSurface(1.0, 1)
                .Surface(2.0, 1, Vector3.zero, new Vector2(1.2f, 0.8f));
            Run(0.9);
            Assert.AreEqual(1, _field.ObstacleCount);

            Run(1.5);
            Assert.IsFalse(_field.IsReady);
            Assert.AreEqual(PathResult.NoSurface, _field.RequestPath(Start, Goal, _path));

            Run(2.5);
            Assert.IsTrue(_field.IsReady);
            Assert.AreEqual(1, _field.ObstacleCount, "Obstacles come back with the surface.");
        }

        [Test]
        public void AResizedSurfaceRebuildsTheGrid()
        {
            _mock.Hold(0, 2.0, 1, "book", Vector3.zero, BookSize, Book)
                .Surface(1.0, 1, Vector3.zero, new Vector2(2.0f, 1.2f));
            Run(0.5);
            Assert.AreEqual(48, _field.Grid.Width);

            Run(1.5);
            Assert.AreEqual(80, _field.Grid.Width);
            Assert.AreEqual(1, _field.ObstacleCount);
            Assert.IsTrue(_changes.Exists(c => c.SurfaceChanged));
        }

        [Test]
        public void PointsOffTheSurfaceAreReported()
        {
            Run(0.1);
            Assert.AreEqual(PathResult.OutsideField, _field.RequestPath(new Vector3(-3f, 0f, 0f), Goal, _path));
        }

        [Test]
        public void ChangeEventsArriveOncePerStepAtMost()
        {
            for (var i = 0; i < 6; i++) _mock.Hold(0, 0.5, i + 1, "book", new Vector3(-0.45f + i * 0.18f, 0f, 0f), new Vector3(0.1f, 0.03f, 0.1f), Book);
            _mock.Update(0.5);
            _changes.Clear();

            _field.Step();
            Assert.LessOrEqual(_changes.Count, 1);
            _field.Step();
            _field.Step();
            Assert.LessOrEqual(_changes.Count, 1, "Nothing changed, nothing is published.");
        }

        [Test]
        public void AZeroBudgetStillMakesProgressEveryStep()
        {
            _field.BudgetMs = 0f;
            for (var i = 0; i < 5; i++) _mock.Hold(0, 0.5, i + 1, "book", new Vector3(-0.4f + i * 0.2f, 0f, 0.2f), new Vector3(0.08f, 0.03f, 0.08f), Book);
            _mock.Update(0.5);

            _field.Step();
            var pending = _field.PendingUpdates;
            Assert.Greater(pending, 0, "A zero budget does one restamp per step.");
            for (var i = 0; i < 10; i++) _field.Step();
            Assert.AreEqual(0, _field.PendingUpdates);
            Assert.AreEqual(5, _field.ObstacleCount);
        }

        [Test]
        public void SteadyStateStepsAndSearchesAllocateNothing()
        {
            _mock.Hold(0, 5.0, 1, "book", Vector3.zero, BookSize, Book);
            Run(1.0);
            for (var i = 0; i < 50; i++)
            {
                _field.Step();
                _field.RequestPath(Start, Goal, _path);
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++)
            {
                _field.Step();
                _field.RequestPath(Start, Goal, _path);
            }

            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, allocated);
        }

        [Test]
        public void AnotherWorldReplacesTheObstaclesAndUnsubscribesTheOld()
        {
            _mock.Hold(0, 0.5, 1, "book", Vector3.zero, BookSize, Book);
            Run(0.5);
            var subscribers = _mock.Registry.SubscriberCount;

            _field.Bind(new MockWorldProvider().World);
            Assert.AreEqual(subscribers - 4, _mock.Registry.SubscriberCount);
            Assert.IsFalse(_field.IsReady);
        }
    }
}
