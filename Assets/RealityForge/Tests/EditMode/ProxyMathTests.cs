using System;
using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.PhysicsProxies;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>S3-T02: proxy geometry, smoothing, hysteresis and the proxy budget. Pure math, no physics needed.</summary>
    public class ProxyMathTests
    {
        ProxySettings _s;

        [SetUp]
        public void SetUp() => _s = new ProxySettings();

        static RealWorldObjectEntity Entity(int id, float confidence = 0.9f, Vector3? position = null, ObjectState state = ObjectState.TrackedStatic, float stability = 1f)
        {
            return new RealWorldObjectEntity
            {
                StableId = id,
                State = state,
                Confidence = confidence,
                Stability = stability,
                Position = position ?? Vector3.zero,
                Extents = new Vector3(0.1f, 0.1f, 0.1f),
            };
        }

        // ---- Size and type ----

        [Test]
        public void TurningInPlaceUpdatesRotationWithoutMovingThePosition()
        {
            var state = new ProxyState();
            state.Step(0.1f, Vector3.zero, Quaternion.identity, Vector3.one, false, _s, out _);
            var target = Quaternion.Euler(0f, 90f, 0f);
            Assert.IsTrue(state.Step(0.1f, Vector3.zero, target, Vector3.one, false, _s, out _));
            Assert.That(Quaternion.Angle(state.Rotation, target), Is.LessThan(30f));
            Assert.AreEqual(Vector3.zero, state.Position);
        }

        [Test]
        public void SmallRotationNoiseDoesNotMoveAStaticProxy()
        {
            var state = new ProxyState();
            state.Step(0.1f, Vector3.zero, Quaternion.identity, Vector3.one, false, _s, out _);
            Assert.IsFalse(state.Step(0.1f, Vector3.zero, Quaternion.Euler(0f, 0.1f, 0f), Vector3.one, false, _s, out _));
            Assert.AreEqual(Quaternion.identity, state.Rotation);
        }

        [Test]
        public void SizeAddsTheMarginToEachSide()
        {
            var size = ProxyShape.Size(new Vector3(0.2f, 0.1f, 0.15f), _s);
            Assert.AreEqual(0.2f * 1.04f + 0.02f, size.x, 1e-5f);
            Assert.AreEqual(0.1f * 1.04f + 0.02f, size.y, 1e-5f);
            Assert.AreEqual(0.15f * 1.04f + 0.02f, size.z, 1e-5f);
        }

        [Test]
        public void ThinObjectsKeepAMinimumThickness()
        {
            var size = ProxyShape.Size(new Vector3(0.2f, 0.004f, 0.15f), _s);
            Assert.AreEqual(_s.MinExtent, size.y, 1e-6f);
        }

        [Test]
        public void ANegativeExtentIsTreatedAsItsMagnitude()
        {
            var size = ProxyShape.Size(new Vector3(-0.2f, 0.1f, 0.1f), _s);
            Assert.Greater(size.x, 0.2f);
        }

        [Test]
        public void ATallNarrowObjectBecomesACapsule()
        {
            Assert.AreEqual(ProxyType.Capsule, ProxyShape.ChooseType(ProxyType.Box, new Vector3(0.07f, 0.24f, 0.07f), _s));
        }

        [Test]
        public void BooksAndCupsStayBoxes()
        {
            Assert.AreEqual(ProxyType.Box, ProxyShape.ChooseType(ProxyType.Box, new Vector3(0.2f, 0.03f, 0.15f), _s));
            Assert.AreEqual(ProxyType.Box, ProxyShape.ChooseType(ProxyType.Box, new Vector3(0.08f, 0.10f, 0.08f), _s));
        }

        [Test]
        public void ARequestedTypeIsKept()
        {
            Assert.AreEqual(ProxyType.Convex, ProxyShape.ChooseType(ProxyType.Convex, new Vector3(0.07f, 0.24f, 0.07f), _s));
            Assert.AreEqual(ProxyType.Capsule, ProxyShape.ChooseType(ProxyType.Capsule, new Vector3(0.3f, 0.03f, 0.3f), _s));
        }

        [Test]
        public void ACapsuleNeverGetsARadiusLargerThanHalfItsHeight()
        {
            ProxyShape.Capsule(new Vector3(0.5f, 0.1f, 0.5f), out var radius, out var height);
            Assert.AreEqual(0.1f, height, 1e-6f);
            Assert.AreEqual(0.05f, radius, 1e-6f);

            ProxyShape.Capsule(new Vector3(0.06f, 0.25f, 0.08f), out radius, out height);
            Assert.AreEqual(0.04f, radius, 1e-6f);
        }

        [Test]
        public void LowConfidenceOrNoDepthMarksAProxyReduced()
        {
            var good = Entity(1, 0.9f);
            good.DepthQuality = RealityForge.Core.DepthQuality.Good;
            Assert.IsFalse(ProxyShape.IsReduced(good, _s));

            var unsure = Entity(2, 0.3f);
            unsure.DepthQuality = RealityForge.Core.DepthQuality.Good;
            Assert.IsTrue(ProxyShape.IsReduced(unsure, _s));

            var noDepth = Entity(3, 0.9f);
            noDepth.DepthQuality = RealityForge.Core.DepthQuality.None;
            Assert.IsTrue(ProxyShape.IsReduced(noDepth, _s));
        }

        // ---- Smoothing and hysteresis ----

        [Test]
        public void TheFirstStepSnapsToTheTarget()
        {
            var state = new ProxyState();
            var changed = state.Step(0.05f, new Vector3(1, 2, 3), Quaternion.identity, new Vector3(0.1f, 0.1f, 0.1f), false, _s, out var sizeChanged);

            Assert.IsTrue(changed);
            Assert.IsTrue(sizeChanged);
            Assert.AreEqual(new Vector3(1, 2, 3), state.Position);
        }

        [Test]
        public void AStaticProxyIgnoresChangesInsideTheHysteresisBand()
        {
            var state = new ProxyState();
            var size = new Vector3(0.1f, 0.1f, 0.1f);
            state.Step(0.05f, Vector3.zero, Quaternion.identity, size, false, _s, out _);

            for (var i = 0; i < 50; i++)
            {
                var noise = new Vector3((i % 2 == 0 ? 1 : -1) * 0.004f, 0, (i % 3 == 0 ? 1 : -1) * 0.004f);
                var changed = state.Step(0.067f, noise, Quaternion.identity, size, false, _s, out _);
                Assert.IsFalse(changed, "Step " + i + " moved a static proxy.");
            }

            Assert.AreEqual(Vector3.zero, state.Position);
        }

        [Test]
        public void ALargerChangeMovesAStaticProxyTowardTheTarget()
        {
            var state = new ProxyState();
            var size = new Vector3(0.1f, 0.1f, 0.1f);
            state.Step(0.05f, Vector3.zero, Quaternion.identity, size, false, _s, out _);

            var target = new Vector3(0.3f, 0, 0);
            var changed = state.Step(0.067f, target, Quaternion.identity, size, false, _s, out _);
            Assert.IsTrue(changed);
            Assert.Greater(state.Position.x, 0f);
            Assert.Less(state.Position.x, 0.3f, "Smoothed, not snapped.");

            for (var i = 0; i < 20; i++) state.Step(0.067f, target, Quaternion.identity, size, false, _s, out _);
            Assert.AreEqual(0.3f, state.Position.x, 0.006f);
        }

        [Test]
        public void AMovingProxyFollowsEvenSmallSteps()
        {
            var state = new ProxyState();
            var size = new Vector3(0.1f, 0.1f, 0.1f);
            state.Step(0.05f, Vector3.zero, Quaternion.identity, size, true, _s, out _);

            var changed = state.Step(0.067f, new Vector3(0.003f, 0, 0), Quaternion.identity, size, true, _s, out _);
            Assert.IsTrue(changed);
            Assert.Greater(state.Position.x, 0f);
        }

        [Test]
        public void SmoothingIsIndependentOfTheStepRate()
        {
            var fast = new ProxyState();
            var slow = new ProxyState();
            var size = new Vector3(0.1f, 0.1f, 0.1f);
            fast.Step(0.05f, Vector3.zero, Quaternion.identity, size, true, _s, out _);
            slow.Step(0.05f, Vector3.zero, Quaternion.identity, size, true, _s, out _);

            var target = new Vector3(1f, 0, 0);
            for (var i = 0; i < 2; i++) fast.Step(0.05f, target, Quaternion.identity, size, true, _s, out _);
            slow.Step(0.10f, target, Quaternion.identity, size, true, _s, out _);

            Assert.AreEqual(fast.Position.x, slow.Position.x, 0.02f);
        }

        [Test]
        public void SmallExtentChangesDoNotResizeButLargeOnesDo()
        {
            var state = new ProxyState();
            var size = new Vector3(0.1f, 0.1f, 0.1f);
            state.Step(0.05f, Vector3.zero, Quaternion.identity, size, false, _s, out _);

            state.Step(0.067f, Vector3.zero, Quaternion.identity, size * 1.05f, false, _s, out var small);
            Assert.IsFalse(small);
            Assert.AreEqual(0.1f, state.Size.x, 1e-6f);

            state.Step(0.067f, Vector3.zero, Quaternion.identity, size * 1.3f, false, _s, out var large);
            Assert.IsTrue(large);
            Assert.AreEqual(0.13f, state.Size.x, 1e-6f);
        }

        [Test]
        public void AResizeReportsAChangeEvenWhenThePositionHolds()
        {
            var state = new ProxyState();
            var size = new Vector3(0.1f, 0.1f, 0.1f);
            state.Step(0.05f, Vector3.zero, Quaternion.identity, size, false, _s, out _);

            var changed = state.Step(0.067f, Vector3.zero, Quaternion.identity, size * 1.5f, false, _s, out var sizeChanged);
            Assert.IsTrue(sizeChanged);
            Assert.IsTrue(changed);
        }

        [Test]
        public void ResetMakesTheNextStepASnap()
        {
            var state = new ProxyState();
            var size = new Vector3(0.1f, 0.1f, 0.1f);
            state.Step(0.05f, Vector3.zero, Quaternion.identity, size, false, _s, out _);
            state.Reset();
            state.Step(0.05f, new Vector3(5, 0, 0), Quaternion.identity, size, false, _s, out _);
            Assert.AreEqual(5f, state.Position.x, 1e-6f);
        }

        // ---- Selection and budget ----

        [Test]
        public void SelectionKeepsOnlyTheBudgetAndPrefersTheStrongest()
        {
            _s.MaxActiveProxies = 5;
            var all = new List<RealWorldObjectEntity>();
            for (var i = 1; i <= 20; i++) all.Add(Entity(i, 0.3f + i * 0.03f));

            var result = new List<RealWorldObjectEntity>();
            new ProxySelector().Select(all, Vector3.zero, false, _s, result);

            Assert.AreEqual(5, result.Count);
            var ids = new HashSet<int>();
            foreach (var e in result) ids.Add(e.StableId);
            CollectionAssert.AreEquivalent(new[] { 16, 17, 18, 19, 20 }, ids);
        }

        [Test]
        public void SelectionIsDeterministicAndBreaksTiesByLowerId()
        {
            _s.MaxActiveProxies = 3;
            var all = new List<RealWorldObjectEntity>();
            for (var i = 10; i >= 1; i--) all.Add(Entity(i, 0.8f));

            var first = new List<RealWorldObjectEntity>();
            var second = new List<RealWorldObjectEntity>();
            new ProxySelector().Select(all, Vector3.zero, false, _s, first);
            new ProxySelector().Select(all, Vector3.zero, false, _s, second);

            Assert.AreEqual(3, first.Count);
            for (var i = 0; i < 3; i++)
            {
                Assert.AreEqual(i + 1, first[i].StableId);
                Assert.AreEqual(first[i].StableId, second[i].StableId);
            }
        }

        [Test]
        public void SelectionSkipsInactiveUnsureAndDistantEntities()
        {
            var all = new List<RealWorldObjectEntity>
            {
                Entity(1, 0.9f, new Vector3(1, 0, 0)),
                Entity(2, 0.9f, new Vector3(1, 0, 0), ObjectState.Lost),
                Entity(3, 0.9f, new Vector3(1, 0, 0), ObjectState.Candidate),
                Entity(4, 0.1f, new Vector3(1, 0, 0)),
                Entity(5, 0.9f, new Vector3(20, 0, 0)),
                Entity(6, 0.9f, new Vector3(2, 0, 0), ObjectState.Occluded),
            };

            var result = new List<RealWorldObjectEntity>();
            new ProxySelector().Select(all, Vector3.zero, true, _s, result);

            var ids = new List<int>();
            foreach (var e in result) ids.Add(e.StableId);
            CollectionAssert.AreEquivalent(new[] { 1, 6 }, ids);
        }

        [Test]
        public void DistanceIsIgnoredWhenNoCameraIsKnown()
        {
            var all = new List<RealWorldObjectEntity> { Entity(1, 0.9f, new Vector3(50, 0, 0)) };
            var result = new List<RealWorldObjectEntity>();
            new ProxySelector().Select(all, Vector3.zero, false, _s, result);
            Assert.AreEqual(1, result.Count);
        }

        [Test]
        public void AMovingObjectBeatsAStillOneWhenSlotsRunOut()
        {
            _s.MaxActiveProxies = 1;
            var moving = Entity(1, 0.4f, null, ObjectState.TrackedMoving);
            var still = Entity(2, 0.9f);
            var result = new List<RealWorldObjectEntity>();

            new ProxySelector().Select(new List<RealWorldObjectEntity> { still, moving }, Vector3.zero, false, _s, result);

            Assert.AreEqual(1, result.Count);
            Assert.AreEqual(1, result[0].StableId);
        }

        [Test]
        public void ANearObjectBeatsAFarOneWithTheSameConfidence()
        {
            _s.MaxActiveProxies = 1;
            var far = Entity(1, 0.8f, new Vector3(6, 0, 0));
            var near = Entity(2, 0.8f, new Vector3(0.5f, 0, 0));
            var result = new List<RealWorldObjectEntity>();

            new ProxySelector().Select(new List<RealWorldObjectEntity> { far, near }, Vector3.zero, true, _s, result);

            Assert.AreEqual(2, result[0].StableId);
        }

        [Test]
        public void SelectionAllocatesNothingInSteadyState()
        {
            _s.MaxActiveProxies = 8;
            var all = new List<RealWorldObjectEntity>();
            for (var i = 1; i <= 30; i++) all.Add(Entity(i, 0.3f + i * 0.02f, new Vector3(i * 0.1f, 0, 0)));
            var result = new List<RealWorldObjectEntity>(16);
            var selector = new ProxySelector();
            selector.Select(all, Vector3.zero, true, _s, result);

            AllocationAssert.None(() =>
            {
                for (var i = 0; i < 200; i++) selector.Select(all, Vector3.zero, true, _s, result);
            });
        }
    }
}
