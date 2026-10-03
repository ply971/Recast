using System;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Perception
{
    [Serializable]
    public sealed class FusionSettings
    {
        /// <summary>Depth is sampled on a grid x grid lattice inside the box.</summary>
        public int GridSize = 5;

        /// <summary>Share of each side removed before sampling, so the box edges (mostly background) are skipped.</summary>
        public float InsetFraction = 0.2f;

        public float MinDepthMeters = 0.15f;
        public float MaxDepthMeters = 6f;

        /// <summary>Inliers lie within this many median absolute deviations of the foreground depth.</summary>
        public float MadRejectK = 2.5f;

        /// <summary>Floor for the deviation, so perfectly flat depth does not reject everything.</summary>
        public float MinMadMeters = 0.01f;

        public int MinValidSamples = 6;

        /// <summary>
        /// Foreground estimate as a percentile of the sorted depths. Below 50 leans toward the near surface, which is
        /// the object, when part of the box shows the table or wall behind it.
        /// </summary>
        public float ForegroundPercentile = 0.4f;

        public float MinExtentMeters = 0.02f;
        public float MaxExtentMeters = 0.6f;

        /// <summary>Confidence multipliers per depth quality.</summary>
        public float GoodFactor = 1f;

        public float OkFactor = 0.8f;
        public float LowFactor = 0.5f;
        public float NoDepthFactor = 0.35f;

        /// <summary>Position standard deviation in meters per depth quality (ARCHITECTURE.md section 7).</summary>
        public float GoodSigma = 0.02f;

        public float OkSigma = 0.04f;
        public float LowSigma = 0.06f;

        /// <summary>
        /// Without depth, the box bottom on the plane is the object's front edge, so the centre may sit up to half its
        /// depth away: sigma = base + this share of the larger horizontal extent.
        /// </summary>
        public float NoDepthSigmaBase = 0.05f;

        public float NoDepthSigmaPerExtent = 0.25f;

        /// <summary>Relative standard deviation of the extents with and without depth.</summary>
        public float DepthSizeSigma = 0.15f;

        public float NoDepthSizeSigma = 0.3f;
    }

    /// <summary>
    /// Places tracked 2D objects in the world (S2-T04). Robust depth sampling inside the box gives the distance,
    /// rays through the box corners give the size, and the supporting plane gives a reduced-confidence fallback
    /// when depth is missing or unusable. It never trusts poor depth silently: the result carries a DepthQuality.
    /// No allocations after construction.
    /// </summary>
    public sealed class DepthFusion
    {
        readonly IViewProjector _projector;
        readonly IDepthProvider _depth;
        readonly FusionSettings _s;
        readonly float[] _samples;
        readonly float[] _deviation;

        /// <summary>
        /// Optional. Without depth, places each object on the surface the ray through its box bottom actually reaches,
        /// for example the desk rather than a larger floor plane. The support plane passed to TryFuse is the fallback.
        /// </summary>
        public ISupportSurfaceRaycaster Surfaces { get; set; }

        /// <summary>
        /// True when the box touches the edge of the picture, so the object is cut off and its bottom centre is not the
        /// object's. WorldSpace does not place such boxes (S3-T10): they moved tracks to wrong places during a turn.
        /// </summary>
        public static bool IsCutOff(Rect box, float margin = 0.01f) =>
            box.xMin <= margin || box.yMin <= margin || box.xMax >= 1f - margin || box.yMax >= 1f - margin;

        public DepthFusion(IViewProjector projector, IDepthProvider depth, FusionSettings settings = null)
        {
            _projector = projector ?? throw new ArgumentNullException(nameof(projector));
            _depth = depth;
            _s = settings ?? new FusionSettings();
            var cells = _s.GridSize * _s.GridSize;
            _samples = new float[cells];
            _deviation = new float[cells];
        }

        /// <summary>
        /// Fuses one track. The support plane is optional but needed for the no-depth fallback.
        /// Returns false when the object cannot be placed at all.
        /// </summary>
        public bool TryFuse(TrackedObject2D track, double timestamp, Plane? support, out ObjectObservation3D result)
        {
            result = default;
            if (track == null) return false;

            var box = track.Box;
            // Image space is y down with the origin at the top left. UV space is y up from the bottom left.
            var uMin = box.xMin;
            var uMax = box.xMax;
            var vMax = 1f - box.yMin;
            var vMin = 1f - box.yMax;
            var center = new Vector2((uMin + uMax) * 0.5f, (vMin + vMax) * 0.5f);

            if (!_projector.TryImageUvToRay(center, timestamp, out var centerRay, out var centerDot) || centerDot <= 1e-4f)
                return false;

            var usedDepth = false;
            var quality = DepthQuality.None;
            var valid = 0;
            var zDepth = 0f;
            var spread = 0f;

            if (_depth != null && _depth.IsAvailable && _depth.Quality != DepthQuality.None)
                usedDepth = TryEstimateDepth(uMin, uMax, vMin, vMax, out zDepth, out spread, out valid, out quality);

            Vector3 position;
            Vector3 extents;
            Vector3 up = support.HasValue ? support.Value.normal : Vector3.up;

            if (usedDepth)
            {
                // The measured surface faces the camera, so the center sits half the object's depth behind it.
                extents = ExtentsAt(uMin, uMax, vMin, vMax, zDepth, timestamp, spread);
                var distance = zDepth / centerDot + extents.z * 0.5f;
                position = centerRay.origin + centerRay.direction * distance;
            }
            else
            {
                var bottom = new Vector2(center.x, vMin);
                if (!_projector.TryImageUvToRay(bottom, timestamp, out var bottomRay, out var bottomDot) || bottomDot <= 1e-4f) return false;
                float enter;
                if (Surfaces != null && Surfaces.TryRaycastSupport(bottomRay, out var hitDistance, out var hitNormal) && hitDistance > 0f)
                {
                    enter = hitDistance;
                    up = hitNormal;
                }
                else if (!support.HasValue || !support.Value.Raycast(bottomRay, out enter) || enter <= 0f)
                {
                    return false;
                }

                var contact = bottomRay.GetPoint(enter);
                var z = enter * bottomDot;
                extents = ExtentsAt(uMin, uMax, vMin, vMax, z, timestamp, 0f);
                position = contact + up * (extents.y * 0.5f);
            }

            var forward = Vector3.ProjectOnPlane(centerRay.direction, up);
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
            var orientation = Quaternion.LookRotation(forward.normalized, up);

            var factor = usedDepth ? FactorFor(quality) : _s.NoDepthFactor;
            result = new ObjectObservation3D
            {
                TrackId = track.TrackId,
                ClassId = track.ClassId,
                Label = track.Label,
                Timestamp = timestamp,
                Position = position,
                Orientation = orientation,
                Extents = extents,
                Confidence3D = Mathf.Clamp01(track.Confidence * factor),
                DepthQuality = usedDepth ? quality : DepthQuality.None,
                UsedDepth = usedDepth,
                ValidDepthSamples = valid,

                // Existence is the track's; depth only decides how well the object is placed (section 7).
                ExistenceLogOdds = track.ExistenceLogOdds,
                PositionSigma = usedDepth ? SigmaFor(quality) : _s.NoDepthSigmaBase + _s.NoDepthSigmaPerExtent * Mathf.Max(extents.x, extents.z),
                SizeSigma = usedDepth ? _s.DepthSizeSigma : _s.NoDepthSizeSigma,
            };
            return true;
        }

        float SigmaFor(DepthQuality q)
        {
            switch (q)
            {
                case DepthQuality.Good: return _s.GoodSigma;
                case DepthQuality.Ok: return _s.OkSigma;
                default: return _s.LowSigma;
            }
        }

        float FactorFor(DepthQuality q)
        {
            switch (q)
            {
                case DepthQuality.Good: return _s.GoodFactor;
                case DepthQuality.Ok: return _s.OkFactor;
                case DepthQuality.Low: return _s.LowFactor;
                default: return _s.NoDepthFactor;
            }
        }

        bool TryEstimateDepth(float uMin, float uMax, float vMin, float vMax, out float zDepth, out float spread, out int valid, out DepthQuality quality)
        {
            zDepth = 0f;
            spread = 0f;
            quality = DepthQuality.None;

            var n = _s.GridSize;
            var insetU = (uMax - uMin) * _s.InsetFraction;
            var insetV = (vMax - vMin) * _s.InsetFraction;
            var u0 = uMin + insetU;
            var u1 = uMax - insetU;
            var v0 = vMin + insetV;
            var v1 = vMax - insetV;

            valid = 0;
            for (var gy = 0; gy < n; gy++)
            {
                var v = n == 1 ? (v0 + v1) * 0.5f : Mathf.Lerp(v0, v1, gy / (float)(n - 1));
                for (var gx = 0; gx < n; gx++)
                {
                    var u = n == 1 ? (u0 + u1) * 0.5f : Mathf.Lerp(u0, u1, gx / (float)(n - 1));
                    if (!_depth.TrySampleMeters(new Vector2(u, v), out var m)) continue;
                    if (float.IsNaN(m) || m < _s.MinDepthMeters || m > _s.MaxDepthMeters) continue;
                    _samples[valid++] = m;
                }
            }

            var total = n * n;
            if (valid < _s.MinValidSamples) return false;

            Sort(_samples, valid);
            var foreground = _samples[Mathf.Clamp(Mathf.RoundToInt(_s.ForegroundPercentile * (valid - 1)), 0, valid - 1)];

            // Median absolute deviation around the foreground estimate.
            for (var i = 0; i < valid; i++) _deviation[i] = Mathf.Abs(_samples[i] - foreground);
            Sort(_deviation, valid);
            var mad = Mathf.Max(_deviation[valid / 2], _s.MinMadMeters);
            var limit = mad * _s.MadRejectK;

            var inliers = 0;
            var min = float.MaxValue;
            var max = float.MinValue;
            var sum = 0f;
            for (var i = 0; i < valid; i++)
            {
                var d = _samples[i];
                if (Mathf.Abs(d - foreground) > limit) continue;
                inliers++;
                sum += d;
                if (d < min) min = d;
                if (d > max) max = d;
            }

            if (inliers < _s.MinValidSamples) return false;

            zDepth = sum / inliers;
            spread = max - min;
            valid = inliers;

            var validFraction = inliers / (float)total;
            var relative = mad / Mathf.Max(zDepth, 0.01f);
            if (_depth.Quality == DepthQuality.Low) quality = DepthQuality.Low;
            else if (validFraction >= 0.6f && relative < 0.05f) quality = _depth.Quality == DepthQuality.Good ? DepthQuality.Good : DepthQuality.Ok;
            else if (validFraction >= 0.35f && relative < 0.15f) quality = DepthQuality.Ok;
            else quality = DepthQuality.Low;
            return true;
        }

        Vector3 ExtentsAt(float uMin, float uMax, float vMin, float vMax, float zDepth, double timestamp, float depthSpread)
        {
            var midU = (uMin + uMax) * 0.5f;
            var midV = (vMin + vMax) * 0.5f;
            var width = DistanceAtZ(new Vector2(uMin, midV), new Vector2(uMax, midV), zDepth, timestamp);
            var height = DistanceAtZ(new Vector2(midU, vMin), new Vector2(midU, vMax), zDepth, timestamp);

            width = Mathf.Clamp(width, _s.MinExtentMeters, _s.MaxExtentMeters);
            height = Mathf.Clamp(height, _s.MinExtentMeters, _s.MaxExtentMeters);
            var depth = Mathf.Clamp(Mathf.Max(depthSpread, Mathf.Min(width, height) * 0.8f), _s.MinExtentMeters, _s.MaxExtentMeters);
            return new Vector3(width, height, depth);
        }

        float DistanceAtZ(Vector2 uvA, Vector2 uvB, float zDepth, double timestamp)
        {
            if (!_projector.TryImageUvToRay(uvA, timestamp, out var a, out var da) || da <= 1e-4f) return 0f;
            if (!_projector.TryImageUvToRay(uvB, timestamp, out var b, out var db) || db <= 1e-4f) return 0f;
            var pa = a.origin + a.direction * (zDepth / da);
            var pb = b.origin + b.direction * (zDepth / db);
            return Vector3.Distance(pa, pb);
        }

        // Insertion sort on a small array. No allocation, no delegates.
        static void Sort(float[] a, int count)
        {
            for (var i = 1; i < count; i++)
            {
                var key = a[i];
                var j = i - 1;
                while (j >= 0 && a[j] > key)
                {
                    a[j + 1] = a[j];
                    j--;
                }

                a[j + 1] = key;
            }
        }
    }
}
