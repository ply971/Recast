using RealityForge.Core;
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

        Camera _poseCamera;
        Vector3 _lastProbePosition;
        float _travelled;
        float _nextProbe;

        void OnEnable()
        {
            _poseCamera = GetComponentInChildren<Camera>(true);
            _travelled = 0f;
            _nextProbe = 0f;
            var services = Services.Current;
            Replace<ISessionProvider>(services, _session);
            Replace<IPlaneProvider>(services, _planes);
            Replace<ICameraProvider>(services, _camera);
            Replace<ICameraPermission>(services, _permission);
            Replace<IFrameSource>(services, _frames);
            Replace<IDepthProvider>(services, _depth);
            Replace<IViewProjector>(services, _projector);
            if (_markers != null) Replace<IImageMarkerProvider>(services, _markers);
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
            Remove<ISessionProvider>(services, _session);
            Remove<IPlaneProvider>(services, _planes);
            Remove<ICameraProvider>(services, _camera);
            Remove<ICameraPermission>(services, _permission);
            Remove<IFrameSource>(services, _frames);
            Remove<IDepthProvider>(services, _depth);
            Remove<IViewProjector>(services, _projector);
            if (_markers != null) Remove<IImageMarkerProvider>(services, _markers);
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
