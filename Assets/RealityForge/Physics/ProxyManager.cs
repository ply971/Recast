using System.Collections.Generic;
using RealityForge.Core;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.PhysicsProxies
{
    /// <summary>
    /// Keeps one invisible collider proxy alive for every real object that games can interact with (S3-T02).
    /// It reads the world through IRealityWorld, so it works the same with the camera and with a scripted mock.
    /// Proxies come from a pool that is built once. Only active entities have a proxy, and a lost entity loses it
    /// at once. Poses are recomputed at a limited rate and pushed to physics through kinematic moves.
    /// </summary>
    [DefaultExecutionOrder(80)]
    public sealed class ProxyManager : MonoBehaviour, IProxyProvider
    {
        [SerializeField] ProxySettings _settings = new ProxySettings();
        [SerializeField] Material _debugMaterial;

        readonly Dictionary<int, ProxyBody> _bodies = new Dictionary<int, ProxyBody>(32);
        readonly Stack<ProxyBody> _pool = new Stack<ProxyBody>(32);
        readonly List<ProxyBody> _all = new List<ProxyBody>(32);
        readonly List<RealWorldObjectEntity> _query = new List<RealWorldObjectEntity>(64);
        readonly List<RealWorldObjectEntity> _selected = new List<RealWorldObjectEntity>(32);
        readonly List<RealWorldObjectEntity> _eligible = new List<RealWorldObjectEntity>(64);
        readonly List<int> _stale = new List<int>(16);
        readonly Dictionary<int, ProxyBody> _surfaceBodies = new Dictionary<int, ProxyBody>(8);
        readonly Stack<ProxyBody> _surfacePool = new Stack<ProxyBody>(8);
        readonly List<ProxyBody> _surfaceAll = new List<ProxyBody>(8);
        readonly ProxySelector _selector = new ProxySelector();
        IRealityWorld _world;
        ICameraProvider _camera;
        SettingsService _appSettings;
        bool _explicitWorld;
        int _tick;
        float _nextTick;
        float _lastTick;
        int _created;
        PerformanceCounters _counters;
        int _movementLatency;
        int _staticResidual;
        double _nextMetricsLog;
        double _lastCapture;
        double _lastFusion;
        double _lastProxy;

        public ProxySettings Settings => _settings;
        public int ActiveCount => _bodies.Count;
        public int PooledCount => _pool.Count;
        public int SurfaceCount => _surfaceBodies.Count;

        /// <summary>How many proxy objects were ever created. It must stop growing once the pool is built.</summary>
        public int CreatedCount => _created;

        public IRealityWorld World => _world;

        void OnEnable()
        {
            PhysicsLayers.ApplyCollisionRules();
            Services.Current.TryGet(out _camera);
            Services.Current.TryGet(out _appSettings);
            Services.Current.TryGet(out _counters);
            if (_counters != null)
            {
                _movementLatency = _counters.Register("capture_to_proxy_ms");
                _staticResidual = _counters.Register("static_pose_residual_mm");
            }
            _nextMetricsLog = Time.realtimeSinceStartupAsDouble + 10;
            Services.Current.Unregister<IProxyProvider>();
            Services.Current.Register<IProxyProvider>(this);
            BuildPool();
            if (_world == null && Services.Current.TryGet(out IRealityWorld world)) Follow(world);
            _lastTick = Time.time;
            _nextTick = 0f;
        }

        void OnDisable()
        {
            if (Services.Current.TryGet<IProxyProvider>(out var current) && ReferenceEquals(current, this))
                Services.Current.Unregister<IProxyProvider>();
            Unbind();
            for (var i = 0; i < _all.Count; i++) _all[i].Release();
            for (var i = 0; i < _surfaceAll.Count; i++) _surfaceAll[i].Release();
            _bodies.Clear();
            _surfaceBodies.Clear();
            _pool.Clear();
            _surfacePool.Clear();
            for (var i = 0; i < _all.Count; i++) _pool.Push(_all[i]);
            for (var i = 0; i < _surfaceAll.Count; i++) _surfacePool.Push(_surfaceAll[i]);
        }

        /// <summary>
        /// Connects the manager to a given world and stops following the registered one. Passing null disconnects,
        /// removes every proxy and goes back to following whatever world is registered.
        /// </summary>
        public void Bind(IRealityWorld world)
        {
            _explicitWorld = world != null;
            Connect(world);
        }

        void Follow(IRealityWorld world) => Connect(world);

        void Connect(IRealityWorld world)
        {
            if (ReferenceEquals(_world, world)) return;
            Unbind();
            _world = world;
            if (_world == null) return;
            _world.ObjectLost += OnGone;
            _world.ObjectRemoved += OnGone;
        }

        void Unbind()
        {
            if (_world != null)
            {
                _world.ObjectLost -= OnGone;
                _world.ObjectRemoved -= OnGone;
            }

            _world = null;
            _stale.Clear();
            foreach (var pair in _bodies) _stale.Add(pair.Key);
            for (var i = 0; i < _stale.Count; i++) ReleaseBody(_stale[i]);
            _stale.Clear();
            foreach (var pair in _surfaceBodies) _stale.Add(pair.Key);
            for (var i = 0; i < _stale.Count; i++) ReleaseSurface(_stale[i]);
            _stale.Clear();
        }

        public bool TryGet(int stableId, out ProxyInfo info)
        {
            if (_bodies.TryGetValue(stableId, out var body))
            {
                info = InfoOf(body);
                return true;
            }

            info = default;
            return false;
        }

        public void GetAll(List<ProxyInfo> results)
        {
            results.Clear();
            foreach (var pair in _bodies) results.Add(InfoOf(pair.Value));
        }

        /// <summary>The collider a live proxy currently uses. Null when the entity has no proxy.</summary>
        public Collider GetCollider(int stableId) => _bodies.TryGetValue(stableId, out var body) ? body.ActiveCollider : null;

        /// <summary>The collider of a surface such as the desk. Null when the surface has none.</summary>
        public Collider GetSurfaceCollider(int surfaceId) => _surfaceBodies.TryGetValue(surfaceId, out var body) ? body.ActiveCollider : null;

        void Update()
        {
            if (_appSettings != null) _settings.Model = _appSettings.Current.trackingModel;

            // Follow the registered world: it may appear later than this component, or be replaced.
            if (!_explicitWorld)
            {
                Services.Current.TryGet(out IRealityWorld registered);
                if (!ReferenceEquals(registered, _world)) Follow(registered);
            }

            if (_world == null || Time.time < _nextTick) return;
            var interval = 1f / Mathf.Max(1f, _settings.UpdateHz);
            _nextTick = Time.time + interval;
            var dt = Mathf.Max(0.001f, Time.time - _lastTick);
            _lastTick = Time.time;
            Tick(dt);
            var now = Time.realtimeSinceStartupAsDouble;
            if (now >= _nextMetricsLog && _counters != null)
            {
                _nextMetricsLog = now + 10;
                // The bounded export records evidence at low frequency. Residual is a jitter proxy, not ground truth.
                Log.Info(LogCategory.Physics, "movement samples=" + _counters.SampleCount(_movementLatency)
                    + " capture_to_proxy_ms=" + _counters.Average(_movementLatency).ToString("0.0")
                    + " capture_to_proxy_median_ms=" + _counters.Median(_movementLatency).ToString("0.0")
                    + " static_pose_residual_mm=" + _counters.Average(_staticResidual).ToString("0.00")
                    + " capture_s=" + _lastCapture.ToString("0.000") + " fusion_s=" + _lastFusion.ToString("0.000")
                    + " proxy_s=" + _lastProxy.ToString("0.000")
                    + " reassociations=" + (_world is ObjectRegistry registry ? registry.Reassociations : 0));
            }
        }

        void FixedUpdate()
        {
            for (var i = 0; i < _all.Count; i++)
            {
                var body = _all[i];
                if (!body.InUse || !body.Dirty) continue;
                body.Push(Time.fixedTime, Time.fixedDeltaTime);
                var now = Time.realtimeSinceStartupAsDouble;
                if (_counters == null || body.CaptureTimestamp < 0 || body.CaptureTimestamp > now
                    || body.MeasuredCaptureTimestamp == body.CaptureTimestamp) continue;
                body.MeasuredCaptureTimestamp = body.CaptureTimestamp;
                _lastCapture = body.CaptureTimestamp;
                _lastFusion = body.FusionTimestamp;
                _lastProxy = now;
                _counters.Record(_movementLatency, (float)((now - body.CaptureTimestamp) * 1000));
            }
        }

        /// <summary>Recomputes every proxy once. Update calls it at the configured rate. Tests call it directly.</summary>
        public void Tick(float dt)
        {
            if (_world == null) return;
            _tick++;

            _query.Clear();
            _world.GetObjects(_query, ObjectQuery.Active);
            var hasViewer = _camera != null && _camera.HasCamera;
            var viewer = hasViewer ? _camera.CameraTransform.position : Vector3.zero;
            if (_settings.Model == TrackingModel.WorldSpace)
            {
                // Existence with hysteresis decides who may have a proxy; the selector then culls by distance and count.
                var now = Time.realtimeSinceStartupAsDouble;
                _eligible.Clear();
                for (var i = 0; i < _query.Count; i++)
                {
                    var e = _query[i];
                    var has = _bodies.TryGetValue(e.StableId, out var body);
                    if (ProxyShape.WantsProxy(e.Existence, has, has ? now - body.AcquiredAt : 0.0, _settings)) _eligible.Add(e);
                }

                _selector.Select(_eligible, viewer, hasViewer, _settings, _selected, 0f);
            }
            else
            {
                _selector.Select(_query, viewer, hasViewer, _settings, _selected);
            }

            for (var i = 0; i < _selected.Count; i++)
            {
                var e = _selected[i];
                var body = Acquire(e);
                if (body == null) continue;
                body.SeenTick = _tick;
                Apply(body, e, dt);
            }

            _stale.Clear();
            foreach (var pair in _bodies)
                if (pair.Value.SeenTick != _tick) _stale.Add(pair.Key);
            for (var i = 0; i < _stale.Count; i++) ReleaseBody(_stale[i]);
            _stale.Clear();

            TickSurfaces(dt);
        }

        void TickSurfaces(float dt)
        {
            var surfaces = _world.Surfaces;
            for (var i = 0; i < surfaces.Count; i++)
            {
                var surface = surfaces[i];
                if (surface.Type != SurfaceType.HorizontalUp && surface.Type != SurfaceType.HorizontalDown) continue;
                var body = AcquireSurface(surface);
                if (body == null) continue;
                body.SeenTick = _tick;

                // A surface only changes when it is refitted or recentred. That is a correction, not motion, so the
                // collider jumps there instead of sliding under whatever rests on it.
                var size = new Vector3(surface.Size.x, _settings.SurfaceThickness, surface.Size.y);
                var center = surface.Center - surface.Normal * (_settings.SurfaceThickness * 0.5f);
                var state = body.State;
                var moved = (state.Position - center).sqrMagnitude > 1e-8f || Quaternion.Angle(state.Rotation, surface.Rotation) > 0.01f;
                var resized = (state.Size - size).sqrMagnitude > 1e-8f;
                if (resized)
                {
                    state.Size = size;
                    body.Configure(ProxyType.Box, size);
                }

                if (moved)
                {
                    state.Position = center;
                    state.Rotation = surface.Rotation;
                    body.Teleport();
                }
            }

            _stale.Clear();
            foreach (var pair in _surfaceBodies)
                if (pair.Value.SeenTick != _tick) _stale.Add(pair.Key);
            for (var i = 0; i < _stale.Count; i++) ReleaseSurface(_stale[i]);
            _stale.Clear();
        }

        ProxyBody AcquireSurface(SurfaceEntity surface)
        {
            if (_surfaceBodies.TryGetValue(surface.SurfaceId, out var existing)) return existing;
            if (_surfacePool.Count == 0) return null;

            var body = _surfacePool.Pop();
            var center = surface.Center - surface.Normal * (_settings.SurfaceThickness * 0.5f);
            body.Acquire(SurfaceKey(surface.SurfaceId), center, surface.Rotation);
            body.Configure(ProxyType.Box, new Vector3(surface.Size.x, _settings.SurfaceThickness, surface.Size.y));
            _surfaceBodies[surface.SurfaceId] = body;
            return body;
        }

        void ReleaseSurface(int surfaceId)
        {
            if (!_surfaceBodies.TryGetValue(surfaceId, out var body)) return;
            _surfaceBodies.Remove(surfaceId);
            body.Release();
            _surfacePool.Push(body);
        }

        static int SurfaceKey(int surfaceId) => 1000000 + surfaceId;

        bool DebugVisible => _settings.ShowDebug || (_appSettings != null && _appSettings.Current.aiVisionMode != AiVisionMode.Off);

        void Apply(ProxyBody body, RealWorldObjectEntity e, float dt)
        {
            var type = ProxyShape.ChooseType(e.ProxyType, e.Extents, _settings);
            var size = ProxyShape.Size(e.Extents, _settings);
            var typeChanged = type != body.Type;
            var changed = body.State.Step(dt, e.Position, e.Rotation, size, e.IsMoving, _settings, out var sizeChanged);

            if (typeChanged || sizeChanged) body.Configure(type, body.State.Size);
            body.Reduced = ProxyShape.IsReduced(e, _settings);
            body.Confidence = e.Confidence;
            if (_counters != null && e.State == ObjectState.TrackedStatic)
                _counters.Record(_staticResidual, e.StaticPoseResidual * 1000f);
            body.SetDebug(DebugVisible, body.Reduced);
            if (changed)
            {
                body.CaptureTimestamp = e.CaptureTimestamp;
                body.FusionTimestamp = e.LastSeen;
                body.BeginMove(Time.fixedTime, 1f / Mathf.Max(1f, _settings.UpdateHz));
            }
        }

        ProxyBody Acquire(RealWorldObjectEntity e)
        {
            if (_bodies.TryGetValue(e.StableId, out var existing)) return existing;
            if (_pool.Count == 0) return null;

            var body = _pool.Pop();
            body.Acquire(e.StableId, e.Position, e.Rotation);
            body.Configure(ProxyShape.ChooseType(e.ProxyType, e.Extents, _settings), ProxyShape.Size(e.Extents, _settings));
            _bodies[e.StableId] = body;
            return body;
        }

        void ReleaseBody(int stableId)
        {
            if (!_bodies.TryGetValue(stableId, out var body)) return;
            _bodies.Remove(stableId);
            body.Release();
            _pool.Push(body);
        }

        void OnGone(RealWorldObjectEntity e) => ReleaseBody(e.StableId);

        void BuildPool()
        {
            if (_all.Count > 0) return;
            var count = Mathf.Max(1, _settings.MaxActiveProxies);
            for (var i = 0; i < count; i++)
            {
                var body = new ProxyBody(transform, i, _debugMaterial);
                _all.Add(body);
                _pool.Push(body);
                _created++;
            }

            for (var i = 0; i < _settings.MaxSurfaceProxies; i++)
            {
                var body = new ProxyBody(transform, 100 + i, null);
                _surfaceAll.Add(body);
                _surfacePool.Push(body);
            }
        }

        static ProxyInfo InfoOf(ProxyBody b) => new ProxyInfo(b.StableId, b.Type, b.State.Position, b.State.Size, b.Confidence, b.Reduced);
    }
}
