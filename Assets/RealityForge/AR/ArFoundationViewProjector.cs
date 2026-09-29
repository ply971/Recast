using RealityForge.Core;
using RealityForge.Perception;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace RealityForge.AR
{
    /// <summary>
    /// Supplies the camera display and projection matrices and keeps a short history of camera poses, so a
    /// detection is placed with the pose it was captured with. The maths lives in DeviceViewProjector.
    /// </summary>
    public sealed class ArFoundationViewProjector : MonoBehaviour, IViewProjector
    {
        [SerializeField] ARCameraManager _cameraManager;
        [SerializeField] Camera _camera;

        readonly PoseHistory _poses = new PoseHistory(180);
        DeviceViewProjector _projector;
        SettingsService _settings;
        Matrix4x4 _display = Matrix4x4.identity;
        bool _haveDisplay;

        void Awake() => _projector = new DeviceViewProjector(_poses);

        void OnEnable()
        {
            Services.Current.TryGet(out _settings);
            if (_cameraManager != null) _cameraManager.frameReceived += OnFrame;
        }

        void OnDisable()
        {
            if (_cameraManager != null) _cameraManager.frameReceived -= OnFrame;
        }

        void OnFrame(ARCameraFrameEventArgs args)
        {
            if (!args.displayMatrix.HasValue) return;
            _display = args.displayMatrix.Value;
            _haveDisplay = true;
        }

        void LateUpdate()
        {
            if (_camera == null) return;
            _poses.Record(Time.realtimeSinceStartupAsDouble, _camera.transform.position, _camera.transform.rotation);
            if (_settings != null)
            {
                _projector.FlipX = _settings.Current.debugFlipImageX;
                _projector.FlipY = _settings.Current.debugFlipImageY;
            }

            if (_haveDisplay) _projector.SetMatrices(_display, _camera.projectionMatrix);
        }

        public bool TryImageUvToRay(Vector2 imageUv, double timestamp, out Ray ray, out float forwardDot) =>
            _projector.TryImageUvToRay(imageUv, timestamp, out ray, out forwardDot);

        public bool TryImageUvToViewport(Vector2 imageUv, out Vector2 viewport) =>
            _projector.TryImageUvToViewport(imageUv, out viewport);

        public bool TryWorldToImageUv(Vector3 world, double timestamp, out Vector2 imageUv) =>
            _projector.TryWorldToImageUv(world, timestamp, out imageUv);
    }
}
