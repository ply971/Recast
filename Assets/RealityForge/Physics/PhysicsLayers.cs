using UnityEngine;

namespace RealityForge.PhysicsProxies
{
    /// <summary>
    /// Collision layers for the real world. Proxies of real objects sit on RealProxy. Virtual balls, characters and
    /// projectiles sit on Virtual. Virtual things hit proxies, and proxies never collide with each other.
    /// ProjectSetup gives the layers these names.
    /// </summary>
    public static class PhysicsLayers
    {
        public const int RealProxy = 8;
        public const int Virtual = 9;

        public const string RealProxyName = "RealProxy";
        public const string VirtualName = "Virtual";

        public static int RealProxyMask => 1 << RealProxy;
        public static int VirtualMask => 1 << Virtual;

        /// <summary>Makes proxies ignore each other. Safe to call more than once.</summary>
        public static void ApplyCollisionRules()
        {
            Physics.IgnoreLayerCollision(RealProxy, RealProxy, true);
        }
    }
}
