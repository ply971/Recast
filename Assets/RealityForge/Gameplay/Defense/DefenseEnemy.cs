using System.Collections.Generic;
using RealityForge.Navigation;
using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// One pooled enemy slot. The game reuses the same objects for the whole session; <see cref="Generation"/> grows
    /// every time a slot is reused, so views and projectiles can tell a new enemy from the one that was there before.
    /// </summary>
    public sealed class DefenseEnemy
    {
        /// <summary>Waypoints a route may have before its list grows. Smoothed desk routes have far fewer.</summary>
        public const int PathCapacity = 64;

        internal readonly List<Vector3> Path = new List<Vector3>(PathCapacity);

        internal bool NeedsPath;
        internal int PathVersion = -1;
        internal float WaitTimer;
        internal float BestCoreDistance;
        internal float NoProgressTime;
        internal int ShortRoutes;

        /// <summary>Seconds without a route since it last had one. At BreachSeconds it launches itself at the Core.</summary>
        internal float BlockedTime;

        internal DefenseEnemy(int slot)
        {
            Slot = slot;
        }

        public int Slot { get; }
        public int Generation { get; internal set; }
        public bool Active { get; internal set; }
        public EnemyArchetype Archetype { get; internal set; }
        public float Health { get; internal set; }
        public Vector3 Position { get; internal set; }

        /// <summary>The direction it walks, flat on the desk.</summary>
        public Vector3 Heading { get; internal set; } = Vector3.forward;

        /// <summary>The portal it came from.</summary>
        public int Portal { get; internal set; }

        public EnemyMoveState State { get; internal set; }

        /// <summary>The navigation field's answer the last time this enemy planned.</summary>
        public PathResult LastPathResult { get; internal set; } = PathResult.NoSurface;

        /// <summary>The current route, from where it planned to the Core. Empty while waiting.</summary>
        public IReadOnlyList<Vector3> Route => Path;

        /// <summary>Index of the route point it walks toward.</summary>
        public int Waypoint { get; internal set; }

        /// <summary>Seconds on the field.</summary>
        public float Age { get; internal set; }

        /// <summary>How often this enemy was caught making no progress.</summary>
        public int StuckIncidents { get; internal set; }

        public float Radius => Archetype != null ? Archetype.Radius : 0.02f;

        public float MaxHealth => Archetype != null ? Archetype.MaxHealth : 1f;

        public float HealthFraction => MaxHealth > 0f ? Mathf.Clamp01(Health / MaxHealth) : 0f;

        /// <summary>The middle of its body, where shots aim.</summary>
        public Vector3 Center => Position + Vector3.up * Radius;
    }
}
