using RealityForge.Core;
using Unity.Collections;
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
    public sealed class ArFoundationFrameSource : MonoBehaviour, IRegionFrameSource
    {
        [SerializeField] ARCameraManager _camera;
        [SerializeField, Min(64)] int _inputSize = 416;

        /// <summary>Largest CPU image width to ask ARCore for. More pixels let tiles find small objects.</summary>
        [SerializeField, Min(320)] int _maxCameraWidth = 1920;

        /// <summary>
        /// Crop regions are y down from the top of the picture, matching the camera buffer's first row. If a device
        /// shows tile detections shifted vertically, flip this.
        /// </summary>
        [SerializeField] bool _regionYFromBottom;

        bool _configChosen;

        Texture2D _content;
        Texture2D _square;
        long _frameId;
        double _lastImageTimestamp = -1;

        public string Description => "AR camera CPU image, letterboxed to " + _inputSize;

        /// <summary>Camera timestamp of the last frame, on the camera's own clock. Kept for latency analysis.</summary>
        public double LastCameraTimestamp { get; private set; }

        public bool TryAcquire(out FrameInput frame) => TryAcquire(new Rect(0f, 0f, 1f, 1f), out frame);

        public bool TryAcquire(Rect region, out FrameInput frame)
        {
            frame = default;
            if (_camera == null || !_camera.enabled) return false;
            if (!_configChosen) ChooseCameraConfiguration();
            if (!_camera.TryAcquireLatestCpuImage(out var image)) return false;
            // Include conversion in acquisition-to-result latency. The native image timestamp
            // is a different clock, so it cannot be subtracted from Unity uptime directly.
            var acquiredAt = Time.realtimeSinceStartupAsDouble;

            using (image)
            {
                if (image.timestamp == _lastImageTimestamp) return false;
                _lastImageTimestamp = image.timestamp;
                LastCameraTimestamp = image.timestamp;

                if (region.width <= 0f || region.height <= 0f) region = new Rect(0f, 0f, 1f, 1f);
                var px = Mathf.Clamp(Mathf.RoundToInt(region.x * image.width), 0, image.width - 1);
                var pw = Mathf.Clamp(Mathf.RoundToInt(region.width * image.width), 1, image.width - px);
                var ph = Mathf.Clamp(Mathf.RoundToInt(region.height * image.height), 1, image.height);
                var top = Mathf.RoundToInt(region.y * image.height);
                var py = Mathf.Clamp(_regionYFromBottom ? image.height - top - ph : top, 0, image.height - ph);

                var size = _inputSize;
                var scale = Mathf.Min(size / (float)pw, size / (float)ph);
                var contentWidth = Mathf.Clamp(Mathf.RoundToInt(pw * scale), 1, size);
                var contentHeight = Mathf.Clamp(Mathf.RoundToInt(ph * scale), 1, size);
                EnsureTextures(size, contentWidth, contentHeight);

                var conversion = new XRCpuImage.ConversionParams
                {
                    inputRect = new RectInt(px, py, pw, ph),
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
                    Width = pw,
                    Height = ph,
                    Region = new Rect(px / (float)image.width, top / (float)image.height, pw / (float)image.width, ph / (float)image.height),
                    ContentWidth = contentWidth,
                    ContentHeight = contentHeight,
                    Image = _square,
                };
            }

            return true;
        }

        /// <summary>
        /// ARCore often starts with a small CPU image (640 x 480). Ask for the largest one up to the width limit at
        /// 30 fps or more, once. Logged so device runs record the resolution the detector really saw.
        /// </summary>
        void ChooseCameraConfiguration()
        {
            if (_camera.subsystem == null || !_camera.subsystem.running) return;
            _configChosen = true;
            using (var configs = _camera.GetConfigurations(Allocator.Temp))
            {
                if (!configs.IsCreated || configs.Length == 0)
                {
                    Log.Info(LogCategory.AR, "camera configurations not available; keeping the default CPU image");
                    return;
                }

                var best = -1;
                for (var i = 0; i < configs.Length; i++)
                {
                    var c = configs[i];
                    if (c.width > _maxCameraWidth) continue;
                    if (c.framerate.HasValue && c.framerate.Value < 30) continue;
                    if (best < 0 || c.width * c.height > configs[best].width * configs[best].height) best = i;
                }

                if (best < 0)
                {
                    Log.Info(LogCategory.AR, "no camera configuration within " + _maxCameraWidth + " px at 30 fps; keeping the default");
                    return;
                }

                var chosen = configs[best];
                var current = _camera.currentConfiguration;
                if (!current.HasValue || current.Value != chosen) _camera.currentConfiguration = chosen;
                Log.Info(LogCategory.AR, "camera CPU image " + chosen.width + "x" + chosen.height + " at " + (chosen.framerate.HasValue ? chosen.framerate.Value + " fps" : "unknown fps"));
            }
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
