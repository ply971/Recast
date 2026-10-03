using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Perception
{
    /// <summary>
    /// IDetectionLocator on top of DepthFusion: a detection is placed exactly as a track with that box would be, with
    /// depth when available and otherwise on the surface its box bottom reaches. Reuses one scratch track, so it
    /// allocates nothing.
    /// </summary>
    public sealed class DetectionLocator : IDetectionLocator
    {
        readonly DepthFusion _fusion;
        readonly IPlaneProvider _planes;
        readonly TrackedObject2D _scratch = new TrackedObject2D { State = TrackState.Tracked };

        public DetectionLocator(DepthFusion fusion, IPlaneProvider planes)
        {
            _fusion = fusion;
            _planes = planes;
        }

        public bool TryLocate(in ObjectObservation2D detection, double timestamp, out Vector3 position)
        {
            position = default;
            if (_fusion == null || DepthFusion.IsCutOff(detection.Box)) return false;
            Plane? support = null;
            if (_planes != null && _planes.TryGetSupportPlane(out var plane)) support = plane;

            _scratch.TrackId = -1;
            _scratch.ClassId = detection.ClassId;
            _scratch.Label = detection.Label;
            _scratch.Box = detection.Box;
            _scratch.Confidence = detection.Confidence;
            if (!_fusion.TryFuse(_scratch, timestamp, support, out var placed)) return false;
            position = placed.Position;
            return true;
        }
    }
}
