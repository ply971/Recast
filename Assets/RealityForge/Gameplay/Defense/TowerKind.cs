using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// One kind of tower the player buys with coins from kills (S7-T03). Kinds differ only by these numbers; they share
    /// one targeting rule in <see cref="DefenseGame"/>: shoot the enemy nearest the Core that is inside the range.
    /// Built by DefenseAssetGenerator, never edited by hand.
    /// </summary>
    [Serializable]
    public sealed class TowerKind
    {
        [SerializeField] string _id = "tower";
        [SerializeField] string _displayName = "Tower";
        [SerializeField] int _cost = 30;

        /// <summary>Reach along the desk, in meters, from the tower to the enemy's edge.</summary>
        [SerializeField] float _range = 0.2f;

        [SerializeField] float _fireInterval = 1f;
        [SerializeField] float _damage = 15f;
        [SerializeField] float _splashDamage;
        [SerializeField] float _splashRadius;
        [SerializeField] float _projectileSpeed = 1.2f;

        /// <summary>Shots arc over real objects instead of stopping at them.</summary>
        [SerializeField] bool _ignoresCover;

        [SerializeField] Color _color = Color.white;
        [SerializeField] GameObject _prefab;

        public TowerKind()
        {
        }

        public TowerKind(string id, string displayName, int cost, float range, float fireInterval, float damage, float splashDamage, float splashRadius,
            float projectileSpeed, bool ignoresCover, Color color, GameObject prefab = null)
        {
            _id = id;
            _displayName = displayName;
            _cost = cost;
            _range = range;
            _fireInterval = fireInterval;
            _damage = damage;
            _splashDamage = splashDamage;
            _splashRadius = splashRadius;
            _projectileSpeed = projectileSpeed;
            _ignoresCover = ignoresCover;
            _color = color;
            _prefab = prefab;
        }

        public string Id => _id;
        public string DisplayName => _displayName;
        public int Cost => _cost;
        public float Range => _range;
        public float FireInterval => _fireInterval;
        public float Damage => _damage;
        public float SplashDamage => _splashDamage;
        public float SplashRadius => _splashRadius;
        public float ProjectileSpeed => _projectileSpeed;
        public bool IgnoresCover => _ignoresCover;
        public Color Color => _color;

        /// <summary>What the tower looks like. Optional: the game runs without visuals in tests.</summary>
        public GameObject Prefab => _prefab;

        /// <summary>Adds a sentence to the list for every number that would break a session.</summary>
        public void Validate(List<string> errors)
        {
            var name = string.IsNullOrEmpty(_id) ? "(no id)" : _id;
            if (string.IsNullOrEmpty(_id)) errors.Add("A tower has no id.");
            if (string.IsNullOrEmpty(_displayName)) errors.Add($"Tower {name} has no display name.");
            if (_cost <= 0) errors.Add($"Tower {name} needs a positive cost.");
            if (!(_range > 0f) || _range > 1f) errors.Add($"Tower {name} needs a range between 0 and 1 m.");
            if (!(_fireInterval > 0f)) errors.Add($"Tower {name} needs a positive fire interval.");
            if (!(_damage > 0f) && !(_splashDamage > 0f && _splashRadius > 0f)) errors.Add($"Tower {name} does no damage.");
            if (!(_projectileSpeed > 0f)) errors.Add($"Tower {name} needs a positive projectile speed.");
        }
    }
}
