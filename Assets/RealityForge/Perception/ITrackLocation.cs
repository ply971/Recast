using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Perception
{
    /// <summary>The world position of a track's object from its last measurement, when it has one (S3-T10).</summary>
    public interface ITrackLocation
    {
        bool TryGetPosition(TrackedObject2D track, out Vector3 position);
    }
}
