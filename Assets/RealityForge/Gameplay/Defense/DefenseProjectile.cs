using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// One pooled projectile slot. A projectile with a target follows it; when the target dies first it flies on to
    /// where the target was. A projectile that does not ignore cover stops at the first real object in its way.
    /// </summary>
    public sealed class DefenseProjectile
    {
        internal int TargetSlot = -1;
        internal int TargetGeneration;

        internal DefenseProjectile(int slot)
        {
            Slot = slot;
        }

        public int Slot { get; }
        public int Generation { get; internal set; }
        public bool Active { get; internal set; }
        public Vector3 Position { get; internal set; }

        /// <summary>Where it is heading: the target's body, or the point it was fired at.</summary>
        public Vector3 TargetPoint { get; internal set; }

        public float Speed { get; internal set; }
        public float Damage { get; internal set; }
        public float SplashDamage { get; internal set; }
        public float SplashRadius { get; internal set; }

        /// <summary>The player's zap comes down from above, so real objects never stop it.</summary>
        public bool IgnoresCover { get; internal set; }

        /// <summary>Seconds left before it gives up.</summary>
        public float Life { get; internal set; }

        public bool HasTarget => TargetSlot >= 0;
    }
}
