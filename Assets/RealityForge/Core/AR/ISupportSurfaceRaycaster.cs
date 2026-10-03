using UnityEngine;

namespace RealityForge.Core
{
    /// <summary>
    /// Finds the detected surface an object stands on. Without depth, an object is placed where the ray through the
    /// bottom of its box meets a surface. The largest plane is often the floor, not the desk, so the surface must be
    /// the one that ray actually reaches first.
    /// </summary>
    public interface ISupportSurfaceRaycaster
    {
        /// <summary>
        /// Casts a world-space ray onto detected upward-facing planes, within their extent, and returns the nearest hit.
        /// </summary>
        bool TryRaycastSupport(Ray ray, out float distance, out Vector3 normal);
    }
}
