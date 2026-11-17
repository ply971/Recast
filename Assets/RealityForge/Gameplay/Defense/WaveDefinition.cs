using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>One wave: the groups of enemies it sends, each on its own timetable.</summary>
    [Serializable]
    public sealed class WaveDefinition
    {
        [SerializeField] string _name = string.Empty;
        [SerializeField] List<SpawnGroup> _groups = new List<SpawnGroup>();

        public WaveDefinition()
        {
        }

        public WaveDefinition(string name, params SpawnGroup[] groups)
        {
            _name = name ?? string.Empty;
            _groups.AddRange(groups);
        }

        public string Name => _name;
        public IReadOnlyList<SpawnGroup> Groups => _groups;

        /// <summary>How many enemies the wave sends in total.</summary>
        public int TotalCount
        {
            get
            {
                var n = 0;
                for (var i = 0; i < _groups.Count; i++)
                    if (_groups[i] != null) n += Mathf.Max(0, _groups[i].Count);
                return n;
            }
        }

        /// <summary>Wave time of the last spawn.</summary>
        public float SpawnDuration
        {
            get
            {
                var end = 0f;
                for (var i = 0; i < _groups.Count; i++)
                    if (_groups[i] != null) end = Mathf.Max(end, _groups[i].LastSpawnTime);
                return end;
            }
        }

        /// <summary>How many enemies of the kind the wave sends.</summary>
        public int CountOf(EnemyArchetype enemy)
        {
            var n = 0;
            for (var i = 0; i < _groups.Count; i++)
                if (_groups[i] != null && _groups[i].Enemy == enemy) n += Mathf.Max(0, _groups[i].Count);
            return n;
        }
    }
}
