using RealityForge.Core;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace RealityForge.AR
{
    /// <summary>
    /// Depth from the AR environment depth image, refreshed ten times a second into one reused float array.
    /// Values are meters along the camera axis. Devices without depth simply report IsAvailable false and the
    /// fusion falls back to the supporting plane. Quality comes from how much of the image holds valid depth.
    /// </summary>
    public sealed class ArFoundationDepth : MonoBehaviour, IDepthProvider
    {
        [SerializeField] AROcclusionManager _occlusion;
        [SerializeField, Min(0.02f)] float _refreshSeconds = 0.1f;

        float[] _meters = System.Array.Empty<float>();
        int _width;
        int _height;
        float _next;

        public bool IsAvailable { get; private set; }
        public DepthQuality Quality { get; private set; } = DepthQuality.None;

        public int Width => _width;
        public int Height => _height;

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + _refreshSeconds;
            Refresh();
        }

        void Refresh()
        {
            IsAvailable = false;
            Quality = DepthQuality.None;
            if (_occlusion == null || !_occlusion.enabled) return;
            if (_occlusion.currentEnvironmentDepthMode == EnvironmentDepthMode.Disabled) return;
            if (!_occlusion.TryAcquireEnvironmentDepthCpuImage(out var image)) return;

            using (image)
            {
                if (!image.valid) return;
                var plane = image.GetPlane(0);
                var w = image.width;
                var h = image.height;
                if (_meters.Length != w * h) _meters = new float[w * h];
                _width = w;
                _height = h;

                var data = plane.data;
                var rowStride = plane.rowStride;
                var pixelStride = plane.pixelStride;
                var validCount = 0;

                // Read the image in place through a typed view of the native buffer. No copies, no allocations.
                if (image.format == XRCpuImage.Format.DepthFloat32 && pixelStride == 4 && rowStride % 4 == 0)
                {
                    var floats = data.Reinterpret<float>(1);
                    var rowFloats = rowStride / 4;
                    for (var y = 0; y < h; y++)
                    {
                        var row = y * rowFloats;
                        for (var x = 0; x < w; x++)
                        {
                            var m = floats[row + x];
                            if (m > 0f && !float.IsNaN(m)) validCount++;
                            else m = 0f;
                            _meters[y * w + x] = m;
                        }
                    }
                }
                else if (image.format == XRCpuImage.Format.DepthUint16 && pixelStride == 2 && rowStride % 2 == 0)
                {
                    var shorts = data.Reinterpret<ushort>(1);
                    var rowShorts = rowStride / 2;
                    for (var y = 0; y < h; y++)
                    {
                        var row = y * rowShorts;
                        for (var x = 0; x < w; x++)
                        {
                            var m = shorts[row + x] * 0.001f; // millimeters to meters
                            if (m > 0f) validCount++;
                            _meters[y * w + x] = m;
                        }
                    }
                }
                else
                {
                    // An image layout this adapter does not understand. Report no depth instead of guessing.
                    Log.Warning(LogCategory.AR, "unsupported depth image format " + image.format + " stride " + pixelStride);
                    return;
                }

                var fraction = validCount / (float)(w * h);
                IsAvailable = true;
                Quality = fraction > 0.7f ? DepthQuality.Good : fraction > 0.4f ? DepthQuality.Ok : DepthQuality.Low;
            }
        }

        public bool TrySampleMeters(Vector2 imageUv, out float meters)
        {
            meters = 0f;
            if (!IsAvailable || _width == 0) return false;
            if (imageUv.x < 0f || imageUv.x > 1f || imageUv.y < 0f || imageUv.y > 1f) return false;

            // Image rows run top to bottom, but image UV has its origin at the bottom left.
            var x = Mathf.Clamp(Mathf.RoundToInt(imageUv.x * (_width - 1)), 0, _width - 1);
            var y = Mathf.Clamp(Mathf.RoundToInt((1f - imageUv.y) * (_height - 1)), 0, _height - 1);
            meters = _meters[y * _width + x];
            return meters > 0f;
        }
    }
}
