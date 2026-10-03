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
        bool _loggedDisplay;

        void Awake() => _projector = new DeviceViewProjector(_poses);

        void OnEnable()
        {
            _loggedDisplay = false;
            Services.Current.TryGet(out _settings);
            if (_cameraManager != null) _cameraManager.frameReceived += OnFrame;
        }

        void OnDisable()
        {
            if (_cameraManager != null) _cameraManager.frameReceived -= OnFrame;
        }

        void OnFrame(ARCameraFrameEventArgs args)
        {
            if (!args.displayMatrix.HasValue)
            {
#if UNITY_EDITOR
                // XR Simulation supplies no display matrix. It renders the camera image at the screen's size and
                // orientation, so the image maps onto the viewport one to one. Checked in the SimLab room on 2026-10-03:
                // boxes wrap the objects and fused positions are within 5 cm of the truth for a cup and a bottle.
                // Phones always supply the matrix.
                _display = Matrix4x4.identity;
                _haveDisplay = true;
#endif
                return;
            }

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

            if (_haveDisplay)
            {
                _projector.SetCameraDisplayMatrix(_display, _camera.projectionMatrix);
                if (!_loggedDisplay)
                {
                    // One diagnostic per enabled camera, not per frame. Records the actual phone mapping for D22.
                    _loggedDisplay = true;
                    var valid = _projector.TryImageUvToViewport(new Vector2(0.5f, 0.5f), out _);
                    Log.Info(LogCategory.AR, $"camera image mapping valid={valid} row0=({_display.m00:F4},{_display.m01:F4}) row1=({_display.m10:F4},{_display.m11:F4}) translation=({_display.m20:F4},{_display.m21:F4})");
                }
            }
        }

        public bool TryImageUvToRay(Vector2 imageUv, double timestamp, out Ray ray, out float forwardDot) =>
            _projector.TryImageUvToRay(imageUv, timestamp, out ray, out forwardDot);

        public bool TryImageUvToViewport(Vector2 imageUv, out Vector2 viewport) =>
            _projector.TryImageUvToViewport(imageUv, out viewport);

        public bool TryWorldToImageUv(Vector3 world, double timestamp, out Vector2 imageUv) =>
            _projector.TryWorldToImageUv(world, timestamp, out imageUv);
    }
}
