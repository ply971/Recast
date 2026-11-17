using RealityForge.PhysicsProxies;
using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>Cover from the real objects' proxy colliders (the RealProxy layer). One raycast, no allocation.</summary>
    public sealed class PhysicsCoverQuery : ICoverQuery
    {
        public bool IsBlocked(Vector3 from, Vector3 to, out Vector3 point)
        {
            point = to;
            var delta = to - from;
            var length = delta.magnitude;
            if (length < 1e-5f) return false;
            if (!Physics.Raycast(from, delta / length, out var hit, length, PhysicsLayers.RealProxyMask, QueryTriggerInteraction.Ignore)) return false;
            point = hit.point;
            return true;
        }
    }
}
