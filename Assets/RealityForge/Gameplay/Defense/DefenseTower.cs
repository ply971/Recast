using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// One pooled tower slot (S7-T03). A tower stands on the desk or on top of a real object; one on a real object is
    /// bound to it (<see cref="BoundObjectId"/>) and the scene moves it along when the object moves.
    /// </summary>
    public sealed class DefenseTower
    {
        internal DefenseTower(int slot)
        {
            Slot = slot;
        }

        public int Slot { get; }
        public int Generation { get; internal set; }
        public bool Active { get; internal set; }

        /// <summary>Index into <see cref="DefenseConfig.Towers"/>.</summary>
        public int KindIndex { get; internal set; }

        public TowerKind Kind { get; internal set; }

        /// <summary>The base of the tower: on the desk, or on the top face of the real object it stands on.</summary>
        public Vector3 Position { get; internal set; }

        /// <summary>The stable id of the real object it stands on, or -1 for the desk.</summary>
        public int BoundObjectId { get; internal set; } = -1;

        /// <summary>Seconds until it may fire again.</summary>
        public float Cooldown { get; internal set; }

        public int Shots { get; internal set; }

        public bool IsBound => BoundObjectId >= 0;

        /// <summary>Where its shots start: a little above the base.</summary>
        public Vector3 Muzzle => Position + Vector3.up * DefenseGame.MuzzleHeight;
    }
}
