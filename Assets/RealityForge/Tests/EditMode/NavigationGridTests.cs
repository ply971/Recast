using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using RealityForge.Navigation;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>S3-T06: grid, obstacle stamping and A* on synthetic tabletop maps. Pure C#.</summary>
    public class NavigationGridTests
    {
        const float Cell = 0.025f;
        static readonly Vector2 Desk = new Vector2(1.2f, 0.8f);

        NavGrid _grid;
        GridPathfinder _finder;
        readonly List<Vector2> _path = new List<Vector2>(64);

        static readonly Vector2 Left = new Vector2(-0.5f, 0f);
        static readonly Vector2 Right = new Vector2(0.5f, 0f);

        [SetUp]
        public void SetUp()
        {
            _grid = new NavGrid(Desk, Cell);
            _finder = new GridPathfinder(_grid);
        }

        static Footprint Box(float x, float y, float halfX, float halfY, float degrees = 0f) =>
            new Footprint(new Vector2(x, y), new Vector2(halfX, halfY), degrees * Mathf.Deg2Rad);

        /// <summary>A wall from one edge of the desk to the other, across the route.</summary>
        static Footprint Wall(float x) => Box(x, 0f, 0.03f, 0.5f);

        float Length()
        {
            var total = 0f;
            for (var i = 1; i < _path.Count; i++) total += Vector2.Distance(_path[i - 1], _path[i]);
            return total;
        }

        void AssertPathAvoidsObstacles()
        {
            for (var i = 1; i < _path.Count; i++)
                Assert.IsTrue(_finder.LineOfSight(_path[i - 1], _path[i]), "Segment " + i + " crosses an obstacle.");
        }

        // ---- Grid ----

        [Test]
        public void ASnappedGoalInTheStartCellNeverEndsInsideAnObstacle()
        {
            var blocked = _grid.CellCenter(24, 16);
            _grid.Add(new Footprint(blocked, Vector2.one * (Cell * 0.4f), 0f));
            var start = _grid.CellCenter(24, 15);
            Assert.AreEqual(PathResult.Found, _finder.Find(start, blocked, _path));
            foreach (var point in _path)
            {
                Assert.IsTrue(_grid.TryCell(point, out var x, out var y));
                Assert.IsFalse(_grid.IsBlocked(x, y));
            }

            AssertPathAvoidsObstacles();
        }

        [Test]
        public void TheGridCoversTheDeskAndIsCentredOnIt()
        {
            Assert.AreEqual(48, _grid.Width);
            Assert.AreEqual(32, _grid.Height);
            Assert.IsTrue(_grid.TryCell(Vector2.zero, out var x, out var y));
            Assert.AreEqual(24, x);
            Assert.AreEqual(16, y);
            Assert.IsFalse(_grid.TryCell(new Vector2(0.7f, 0f), out _, out _));
        }

        [Test]
        public void AddingAndRemovingTheSameFootprintRestoresTheGrid()
        {
            var f = Box(0.1f, 0.05f, 0.1f, 0.06f, 30f);
            _grid.Add(f);
            Assert.Greater(_grid.BlockedCells, 0);
            _grid.Remove(f);
            Assert.AreEqual(0, _grid.BlockedCells);
        }

        [Test]
        public void OverlappingObstaclesKeepTheOverlapBlockedUntilBothAreGone()
        {
            var a = Box(0f, 0f, 0.1f, 0.1f);
            var b = Box(0.08f, 0f, 0.1f, 0.1f);
            _grid.Add(a);
            _grid.Add(b);
            _grid.Remove(a);

            Assert.IsTrue(_grid.TryCell(new Vector2(0.05f, 0f), out var x, out var y));
            Assert.IsTrue(_grid.IsBlocked(x, y), "Still covered by b.");
            _grid.Remove(b);
            Assert.AreEqual(0, _grid.BlockedCells);
        }

        [Test]
        public void ARotatedFootprintBlocksItsDiagonalNotItsBoundingBoxCorners()
        {
            _grid.Add(Box(0f, 0f, 0.2f, 0.02f, 45f));

            Assert.IsTrue(_grid.TryCell(new Vector2(0.1f, 0.1f), out var x, out var y));
            Assert.IsTrue(_grid.IsBlocked(x, y), "On the diagonal.");
            Assert.IsTrue(_grid.TryCell(new Vector2(0.1f, -0.1f), out x, out y));
            Assert.IsFalse(_grid.IsBlocked(x, y), "Corner of the bounding box, not the object.");
        }

        [Test]
        public void AFootprintOffTheDeskChangesNothing()
        {
            var r = _grid.Add(Box(3f, 3f, 0.1f, 0.1f));
            Assert.IsTrue(r.IsEmpty);
            Assert.AreEqual(0, _grid.BlockedCells);
        }

        [Test]
        public void StampingTouchesOnlyTheChangedRegion()
        {
            _grid.Add(Box(-0.3f, 0.1f, 0.05f, 0.05f));
            var before = Snapshot();
            var f = Box(0.3f, -0.1f, 0.05f, 0.05f);
            var r = _grid.Add(f);
            var after = Snapshot();

            for (var y = 0; y < _grid.Height; y++)
            {
                for (var x = 0; x < _grid.Width; x++)
                {
                    var inside = x >= r.MinX && x <= r.MaxX && y >= r.MinY && y <= r.MaxY;
                    if (!inside) Assert.AreEqual(before[_grid.Index(x, y)], after[_grid.Index(x, y)], "Cell " + x + "," + y + " changed outside the region.");
                }
            }

            Assert.Less(r.CellCount, _grid.CellCount / 20);
        }

        bool[] Snapshot()
        {
            var s = new bool[_grid.CellCount];
            for (var i = 0; i < s.Length; i++) s[i] = _grid.IsBlocked(i);
            return s;
        }

        [Test]
        public void TheVersionChangesOnlyWhenWalkabilityChanges()
        {
            var v0 = _grid.Version;
            var f = Box(0f, 0f, 0.05f, 0.05f);
            _grid.Add(f);
            var v1 = _grid.Version;
            Assert.Greater(v1, v0);
            _grid.Add(f);
            Assert.AreEqual(v1, _grid.Version, "Already blocked cells did not change walkability.");
            _grid.Remove(f);
            Assert.AreEqual(v1, _grid.Version, "Still blocked once.");
            _grid.Remove(f);
            Assert.Greater(_grid.Version, v1);
        }

        // ---- Paths ----

        [Test]
        public void AnOpenDeskGivesAStraightLine()
        {
            Assert.AreEqual(PathResult.Found, _finder.Find(Left, Right, _path));
            Assert.AreEqual(2, _path.Count, "Line of sight smoothing leaves only start and goal.");
            Assert.AreEqual(Left, _path[0]);
            Assert.AreEqual(Right, _path[1]);
        }

        [Test]
        public void ASingleObstacleIsWalkedAround()
        {
            _grid.Add(Box(0f, 0f, 0.1f, 0.15f));

            Assert.AreEqual(PathResult.Found, _finder.Find(Left, Right, _path));
            Assert.Greater(_path.Count, 2);
            AssertPathAvoidsObstacles();
            Assert.Less(Length(), 1.4f, "Around the box, not around the whole desk.");
        }

        [Test]
        public void AFullyBlockedRouteReportsNoPath()
        {
            _grid.Add(Wall(0f));
            Assert.AreEqual(PathResult.NoPath, _finder.Find(Left, Right, _path));
            Assert.AreEqual(0, _path.Count);
        }

        [Test]
        public void MovingTheObstacleAwayOpensTheRouteAgain()
        {
            var wall = Wall(0f);
            _grid.Add(wall);
            Assert.AreEqual(PathResult.NoPath, _finder.Find(Left, Right, _path));

            _grid.Remove(wall);
            _grid.Add(Box(0f, 0.35f, 0.05f, 0.05f));
            Assert.AreEqual(PathResult.Found, _finder.Find(Left, Right, _path));
            Assert.AreEqual(2, _path.Count);
        }

        [Test]
        public void AnObstacleThatAppearsOnThePathChangesThePath()
        {
            Assert.AreEqual(PathResult.Found, _finder.Find(Left, Right, _path));
            var straight = Length();

            _grid.Add(Box(0f, 0f, 0.08f, 0.2f));
            Assert.AreEqual(PathResult.Found, _finder.Find(Left, Right, _path));
            Assert.Greater(Length(), straight + 0.01f);
            AssertPathAvoidsObstacles();
        }

        [Test]
        public void AStartJustInsideAnObstacleIsMovedToTheNearestFreeCell()
        {
            _grid.Add(Box(-0.5f, 0f, 0.04f, 0.04f));

            Assert.AreEqual(PathResult.Found, _finder.Find(Left, Right, _path));
            Assert.AreEqual(Left, _path[0]);
            Assert.Greater(_path.Count, 2, "The path steps out of the obstacle first.");
        }

        [Test]
        public void AStartDeepInsideAnObstacleIsReported()
        {
            _grid.Add(Box(-0.5f, 0f, 0.2f, 0.2f));
            Assert.AreEqual(PathResult.StartBlocked, _finder.Find(Left, Right, _path));
        }

        [Test]
        public void AGoalDeepInsideAnObstacleIsReported()
        {
            _grid.Add(Box(0.5f, 0f, 0.2f, 0.2f));
            Assert.AreEqual(PathResult.GoalBlocked, _finder.Find(Left, Right, _path));
        }

        [Test]
        public void AGoalJustInsideAnObstacleEndsAtTheNearestFreeCell()
        {
            _grid.Add(Box(0.5f, 0f, 0.03f, 0.03f));
            Assert.AreEqual(PathResult.Found, _finder.Find(Left, Right, _path));
            Assert.AreNotEqual(Right, _path[_path.Count - 1]);
            Assert.Less(Vector2.Distance(Right, _path[_path.Count - 1]), 0.1f);
        }

        [Test]
        public void PointsOffTheDeskAreReported()
        {
            Assert.AreEqual(PathResult.OutsideField, _finder.Find(new Vector2(-2f, 0f), Right, _path));
            Assert.AreEqual(PathResult.OutsideField, _finder.Find(Left, new Vector2(0f, 3f), _path));
        }

        [Test]
        public void SeveralObstaclesFormAMaze()
        {
            _grid.Add(Box(-0.25f, -0.1f, 0.03f, 0.3f));
            _grid.Add(Box(0f, 0.1f, 0.03f, 0.3f));
            _grid.Add(Box(0.25f, -0.1f, 0.03f, 0.3f));

            Assert.AreEqual(PathResult.Found, _finder.Find(Left, Right, _path));
            AssertPathAvoidsObstacles();
            Assert.Greater(Length(), 1.4f, "It has to weave through the gaps.");
        }

        [Test]
        public void TheSearchStopsAtItsBudget()
        {
            _grid.Add(Wall(0f));
            _finder.MaxExpansions = 50;
            Assert.AreEqual(PathResult.Budget, _finder.Find(Left, Right, _path));
        }

        [Test]
        public void RepeatedSearchesGiveTheSameAnswer()
        {
            _grid.Add(Box(0f, 0f, 0.08f, 0.2f));
            _finder.Find(Left, Right, _path);
            var first = new List<Vector2>(_path);
            for (var i = 0; i < 20; i++) _finder.Find(Left, Right, _path);
            CollectionAssert.AreEqual(first, _path);
        }

        [Test]
        public void SearchingAllocatesNothingAfterWarmUp()
        {
            _grid.Add(Box(0f, 0f, 0.08f, 0.2f));

            // Enough warm-up for any runtime that recompiles hot methods after a few dozen calls.
            for (var i = 0; i < 200; i++) _finder.Find(Left, Right, _path);

            AllocationAssert.None(() =>
            {
                for (var i = 0; i < 100; i++) _finder.Find(Left, Right, _path);
            });
        }

        // ---- Profiling with a time budget ----

        /// <summary>
        /// A 4 m by 4 m field at 2.5 cm, twelve obstacles, one moving back and forth. Measures the restamp that runs per
        /// movement event and a worst-case corner-to-corner search. The budget is for a desktop CPU. Phone numbers are
        /// recorded separately in Docs/PROJECT_DECISIONS.md.
        /// </summary>
        [Test]
        public void MovementUpdateAndSearchStayInsideTheFrameBudget()
        {
            var grid = new NavGrid(new Vector2(4f, 4f), Cell);
            var finder = new GridPathfinder(grid);
            var path = new List<Vector2>(128);
            for (var i = 0; i < 12; i++) grid.Add(Box(-1.5f + i * 0.27f, (i % 2 == 0 ? 1 : -1) * 0.4f, 0.1f, 0.6f, i * 15f));

            var moving = Box(0f, 0f, 0.12f, 0.08f);
            grid.Add(moving);
            finder.Find(new Vector2(-1.9f, -1.9f), new Vector2(1.9f, 1.9f), path);

            const int Rounds = 200;
            var restamp = Stopwatch.StartNew();
            for (var i = 0; i < Rounds; i++)
            {
                grid.Remove(moving);
                moving.Center = new Vector2(Mathf.Sin(i * 0.1f) * 0.5f, 0f);
                grid.Add(moving);
            }

            restamp.Stop();

            var search = Stopwatch.StartNew();
            for (var i = 0; i < Rounds; i++) finder.Find(new Vector2(-1.9f, -1.9f), new Vector2(1.9f, 1.9f), path);
            search.Stop();

            var restampMs = restamp.Elapsed.TotalMilliseconds / Rounds;
            var searchMs = search.Elapsed.TotalMilliseconds / Rounds;
            TestContext.WriteLine($"grid {grid.Width}x{grid.Height} restamp_ms={restampMs:F4} search_ms={searchMs:F3} expanded={finder.Expanded}");

            Assert.Less(restampMs, 0.25, "Moving one obstacle must cost a small fraction of a frame.");
            Assert.Less(searchMs, 4.0, "A worst-case search must fit inside a frame on a desktop.");
        }
    }
}
