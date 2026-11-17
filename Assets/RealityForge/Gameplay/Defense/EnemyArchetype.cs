using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// One kind of enemy (S5-T01). Kinds differ only by these numbers; they share one movement and attack rule in
    /// <see cref="DefenseGame"/>. Built by DefenseAssetGenerator, never edited by hand.
    /// </summary>
    [CreateAssetMenu(menuName = "RealityForge/Defense Enemy", fileName = "Enemy")]
    public sealed class EnemyArchetype : ScriptableObject
    {
        [SerializeField] string _id = "enemy";
        [SerializeField] string _displayName = "Enemy";
        [SerializeField] float _maxHealth = 50f;

        /// <summary>Walking speed in meters per second. A desk is about one meter wide.</summary>
        [SerializeField] float _speed = 0.06f;

        /// <summary>Health the Core loses when this enemy reaches it.</summary>
        [SerializeField] float _coreDamage = 10f;

        /// <summary>Body radius in meters, for hits and for reaching the Core.</summary>
        [SerializeField] float _radius = 0.02f;

        [SerializeField] int _scoreValue = 10;

        /// <summary>Coins the player gets for killing it (S7-T03).</summary>
        [SerializeField] int _bounty = 5;

        [SerializeField] GameObject _prefab;

        public string Id => _id;
        public string DisplayName => _displayName;
        public float MaxHealth => _maxHealth;
        public float Speed => _speed;
        public float CoreDamage => _coreDamage;
        public float Radius => _radius;
        public int ScoreValue => _scoreValue;
        public int Bounty => _bounty;

        /// <summary>What the enemy looks like. Optional: the game runs without visuals in tests.</summary>
        public GameObject Prefab => _prefab;

        /// <summary>Sets every number at once. Used by the generator and by tests.</summary>
        public void Setup(string id, string displayName, float maxHealth, float speed, float coreDamage, float radius, int scoreValue, GameObject prefab = null)
        {
            _id = id;
            _displayName = displayName;
            _maxHealth = maxHealth;
            _speed = speed;
            _coreDamage = coreDamage;
            _radius = radius;
            _scoreValue = scoreValue;
            _prefab = prefab;
        }

        public void SetBounty(int coins) => _bounty = coins;

        /// <summary>Adds a sentence to the list for every number that would break a session.</summary>
        public void Validate(List<string> errors)
        {
            var name = string.IsNullOrEmpty(_id) ? "(no id)" : _id;
            if (string.IsNullOrEmpty(_id)) errors.Add("An enemy has no id.");
            if (string.IsNullOrEmpty(_displayName)) errors.Add($"Enemy {name} has no display name.");
            if (!(_maxHealth > 0f)) errors.Add($"Enemy {name} needs positive health.");
            if (!(_speed > 0f) || _speed > 1f) errors.Add($"Enemy {name} needs a speed between 0 and 1 m/s.");
            if (!(_coreDamage > 0f)) errors.Add($"Enemy {name} needs positive Core damage.");
            if (!(_radius > 0f) || _radius > 0.1f) errors.Add($"Enemy {name} needs a radius between 0 and 0.1 m.");
            if (_scoreValue < 0) errors.Add($"Enemy {name} has a negative score value.");
            if (_bounty < 0) errors.Add($"Enemy {name} has a negative bounty.");
        }
    }
}
