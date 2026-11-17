using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>The damage rules of Reality Defense, as plain functions so they are tested on their own.</summary>
    public static class DamageMath
    {
        /// <summary>Health after a hit. Health never goes below zero, and zero, negative or NaN damage changes nothing.</summary>
        public static float Apply(float health, float damage)
        {
            if (!(damage > 0f)) return health;
            return Mathf.Max(0f, health - damage);
        }

        public static bool IsDead(float health) => !(health > 0f);

        /// <summary>
        /// Area damage at a distance from the impact: full at the centre, half at the edge of the radius, nothing
        /// beyond it.
        /// </summary>
        public static float Splash(float damage, float distance, float radius)
        {
            if (!(damage > 0f) || !(radius > 0f) || !(distance <= radius)) return 0f;
            return damage * (1f - 0.5f * Mathf.Max(0f, distance) / radius);
        }

        /// <summary>How many hits of the damage it takes to bring the health to zero.</summary>
        public static int HitsToKill(float health, float damage)
        {
            if (!(health > 0f)) return 0;
            if (!(damage > 0f)) return int.MaxValue;
            return Mathf.CeilToInt(health / damage - 1e-4f);
        }
    }
}
