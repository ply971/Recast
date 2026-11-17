using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// Answers whether a real object stands between two points, so real objects give cover. The scene uses the real
    /// objects' proxy colliders (<see cref="PhysicsCoverQuery"/>); tests use a fake.
    /// </summary>
    public interface ICoverQuery
    {
        /// <summary>True when something real blocks the straight line; the point is where it is hit.</summary>
        bool IsBlocked(Vector3 from, Vector3 to, out Vector3 point);
    }
}
