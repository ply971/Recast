using System;
using System.Collections.Generic;
using RealityForge.Core;
using RealityForge.Navigation;
using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// The rules of a Reality Defense session (S5-T01, PROJECT_SPEC.md section 2.9), without any scene objects, so
    /// the whole game runs in tests against the mock world and a fixed clock.
    /// <para>
    /// Flow: Setup (place the Core, then one or two portals) to Ready; Start runs wave 1; a wave is cleared when its
    /// timetable is done and no enemy is left; then a countdown (Intermission) leads to the next wave. Clearing the
    /// last wave wins. The Core's health reaching zero loses. Restart keeps the layout and resets everything else;
    /// ClearLayout goes back to Setup. Nothing here touches the app's own state, so neither needs an app reset.
    /// </para>
    /// <para>
    /// Enemies walk routes from the shared navigation field to the Core and plan again whenever the field changes
    /// (a real object moved), a few per tick. When no route exists they wait where they are and plan again when the
    /// field changes or after a short retry delay (decision 2026-11-04). An enemy that finds no route for
    /// BreachSeconds launches itself at the Core and counts as a leak (S7-T03): it still never walks through or damages
    /// a real object, but a wall of real objects buys time instead of winning the game alone.
    /// </para>
    /// <para>
    /// Towers (S7-T03) are bought with coins: the session starts with some, every kill pays the enemy's bounty and
    /// every cleared wave pays a bonus. Towers can be built from Ready until the session ends, on the desk or on top of
    /// a real object (bound to it; the scene moves it along). Each one shoots the enemy nearest the Core inside its
    /// range. Restart and a new layout remove the towers and reset the coins. Enemies, projectiles and towers live in
    /// fixed pools; a tick allocates nothing.
    /// </para>
    /// </summary>
    public sealed class DefenseGame
    {
        public const int MaxPortals = 2;

        /// <summary>Tower shots leave from this high above the tower's base.</summary>
        public const float MuzzleHeight = 0.04f;

        /// <summary>Longest time step a tick simulates. A longer frame (a hitch, a resume) is cut to this.</summary>
        public const float MaxStep = 0.1f;

        /// <summary>A projectile older than this gives up.</summary>
        const float ProjectileLife = 4f;

        /// <summary>Getting this much closer to the Core counts as progress for the stuck watchdog.</summary>
        const float ProgressEpsilon = 0.01f;

        /// <summary>A route that ends short of the Core this many times in a row means a real object guards the Core.</summary>
        const int MaxShortRoutes = 2;

        readonly DefenseConfig _config;
        readonly WaveScheduler _scheduler = new WaveScheduler();
        readonly DefenseEnemy[] _enemies;
        readonly DefenseProjectile[] _projectiles;
        readonly DefenseTower[] _towers;
        readonly SpawnRequest[] _spawns = new SpawnRequest[8];
        readonly Vector3[] _portals = new Vector3[MaxPortals];

        int _portalCount;
        bool _hasCore;
        Vector3 _core;
        int _repathCursor;
        int _loggedWaiting;
        bool _changed;

        public DefenseGame(DefenseConfig config, INavigationField field = null, ICoverQuery cover = null)
        {
            _config = config != null ? config : throw new ArgumentNullException(nameof(config));
            Field = field;
            Cover = cover;
            _enemies = new DefenseEnemy[Mathf.Max(1, config.MaxEnemies)];
            for (var i = 0; i < _enemies.Length; i++) _enemies[i] = new DefenseEnemy(i);
            _projectiles = new DefenseProjectile[Mathf.Max(1, config.MaxProjectiles)];
            for (var i = 0; i < _projectiles.Length; i++) _projectiles[i] = new DefenseProjectile(i);
            _towers = new DefenseTower[Mathf.Max(1, config.MaxTowers)];
            for (var i = 0; i < _towers.Length; i++) _towers[i] = new DefenseTower(i);
            CoreHealth = config.CoreMaxHealth;
            Coins = config.StartingCoins;
        }

        // ---- Events (raised on the caller's thread, inside the call that caused them) ----

        public event Action<DefenseEnemy> EnemySpawned;
        public event Action<DefenseEnemy, EnemyRemoval> EnemyRemoved;
        public event Action<DefenseProjectile> ProjectileFired;
        public event Action<DefenseProjectile, ProjectileEnd> ProjectileEnded;
        public event Action<DefensePhase> PhaseChanged;

        /// <summary>The session was won or lost. The result is also in <see cref="LastResult"/>.</summary>
        public event Action<DefenseResult> SessionEnded;

        /// <summary>Something the HUD shows changed: wave, Core health, score, counts or the layout. At most once per call.</summary>
        public event Action Changed;

        // ---- State ----

        public DefenseConfig Config => _config;

        /// <summary>The shared walkable space. Null until the scene has one; enemies wait without it.</summary>
        public INavigationField Field { get; set; }

        /// <summary>Real objects as cover for projectiles that do not ignore it. Optional.</summary>
        public ICoverQuery Cover { get; set; }

        public DefensePhase Phase { get; private set; } = DefensePhase.Setup;

        /// <summary>The wave in progress or just cleared, from 1. Zero before the first wave.</summary>
        public int Wave { get; private set; }

        public int WaveCount => _config.Waves.Count;
        public float CoreHealth { get; private set; }
        public float CoreMaxHealth => _config.CoreMaxHealth;
        public int Score { get; private set; }
        public int Kills { get; private set; }
        public int Leaks { get; private set; }

        /// <summary>Times a walking enemy was caught making no progress this session. Each one re-planned.</summary>
        public int StuckCount { get; private set; }

        /// <summary>Enemies now waiting because no route reaches the Core.</summary>
        public int WaitingCount { get; private set; }

        public int ActiveEnemyCount { get; private set; }

        /// <summary>Coins to buy towers with.</summary>
        public int Coins { get; private set; }

        public int TowerCount { get; private set; }

        /// <summary>Enemies that waited too long behind real objects and launched themselves at the Core.</summary>
        public int Breaches { get; private set; }
        public int ActiveProjectileCount { get; private set; }

        /// <summary>Seconds until the next wave starts by itself.</summary>
        public float IntermissionLeft { get; private set; }

        public float ZapCooldownLeft { get; private set; }

        /// <summary>A zap can be fired now.</summary>
        public bool ZapReady => Phase == DefensePhase.Wave && _hasCore && ZapCooldownLeft <= 0f;

        /// <summary>Seconds played this session, without pauses.</summary>
        public float SessionSeconds { get; private set; }

        public bool HasCore => _hasCore;
        public Vector3 CorePosition => _core;
        public int PortalCount => _portalCount;
        public bool HasLayout => _hasCore && _portalCount > 0;

        /// <summary>The Core and the portals can be placed now: before the first wave.</summary>
        public bool CanEditLayout => Phase == DefensePhase.Setup || Phase == DefensePhase.Ready;

        /// <summary>Every enemy slot, active or not. Index is <see cref="DefenseEnemy.Slot"/>.</summary>
        public IReadOnlyList<DefenseEnemy> Enemies => _enemies;

        /// <summary>Every projectile slot, active or not.</summary>
        public IReadOnlyList<DefenseProjectile> Projectiles => _projectiles;

        /// <summary>Every tower slot, active or not.</summary>
        public IReadOnlyList<DefenseTower> Towers => _towers;

        /// <summary>Towers can be built now: from Ready until the session ends.</summary>
        public bool CanBuildTowers => _hasCore && (Phase == DefensePhase.Ready || Phase == DefensePhase.Wave || Phase == DefensePhase.Intermission);

        public WaveScheduler Scheduler => _scheduler;

        /// <summary>The result of the last session that ended.</summary>
        public DefenseResult LastResult { get; private set; }

        public Vector3 Portal(int index) => _portals[Mathf.Clamp(index, 0, MaxPortals - 1)];

        /// <summary>Where zap bolts start: above the Core.</summary>
        public Vector3 LaunchPoint => _core + Vector3.up * _config.BoltLaunchHeight;

        // ---- Layout ----

        /// <summary>Puts the Core on the desk. It needs open desk: not a spot a real object covers.</summary>
        public PlacementResult PlaceCore(Vector3 point)
        {
            if (!CanEditLayout) return PlacementResult.NotNow;
            if (_hasCore) return PlacementResult.AlreadyPlaced;
            var ground = CheckGround(point);
            if (ground != PlacementResult.Ok) return ground;

            _hasCore = true;
            _core = point;
            Log.Info(LogCategory.Game, $"defense core placed at {point.ToString("F2")}");
            RaiseChanged();
            return PlacementResult.Ok;
        }

        /// <summary>Puts a spawn portal on the desk, away from the Core and the other portal. The first one makes the game ready.</summary>
        public PlacementResult PlacePortal(Vector3 point)
        {
            if (!CanEditLayout) return PlacementResult.NotNow;
            if (!_hasCore) return PlacementResult.NoCore;
            if (_portalCount >= MaxPortals) return PlacementResult.Full;
            if (PlanarDistance(point, _core) < _config.MinPortalDistance) return PlacementResult.TooClose;
            for (var i = 0; i < _portalCount; i++)
                if (PlanarDistance(point, _portals[i]) < _config.MinPortalSpacing) return PlacementResult.TooClose;
            var ground = CheckGround(point);
            if (ground != PlacementResult.Ok) return ground;

            _portals[_portalCount++] = point;
            Log.Info(LogCategory.Game, $"defense portal {_portalCount} placed at {point.ToString("F2")}");
            SetPhase(DefensePhase.Ready);
            RaiseChanged();
            return PlacementResult.Ok;
        }

        /// <summary>True when a route from the portal to the Core exists right now.</summary>
        public bool HasRoute(int portal) => Field != null && _hasCore && portal >= 0 && portal < _portalCount && Field.HasPath(_portals[portal], _core);

        /// <summary>Removes the Core and the portals and resets the session. Back to Setup.</summary>
        public void ClearLayout()
        {
            ClearActors();
            ResetSession();
            ResetTowers();
            _hasCore = false;
            _portalCount = 0;
            SetPhase(DefensePhase.Setup);
            Log.Info(LogCategory.Game, "defense layout cleared");
            RaiseChanged();
        }

        PlacementResult CheckGround(Vector3 point)
        {
            if (Field == null || !Field.IsReady) return PlacementResult.NoSurface;
            return Field.IsWalkable(point) ? PlacementResult.Ok : PlacementResult.Blocked;
        }

        // ---- Session flow ----

        /// <summary>Starts wave 1 from Ready. Returns false in any other phase.</summary>
        public bool StartGame()
        {
            if (Phase != DefensePhase.Ready || !HasLayout) return false;
            ClearActors();
            ResetSession();
            Log.Info(LogCategory.Game, $"defense session started: {WaveCount} waves, {_portalCount} portals, core {CoreMaxHealth:0}");
            BeginWave(1);
            return true;
        }

        /// <summary>Skips the rest of the countdown between waves.</summary>
        public bool StartNextWave()
        {
            if (Phase != DefensePhase.Intermission) return false;
            BeginWave(Wave + 1);
            return true;
        }

        /// <summary>
        /// Starts over without touching the app: enemies and projectiles go back to their pools, health, score and
        /// counters reset. The Core and portals stay, so the next game can start at once.
        /// </summary>
        public void Restart()
        {
            ClearActors();
            ResetSession();
            ResetTowers();
            SetPhase(HasLayout ? DefensePhase.Ready : DefensePhase.Setup);
            Log.Info(LogCategory.Game, "defense session restarted");
            RaiseChanged();
        }

        void ResetSession()
        {
            CoreHealth = _config.CoreMaxHealth;
            Score = 0;
            Kills = 0;
            Leaks = 0;
            Breaches = 0;
            StuckCount = 0;
            WaitingCount = 0;
            Wave = 0;
            SessionSeconds = 0f;
            ZapCooldownLeft = 0f;
            IntermissionLeft = 0f;
            _loggedWaiting = 0;
            _repathCursor = 0;
            _scheduler.Reset();
        }

        void BeginWave(int number)
        {
            Wave = number;
            IntermissionLeft = 0f;
            _scheduler.Begin(_config.Waves[number - 1], _portalCount);
            Log.Info(LogCategory.Game, $"defense wave {number}/{WaveCount} started: {_scheduler.Total} enemies");
            SetPhase(DefensePhase.Wave);
            RaiseChanged();
        }

        void CompleteWave()
        {
            Score += DefenseScoring.WaveClear(Wave, _config.WaveClearBonus);
            Coins += Mathf.Max(0, _config.WaveClearCoins);
            ClearProjectiles();
            Log.Info(LogCategory.Game, $"defense wave {Wave} cleared: core {CoreHealth:0}/{CoreMaxHealth:0}, score {Score}, kills {Kills}, leaks {Leaks}, stuck {StuckCount}");
            if (Wave >= WaveCount)
            {
                Score += DefenseScoring.Victory(CoreHealth, _config.CoreHealthBonus);
                End(true);
                return;
            }

            IntermissionLeft = _config.IntermissionSeconds;
            SetPhase(DefensePhase.Intermission);
        }

        void End(bool won)
        {
            ClearActors();
            LastResult = new DefenseResult
            {
                Won = won,
                WaveReached = Mathf.Max(1, Wave),
                WaveCount = WaveCount,
                CoreHealth = CoreHealth,
                CoreMaxHealth = CoreMaxHealth,
                Score = Score,
                Kills = Kills,
                Leaks = Leaks,
                StuckCount = StuckCount,
                Seconds = SessionSeconds,
            };
            Log.Info(LogCategory.Game, $"defense session {(won ? "won" : "lost")} in wave {LastResult.WaveReached}: score {Score}, core {CoreHealth:0}, kills {Kills}, leaks {Leaks}, stuck {StuckCount}, {SessionSeconds:0} s");
            SetPhase(won ? DefensePhase.Won : DefensePhase.Lost);
            SessionEnded?.Invoke(LastResult);
            RaiseChanged();
        }

        // ---- Towers ----

        /// <summary>True when the kind exists and the coins cover it.</summary>
        public bool CanAfford(int kindIndex)
        {
            var kinds = _config.Towers;
            return kindIndex >= 0 && kindIndex < kinds.Count && kinds[kindIndex] != null && Coins >= kinds[kindIndex].Cost;
        }

        /// <summary>
        /// Buys a tower of the kind and puts its base at the point. A tower on the desk needs open desk; a tower on a
        /// real object passes that object's stable id and stands on its top face, so the walkable check is skipped.
        /// Towers keep <see cref="DefenseConfig.TowerSpacing"/> from each other, the Core and the portals.
        /// </summary>
        public PlacementResult PlaceTower(int kindIndex, Vector3 point, int boundObjectId = -1)
        {
            if (!CanBuildTowers) return PlacementResult.NotNow;
            var kinds = _config.Towers;
            if (kindIndex < 0 || kindIndex >= kinds.Count || kinds[kindIndex] == null) return PlacementResult.NotNow;
            var kind = kinds[kindIndex];
            if (Coins < kind.Cost) return PlacementResult.NoCoins;

            DefenseTower slot = null;
            for (var i = 0; i < _towers.Length; i++)
            {
                if (_towers[i].Active) continue;
                slot = _towers[i];
                break;
            }

            if (slot == null) return PlacementResult.Full;

            var spacing = _config.TowerSpacing;
            if (PlanarDistance(point, _core) < spacing) return PlacementResult.TooClose;
            for (var i = 0; i < _portalCount; i++)
                if (PlanarDistance(point, _portals[i]) < spacing) return PlacementResult.TooClose;
            for (var i = 0; i < _towers.Length; i++)
                if (_towers[i].Active && PlanarDistance(point, _towers[i].Position) < spacing) return PlacementResult.TooClose;

            if (boundObjectId < 0)
            {
                var ground = CheckGround(point);
                if (ground != PlacementResult.Ok) return ground;
            }

            Coins -= kind.Cost;
            slot.Generation++;
            slot.Active = true;
            slot.KindIndex = kindIndex;
            slot.Kind = kind;
            slot.Position = point;
            slot.BoundObjectId = boundObjectId;
            slot.Cooldown = 0f;
            slot.Shots = 0;
            TowerCount++;
            var on = boundObjectId >= 0 ? " on object " + boundObjectId : string.Empty;
            Log.Info(LogCategory.Game, $"defense {kind.Id} tower bought for {kind.Cost} at {point.ToString("F2")}{on}; coins {Coins}");
            RaiseChanged();
            return PlacementResult.Ok;
        }

        /// <summary>Moves a tower, for one that rides on a real object. Ignores free slots.</summary>
        public void MoveTower(int slot, Vector3 point)
        {
            if (slot < 0 || slot >= _towers.Length || !_towers[slot].Active) return;
            _towers[slot].Position = point;
        }

        void ResetTowers()
        {
            for (var i = 0; i < _towers.Length; i++)
            {
                _towers[i].Active = false;
                _towers[i].BoundObjectId = -1;
            }

            TowerCount = 0;
            Coins = _config.StartingCoins;
        }

        /// <summary>Every ready tower shoots the enemy nearest the Core inside its range.</summary>
        void FireTowers(float dt)
        {
            for (var t = 0; t < _towers.Length; t++)
            {
                var tower = _towers[t];
                if (!tower.Active) continue;
                if (tower.Cooldown > 0f)
                {
                    tower.Cooldown -= dt;
                    if (tower.Cooldown > 0f) continue;
                }

                var kind = tower.Kind;
                var target = -1;
                var best = float.MaxValue;
                for (var i = 0; i < _enemies.Length; i++)
                {
                    var e = _enemies[i];
                    if (!e.Active || PlanarDistance(e.Position, tower.Position) > kind.Range + e.Radius) continue;
                    var toCore = PlanarDistance(e.Position, _core);
                    if (toCore >= best) continue;
                    best = toCore;
                    target = i;
                }

                if (target < 0)
                {
                    tower.Cooldown = 0f;
                    continue;
                }

                // A tower on a real object shoots down from its top, so that object never stops its own tower's shots.
                var enemy = _enemies[target];
                var p = Fire(tower.Muzzle, enemy.Center, kind.ProjectileSpeed, kind.Damage, kind.SplashDamage, kind.SplashRadius, kind.IgnoresCover || tower.IsBound);
                if (p == null) continue;
                p.TargetSlot = target;
                p.TargetGeneration = enemy.Generation;
                tower.Cooldown += kind.FireInterval;
                tower.Shots++;
            }
        }

        // ---- Player zap ----

        /// <summary>Fires a zap bolt from above the Core at the enemy in the slot. It follows the enemy.</summary>
        public bool ZapEnemy(int slot)
        {
            if (!ZapReady || slot < 0 || slot >= _enemies.Length || !_enemies[slot].Active) return false;
            var target = _enemies[slot];
            var p = Fire(LaunchPoint, target.Center, _config.BoltSpeed, _config.ZapDamage, _config.ZapSplashDamage, _config.ZapSplashRadius, true);
            if (p == null) return false;
            p.TargetSlot = slot;
            p.TargetGeneration = target.Generation;
            ZapCooldownLeft = _config.ZapCooldown;
            return true;
        }

        /// <summary>Fires a zap bolt at a point on the desk. It only does area damage where it lands.</summary>
        public bool ZapPoint(Vector3 point)
        {
            if (!ZapReady) return false;
            if (Fire(LaunchPoint, point, _config.BoltSpeed, 0f, _config.ZapSplashDamage + _config.ZapDamage * 0.5f, _config.ZapSplashRadius, true) == null) return false;
            ZapCooldownLeft = _config.ZapCooldown;
            return true;
        }

        DefenseProjectile Fire(Vector3 from, Vector3 to, float speed, float damage, float splashDamage, float splashRadius, bool ignoresCover)
        {
            DefenseProjectile p = null;
            for (var i = 0; i < _projectiles.Length; i++)
            {
                if (_projectiles[i].Active) continue;
                p = _projectiles[i];
                break;
            }

            if (p == null) return null;
            p.Generation++;
            p.Active = true;
            p.Position = from;
            p.TargetPoint = to;
            p.Speed = speed;
            p.Damage = damage;
            p.SplashDamage = splashDamage;
            p.SplashRadius = splashRadius;
            p.IgnoresCover = ignoresCover;
            p.Life = ProjectileLife;
            p.TargetSlot = -1;
            p.TargetGeneration = 0;
            ActiveProjectileCount++;
            ProjectileFired?.Invoke(p);
            return p;
        }

        // ---- Simulation ----

        /// <summary>Advances the session. Steps longer than <see cref="MaxStep"/> are cut. Allocates nothing.</summary>
        public void Tick(float dt)
        {
            if (!(dt > 0f)) return;
            if (dt > MaxStep) dt = MaxStep;

            switch (Phase)
            {
                case DefensePhase.Wave:
                    TickWave(dt);
                    break;
                case DefensePhase.Intermission:
                    SessionSeconds += dt;
                    var before = Mathf.CeilToInt(IntermissionLeft);
                    IntermissionLeft -= dt;
                    if (IntermissionLeft <= 0f) BeginWave(Wave + 1);
                    else if (Mathf.CeilToInt(IntermissionLeft) != before) _changed = true;
                    break;
            }

            if (!_changed) return;
            _changed = false;
            Changed?.Invoke();
        }

        void TickWave(float dt)
        {
            SessionSeconds += dt;
            if (ZapCooldownLeft > 0f) ZapCooldownLeft = Mathf.Max(0f, ZapCooldownLeft - dt);

            var n = _scheduler.Tick(dt, _spawns, _enemies.Length - ActiveEnemyCount);
            for (var i = 0; i < n; i++) Spawn(_spawns[i]);

            Replan();
            MoveEnemies(dt);
            if (Phase != DefensePhase.Wave) return;
            FireTowers(dt);
            MoveProjectiles(dt);
            if (_scheduler.IsComplete && ActiveEnemyCount == 0) CompleteWave();
        }

        void Spawn(in SpawnRequest request)
        {
            DefenseEnemy e = null;
            for (var i = 0; i < _enemies.Length; i++)
            {
                if (_enemies[i].Active) continue;
                e = _enemies[i];
                break;
            }

            if (e == null || request.Enemy == null) return;
            var portal = Mathf.Clamp(request.Portal, 0, Mathf.Max(0, _portalCount - 1));
            e.Generation++;
            e.Active = true;
            e.Archetype = request.Enemy;
            e.Health = request.Enemy.MaxHealth;
            e.Portal = portal;
            e.Position = _portals[portal];
            e.Heading = Flat(_core - e.Position, Vector3.forward);
            e.State = EnemyMoveState.Moving;
            e.LastPathResult = PathResult.NoSurface;
            e.Path.Clear();
            e.Waypoint = 0;
            e.NeedsPath = true;
            e.PathVersion = -1;
            e.WaitTimer = 0f;
            e.BestCoreDistance = PlanarDistance(e.Position, _core);
            e.NoProgressTime = 0f;
            e.ShortRoutes = 0;
            e.StuckIncidents = 0;
            e.BlockedTime = 0f;
            e.Age = 0f;
            ActiveEnemyCount++;
            EnemySpawned?.Invoke(e);
            _changed = true;
        }

        /// <summary>
        /// Plans routes for enemies that need one: new enemies, enemies whose route is older than the navigation
        /// field, and waiting enemies whose retry is due. A few per tick, taking turns, so a moved object never costs
        /// one frame dozens of searches.
        /// </summary>
        void Replan()
        {
            var field = Field;
            var version = field != null && field.IsReady ? field.Version : -1;
            var budget = _config.MaxRepathsPerTick;
            var n = _enemies.Length;
            for (var k = 0; k < n && budget > 0; k++)
            {
                var i = (_repathCursor + k) % n;
                var e = _enemies[i];
                if (!e.Active || (!e.NeedsPath && e.PathVersion == version)) continue;
                budget--;
                _repathCursor = (i + 1) % n;
                Plan(e, field, version);
            }
        }

        void Plan(DefenseEnemy e, INavigationField field, int version)
        {
            var result = field != null ? field.RequestPath(e.Position, _core, e.Path) : PathResult.NoSurface;
            if (field == null) e.Path.Clear();
            e.LastPathResult = result;
            if (result == PathResult.Budget)
            {
                // The search ran out of work this time; ask again next tick.
                e.NeedsPath = true;
                return;
            }

            e.NeedsPath = false;
            e.PathVersion = version;
            if (result == PathResult.Found && e.Path.Count > 0)
            {
                e.Waypoint = e.Path.Count > 1 ? 1 : 0;
                e.BlockedTime = 0f;
                if (e.State == EnemyMoveState.Waiting)
                {
                    e.State = EnemyMoveState.Moving;
                    e.NoProgressTime = 0f;
                    e.BestCoreDistance = PlanarDistance(e.Position, _core);
                    _changed = true;
                }

                return;
            }

            Wait(e);
        }

        void Wait(DefenseEnemy e)
        {
            e.Path.Clear();
            e.Waypoint = 0;
            e.WaitTimer = 0f;
            if (e.State == EnemyMoveState.Waiting) return;
            e.State = EnemyMoveState.Waiting;
            _changed = true;
        }

        void MoveEnemies(float dt)
        {
            var waiting = 0;
            for (var i = 0; i < _enemies.Length; i++)
            {
                var e = _enemies[i];
                if (!e.Active) continue;
                e.Age += dt;

                if (e.State == EnemyMoveState.Waiting)
                {
                    e.BlockedTime += dt;
                    if (e.BlockedTime >= _config.BreachSeconds)
                    {
                        Breaches++;
                        Log.Info(LogCategory.Game, $"defense enemy {e.Slot} ({e.Archetype.Id}) found no route for {_config.BreachSeconds:0} s and launched itself at the core");
                        ReachCore(e);
                        if (Phase != DefensePhase.Wave) return;
                        continue;
                    }

                    e.WaitTimer += dt;
                    if (e.WaitTimer >= _config.WaitRetrySeconds)
                    {
                        e.WaitTimer = 0f;
                        e.NeedsPath = true;
                    }
                }
                else
                {
                    Walk(e, dt);
                }

                var distance = PlanarDistance(e.Position, _core);
                if (distance <= _config.CoreReach + e.Radius)
                {
                    ReachCore(e);
                    if (Phase != DefensePhase.Wave) return;
                    continue;
                }

                if (e.State == EnemyMoveState.Waiting) waiting++;
                else Watch(e, distance, dt);
            }

            if (waiting != WaitingCount)
            {
                WaitingCount = waiting;
                _changed = true;
            }

            if ((waiting > 0) == (_loggedWaiting > 0)) return;
            _loggedWaiting = waiting;
            if (waiting > 0) Log.Info(LogCategory.Game, "defense route to the core blocked; enemies wait for an opening");
            else Log.Info(LogCategory.Game, "defense route to the core open again");
        }

        /// <summary>Walks the route at the enemy's speed. Keeps walking the old route while a new one is pending.</summary>
        void Walk(DefenseEnemy e, float dt)
        {
            var path = e.Path;
            if (path.Count == 0) return;

            var step = e.Archetype.Speed * dt;
            var position = e.Position;
            while (step > 0f && e.Waypoint < path.Count)
            {
                var to = path[e.Waypoint] - position;
                var length = to.magnitude;
                if (length <= step)
                {
                    position = path[e.Waypoint];
                    step -= length;
                    e.Waypoint++;
                    continue;
                }

                var direction = to / length;
                position += direction * step;
                e.Heading = Flat(direction, e.Heading);
                step = 0f;
            }

            e.Position = position;
            if (e.Waypoint < path.Count || e.NeedsPath) return;

            // The route ended short of the Core: its goal was moved out of a real object next to the Core. Planning
            // again usually helps (the object moved); if it keeps happening the Core is walled in, so wait.
            if (PlanarDistance(position, _core) <= _config.CoreReach + e.Radius) return;
            e.ShortRoutes++;
            if (e.ShortRoutes > MaxShortRoutes) Wait(e);
            else e.NeedsPath = true;
        }

        /// <summary>
        /// The stuck watchdog: a walking enemy that got no closer to the Core for StuckSeconds is counted and plans
        /// again. Waiting enemies are not stuck; they wait by design.
        /// </summary>
        void Watch(DefenseEnemy e, float distance, float dt)
        {
            if (e.Path.Count == 0) return;
            if (distance < e.BestCoreDistance - ProgressEpsilon)
            {
                e.BestCoreDistance = distance;
                e.NoProgressTime = 0f;
                e.ShortRoutes = 0;
                return;
            }

            e.NoProgressTime += dt;
            if (e.NoProgressTime < _config.StuckSeconds) return;

            StuckCount++;
            e.StuckIncidents++;
            e.NoProgressTime = 0f;
            e.BestCoreDistance = distance;
            e.NeedsPath = true;
            _changed = true;
            Log.Warning(LogCategory.Game, $"defense enemy {e.Slot} ({e.Archetype.Id}) made no progress for {_config.StuckSeconds:0} s; re-planning (stuck count {StuckCount})");
        }

        void ReachCore(DefenseEnemy e)
        {
            CoreHealth = DamageMath.Apply(CoreHealth, e.Archetype.CoreDamage);
            Leaks++;
            Remove(e, EnemyRemoval.ReachedCore);
            if (DamageMath.IsDead(CoreHealth)) End(false);
        }

        void MoveProjectiles(float dt)
        {
            for (var i = 0; i < _projectiles.Length; i++)
            {
                var p = _projectiles[i];
                if (!p.Active) continue;
                p.Life -= dt;

                var hitRadius = 0.005f;
                if (p.TargetSlot >= 0)
                {
                    var target = _enemies[p.TargetSlot];
                    if (target.Active && target.Generation == p.TargetGeneration)
                    {
                        p.TargetPoint = target.Center;
                        hitRadius = target.Radius;
                    }
                    else
                    {
                        // The target died or left: fly on to where it was.
                        p.TargetSlot = -1;
                    }
                }

                var to = p.TargetPoint - p.Position;
                var distance = to.magnitude;
                var step = p.Speed * dt;
                var arriving = distance <= step + hitRadius;
                var next = arriving ? p.TargetPoint : p.Position + to * (step / Mathf.Max(distance, 1e-6f));

                if (!p.IgnoresCover && Cover != null && Cover.IsBlocked(p.Position, next, out var blockedAt))
                {
                    p.Position = blockedAt;
                    EndProjectile(p, ProjectileEnd.Blocked);
                    continue;
                }

                p.Position = next;
                if (arriving) Impact(p);
                else if (p.Life <= 0f) EndProjectile(p, ProjectileEnd.Expired);
            }
        }

        void Impact(DefenseProjectile p)
        {
            var point = p.Position;
            var direct = p.TargetSlot >= 0 ? _enemies[p.TargetSlot] : null;
            if (direct != null) Damage(direct, p.Damage);

            if (p.SplashRadius > 0f && p.SplashDamage > 0f)
            {
                for (var i = 0; i < _enemies.Length; i++)
                {
                    var e = _enemies[i];
                    if (!e.Active || ReferenceEquals(e, direct)) continue;
                    Damage(e, DamageMath.Splash(p.SplashDamage, PlanarDistance(e.Position, point), p.SplashRadius + e.Radius));
                }
            }

            EndProjectile(p, ProjectileEnd.Hit);
        }

        void Damage(DefenseEnemy e, float amount)
        {
            if (!e.Active || !(amount > 0f)) return;
            e.Health = DamageMath.Apply(e.Health, amount);
            if (!DamageMath.IsDead(e.Health)) return;
            Kills++;
            Score += DefenseScoring.Kill(e.Archetype);
            Coins += Mathf.Max(0, e.Archetype.Bounty);
            Remove(e, EnemyRemoval.Killed);
        }

        void Remove(DefenseEnemy e, EnemyRemoval reason)
        {
            if (!e.Active) return;
            e.Active = false;
            e.Path.Clear();
            ActiveEnemyCount--;
            _changed = true;
            EnemyRemoved?.Invoke(e, reason);
        }

        void EndProjectile(DefenseProjectile p, ProjectileEnd end)
        {
            if (!p.Active) return;
            p.Active = false;
            p.TargetSlot = -1;
            ActiveProjectileCount--;
            ProjectileEnded?.Invoke(p, end);
        }

        void ClearProjectiles()
        {
            for (var i = 0; i < _projectiles.Length; i++) EndProjectile(_projectiles[i], ProjectileEnd.Cleared);
        }

        void ClearActors()
        {
            for (var i = 0; i < _enemies.Length; i++) Remove(_enemies[i], EnemyRemoval.Cleared);
            ClearProjectiles();
            WaitingCount = 0;
        }

        void SetPhase(DefensePhase phase)
        {
            if (Phase == phase) return;
            Phase = phase;
            _changed = true;
            PhaseChanged?.Invoke(phase);
        }

        void RaiseChanged()
        {
            _changed = false;
            Changed?.Invoke();
        }

        // ---- Geometry ----

        /// <summary>Distance along the desk, ignoring height.</summary>
        public static float PlanarDistance(Vector3 a, Vector3 b)
        {
            var dx = a.x - b.x;
            var dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static Vector3 Flat(Vector3 v, Vector3 fallback)
        {
            v.y = 0f;
            var m = v.magnitude;
            return m > 1e-5f ? v / m : fallback;
        }
    }
}
