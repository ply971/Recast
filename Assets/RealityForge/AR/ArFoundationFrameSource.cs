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

        /// <summary>For a device whose back camera image is upright in landscape-left instead of landscape-right.</summary>
        [SerializeField] bool _sensorUprightInLandscapeLeft;

        bool _configChosen;
        int _chosenWidth;
        double _nextConfigCheck;

        Texture2D _content;
        Texture2D _square;
        Texture2D _padding;
        // Full-frame and overlapping crops can have different rounded sizes. Cache a bounded set, including
        // low-resolution camera fallback shapes, instead of creating a texture at every tile transition.
        readonly Texture2D[] _contents = new Texture2D[8];
        int _replaceContent;
        string _captureFolder;
        string _captureTrigger;
        double _nextCapturePoll;
        bool _captureRequested;
        long _frameId;
        double _lastImageTimestamp = -1;

        public string Description => "AR camera CPU image, letterboxed to " + _inputSize;

        /// <summary>Camera timestamp of the last frame, on the camera's own clock. Kept for latency analysis.</summary>
        public double LastCameraTimestamp { get; private set; }

        void Awake()
        {
            _captureFolder = Application.persistentDataPath;
            _captureTrigger = System.IO.Path.Combine(_captureFolder, "capture_detector_input");
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        void Update()
        {
            // Developer capture is opt-in via the trigger file. Poll outside camera acquisition, at most once a
            // second, using cached paths. Encoding and disk writes only happen for an explicit capture request.
            var now = Time.realtimeSinceStartupAsDouble;
            if (now < _nextCapturePoll) return;
            _nextCapturePoll = now + 1.0;
            _captureRequested = System.IO.File.Exists(_captureTrigger);
        }
#endif

        public bool TryAcquire(out FrameInput frame) => TryAcquire(new Rect(0f, 0f, 1f, 1f), out frame);

        public bool TryAcquire(Rect region, out FrameInput frame)
        {
            frame = default;
            if (_camera == null || !_camera.enabled) return false;
            if (!_configChosen || ConfigurationWasReset()) ChooseCameraConfiguration();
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
                var rowsFromBottom = _regionYFromBottom;
#if UNITY_EDITOR
                rowsFromBottom = true; // XR Simulation stores rows bottom up, see the conversion below.
#endif
                var py = Mathf.Clamp(rowsFromBottom ? image.height - top - ph : top, 0, image.height - ph);

                // XRCpuImage cannot enlarge: a crop smaller than the model input keeps its own size inside the letterbox.
                // This happens when ARCore falls back to a small image, for example after a session restart.
                var size = _inputSize;
                var scale = Mathf.Min(1f, Mathf.Min(size / (float)pw, size / (float)ph));
                var contentWidth = Mathf.Clamp(Mathf.RoundToInt(pw * scale), 1, Mathf.Min(size, pw));
                var contentHeight = Mathf.Clamp(Mathf.RoundToInt(ph * scale), 1, Mathf.Min(size, ph));
                EnsureTextures(size, contentWidth, contentHeight);

                var rotated = UpsideDown();
                var conversion = new XRCpuImage.ConversionParams
                {
                    inputRect = new RectInt(px, py, pw, ph),
                    outputDimensions = new Vector2Int(contentWidth, contentHeight),
                    outputFormat = TextureFormat.RGBA32,
                    // MirrorY gives an upright Unity texture when the camera image is upright. The camera sensor has a
                    // fixed orientation, so with the phone in the other landscape direction the image is upside down;
                    // turning it 180 degrees on top of MirrorY leaves MirrorX. Models trained on upright photos miss most
                    // objects upside down (seen on the A73 on 2026-09-30; direction confirmed against a screenshot of
                    // the app's camera view on 2026-10-01).
                    transformation = rotated ? XRCpuImage.Transformation.MirrorX : XRCpuImage.Transformation.MirrorY,
                };
#if UNITY_EDITOR
                // XR Simulation's CPU image is already an upright Unity texture: rows bottom up, not mirrored. Saved
                // detector inputs showed it mirrored with MirrorY and upside down with MirrorX | MirrorY (2026-10-03).
                // ARCore does not run in the editor, so phones are unaffected.
                rotated = false;
                conversion.transformation = XRCpuImage.Transformation.None;
#endif

                var raw = _content.GetRawTextureData<byte>();
                image.Convert(conversion, raw);
                _content.Apply(false);

                // Textures have their origin at the bottom left, so the top of the square is the last rows.
                // The rest of the square keeps the grey padding, including any area a smaller crop leaves empty.
                Graphics.CopyTexture(_content, 0, 0, 0, 0, contentWidth, contentHeight, _square, 0, 0, 0, size - contentHeight);
                CaptureIfRequested(region);

                frame = new FrameInput
                {
                    FrameId = ++_frameId,
                    Timestamp = acquiredAt,
                    Width = pw,
                    Height = ph,
                    Region = new Rect(px / (float)image.width, top / (float)image.height, pw / (float)image.width, ph / (float)image.height),
                    Rotated180 = rotated,
                    ContentWidth = contentWidth,
                    ContentHeight = contentHeight,
                    Image = _square,
                };
            }

            return true;
        }

        /// <summary>
        /// Whether the camera image is upside down relative to how the player holds the phone. On the A73 the
        /// MirrorY picture is upright in landscape-right and upside down in landscape-left (checked by comparing the
        /// saved detector input with a screenshot of the app). The setting flips the choice for devices whose sensor
        /// is mounted the other way.
        /// </summary>
        bool UpsideDown()
        {
            var landscapeLeft = Screen.orientation == ScreenOrientation.LandscapeLeft;
            return _sensorUprightInLandscapeLeft ? !landscapeLeft : landscapeLeft;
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
                _chosenWidth = chosen.width;
                var current = _camera.currentConfiguration;
                if (!current.HasValue || current.Value != chosen) _camera.currentConfiguration = chosen;
                Log.Info(LogCategory.AR, "camera CPU image " + chosen.width + "x" + chosen.height + " at " + (chosen.framerate.HasValue ? chosen.framerate.Value + " fps" : "unknown fps"));
            }
        }

        /// <summary>
        /// ARCore goes back to its default (small, 4:3) image when the session restarts, for example after the app was in
        /// the background (seen on the A73 on 2026-10-01: 416x312 detector input after resuming). Checked once a second.
        /// </summary>
        bool ConfigurationWasReset()
        {
            if (_chosenWidth == 0) return false;
            var now = Time.realtimeSinceStartupAsDouble;
            if (now < _nextConfigCheck) return false;
            _nextConfigCheck = now + 1.0;
            if (_camera.subsystem == null || !_camera.subsystem.running) return false;
            var current = _camera.currentConfiguration;
            if (current.HasValue && current.Value.width == _chosenWidth) return false;
            Log.Info(LogCategory.AR, "camera configuration was reset by the session; choosing again");
            return true;
        }

        /// <summary>
        /// Debug aid for device runs: when a file named capture_detector_input exists in the app's data folder, the next
        /// detector input is saved there as a PNG and the trigger is removed. Pull it with adb to see what the model saw.
        /// </summary>
        void CaptureIfRequested(Rect region)
        {
            if (!_captureRequested) return;
            _captureRequested = false;
            try
            {
                System.IO.File.Delete(_captureTrigger);
                // The picture part of the input, before the grey padding. Its CPU copy is current (written by Convert).
                var png = _content.EncodeToPNG();
                var name = "detector_input_" + _frameId + (region.width < 0.999f ? "_tile" : "_full") + ".png";
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(_captureFolder, name), png);
                Log.Info(LogCategory.ML, "saved detector input " + name + " region " + region + " orientation " + Screen.orientation + " turned180 " + UpsideDown());
            }
            catch (System.Exception e)
            {
                Log.Warning(LogCategory.ML, "could not save detector input: " + e.Message);
            }
        }

        void EnsureTextures(int size, int contentWidth, int contentHeight)
        {
            if (_square == null || _square.width != size)
            {
                ReleaseTextures();
                _square = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "DetectorInput" };
                _padding = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "DetectorPadding" };

                // Grey 114 padding, the value YOLOX used when it was trained. The picture overwrites the top part.
                var grey = new Color32(114, 114, 114, 255);
                var pixels = new Color32[size * size];
                for (var i = 0; i < pixels.Length; i++) pixels[i] = grey;
                _padding.SetPixels32(pixels);
                _padding.Apply(false);
            }

            if (_content != null && _content.width == contentWidth && _content.height == contentHeight) return;
            _content = null;
            for (var i = 0; i < _contents.Length; i++)
            {
                var cached = _contents[i];
                if (cached == null || cached.width != contentWidth || cached.height != contentHeight) continue;
                _content = cached;
                break;
            }

            if (_content == null)
            {
                ReleaseTexture(_contents[_replaceContent]);
                _content = new Texture2D(contentWidth, contentHeight, TextureFormat.RGBA32, false) { name = "DetectorContent" };
                _contents[_replaceContent] = _content;
                _replaceContent = (_replaceContent + 1) % _contents.Length;
            }

            // The previous crop may have occupied more of the square. Clear it on the GPU before copying the new
            // shape, or stale pixels become part of the next model input instead of grey letterbox padding.
            Graphics.CopyTexture(_padding, _square);
        }

        void OnDestroy() => ReleaseTextures();

        void ReleaseTextures()
        {
            ReleaseTexture(_square);
            ReleaseTexture(_padding);
            _square = _padding = _content = null;
            for (var i = 0; i < _contents.Length; i++)
            {
                ReleaseTexture(_contents[i]);
                _contents[i] = null;
            }

            _replaceContent = 0;
        }

        static void ReleaseTexture(Texture2D texture)
        {
            if (texture == null) return;
            if (Application.isPlaying) Destroy(texture);
            else DestroyImmediate(texture);
        }
    }
}
