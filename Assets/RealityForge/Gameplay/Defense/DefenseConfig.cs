using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// Everything a Reality Defense session is made of (S5-T01, PROJECT_SPEC.md section 2.9): the enemy kinds, the
    /// five waves, the Core, the player's zap and the limits that keep a session inside the phone's budget. Built by
    /// DefenseAssetGenerator (RealityForge > Setup > Build Defense Content), never edited by hand.
    /// </summary>
    [CreateAssetMenu(menuName = "RealityForge/Defense Config", fileName = "DefenseConfig")]
    public sealed class DefenseConfig : ScriptableObject
    {
        /// <summary>PROJECT_SPEC.md section 3: 5 waves, 3 enemy kinds.</summary>
        public const int RequiredWaves = 5;

        public const int RequiredArchetypes = 3;

        [SerializeField] List<EnemyArchetype> _archetypes = new List<EnemyArchetype>();
        [SerializeField] List<WaveDefinition> _waves = new List<WaveDefinition>();

        [Header("Core")]
        [SerializeField] float _coreMaxHealth = 100f;

        /// <summary>An enemy whose edge comes this close to the Core's centre reaches it.</summary>
        [SerializeField] float _coreReach = 0.06f;

        [Header("Layout")]
        [SerializeField] float _minPortalDistance = 0.25f;
        [SerializeField] float _minPortalSpacing = 0.1f;

        [Header("Flow")]
        [SerializeField] float _intermissionSeconds = 8f;

        [Header("Player zap")]
        [SerializeField] float _zapDamage = 35f;
        [SerializeField] float _zapSplashDamage = 15f;
        [SerializeField] float _zapSplashRadius = 0.06f;
        [SerializeField] float _zapCooldown = 0.25f;
        [SerializeField] float _boltSpeed = 1.6f;

        /// <summary>Zap bolts leave from this high above the Core, so they come down onto their target.</summary>
        [SerializeField] float _boltLaunchHeight = 0.12f;

        [Header("Scoring")]
        [SerializeField] int _waveClearBonus = 50;
        [SerializeField] int _coreHealthBonus = 5;

        [Header("Limits")]
        [SerializeField] int _maxEnemies = 32;
        [SerializeField] int _maxProjectiles = 48;
        [SerializeField] int _maxRepathsPerTick = 4;

        [Header("Navigation")]
        [SerializeField] float _waitRetrySeconds = 1f;

        /// <summary>A walking enemy that got no closer to the Core for this long counts as stuck and re-plans.</summary>
        [SerializeField] float _stuckSeconds = 12f;

        public IReadOnlyList<EnemyArchetype> Archetypes => _archetypes;
        public IReadOnlyList<WaveDefinition> Waves => _waves;

        public float CoreMaxHealth => _coreMaxHealth;
        public float CoreReach => _coreReach;
        public float MinPortalDistance => _minPortalDistance;
        public float MinPortalSpacing => _minPortalSpacing;
        public float IntermissionSeconds => _intermissionSeconds;
        public float ZapDamage => _zapDamage;
        public float ZapSplashDamage => _zapSplashDamage;
        public float ZapSplashRadius => _zapSplashRadius;
        public float ZapCooldown => _zapCooldown;
        public float BoltSpeed => _boltSpeed;
        public float BoltLaunchHeight => _boltLaunchHeight;
        public int WaveClearBonus => _waveClearBonus;
        public int CoreHealthBonus => _coreHealthBonus;
        public int MaxEnemies => _maxEnemies;
        public int MaxProjectiles => _maxProjectiles;
        public int MaxRepathsPerTick => _maxRepathsPerTick;
        public float WaitRetrySeconds => _waitRetrySeconds;
        public float StuckSeconds => _stuckSeconds;

        /// <summary>Replaces the enemy kinds and the waves. Used by the generator and by tests.</summary>
        public void SetContent(IEnumerable<EnemyArchetype> archetypes, IEnumerable<WaveDefinition> waves)
        {
            _archetypes.Clear();
            _archetypes.AddRange(archetypes);
            _waves.Clear();
            _waves.AddRange(waves);
        }

        /// <summary>Sets the Core and the flow. Used by the generator and by tests.</summary>
        public void SetCore(float maxHealth, float reach, float intermissionSeconds)
        {
            _coreMaxHealth = maxHealth;
            _coreReach = reach;
            _intermissionSeconds = intermissionSeconds;
        }

        public void SetLayout(float minPortalDistance, float minPortalSpacing)
        {
            _minPortalDistance = minPortalDistance;
            _minPortalSpacing = minPortalSpacing;
        }

        public void SetZap(float damage, float splashDamage, float splashRadius, float cooldown, float boltSpeed, float launchHeight)
        {
            _zapDamage = damage;
            _zapSplashDamage = splashDamage;
            _zapSplashRadius = splashRadius;
            _zapCooldown = cooldown;
            _boltSpeed = boltSpeed;
            _boltLaunchHeight = launchHeight;
        }

        public void SetScoring(int waveClearBonus, int coreHealthBonus)
        {
            _waveClearBonus = waveClearBonus;
            _coreHealthBonus = coreHealthBonus;
        }

        public void SetLimits(int maxEnemies, int maxProjectiles, int maxRepathsPerTick)
        {
            _maxEnemies = maxEnemies;
            _maxProjectiles = maxProjectiles;
            _maxRepathsPerTick = maxRepathsPerTick;
        }

        public void SetNavigation(float waitRetrySeconds, float stuckSeconds)
        {
            _waitRetrySeconds = waitRetrySeconds;
            _stuckSeconds = stuckSeconds;
        }

        /// <summary>The most enemies of the kind any single wave sends, to size the view pools.</summary>
        public int PeakCountOf(EnemyArchetype enemy)
        {
            var peak = 0;
            for (var i = 0; i < _waves.Count; i++)
                if (_waves[i] != null) peak = Mathf.Max(peak, _waves[i].CountOf(enemy));
            return Mathf.Min(peak, _maxEnemies);
        }

        /// <summary>Checks the content rules. Returns true when there is nothing to report.</summary>
        public bool Validate(List<string> errors)
        {
            errors.Clear();
            if (_waves.Count != RequiredWaves) errors.Add($"There are {_waves.Count} waves; a session has {RequiredWaves}.");

            var kinds = new HashSet<EnemyArchetype>();
            var ids = new HashSet<string>();
            foreach (var a in _archetypes)
            {
                if (a == null)
                {
                    errors.Add("An enemy kind is empty.");
                    continue;
                }

                a.Validate(errors);
                kinds.Add(a);
                if (!string.IsNullOrEmpty(a.Id) && !ids.Add(a.Id)) errors.Add($"The enemy id {a.Id} is used twice.");
            }

            if (kinds.Count != RequiredArchetypes) errors.Add($"There are {kinds.Count} enemy kinds; the game has {RequiredArchetypes}.");

            var used = new HashSet<EnemyArchetype>();
            for (var w = 0; w < _waves.Count; w++)
            {
                var wave = _waves[w];
                var label = "Wave " + (w + 1);
                if (wave == null || wave.Groups.Count == 0)
                {
                    errors.Add(label + " sends nobody.");
                    continue;
                }

                if (wave.Groups.Count > WaveScheduler.MaxGroups) errors.Add($"{label} has more than {WaveScheduler.MaxGroups} groups.");
                foreach (var g in wave.Groups)
                {
                    if (g == null || g.Enemy == null)
                    {
                        errors.Add(label + " has a group without an enemy kind.");
                        continue;
                    }

                    if (!kinds.Contains(g.Enemy)) errors.Add($"{label} uses {g.Enemy.Id}, which is not one of the enemy kinds.");
                    if (g.Count <= 0) errors.Add($"{label} has a group of {g.Count} {g.Enemy.Id}.");
                    if (g.StartTime < 0f || !(g.Interval > 0f)) errors.Add($"{label}: {g.Enemy.Id} needs a start time of 0 or more and a positive interval.");
                    used.Add(g.Enemy);
                }

                if (wave.TotalCount > _maxEnemies) errors.Add($"{label} sends {wave.TotalCount} enemies; at most {_maxEnemies} can be alive.");
            }

            foreach (var a in kinds)
                if (!used.Contains(a)) errors.Add($"No wave sends {a.Id}.");

            if (!(_coreMaxHealth > 0f)) errors.Add("The Core needs positive health.");
            if (!(_coreReach > 0f)) errors.Add("The Core needs a positive reach.");
            if (_intermissionSeconds < 0f) errors.Add("The intermission cannot be negative.");
            if (!(_zapDamage > 0f) || !(_zapCooldown > 0f) || !(_boltSpeed > 0f)) errors.Add("The zap needs positive damage, cooldown and bolt speed.");
            if (_maxEnemies < 1 || _maxProjectiles < 1 || _maxRepathsPerTick < 1) errors.Add("The limits must be at least 1.");
            if (!(_waitRetrySeconds > 0f) || !(_stuckSeconds > 0f)) errors.Add("The navigation timers must be positive.");
            return errors.Count == 0;
        }
    }
}
