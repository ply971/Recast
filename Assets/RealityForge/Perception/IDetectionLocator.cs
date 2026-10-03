using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Perception
{
    /// <summary>
    /// Places a single detection in the world with the camera pose of its frame, the way fusion places a track (S3-T10).
    /// Lets association compare where things are on the desk, not only how their boxes overlap.
    /// </summary>
    public interface IDetectionLocator
    {
        bool TryLocate(in ObjectObservation2D detection, double timestamp, out Vector3 position);
    }
}
