using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Core
{
    /// <summary>
    /// Chooses which detected horizontal plane is the desk. The largest plane is often the floor once the phone has
    /// seen it, which put the desk collider and every object on the floor (found in the SimLab room, S3-T08). The desk
    /// is the largest table-sized plane clearly above the lowest one, so neither the floor nor a laptop's keyboard deck
    /// on the desk wins. When no such plane exists, the largest plane is used, as before.
    /// </summary>
    public static class DeskPlaneRule
    {
        /// <summary>Smallest area that can be a desk top, in square meters. A book's top is smaller.</summary>
        public const float MinDeskArea = 0.12f;

        /// <summary>A desk stands at least this far above the floor, in meters.</summary>
        public const float MinHeightAboveFloor = 0.3f;

        /// <summary>A desk is at least this far below the phone, in meters.</summary>
        public const float MinDropBelowCamera = 0.15f;

        /// <summary>Smallest area that can be the ground in Ground mode, in square meters.</summary>
        public const float MinGroundArea = 0.25f;

        /// <summary>Planes this close above the lowest one are the same ground (a lawn is not flat), in meters.</summary>
        public const float GroundBand = 0.15f;

        /// <summary>
        /// Index of the desk among planes given as (height of the centre, area), or -1 for an empty list.
        /// </summary>
        public static int Choose(IReadOnlyList<Vector2> planes, float cameraHeight)
        {
            var floor = float.MaxValue;
            for (var i = 0; i < planes.Count; i++)
                if (planes[i].y >= MinDeskArea && planes[i].x < floor) floor = planes[i].x;

            var best = -1;
            for (var i = 0; i < planes.Count; i++)
            {
                var p = planes[i];
                var desk = p.y >= MinDeskArea && p.x >= floor + MinHeightAboveFloor && p.x <= cameraHeight - MinDropBelowCamera;
                if (desk && (best < 0 || p.y > planes[best].y)) best = i;
            }

            if (best >= 0) return best;
            return Largest(planes);
        }

        /// <summary>
        /// Ground mode (S7-T06): the floor or lawn, not a table or a bench. The largest plane near the lowest one that is
        /// big enough to be ground; when none is, the largest plane, as for the desk. Planes are (height, area) in meters.
        /// </summary>
        public static int ChooseGround(IReadOnlyList<Vector2> planes)
        {
            var ground = float.MaxValue;
            for (var i = 0; i < planes.Count; i++)
                if (planes[i].y >= MinGroundArea && planes[i].x < ground) ground = planes[i].x;

            var best = -1;
            for (var i = 0; i < planes.Count; i++)
            {
                var p = planes[i];
                if (p.x > ground + GroundBand) continue;
                if (best < 0 || p.y > planes[best].y) best = i;
            }

            return best >= 0 ? best : Largest(planes);
        }

        static int Largest(IReadOnlyList<Vector2> planes)
        {
            var best = -1;
            for (var i = 0; i < planes.Count; i++)
                if (best < 0 || planes[i].y > planes[best].y) best = i;
            return best;
        }
    }
}
