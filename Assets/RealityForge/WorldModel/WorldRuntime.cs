using RealityForge.Core;
using UnityEngine;

namespace RealityForge.WorldModel
{
    /// <summary>
    /// Owns the live world model of a mode scene. It creates the registry, registers it as IRealityWorld for games,
    /// feeds it from the tracker when perception is running, and keeps one surface for the desk taken from the AR
    /// support plane. Games and the proxy manager only see IRealityWorld. With no camera and no perception it simply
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

        ObjectRegistry _registry;
        PerceptionWorldFeeder _feeder;
        SettingsService _appSettings;
        IPlaneProvider _planes;
        ICameraProvider _camera;
        float _nextSurface;
        bool _registered;
        Vector3 _surfaceCenter;
        Plane _surfacePlane;
        bool _hasSurface;

        public ObjectRegistry Registry => _registry;
        public PerceptionWorldFeeder Feeder => _feeder;

        void OnEnable()
        {
            var classes = LoadClasses();
            _registry = new ObjectRegistry(_settings, classes);
            _feeder = new PerceptionWorldFeeder(_registry);

            var services = Services.Current;
            services.TryGet(out _planes);
            services.TryGet(out _camera);
            services.Unregister<IRealityWorld>();
            services.Register<IRealityWorld>(_registry);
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
                _registered = false;
            }

            _registry?.Clear();
            _registry = null;
            _feeder = null;
        }

        void Update()
        {
            if (_registry == null) return;

            // Perception may start later than this component, and it registers a new tracker every time a mode opens.
            var services = Services.Current;
            if (services.TryGet(out IObjectTracker tracker) && services.TryGet(out ObservationStore store)) _feeder.Attach(tracker, store);
            else _feeder.Detach();

            if (_appSettings == null) services.TryGet(out _appSettings);
            _settings.Model = _appSettings != null ? _appSettings.Current.trackingModel : TrackingModel.Legacy;

            _feeder.Feed();
            _registry.Tick(Time.realtimeSinceStartupAsDouble);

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
