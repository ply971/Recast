using RealityForge.Core;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace RealityForge.AR
{
    /// <summary>
    /// Root of the AR rig prefab. Registers the AR providers in the service registry while the rig exists
    /// and removes them when it goes away, so game code always finds the providers of the current scene only.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public sealed class ArRigController : MonoBehaviour
    {
        [SerializeField] ArFoundationSession _session;
        [SerializeField] ArFoundationPlanes _planes;
        [SerializeField] ArFoundationCamera _camera;
        [SerializeField] ArFoundationFrameSource _frames;
        [SerializeField] ArFoundationDepth _depth;
        [SerializeField] ArFoundationViewProjector _projector;
        [SerializeField] ArFoundationImageMarkers _markers;

        readonly CameraPermission _permission = new CameraPermission();

        // What this rig registered, so OnDisable removes exactly that: AR Foundation, or the simulated desk (S7-T05).
        ISessionProvider _sessionService;
        IPlaneProvider _planeService;
        ICameraProvider _cameraService;
        ICameraPermission _permissionService;
        IImageMarkerProvider _markerService;

        Camera _poseCamera;
        Vector3 _lastProbePosition;
        float _travelled;
        float _nextProbe;

        /// <summary>The XR Origin's scale: game units per real meter. 1 on a desk, 1/4 on the ground (S7-T06).</summary>
        public float UnitsPerMeter { get; private set; } = 1f;

        void OnEnable()
        {
            ApplyPlayArea();
            _poseCamera = GetComponentInChildren<Camera>(true);
            _travelled = 0f;
            _nextProbe = 0f;
            var services = Services.Current;
            _sessionService = _session;
            _planeService = _planes;
            _cameraService = _camera;
            _permissionService = _permission;
            _markerService = _markers != null ? _markers : null;
            if (SimulatedDesk.Requested)
            {
                var sim = GetComponent<SimulatedDesk>();
                if (sim == null)
                {
                    sim = gameObject.AddComponent<SimulatedDesk>();
                    sim.Begin(_poseCamera);
                }

                _sessionService = sim;
                _planeService = sim;
                _cameraService = sim;
                _permissionService = sim;
                _markerService = sim;
            }

            Replace(services, _sessionService);
            Replace(services, _planeService);
            Replace(services, _cameraService);
            Replace(services, _permissionService);
            Replace<IFrameSource>(services, _frames);
            Replace<IDepthProvider>(services, _depth);
            Replace<IViewProjector>(services, _projector);
            if (_markerService != null) Replace(services, _markerService);
        }

        // Ground mode (S7-T06): scaling the XR Origin down is AR Foundation's way to make content look bigger. Camera
        // poses, planes, raycasts and tracked images all come out in game units, so 4 m of lawn is the 1 m play space
        // every game is tuned for. Occlusion rendering is off (ArAssetBuilder), so real depth never meets game depth.
        void ApplyPlayArea()
        {
            var area = Services.Current.TryGet(out SettingsService settings) ? settings.Current.playArea : PlayArea.Desk;
            PlaySpace.Area = area;
            UnitsPerMeter = 1f / PlaySpace.RealMetersPerUnit(area);
            var origin = GetComponentInChildren<XROrigin>(true);
            if (origin != null) origin.transform.localScale = Vector3.one * UnitsPerMeter;
            if (_planes != null) _planes.PreferGround = area == PlayArea.Ground;
            Log.Info(LogCategory.AR, "play area " + area + ", " + UnitsPerMeter.ToString("F2") + " game units per meter");
        }

        // Logs how far the virtual camera moved. If the phone moves and this stays near zero, the pose driver is not tracking.
        void Update()
        {
            if (_poseCamera == null) return;
            var position = _poseCamera.transform.position;
            _travelled += Vector3.Distance(position, _lastProbePosition);
            _lastProbePosition = position;
            if (Time.unscaledTime < _nextProbe) return;
            _nextProbe = Time.unscaledTime + 1f;
            Log.Info(LogCategory.AR, "camera pose pos=" + position.ToString("F2") + " travelled=" + _travelled.ToString("F2") + "m yaw=" + _poseCamera.transform.eulerAngles.y.ToString("F0"));
        }

        void OnDisable()
        {
            var services = Services.Current;
            Remove(services, _sessionService);
            Remove(services, _planeService);
            Remove(services, _cameraService);
            Remove(services, _permissionService);
            Remove<IFrameSource>(services, _frames);
            Remove<IDepthProvider>(services, _depth);
            Remove<IViewProjector>(services, _projector);
            if (_markerService != null) Remove(services, _markerService);
        }

        static void Replace<T>(ServiceRegistry services, T instance) where T : class
        {
            services.Unregister<T>();
            services.Register(instance);
        }

        static void Remove<T>(ServiceRegistry services, T instance) where T : class
        {
            // Only remove our own registration. A newer rig may already have replaced it.
            if (services.TryGet<T>(out var current) && ReferenceEquals(current, instance)) services.Unregister<T>();
        }
    }
}
