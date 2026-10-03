using RealityForge.Core;

namespace RealityForge.Perception
{
    /// <summary>
    /// Optional companion of ITrackPredictor: how much of a track's object the camera can see now, judged from its 3D
    /// position. A 2D box cannot tell that an object went behind the camera, so without this a look-away looked like a
    /// visible object the detector kept missing (S3-T09, SimLab S4).
    /// </summary>
    public interface ITrackVisibility
    {
        /// <summary>
        /// Share of the object inside the camera view, 0 when it is behind the camera or outside the picture. False when
        /// the object has no 3D position yet; the caller then judges from the 2D box.
        /// </summary>
        bool TryGetVisibleFraction(TrackedObject2D track, double timestamp, out float fraction);
    }
}
