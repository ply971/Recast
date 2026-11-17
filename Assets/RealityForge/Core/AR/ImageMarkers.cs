using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Core
{
    /// <summary>One printed marker card as the AR platform currently sees it (S7-T01).</summary>
    public struct MarkerSighting
    {
        /// <summary>The card's name in the reference image library, for example "Card A".</summary>
        public string Name;

        /// <summary>Centre of the card in world space.</summary>
        public Vector3 Position;

        /// <summary>The card's pose. Its local Y axis is the card's normal, X and Z lie in the card.</summary>
        public Quaternion Rotation;

        /// <summary>Physical width and height of the card in meters.</summary>
        public Vector2 Size;

        /// <summary>True while the platform tracks the card in the camera image. False means the pose is a last guess.</summary>
        public bool IsTracking;
    }

    /// <summary>
    /// Printed marker cards found by AR image tracking (ARCore Augmented Images, ARKit image tracking). Platform code
    /// implements it in <c>AR/</c>. No ML is involved.
    /// </summary>
    public interface IImageMarkerProvider
    {
        /// <summary>Copies every card the session knows about into the list, after clearing it. Allocates nothing.</summary>
        void GetMarkers(List<MarkerSighting> results);
    }
}
