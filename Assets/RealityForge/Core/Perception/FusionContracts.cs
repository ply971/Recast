using System;
using UnityEngine;

namespace RealityForge.Core
{
    public enum DepthQuality
    {
        /// <summary>No depth was used. The position comes from the supporting plane.</summary>
        None,
        Low,
        Ok,
        Good,
    }

    /// <summary>
    /// Depth image access. UV is image space with the origin at the bottom left, matching Unity textures.
    /// Values are z-depth in meters along the camera axis.
    /// </summary>
    public interface IDepthProvider
    {
        /// <summary>True when the device and session currently deliver depth.</summary>
        bool IsAvailable { get; }

        /// <summary>Overall trust in the current depth image.</summary>
        DepthQuality Quality { get; }

        /// <summary>Returns false for missing, zero, NaN or out-of-image samples.</summary>
        bool TrySampleMeters(Vector2 imageUv, out float meters);
    }

    /// <summary>
    /// Turns a point in the camera image into a world-space ray, using the camera pose at the time of the frame.
    /// All display rotation and mirroring lives behind this interface.
    /// </summary>
    public interface IViewProjector
    {
        /// <summary>
        /// ForwardDot is the cosine between the ray and the camera's forward axis. Dividing a z-depth by it
        /// gives the distance along the ray.
        /// </summary>
        bool TryImageUvToRay(Vector2 imageUv, double timestamp, out Ray ray, out float forwardDot);

        /// <summary>
        /// Where an image point appears on screen, as a viewport point (0 to 1, origin bottom left).
        /// Used to draw overlays that line up with the camera picture whatever the screen rotation.
        /// </summary>
        bool TryImageUvToViewport(Vector2 imageUv, out Vector2 viewport);

        /// <summary>
        /// Where a world point appears in the camera image at the given time, as image UV (origin bottom left).
        /// False when the point is behind the camera or no pose is known. The inverse of TryImageUvToRay.
        /// </summary>
        bool TryWorldToImageUv(Vector3 world, double timestamp, out Vector2 imageUv);
    }

    /// <summary>A tracked object placed in world space.</summary>
    public struct ObjectObservation3D
    {
        public int TrackId;
        public int ClassId;
        public string Label;
        public double Timestamp;
        public Vector3 Position;
        public Quaternion Orientation;

        /// <summary>Approximate size in meters: width, height, depth.</summary>
        public Vector3 Extents;

        /// <summary>Legacy confidence: detector score reduced by depth quality. Kept for existing consumers.</summary>
        public float Confidence3D;
        public DepthQuality DepthQuality;
        public bool UsedDepth;
        public int ValidDepthSamples;

        /// <summary>The track's belief that the object exists, as log-odds (ExistenceModel).</summary>
        public float ExistenceLogOdds;

        /// <summary>
        /// Standard deviation of the position estimate in meters. Poor or missing depth widens it; it never lowers
        /// existence (ARCHITECTURE.md section 7).
        /// </summary>
        public float PositionSigma;

        /// <summary>Relative standard deviation of the extents, for example 0.3 for plus or minus 30%.</summary>
        public float SizeSigma;
    }

    /// <summary>Recent camera poses, so a detection can be placed with the pose it was captured with.</summary>
    public sealed class PoseHistory
    {
        readonly double[] _times;
        readonly Vector3[] _positions;
        readonly Quaternion[] _rotations;
        int _head;
        int _count;

        public PoseHistory(int capacity = 90)
        {
            if (capacity < 2) throw new ArgumentOutOfRangeException(nameof(capacity));
            _times = new double[capacity];
            _positions = new Vector3[capacity];
            _rotations = new Quaternion[capacity];
        }

        public int Count => _count;

        public void Record(double time, Vector3 position, Quaternion rotation)
        {
            var index = (_head + _count) % _times.Length;
            if (_count == _times.Length)
            {
                index = _head;
                _head = (_head + 1) % _times.Length;
            }
            else
            {
                _count++;
            }

            _times[index] = time;
            _positions[index] = position;
            _rotations[index] = rotation;
        }

        /// <summary>Interpolated pose at the time. Times outside the recorded range clamp to the nearest pose.</summary>
        public bool TryGet(double time, out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            if (_count == 0) return false;

            var first = At(0);
            if (time <= _times[first])
            {
                position = _positions[first];
                rotation = _rotations[first];
                return true;
            }

            var last = At(_count - 1);
            if (time >= _times[last])
            {
                position = _positions[last];
                rotation = _rotations[last];
                return true;
            }

            for (var i = 0; i < _count - 1; i++)
            {
                var a = At(i);
                var b = At(i + 1);
                if (time < _times[a] || time > _times[b]) continue;
                var span = _times[b] - _times[a];
                var t = span <= 1e-9 ? 0f : (float)((time - _times[a]) / span);
                position = Vector3.Lerp(_positions[a], _positions[b], t);
                rotation = Quaternion.Slerp(_rotations[a], _rotations[b], t);
                return true;
            }

            return false;
        }

        int At(int i) => (_head + i) % _times.Length;
    }

    /// <summary>
    /// Rolling positional jitter: RMS distance of the last N positions from their mean, in meters.
    /// Hold an object still and read Jitter to measure proxy stability (device test D03).
    /// </summary>
    public sealed class JitterMeter
    {
        readonly Vector3[] _samples;
        int _next;
        int _count;

        public JitterMeter(int window = 30)
        {
            if (window < 2) throw new ArgumentOutOfRangeException(nameof(window));
            _samples = new Vector3[window];
        }

        public int Count => _count;

        public void Push(Vector3 position)
        {
            _samples[_next] = position;
            _next = (_next + 1) % _samples.Length;
            if (_count < _samples.Length) _count++;
        }

        public void Clear()
        {
            _count = 0;
            _next = 0;
        }

        public float Jitter
        {
            get
            {
                if (_count < 2) return 0f;
                var mean = Vector3.zero;
                for (var i = 0; i < _count; i++) mean += _samples[i];
                mean /= _count;
                double sum = 0;
                for (var i = 0; i < _count; i++) sum += (_samples[i] - mean).sqrMagnitude;
                return (float)Math.Sqrt(sum / _count);
            }
        }
    }
}
