namespace RealityForge.Core
{
    /// <summary>
    /// Chooses which detected horizontal plane is the desk. The largest plane is often the floor once the phone has
    /// seen it, which put the desk collider and every object on the floor (found in the SimLab room, S3-T08). The desk
    /// is the highest plane below the phone that is big enough to be a table; small planes such as a book's top do not
    /// count. When no plane qualifies, the largest plane is used, as before.
    /// </summary>
    public static class DeskPlaneRule
    {
        /// <summary>Smallest area that can be a desk top, in square meters. A book or a laptop deck is smaller.</summary>
        public const float MinDeskArea = 0.12f;

        /// <summary>A desk is at least this far below the phone, in meters.</summary>
        public const float MinDropBelowCamera = 0.15f;

        /// <summary>Planes closer in height than this are the same level; the larger one wins.</summary>
        public const float SameLevel = 0.05f;

        /// <summary>
        /// True when the candidate plane (height of its centre, area) is a better desk than the current best. Pass
        /// <c>hasBest = false</c> for the first plane.
        /// </summary>
        public static bool IsBetter(float height, float area, bool hasBest, float bestHeight, float bestArea, float cameraHeight)
        {
            if (!hasBest) return true;
            var qualifies = Qualifies(height, area, cameraHeight);
            var bestQualifies = Qualifies(bestHeight, bestArea, cameraHeight);
            if (qualifies != bestQualifies) return qualifies;
            if (!qualifies) return area > bestArea;
            if (height > bestHeight + SameLevel) return true;
            if (height < bestHeight - SameLevel) return false;
            return area > bestArea;
        }

        static bool Qualifies(float height, float area, float cameraHeight) =>
            area >= MinDeskArea && height <= cameraHeight - MinDropBelowCamera;
    }
}
