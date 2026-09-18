using RealityForge.Core;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace RealityForge.AR
{
    /// <summary>
    /// Camera frames for the detector. Takes the latest CPU image, scales it to the model input size and converts
    /// it to RGBA32 into one reused texture, so there are no per-frame allocations. The picture is mirrored on Y so
    /// the texture is upright in Unity's convention. Boxes stay normalized, so the stretch to a square input does
    /// not change where an object is reported.
    /// </summary>
    public sealed class ArFoundationFrameSource : MonoBehaviour, IFrameSource
    {
        [SerializeField] ARCameraManager _camera;
        [SerializeField, Min(64)] int _inputSize = 320;

        Texture2D _texture;
        long _frameId;
        double _lastImageTimestamp = -1;

        public string Description => "AR camera CPU image " + _inputSize + "x" + _inputSize;

        /// <summary>Camera timestamp of the last frame, on the camera's own clock. Kept for latency analysis.</summary>
        public double LastCameraTimestamp { get; private set; }

        public bool TryAcquire(out FrameInput frame)
        {
            frame = default;
            if (_camera == null || !_camera.enabled) return false;
            if (!_camera.TryAcquireLatestCpuImage(out var image)) return false;

            using (image)
            {
                if (image.timestamp == _lastImageTimestamp) return false;
                _lastImageTimestamp = image.timestamp;
                LastCameraTimestamp = image.timestamp;

                var size = Mathf.Min(_inputSize, Mathf.Min(image.width, image.height));
                EnsureTexture(size);

                var conversion = new XRCpuImage.ConversionParams
                {
                    inputRect = new RectInt(0, 0, image.width, image.height),
                    outputDimensions = new Vector2Int(size, size),
                    outputFormat = TextureFormat.RGBA32,
                    transformation = XRCpuImage.Transformation.MirrorY,
                };

                var raw = _texture.GetRawTextureData<byte>();
                image.Convert(conversion, raw);
                _texture.Apply(false);

                frame = new FrameInput
                {
                    FrameId = ++_frameId,
                    Timestamp = Time.realtimeSinceStartupAsDouble,
                    Width = size,
                    Height = size,
                    Image = _texture,
                };
            }

            return true;
        }

        void EnsureTexture(int size)
        {
            if (_texture != null && _texture.width == size) return;
            if (_texture != null) Destroy(_texture);
            _texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "DetectorInput" };
        }

        void OnDestroy()
        {
            if (_texture != null) Destroy(_texture);
        }
    }
}
