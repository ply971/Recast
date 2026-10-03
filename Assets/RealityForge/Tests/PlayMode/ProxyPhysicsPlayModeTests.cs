using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.PhysicsProxies;
using RealityForge.WorldModel;
using UnityEngine;
using UnityEngine.TestTools;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>S3-T02: proxies built from a scripted world, checked against the real physics engine. No camera, no ML.</summary>
    public class ProxyPhysicsPlayModeTests
    {
        static readonly Vector3 BookExtents = new Vector3(0.2f, 0.04f, 0.15f);
        static readonly Vector3 BookPosition = new Vector3(0f, 0.02f, 0f);

        GameObject _host;
        ProxyManager _manager;
        MockWorldProvider _world;
        readonly List<GameObject> _spawned = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            _world = new MockWorldProvider();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned)
                if (go != null) UnityEngine.Object.Destroy(go);
            _spawned.Clear();
            if (_host != null) UnityEngine.Object.Destroy(_host);
        }

        ProxyManager StartManager(Action<ProxySettings> configure = null)
        {
            _host = new GameObject("ProxyManager");
            _host.SetActive(false);
            _manager = _host.AddComponent<ProxyManager>();
            configure?.Invoke(_manager.Settings);
            _host.SetActive(true);
            _manager.Bind(_world.World);
            return _manager;
        }

        [Test]
        public void ProxyInformationIsRegisteredForInterfaceConsumersAndRemovedOnDisable()
        {
            StartManager();
            Assert.IsTrue(RealityForge.Core.Services.Current.TryGet<IProxyProvider>(out var provider));
            Assert.AreSame(_manager, provider);
            _host.SetActive(false);
            Assert.IsFalse(RealityForge.Core.Services.Current.TryGet<IProxyProvider>(out _));
        }

        [UnityTest]
        public IEnumerator PhysicalProxyUpdatesRecordCaptureLatencyOncePerDetection()
        {
            var services = RealityForge.Core.Services.Current;
            services.TryGet<RealityForge.Core.PerformanceCounters>(out var previous);
            services.Unregister<RealityForge.Core.PerformanceCounters>();
            var counters = new RealityForge.Core.PerformanceCounters();
            services.Register(counters);
            try
            {
                PlaceBook();
                yield return new WaitForSecondsRealtime(0.25f);
                _world.Registry.Objects[0].CaptureTimestamp = Time.realtimeSinceStartupAsDouble - 0.2;
                StartManager().Tick(0.1f);
                var handle = counters.Register("capture_to_proxy_ms");
                Assert.AreEqual(0, counters.SampleCount(handle), "Preparing a target is not a physics update.");
                yield return new WaitForFixedUpdate();
                yield return null;
                Assert.AreEqual(1, counters.SampleCount(handle));
                Assert.That(counters.Last(handle), Is.GreaterThanOrEqualTo(190f));
                yield return new WaitForFixedUpdate();
                Assert.AreEqual(1, counters.SampleCount(handle));
            }
            finally
            {
                services.Unregister<RealityForge.Core.PerformanceCounters>();
                if (previous != null) services.Register(previous);
            }
        }

        GameObject DropBall(Vector3 position)
        {
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.transform.position = position;
            ball.transform.localScale = Vector3.one * 0.05f;
            ball.layer = PhysicsLayers.Virtual;
            var body = ball.AddComponent<Rigidbody>();
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _spawned.Add(ball);
            return ball;
        }

        void PlaceBook(int track = 1)
        {
            _world.Hold(0, 1, track, "book", BookPosition, BookExtents);
            _world.Update(1.0);
        }

        RealWorldObjectEntity Entity(int stableId)
        {
            Assert.IsTrue(_world.World.TryGetObject(stableId, out var e));
            return e;
        }

        [UnityTest]
        public IEnumerator ABallDroppedOnAStationaryObjectLandsOnItsProxy()
        {
            PlaceBook();
            StartManager().Tick(0.1f);
            Assert.AreEqual(1, _manager.ActiveCount);

            var ball = DropBall(new Vector3(0f, 0.5f, 0f));
            yield return new WaitForSeconds(1.5f);

            var size = ProxyShape.Size(BookExtents, _manager.Settings);
            var expected = BookPosition.y + size.y * 0.5f + 0.025f;
            Assert.AreEqual(expected, ball.transform.position.y, 0.02f, "The ball should rest on top of the book's proxy.");
            Assert.Less(ball.GetComponent<Rigidbody>().linearVelocity.magnitude, 0.2f);
        }

        [UnityTest]
        public IEnumerator WithoutAProxyTheBallFallsThrough()
        {
            StartManager();
            var ball = DropBall(new Vector3(0f, 0.5f, 0f));
            yield return new WaitForSeconds(1.0f);
            Assert.Less(ball.transform.position.y, -1f, "This proves the previous test is really about the proxy.");
        }

        [UnityTest]
        public IEnumerator ABallSlidesOffTheEdgeOfTheProxyNotThroughIt()
        {
            PlaceBook();
            StartManager().Tick(0.1f);

            var ball = DropBall(new Vector3(0.3f, 0.3f, 0f));
            yield return new WaitForSeconds(1.0f);

            Assert.Less(ball.transform.position.y, -0.5f, "Beside the book there is nothing to stop it.");
        }

        [Test]
        public void StaticProxyDoesNotJitterUnderMeasurementNoise()
        {
            PlaceBook();
            StartManager().Tick(0.1f);
            var entity = Entity(1);
            var collider = _manager.GetCollider(1);
            var start = collider.transform.position;
            var basePosition = entity.Position;

            for (var i = 0; i < 100; i++)
            {
                entity.Position = basePosition + new Vector3((i % 2 == 0 ? 1 : -1) * 0.003f, 0f, (i % 3 == 0 ? 1 : -1) * 0.003f);
                _manager.Tick(0.067f);
                Assert.AreEqual(start, collider.transform.position, "Step " + i + " moved the collider.");
            }
        }

        [Test]
        public void SmallExtentChangesKeepTheColliderAndLargeOnesResizeIt()
        {
            PlaceBook();
            StartManager().Tick(0.1f);
            var entity = Entity(1);
            var box = (BoxCollider)_manager.GetCollider(1);
            var original = box.size;

            entity.Extents = BookExtents * 1.05f;
            _manager.Tick(0.067f);
            Assert.AreEqual(original, box.size);

            entity.Extents = BookExtents * 1.4f;
            _manager.Tick(0.067f);
            Assert.Greater(box.size.x, original.x * 1.2f);
        }

        [Test]
        public void ALostEntityLosesItsProxyAtOnce()
        {
            PlaceBook();
            StartManager().Tick(0.1f);
            Assert.AreEqual(1, _manager.ActiveCount);
            Assert.IsNotNull(_manager.GetCollider(1));

            _world.Lose(1.5, 1);
            _world.Update(1.5);

            Assert.AreEqual(0, _manager.ActiveCount, "No wait for the next tick.");
            Assert.IsNull(_manager.GetCollider(1));
            Assert.AreEqual(_manager.Settings.MaxActiveProxies, _manager.PooledCount);
        }

        [Test]
        public void AnOccludedEntityKeepsItsProxy()
        {
            PlaceBook();
            StartManager().Tick(0.1f);

            _world.Occlude(1.5, 1);
            _world.Update(1.5);
            _manager.Tick(0.1f);

            Assert.AreEqual(1, _manager.ActiveCount);
            Assert.IsNotNull(_manager.GetCollider(1));
        }

        [Test]
        public void ACandidateNeverGetsAProxy()
        {
            _world.Observe(0.0, 1, "book", BookPosition, BookExtents);
            _world.Update(0.1);
            StartManager().Tick(0.1f);
            Assert.AreEqual(0, _manager.ActiveCount);
        }

        [Test]
        public void TheProxyCountIsBoundedAndThePoolNeverGrows()
        {
            for (var i = 1; i <= 12; i++)
                _world.Hold(0, 1, i, "cup", new Vector3(i * 0.15f, 0.05f, 0f), new Vector3(0.08f, 0.1f, 0.08f));
            _world.Update(1.0);
            StartManager(s => s.MaxActiveProxies = 4).Tick(0.1f);

            Assert.AreEqual(4, _manager.ActiveCount);
            Assert.AreEqual(4, _manager.CreatedCount);

            for (var round = 0; round < 10; round++)
            {
                _world.Lose(1.0 + round, 1 + round % 12);
                _world.Update(1.0 + round);
                _manager.Tick(0.1f);
                Assert.LessOrEqual(_manager.ActiveCount, 4);
            }

            Assert.AreEqual(4, _manager.CreatedCount, "Proxies are pooled, never created again.");
        }

        [Test]
        public void TheClosestAndStrongestEntitiesWinWhenOverBudget()
        {
            for (var i = 1; i <= 6; i++)
                _world.Hold(0, 1, i, "cup", new Vector3(i * 0.15f, 0.05f, 0f), new Vector3(0.08f, 0.1f, 0.08f));
            _world.Update(1.0);
            StartManager(s => s.MaxActiveProxies = 2);
            Entity(1).Confidence = 0.3f;
            Entity(6).Confidence = 0.99f;
            Entity(5).Confidence = 0.95f;
            _manager.Tick(0.1f);

            Assert.AreEqual(2, _manager.ActiveCount);
            Assert.IsTrue(_manager.TryGet(5, out _));
            Assert.IsTrue(_manager.TryGet(6, out _));
        }

        [Test]
        public void TallNarrowObjectsGetACapsuleAndBooksGetABox()
        {
            _world.Hold(0, 1, 1, "bottle", new Vector3(0f, 0.12f, 0f), new Vector3(0.07f, 0.24f, 0.07f));
            _world.Hold(0, 1, 2, "book", new Vector3(0.5f, 0.02f, 0f), BookExtents);
            _world.Update(1.0);
            StartManager().Tick(0.1f);

            Assert.IsInstanceOf<CapsuleCollider>(_manager.GetCollider(1));
            Assert.IsInstanceOf<BoxCollider>(_manager.GetCollider(2));
        }

        [Test]
        public void AnEntityThatAsksForConvexGetsAConvexMeshCollider()
        {
            PlaceBook();
            StartManager();
            Entity(1).ProxyType = ProxyType.Convex;
            _manager.Tick(0.1f);

            var mesh = _manager.GetCollider(1) as MeshCollider;
            Assert.IsNotNull(mesh);
            Assert.IsTrue(mesh.convex);
        }

        [Test]
        public void ReducedConfidenceIsExposedToGamesAndTheDebugView()
        {
            PlaceBook();
            StartManager();
            Entity(1).DepthQuality = RealityForge.Core.DepthQuality.None;
            _manager.Tick(0.1f);

            Assert.IsTrue(_manager.TryGet(1, out var info));
            Assert.IsTrue(info.Reduced);
            Assert.AreEqual(ProxyType.Box, info.Type);
            Assert.AreEqual(Entity(1).Confidence, info.Confidence, 1e-5f);
        }

        [Test]
        public void ProxiesLiveOnTheirOwnLayerAndNeverCollideWithEachOther()
        {
            PlaceBook();
            StartManager().Tick(0.1f);

            Assert.AreEqual(PhysicsLayers.RealProxy, _manager.GetCollider(1).gameObject.layer);
            Assert.IsTrue(Physics.GetIgnoreLayerCollision(PhysicsLayers.RealProxy, PhysicsLayers.RealProxy));
            Assert.IsFalse(Physics.GetIgnoreLayerCollision(PhysicsLayers.RealProxy, PhysicsLayers.Virtual));
        }

        [Test]
        public void ProxiesUseKinematicBodiesSoMovingThemDoesNotTeleportThroughContacts()
        {
            PlaceBook();
            StartManager().Tick(0.1f);
            var body = _manager.GetCollider(1).attachedRigidbody;
            Assert.IsNotNull(body);
            Assert.IsTrue(body.isKinematic);
        }

        [Test]
        public void SteadyStateTicksAllocateNothing()
        {
            for (var i = 1; i <= 3; i++)
                _world.Hold(0, 1, i, "cup", new Vector3(i * 0.2f, 0.05f, 0f), new Vector3(0.08f, 0.1f, 0.08f));
            _world.Update(1.0);
            StartManager().Tick(0.1f);
            _manager.Tick(0.067f);
            _manager.Tick(0.067f);

            AllocationAssert.None(() =>
            {
                for (var i = 0; i < 100; i++) _manager.Tick(0.067f);
            });
        }

        [Test]
        public void DisablingTheManagerRemovesEveryProxyAndRestoresThePool()
        {
            PlaceBook();
            StartManager().Tick(0.1f);
            Assert.AreEqual(1, _manager.ActiveCount);

            _host.SetActive(false);
            Assert.AreEqual(0, _manager.ActiveCount);
            Assert.AreEqual(_manager.Settings.MaxActiveProxies, _manager.PooledCount);

            _host.SetActive(true);
            _manager.Bind(_world.World);
            _manager.Tick(0.1f);
            Assert.AreEqual(1, _manager.ActiveCount);
            Assert.AreEqual(_manager.Settings.MaxActiveProxies, _manager.CreatedCount);
        }

        [UnityTest]
        public IEnumerator TheManagerFollowsAReplacedRegisteredWorld()
        {
            var services = RealityForge.Core.Services.Current;
            services.Unregister<IRealityWorld>();
            services.Register<IRealityWorld>(_world.World);
            _host = new GameObject("ProxyManager");
            _manager = _host.AddComponent<ProxyManager>();
            PlaceBook();
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(1, _manager.ActiveCount);

            var replacement = new MockWorldProvider();
            replacement.Hold(0, 1, 1, "cup", new Vector3(0.5f, 0.05f, 0f), new Vector3(0.08f, 0.1f, 0.08f))
                .Hold(0, 1, 2, "cup", new Vector3(-0.5f, 0.05f, 0f), new Vector3(0.08f, 0.1f, 0.08f));
            replacement.Update(1.0);
            services.Unregister<IRealityWorld>();
            services.Register<IRealityWorld>(replacement.World);
            yield return new WaitForSeconds(0.3f);

            services.Unregister<IRealityWorld>();
            Assert.AreSame(replacement.World, _manager.World);
            Assert.AreEqual(2, _manager.ActiveCount, "Proxies come from the new world, not the old one.");
        }

        [UnityTest]
        public IEnumerator ARecentredDeskJumpsInsteadOfDraggingWhatRestsOnIt()
        {
            _world.Surface(0, 1, Vector3.zero, new Vector2(4f, 4f));
            _world.Update(0.1);
            StartManager().Tick(0.1f);
            var ball = DropBall(new Vector3(0.2f, 0.2f, 0f));
            yield return new WaitForSeconds(1.0f);
            var restX = ball.transform.position.x;

            _world.Surface(1.0, 1, new Vector3(1.0f, 0f, 0f), new Vector2(4f, 4f));
            _world.Update(1.0);
            for (var i = 0; i < 10; i++)
            {
                _manager.Tick(0.067f);
                yield return new WaitForFixedUpdate();
            }

            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(restX, ball.transform.position.x, 0.02f, "The ball must not be dragged sideways by the recentre.");
            Assert.Greater(ball.transform.position.y, 0f, "It still rests on the desk.");
        }

        [UnityTest]
        public IEnumerator AProxyMoveIsSpreadOverPhysicsSteps()
        {
            PlaceBook();
            StartManager().Tick(0.1f);
            yield return new WaitForFixedUpdate();
            var body = _manager.GetCollider(1).attachedRigidbody;
            var entity = Entity(1);

            entity.State = ObjectState.TrackedMoving;
            entity.Position += new Vector3(0.05f, 0f, 0f);
            _manager.Tick(1f / 15f);
            var start = body.position.x;
            yield return new WaitForFixedUpdate();
            var afterOneStep = body.position.x - start;

            Assert.Greater(afterOneStep, 0f, "It moves.");
            Assert.Less(afterOneStep, 0.045f, "One physics step covers only part of the tick's motion.");
        }

        [Test]
        public void ARestartedWorldClearsTheProxies()
        {
            PlaceBook();
            StartManager().Tick(0.1f);
            _manager.Bind(null);
            Assert.AreEqual(0, _manager.ActiveCount);
            _manager.Tick(0.1f);
            Assert.AreEqual(0, _manager.ActiveCount);
        }
    }
}
