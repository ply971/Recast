using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Perception
{
    /// <summary>Predicts where a track's box will be at a given time. The tracker falls back to 2D motion when it returns false.</summary>
    public interface ITrackPredictor
    {
        bool TryPredict(TrackedObject2D track, double timestamp, out Rect box);
    }

    /// <summary>
    /// Ego-motion aware prediction (PERCEPTION_METHOD.md, step 3). When a track has a 3D observation, its last measured
    /// box is moved and scaled by how the object's 3D box projects at measurement time versus the requested time. Moving
    /// the phone then moves the prediction with the picture, so a panning camera no longer breaks association.
    /// This predictor supplies camera motion; ObjectTracker adds the separately learned motion of the object.
    /// </summary>
    public sealed class ReprojectionPredictor : ITrackPredictor, ITrackVisibility, ITrackLocation
    {
        readonly ObservationStore _store;
        readonly IViewProjector _projector;

        public ReprojectionPredictor(ObservationStore store, IViewProjector projector)
        {
            _store = store;
            _projector = projector;
        }

        public long Predictions { get; private set; }
        public long Fallbacks { get; private set; }

        /// <summary>Distance assumed for objects that have no 3D position yet. Camera rotation does not depend on it.</summary>
        public float AssumedDistance { get; set; } = 1.2f;

        public long RotationCompensated { get; private set; }

        /// <summary>WorldSpace: project the 3D box directly when the last measurement's pose is no longer in the history.</summary>
        public bool AbsoluteFallback { get; set; }

        /// <summary>Predictions taken directly from the 3D box because the measurement's pose was no longer known.</summary>
        public long AbsolutePredictions { get; private set; }

        public bool TryPredict(TrackedObject2D track, double timestamp, out Rect box)
        {
            box = default;
            if (_projector == null)
            {
                Fallbacks++;
                return false;
            }

            if (_store == null || !_store.TryGet(track.TrackId, out var obs))
            {
                // No 3D position yet, for example a new candidate. Compensate the camera's own motion by sending the
                // box centre out along its ray at measurement time and projecting it at the requested time. Exact for
                // rotation, which dominates when people scan; translation uses the assumed distance.
                if (TryShiftByEgoMotion(track, timestamp, out box))
                {
                    RotationCompensated++;
                    return true;
                }

                Fallbacks++;
                return false;
            }

            if (!TryProjectBox(obs, timestamp, out var now))
            {
                Fallbacks++;
                return false;
            }

            if (!TryProjectBox(obs, track.LastUpdate, out var then) || then.width < 1e-5f || then.height < 1e-5f)
            {
                // The pose of the last measurement has left the history, for example after a long look-away. In
                // WorldSpace the 3D box projected now replaces the stale 2D box (S3-T10); Legacy keeps the old fallback.
                if (!AbsoluteFallback)
                {
                    Fallbacks++;
                    return false;
                }

                box = now;
                AbsolutePredictions++;
                return true;
            }

            var measured = track.MeasuredBox;
            var scaleX = now.width / then.width;
            var scaleY = now.height / then.height;
            var center = measured.center + (now.center - then.center);
            var size = new Vector2(measured.width * scaleX, measured.height * scaleY);
            box = new Rect(center - size * 0.5f, size);
            Predictions++;
            return true;
        }

        bool TryShiftByEgoMotion(TrackedObject2D track, double timestamp, out Rect box)
        {
            box = default;
            var measured = track.MeasuredBox;
            var centerUv = new Vector2(measured.center.x, 1f - measured.center.y);
            if (!_projector.TryImageUvToRay(centerUv, track.LastUpdate, out var ray, out var forwardDot) || forwardDot <= 1e-3f) return false;
            var point = ray.GetPoint(AssumedDistance / forwardDot);
            if (!_projector.TryWorldToImageUv(point, timestamp, out var nowUv)) return false;
            var center = new Vector2(nowUv.x, 1f - nowUv.y);
            box = new Rect(center - measured.size * 0.5f, measured.size);
            return true;
        }

        /// <summary>The image rectangle (normalized, y down) covered by the observation's 3D box at the given time.</summary>
        public bool TryGetPosition(TrackedObject2D track, out Vector3 position)
        {
            position = default;
            if (_store == null || !_store.TryGet(track.TrackId, out var obs)) return false;
            position = obs.Position;
            return true;
        }

        public bool TryGetVisibleFraction(TrackedObject2D track, double timestamp, out float fraction)
        {
            fraction = 0f;
            if (_projector == null || _store == null || !_store.TryGet(track.TrackId, out var obs)) return false;

            // A corner that cannot be projected is behind the camera: the object is out of view.
            if (!TryProjectBox(obs, timestamp, out var rect)) return true;
            var area = rect.width * rect.height;
            if (area <= 0f) return true;
            var w = Mathf.Min(rect.xMax, 1f) - Mathf.Max(rect.xMin, 0f);
            var h = Mathf.Min(rect.yMax, 1f) - Mathf.Max(rect.yMin, 0f);
            fraction = w > 0f && h > 0f ? Mathf.Clamp01(w * h / area) : 0f;
            return true;
        }

        public bool TryProjectBox(in ObjectObservation3D obs, double timestamp, out Rect rect)
        {
            rect = default;
            var half = obs.Extents * 0.5f;
            var rotation = obs.Orientation.w == 0f && obs.Orientation.x == 0f && obs.Orientation.y == 0f && obs.Orientation.z == 0f
                ? Quaternion.identity
                : obs.Orientation;

            var minX = float.MaxValue;
            var minY = float.MaxValue;
            var maxX = float.MinValue;
            var maxY = float.MinValue;
            for (var i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? -half.x : half.x, (i & 2) == 0 ? -half.y : half.y, (i & 4) == 0 ? -half.z : half.z);
                if (!_projector.TryWorldToImageUv(obs.Position + rotation * corner, timestamp, out var uv)) return false;

                // Image UV has its origin at the bottom left; track boxes are y down.
                var x = uv.x;
                var y = 1f - uv.y;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }

            rect = Rect.MinMaxRect(minX, minY, maxX, maxY);
            return true;
        }
    }
}
