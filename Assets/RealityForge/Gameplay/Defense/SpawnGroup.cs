using System;
using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// A run of identical enemies inside a wave: <see cref="Count"/> of them, the first at <see cref="StartTime"/>
    /// seconds after the wave began and then one every <see cref="Interval"/> seconds.
    /// </summary>
    [Serializable]
    public sealed class SpawnGroup
    {
        /// <summary>Which portal the group uses. With one portal every choice means that portal.</summary>
        public enum PortalPick
        {
            /// <summary>Takes turns between the portals, shared across the whole wave.</summary>
            Alternate,
            First,
            Second,
        }

        [SerializeField] EnemyArchetype _enemy;
        [SerializeField] int _count = 1;
        [SerializeField] float _startTime;
        [SerializeField] float _interval = 1f;
        [SerializeField] PortalPick _portal;

        public SpawnGroup()
        {
        }

        public SpawnGroup(EnemyArchetype enemy, int count, float startTime, float interval, PortalPick portal = PortalPick.Alternate)
        {
            _enemy = enemy;
            _count = count;
            _startTime = startTime;
            _interval = interval;
            _portal = portal;
        }

        public EnemyArchetype Enemy => _enemy;
        public int Count => _count;
        public float StartTime => _startTime;
        public float Interval => _interval;
        public PortalPick Portal => _portal;

        /// <summary>Wave time of the last spawn of this group.</summary>
        public float LastSpawnTime => _startTime + Mathf.Max(0, _count - 1) * _interval;

        /// <summary>Wave time of the spawn with this index (0 is the first).</summary>
        public float SpawnTime(int index) => _startTime + index * _interval;
    }
}
