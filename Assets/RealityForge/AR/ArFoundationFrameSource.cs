using RealityForge.Core;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace RealityForge.AR
{
    /// <summary>
    /// Camera frames for the detector. Takes the latest CPU image, scales it to fit the model input width while keeping
    /// its aspect ratio, and copies it to the top of a grey square, the way YOLOX was trained (letterbox). The picture is
    /// mirrored on Y so the texture is upright in Unity's convention. Two textures are reused, so there are no per-frame
    /// allocations. The frame reports the picture size, and the detector divides by it to get normalized boxes.
    /// Stretching the picture to a square instead scored clearly lower on the same photo (0.57 against 0.75).
    /// </summary>
    public sealed class ArFoundationFrameSource : MonoBehaviour, IFrameSource
    {
        [SerializeField] ARCameraManager _camera;
        [SerializeField, Min(64)] int _inputSize = 416;

        Texture2D _content;
        Texture2D _square;
        long _frameId;
        double _lastImageTimestamp = -1;

        public string Description => "AR camera CPU image, letterboxed to " + _inputSize;

        /// <summary>Camera timestamp of the last frame, on the camera's own clock. Kept for latency analysis.</summary>
        public double LastCameraTimestamp { get; private set; }

        public bool TryAcquire(out FrameInput frame)
        {
            frame = default;
            if (_camera == null || !_camera.enabled) return false;
            if (!_camera.TryAcquireLatestCpuImage(out var image)) return false;
            // Include conversion in acquisition-to-result latency. The native image timestamp
            // is a different clock, so it cannot be subtracted from Unity uptime directly.
            var acquiredAt = Time.realtimeSinceStartupAsDouble;

            using (image)
            {
                if (image.timestamp == _lastImageTimestamp) return false;
                _lastImageTimestamp = image.timestamp;
                LastCameraTimestamp = image.timestamp;

                var size = _inputSize;
                var scale = Mathf.Min(1f, Mathf.Min(size / (float)image.width, size / (float)image.height));
                var contentWidth = Mathf.Max(1, Mathf.RoundToInt(image.width * scale));
                var contentHeight = Mathf.Max(1, Mathf.RoundToInt(image.height * scale));
                EnsureTextures(size, contentWidth, contentHeight);

                var conversion = new XRCpuImage.ConversionParams
                {
                    inputRect = new RectInt(0, 0, image.width, image.height),
                    outputDimensions = new Vector2Int(contentWidth, contentHeight),
                    outputFormat = TextureFormat.RGBA32,
                    transformation = XRCpuImage.Transformation.MirrorY,
                };

                var raw = _content.GetRawTextureData<byte>();
                image.Convert(conversion, raw);
                _content.Apply(false);

                // Textures have their origin at the bottom left, so the top of the square is the last rows.
                Graphics.CopyTexture(_content, 0, 0, 0, 0, contentWidth, contentHeight, _square, 0, 0, 0, size - contentHeight);

                frame = new FrameInput
                {
                    FrameId = ++_frameId,
                    Timestamp = acquiredAt,
                    Width = image.width,
                    Height = image.height,
                    ContentWidth = contentWidth,
                    ContentHeight = contentHeight,
                    Image = _square,
                };
            }

            return true;
        }

        void EnsureTextures(int size, int contentWidth, int contentHeight)
        {
            if (_square == null || _square.width != size)
            {
                if (_square != null) Destroy(_square);
                _square = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "DetectorInput" };

                // Grey 114 padding, the value YOLOX used when it was trained. The picture overwrites the top part.
                var grey = new Color32(114, 114, 114, 255);
                var pixels = new Color32[size * size];
                for (var i = 0; i < pixels.Length; i++) pixels[i] = grey;
                _square.SetPixels32(pixels);
                _square.Apply(false);
            }

            if (_content == null || _content.width != contentWidth || _content.height != contentHeight)
            {
                if (_content != null) Destroy(_content);
                _content = new Texture2D(contentWidth, contentHeight, TextureFormat.RGBA32, false) { name = "DetectorContent" };
            }
        }

        void OnDestroy()
        {
            if (_square != null) Destroy(_square);
            if (_content != null) Destroy(_content);
        }
    }
}
