using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.PhysicsProxies;
using RealityForge.WorldModel;
using UnityEngine;
using UnityEngine.TestTools;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>
    /// S3-T03: the composed runtime. A tracker feeds the world, the world creates proxies, and a virtual ball obeys them.
    /// Uses fakes for the tracker and the AR plane, so it needs no camera and no ML model.
    /// </summary>
    public class WorldRuntimePlayModeTests
    {
        sealed class FakeTracker : IObjectTracker
        {
            public readonly List<TrackedObject2D> Live = new List<TrackedObject2D>();
            public IReadOnlyList<TrackedObject2D> Tracks => Live;
            public event Action<TrackEvent> Changed;
            public long TracksCreated => 0;
            public long TracksConfirmed => 0;
            public long TracksLost => 0;
            public int ConfirmedCount => Live.Count;

            public void Update(IReadOnlyList<ObjectObservation2D> detections, double timestamp)
            {
            }

            public void Advance(double now)
            {
            }

            public void Reset() => Live.Clear();

            public void Raise(TrackedObject2D track, TrackChange change) =>
                Changed?.Invoke(new TrackEvent(track, change, Time.realtimeSinceStartupAsDouble));
        }

        sealed class FakePlanes : IPlaneProvider
        {
            public int PlaneCount => 1;
            public event Action PlanesChanged;

            public bool TryRaycast(Vector2 screenPoint, out PlaneHit hit)
            {
                hit = default;
                return false;
            }

            public bool TryGetSupportPlane(out Plane plane)
            {
                plane = new Plane(Vector3.up, Vector3.zero);
                return true;
            }
        }

        sealed class MemoryStorage : ISettingsStorage
        {
            string _text;

            public string Read() => _text;

            public void Write(string text) => _text = text;
        }

        sealed class FakeMarkers : IImageMarkerProvider
        {
            public readonly List<MarkerSighting> Cards = new List<MarkerSighting>();

            public void GetMarkers(List<MarkerSighting> results)
            {
                results.Clear();
                results.AddRange(Cards);
            }
        }

        SettingsService _settings;
        SettingsService _previousSettings;
        GameObject _host;
        GameObject _proxyHost;
        FakeTracker _tracker;
        ObservationStore _store;
        readonly List<GameObject> _spawned = new List<GameObject>();
        TrackedObject2D _track;

        [SetUp]
        public void SetUp()
        {
            _tracker = new FakeTracker();
            _store = new ObservationStore();
            _track = null;
            var services = Services.Current;
            services.Unregister<IObjectTracker>();
            services.Unregister<ObservationStore>();
            services.Unregister<IPlaneProvider>();
            services.Unregister<IRealityWorld>();
            services.Register<IObjectTracker>(_tracker);
            services.Register(_store);
            services.Register<IPlaneProvider>(new FakePlanes());

            // These tests feed the world from a fake ML tracker, so they turn "AI objects in game" on (S7-T01). They were
            // written for the Legacy model, which the runtime used when no settings service existed.
            services.TryGet(out _previousSettings);
            services.Unregister<SettingsService>();
            _settings = new SettingsService(new MemoryStorage());
            _settings.Load();
            _settings.Update(s =>
            {
                s.aiObjectsInGame = true;
                s.trackingModel = TrackingModel.Legacy;
            });
            services.Register(_settings);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned)
                if (go != null) UnityEngine.Object.Destroy(go);
            if (_proxyHost != null) UnityEngine.Object.Destroy(_proxyHost);
            if (_host != null) UnityEngine.Object.Destroy(_host);
            var services = Services.Current;
            services.Unregister<IObjectTracker>();
            services.Unregister<ObservationStore>();
            services.Unregister<IPlaneProvider>();
            services.Unregister<IRealityWorld>();
            services.Unregister<IImageMarkerProvider>();
            services.Unregister<SettingsService>();
            if (_previousSettings != null) services.Register(_previousSettings);
        }

        void StartRuntime()
        {
            _host = new GameObject("World");
            _host.AddComponent<WorldRuntime>();
            _proxyHost = new GameObject("Proxies");
            _proxyHost.AddComponent<ProxyManager>();
        }

        void ObserveBook(Vector3 position)
        {
            if (_track == null)
            {
                _track = new TrackedObject2D { TrackId = 1, State = TrackState.Tracked, ClassId = 73, Label = "book" };
                _tracker.Live.Add(_track);
            }

            _store.Set(new ObjectObservation3D
            {
                TrackId = 1,
                ClassId = 73,
                Label = "book",
                Timestamp = Time.realtimeSinceStartupAsDouble,
                Position = position,
                Orientation = Quaternion.identity,
                Extents = new Vector3(0.2f, 0.04f, 0.15f),
                Confidence3D = 0.9f,
                DepthQuality = DepthQuality.Good,
                UsedDepth = true,
                ValidDepthSamples = 60,
            });
        }

        IEnumerator Observe(Vector3 position, float seconds)
        {
            var end = Time.time + seconds;
            while (Time.time < end)
            {
                ObserveBook(position);
                yield return null;
            }
        }

        GameObject DropBall(Vector3 position)
        {
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.transform.position = position;
            ball.transform.localScale = Vector3.one * 0.05f;
            ball.layer = PhysicsLayers.Virtual;
            ball.AddComponent<Rigidbody>().collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _spawned.Add(ball);
            return ball;
        }

        [UnityTest]
        public IEnumerator ATrackedObjectBecomesAnEntityAndAProxyWithNoExtraWiring()
        {
            StartRuntime();
            yield return Observe(new Vector3(0f, 0.02f, 0f), 1.0f);

            Assert.IsTrue(Services.Current.TryGet(out IRealityWorld world), "The runtime registers the world for games.");
            var list = new List<RealWorldObjectEntity>();
            world.GetObjects(list, ObjectQuery.Active);
            Assert.AreEqual(1, list.Count);
            Assert.AreEqual("book", list[0].Label);
            Assert.IsTrue(list[0].HasTag("platform-anchor"), "Roles come from the class map.");

            var proxies = _proxyHost.GetComponent<ProxyManager>();
            Assert.AreEqual(1, proxies.ActiveCount);
            Assert.IsNotNull(proxies.GetCollider(list[0].StableId));
        }

        [UnityTest]
        public IEnumerator TheDeskFromTheSupportPlaneStopsABall()
        {
            StartRuntime();
            yield return Observe(new Vector3(2f, 0.02f, 2f), 0.6f);

            Assert.IsNotNull(_proxyHost.GetComponent<ProxyManager>().GetSurfaceCollider(WorldRuntime.DeskSurfaceId), "The desk has a collider.");

            var ball = DropBall(new Vector3(-0.5f, 0.4f, -0.5f));
            yield return new WaitForSeconds(1.5f);

            Assert.AreEqual(0.025f, ball.transform.position.y, 0.03f, "The ball rests on the desk, not below it.");
        }

        [UnityTest]
        public IEnumerator ABallLandsOnARealObjectStandingOnTheDesk()
        {
            StartRuntime();
            yield return Observe(new Vector3(0f, 0.02f, 0f), 0.8f);

            var ball = DropBall(new Vector3(0f, 0.5f, 0f));
            yield return new WaitForSeconds(1.5f);

            var top = 0.02f + 0.04f * 1.04f * 0.5f + 0.01f;
            Assert.AreEqual(top + 0.025f, ball.transform.position.y, 0.03f, "The ball rests on the book, above the desk.");
        }

        [UnityTest]
        public IEnumerator MovingTheRealObjectMovesTheProxyAndTheNextBallLandsThere()
        {
            StartRuntime();
            yield return Observe(new Vector3(0f, 0.02f, 0f), 0.8f);
            var proxies = _proxyHost.GetComponent<ProxyManager>();
            Services.Current.TryGet(out IRealityWorld world);
            var list = new List<RealWorldObjectEntity>();
            world.GetObjects(list, ObjectQuery.Active);
            var id = list[0].StableId;

            // The hand moves the book half a meter to the side over one second.
            var end = Time.time + 1.0f;
            var start = Time.time;
            while (Time.time < end)
            {
                var t = (Time.time - start) / 1.0f;
                ObserveBook(new Vector3(0.5f * t, 0.02f, 0f));
                yield return null;
            }

            yield return Observe(new Vector3(0.5f, 0.02f, 0f), 1.0f);

            world.GetObjects(list, ObjectQuery.Active);
            Assert.AreEqual(1, list.Count);
            Assert.AreEqual(id, list[0].StableId, "Same entity after the move.");
            Assert.IsTrue(proxies.TryGet(id, out var info));
            Assert.AreEqual(0.5f, info.Position.x, 0.06f, "The proxy followed.");

            var oldSpot = DropBall(new Vector3(0f, 0.5f, 0f));
            var newSpot = DropBall(new Vector3(0.5f, 0.5f, 0f));
            yield return new WaitForSeconds(1.5f);

            Assert.Less(oldSpot.transform.position.y, 0.05f, "The old spot is empty desk again.");
            Assert.Greater(newSpot.transform.position.y, 0.05f, "The new spot holds the book.");
        }

        [UnityTest]
        public IEnumerator ALostTrackRemovesTheProxyAndTheBallFallsToTheDesk()
        {
            StartRuntime();
            yield return Observe(new Vector3(0f, 0.02f, 0f), 0.8f);
            var proxies = _proxyHost.GetComponent<ProxyManager>();
            Assert.AreEqual(1, proxies.ActiveCount);

            _tracker.Live.Clear();
            _tracker.Raise(_track, TrackChange.Lost);
            yield return null;
            Assert.AreEqual(0, proxies.ActiveCount);

            var ball = DropBall(new Vector3(0f, 0.5f, 0f));
            yield return new WaitForSeconds(1.5f);
            Assert.Less(ball.transform.position.y, 0.06f, "With the book gone the ball reaches the desk.");
        }

        [UnityTest]
        public IEnumerator DisablingTheRuntimeUnregistersTheWorld()
        {
            StartRuntime();
            yield return Observe(new Vector3(0f, 0.02f, 0f), 0.5f);
            Assert.IsTrue(Services.Current.TryGet(out IRealityWorld _));

            _host.SetActive(false);
            yield return new WaitForSeconds(0.3f);

            Assert.IsFalse(Services.Current.TryGet(out IRealityWorld _));
            Assert.AreEqual(0, _proxyHost.GetComponent<ProxyManager>().ActiveCount);
        }

        [UnityTest]
        public IEnumerator MlObjectsStayOutOfTheGameWhenTheSettingIsOff()
        {
            _settings.Update(s => s.aiObjectsInGame = false);
            StartRuntime();
            yield return Observe(new Vector3(0f, 0.02f, 0f), 1.0f);

            Assert.IsTrue(Services.Current.TryGet(out IRealityWorld world));
            var list = new List<RealWorldObjectEntity>();
            world.GetObjects(list, ObjectQuery.Active);
            Assert.AreEqual(0, list.Count, "With the setting off, ML detections never become game objects.");
            Assert.IsFalse(_host.GetComponent<WorldRuntime>().Feeder.IsAttached);
        }

        [UnityTest]
        public IEnumerator AMarkerCardBecomesAProxyWithTheMlOff()
        {
            _settings.Update(s => s.aiObjectsInGame = false);
            var markers = new FakeMarkers();
            markers.Cards.Add(new MarkerSighting { Name = "Card A", Position = new Vector3(0f, 0.15f, 0f), Rotation = Quaternion.identity, Size = new Vector2(0.09f, 0.09f), IsTracking = true });
            Services.Current.Register<IImageMarkerProvider>(markers);
            StartRuntime();
            yield return new WaitForSeconds(0.6f);

            Assert.IsTrue(Services.Current.TryGet(out IRealityWorld world));
            var list = new List<RealWorldObjectEntity>();
            world.GetObjects(list, ObjectQuery.Active);
            Assert.AreEqual(1, list.Count);
            Assert.AreEqual("Card A", list[0].Label);
            Assert.IsNotNull(_proxyHost.GetComponent<ProxyManager>().GetCollider(list[0].StableId), "The card's block has a collider.");
        }

        [UnityTest]
        public IEnumerator AMarkedBlockStopsABall()
        {
            _settings.Update(s => s.aiObjectsInGame = false);
            StartRuntime();
            Assert.IsTrue(Services.Current.TryGet(out ManualObjects manual), "The runtime registers tap-to-mark for mode UIs.");
            manual.Add(new Vector3(0f, 0f, 0f), new Vector3(0.2f, 0.1f, 0.2f));
            yield return new WaitForSeconds(0.6f);

            var ball = DropBall(new Vector3(0f, 0.5f, 0f));
            yield return new WaitForSeconds(1.5f);
            Assert.Greater(ball.transform.position.y, 0.09f, "The ball rests on the marked block, not on the desk.");
        }
    }
}
