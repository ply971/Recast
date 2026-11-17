using RealityForge.Core;
using UnityEngine;

namespace RealityForge.WorldModel
{
    /// <summary>
    /// Owns the live world model of a mode scene. It creates the registry, registers it as IRealityWorld for games,
    /// feeds it from printed marker cards and tap-to-mark blocks (S7-T01), from the ML tracker only when the
    /// "AI objects in game" setting is on, and keeps one surface for the desk taken from the AR support plane. Games and the proxy manager only see IRealityWorld. With no camera and no perception it simply
    /// stays empty, and tests or a mock provider can drive the registry directly.
    /// </summary>
    [DefaultExecutionOrder(70)]
    public sealed class WorldRuntime : MonoBehaviour
    {
        public const int DeskSurfaceId = 1;

        /// <summary>The desk plane from ARCore is infinite. The world model needs a finite rectangle, this wide and deep.</summary>
        const float SurfaceSize = 4f;

        const float SurfaceRefreshSeconds = 0.5f;
        const float SurfaceRecenterDistance = 1.0f;
        const float SurfaceMoveEpsilon = 0.01f;

        [SerializeField] WorldSettings _settings = new WorldSettings();
        [SerializeField] MarkerBlockSettings _markerBlocks = new MarkerBlockSettings();

        ObjectRegistry _registry;
        PerceptionWorldFeeder _feeder;
        MarkerWorldFeeder _markers;
        ManualObjects _manual;
        SettingsService _appSettings;
        IPlaneProvider _planes;
        ICameraProvider _camera;
        float _nextSurface;
        bool _registered;
        Vector3 _surfaceCenter;
        Plane _surfacePlane;
        Plane _deskPlane;
        bool _hasSurface;

        public ObjectRegistry Registry => _registry;
        public PerceptionWorldFeeder Feeder => _feeder;
        public MarkerWorldFeeder Markers => _markers;
        public ManualObjects Manual => _manual;

        void OnEnable()
        {
            var classes = LoadClasses();
            _registry = new ObjectRegistry(_settings, classes);
            _feeder = new PerceptionWorldFeeder(_registry);
            _markers = new MarkerWorldFeeder(_registry, _markerBlocks);
            _manual = new ManualObjects(_registry);

            var services = Services.Current;
            services.TryGet(out _planes);
            services.TryGet(out _camera);
            services.Unregister<IRealityWorld>();
            services.Register<IRealityWorld>(_registry);
            services.Unregister<ManualObjects>();
            services.Register(_manual);
            _registered = true;
            _hasSurface = false;
            _nextSurface = 0f;
        }

        void OnDisable()
        {
            _feeder?.Detach();
            if (_registered)
            {
                var services = Services.Current;
                if (services.TryGet<IRealityWorld>(out var current) && ReferenceEquals(current, _registry)) services.Unregister<IRealityWorld>();
                if (services.TryGet<ManualObjects>(out var manual) && ReferenceEquals(manual, _manual)) services.Unregister<ManualObjects>();
                _registered = false;
            }

            _registry?.Clear();
            _registry = null;
            _feeder = null;
            _markers = null;
            _manual = null;
        }

        void Update()
        {
            if (_registry == null) return;

            var services = Services.Current;
            if (_appSettings == null) services.TryGet(out _appSettings);
            _settings.Model = _appSettings != null ? _appSettings.Current.trackingModel : TrackingModel.Legacy;

            // ML detections reach the game only when the player turned "AI objects in game" on (S7-T01). Without an app
            // settings service (unit tests, tools) the old behaviour stays. Perception may start later than this
            // component, and it registers a new tracker every time a mode opens.
            var aiObjects = _appSettings == null || _appSettings.Current.aiObjectsInGame;
            if (aiObjects && services.TryGet(out IObjectTracker tracker) && services.TryGet(out ObservationStore store)) _feeder.Attach(tracker, store);
            else _feeder.Detach();

            var now = Time.realtimeSinceStartupAsDouble;
            var hasDesk = _planes != null && _planes.TryGetSupportPlane(out _deskPlane);
            services.TryGet(out IImageMarkerProvider markers);
            var tracking = _markers.TrackingCount;
            _markers.Feed(markers, hasDesk, _deskPlane, now);
            if (_markers.TrackingCount > tracking) Sounds.Play(SoundId.MarkerFound);
            else if (_markers.TrackingCount < tracking) Sounds.Play(SoundId.MarkerLost);
            _manual.Feed(hasDesk ? _deskPlane.normal : Vector3.up, now);

            _feeder.Feed();
            _registry.Tick(now);

            if (Time.unscaledTime >= _nextSurface)
            {
                _nextSurface = Time.unscaledTime + SurfaceRefreshSeconds;
                SyncSurface();
            }
        }

        static ClassMap LoadClasses()
        {
            try
            {
                return ClassMap.LoadFromResources();
            }
            catch (System.Exception e)
            {
                Log.Warning(LogCategory.ML, "World model runs without class roles: " + e.Message);
                return null;
            }
        }

        /// <summary>Mirrors the AR support plane as a finite desk surface around the camera.</summary>
        void SyncSurface()
        {
            if (_planes == null || !_planes.TryGetSupportPlane(out var plane))
            {
                if (_hasSurface)
                {
                    _registry.RemoveSurface(DeskSurfaceId);
                    _hasSurface = false;
                }

                return;
            }

            var origin = _camera != null && _camera.HasCamera ? _camera.CameraTransform.position : plane.ClosestPointOnPlane(Vector3.zero);
            var foot = plane.ClosestPointOnPlane(origin);
            var planeMoved = !_hasSurface || Vector3.Angle(_surfacePlane.normal, plane.normal) > 1f || Mathf.Abs(_surfacePlane.distance - plane.distance) > SurfaceMoveEpsilon;
            var farFromCenter = !_hasSurface || Vector3.Distance(_surfaceCenter, foot) > SurfaceRecenterDistance;
            if (!planeMoved && !farFromCenter) return;

            _surfacePlane = plane;
            _surfaceCenter = foot;
            _hasSurface = true;
            var rotation = Quaternion.FromToRotation(Vector3.up, plane.normal);
            _registry.SetSurface(DeskSurfaceId, SurfaceType.HorizontalUp, foot, rotation, new Vector2(SurfaceSize, SurfaceSize));
        }
    }
}
