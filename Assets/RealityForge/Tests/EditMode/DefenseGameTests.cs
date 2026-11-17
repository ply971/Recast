using System;
using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Gameplay.Defense;
using RealityForge.Navigation;
using RealityForge.WorldModel;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.EditMode
{
    /// <summary>
    /// S7-T03: Reality Defense rules without a scene: the wave scheduler, damage, scoring, buying towers, towers
    /// shooting, the bounty, the breach rule for fully blocked enemies and the shipped content. The navigation field is
    /// a fake with straight routes that the test can block.
    /// </summary>
    public class DefenseGameTests
    {
        const string ConfigPath = "Assets/RealityForge/Gameplay/Defense/Data/DefenseConfig.asset";
        static readonly Vector3 Core = Vector3.zero;
        static readonly Vector3 Portal = new Vector3(0.4f, 0f, 0f);

        sealed class FakeField : INavigationField
        {
            public bool Blocked;
            public Func<Vector3, bool> Walkable = _ => true;
            public bool IsReady => true;
            public int Version { get; set; }
            public bool HasPath(Vector3 start, Vector3 goal) => !Blocked;

            public PathResult RequestPath(Vector3 start, Vector3 goal, List<Vector3> path)
            {
                path.Clear();
                if (Blocked) return PathResult.NoPath;
                path.Add(start);
                path.Add(goal);
                return PathResult.Found;
            }

            public bool IsWalkable(Vector3 point) => Walkable(point);
            public event Action<NavigationChange> ObstaclesChanged { add { } remove { } }
        }

        readonly List<Object> _assets = new List<Object>();
        FakeField _field;

        [SetUp]
        public void SetUp() => _field = new FakeField();

        [TearDown]
        public void TearDown()
        {
            foreach (var a in _assets) Object.DestroyImmediate(a);
            _assets.Clear();
        }

        EnemyArchetype Enemy(string id, float health, float speed, int bounty = 5)
        {
            var e = ScriptableObject.CreateInstance<EnemyArchetype>();
            e.Setup(id, id, health, speed, 10f, 0.02f, 10);
            e.SetBounty(bounty);
            _assets.Add(e);
            return e;
        }

        /// <summary>Three kinds, five short waves of one enemy each, three towers. Coins: 60, wave bonus 20.</summary>
        DefenseConfig Config(float speed = 0.1f, float health = 30f)
        {
            var a = Enemy("a", health, speed);
            var b = Enemy("b", health, speed);
            var c = Enemy("c", health, speed);
            var config = ScriptableObject.CreateInstance<DefenseConfig>();
            _assets.Add(config);
            config.SetContent(new[] { a, b, c }, new[]
            {
                new WaveDefinition("1", new SpawnGroup(a, 1, 0f, 1f)),
                new WaveDefinition("2", new SpawnGroup(b, 1, 0f, 1f)),
                new WaveDefinition("3", new SpawnGroup(c, 1, 0f, 1f)),
                new WaveDefinition("4", new SpawnGroup(a, 1, 0f, 1f)),
                new WaveDefinition("5", new SpawnGroup(b, 1, 0f, 1f)),
            });
            config.SetTowers(new[]
            {
                new TowerKind("blaster", "Blaster", 30, 0.2f, 0.5f, 10f, 0f, 0f, 2f, true, Color.cyan),
                new TowerKind("sniper", "Sniper", 50, 0.4f, 1f, 40f, 0f, 0f, 3f, true, Color.magenta),
                new TowerKind("mortar", "Mortar", 70, 0.25f, 2f, 10f, 20f, 0.06f, 1f, true, Color.yellow),
            });
            config.SetCore(100f, 0.06f, 1f);
            config.SetEconomy(60, 20, 4, 0.05f);
            config.SetBreach(3f);
            return config;
        }

        DefenseGame Ready(DefenseConfig config)
        {
            var game = new DefenseGame(config, _field);
            Assert.That(game.PlaceCore(Core), Is.EqualTo(PlacementResult.Ok));
            Assert.That(game.PlacePortal(Portal), Is.EqualTo(PlacementResult.Ok));
            return game;
        }

        static void Run(DefenseGame game, float seconds, float step = 0.05f)
        {
            for (var t = 0f; t < seconds; t += step) game.Tick(step);
        }

        static void RunUntil(DefenseGame game, Func<bool> done, float seconds, float step = 0.05f)
        {
            for (var t = 0f; t < seconds && !done(); t += step) game.Tick(step);
            Assert.That(done(), Is.True, $"not done after {seconds} s");
        }

        // ---- Wave scheduler ----

        [Test]
        public void TheSchedulerSpawnsOnItsTimetableAndAlternatesPortals()
        {
            var a = Enemy("a", 10f, 0.1f);
            var wave = new WaveDefinition("w", new SpawnGroup(a, 3, 1f, 0.5f));
            var scheduler = new WaveScheduler();
            var buffer = new SpawnRequest[8];
            scheduler.Begin(wave, 2);
            Assert.That(scheduler.Total, Is.EqualTo(3));

            Assert.That(scheduler.Tick(0.9f, buffer, 8), Is.EqualTo(0), "nothing before the start time");
            Assert.That(scheduler.Tick(0.1f, buffer, 8), Is.EqualTo(1));
            Assert.That(buffer[0].Portal, Is.EqualTo(0));
            Assert.That(scheduler.Tick(1f, buffer, 8), Is.EqualTo(2), "a long step releases everything due");
            Assert.That(buffer[0].Portal, Is.EqualTo(1));
            Assert.That(buffer[1].Portal, Is.EqualTo(0));
            Assert.That(scheduler.IsComplete, Is.True);
        }

        [Test]
        public void TheSchedulerNeverWritesMoreThanTheCapacity()
        {
            var a = Enemy("a", 10f, 0.1f);
            var scheduler = new WaveScheduler();
            var buffer = new SpawnRequest[8];
            scheduler.Begin(new WaveDefinition("w", new SpawnGroup(a, 5, 0f, 0.1f)), 1);
            Assert.That(scheduler.Tick(10f, buffer, 2), Is.EqualTo(2));
            Assert.That(scheduler.Tick(0f, buffer, 8), Is.EqualTo(3), "the rest come next tick");
        }

        // ---- Damage and scoring ----

        [Test]
        public void DamageNeverGoesBelowZeroAndSplashHalvesAtTheEdge()
        {
            Assert.That(DamageMath.Apply(10f, 25f), Is.EqualTo(0f));
            Assert.That(DamageMath.Apply(10f, -5f), Is.EqualTo(10f));
            Assert.That(DamageMath.Apply(10f, float.NaN), Is.EqualTo(10f));
            Assert.That(DamageMath.IsDead(0f), Is.True);
            Assert.That(DamageMath.Splash(20f, 0f, 0.1f), Is.EqualTo(20f).Within(1e-4f));
            Assert.That(DamageMath.Splash(20f, 0.1f, 0.1f), Is.EqualTo(10f).Within(1e-4f));
            Assert.That(DamageMath.Splash(20f, 0.11f, 0.1f), Is.EqualTo(0f));
            Assert.That(DamageMath.HitsToKill(30f, 10f), Is.EqualTo(3));
        }

        [Test]
        public void ScoringCountsKillsWavesAndCoreHealth()
        {
            var a = Enemy("a", 10f, 0.1f);
            Assert.That(DefenseScoring.Kill(a), Is.EqualTo(10));
            Assert.That(DefenseScoring.Kill(null), Is.EqualTo(0));
            Assert.That(DefenseScoring.WaveClear(3, 50), Is.EqualTo(150));
            Assert.That(DefenseScoring.Victory(40.2f, 5), Is.EqualTo(205));
            Assert.That(DefenseScoring.Victory(0f, 5), Is.EqualTo(0));
        }

        // ---- Towers ----

        [Test]
        public void TowersCostCoinsAndNeedALayoutFirst()
        {
            var config = Config();
            var game = new DefenseGame(config, _field);
            Assert.That(game.Coins, Is.EqualTo(60));
            Assert.That(game.PlaceTower(0, new Vector3(0.2f, 0f, 0.1f)), Is.EqualTo(PlacementResult.NotNow), "no Core yet");

            game.PlaceCore(Core);
            game.PlacePortal(Portal);
            Assert.That(game.PlaceTower(0, new Vector3(0.2f, 0f, 0.1f)), Is.EqualTo(PlacementResult.Ok));
            Assert.That(game.Coins, Is.EqualTo(30));
            Assert.That(game.TowerCount, Is.EqualTo(1));
            Assert.That(game.CanAfford(1), Is.False);
            Assert.That(game.PlaceTower(1, new Vector3(-0.2f, 0f, 0.1f)), Is.EqualTo(PlacementResult.NoCoins));
            Assert.That(game.Coins, Is.EqualTo(30), "a refused purchase costs nothing");
        }

        [Test]
        public void TowersKeepTheirDistanceAndNeedOpenDeskUnlessOnAnObject()
        {
            var game = Ready(Config());
            Assert.That(game.PlaceTower(0, new Vector3(0.02f, 0f, 0f)), Is.EqualTo(PlacementResult.TooClose), "on the Core");
            Assert.That(game.PlaceTower(0, Portal + new Vector3(0.01f, 0f, 0f)), Is.EqualTo(PlacementResult.TooClose), "on the portal");
            Assert.That(game.PlaceTower(0, new Vector3(0.2f, 0f, 0.1f)), Is.EqualTo(PlacementResult.Ok));
            Assert.That(game.PlaceTower(0, new Vector3(0.21f, 0f, 0.1f)), Is.EqualTo(PlacementResult.TooClose), "on another tower");

            _field.Walkable = _ => false;
            Assert.That(game.PlaceTower(0, new Vector3(-0.2f, 0f, 0.1f)), Is.EqualTo(PlacementResult.Blocked), "a real object covers the desk there");
            Assert.That(game.PlaceTower(0, new Vector3(-0.2f, 0.08f, 0.1f), 7), Is.EqualTo(PlacementResult.Ok), "on top of the object is fine");
            var bound = game.Towers[1];
            Assert.That(bound.IsBound, Is.True);
            Assert.That(bound.BoundObjectId, Is.EqualTo(7));

            game.MoveTower(1, new Vector3(-0.3f, 0.08f, 0.1f));
            Assert.That(bound.Position.x, Is.EqualTo(-0.3f).Within(1e-5f), "a bound tower rides along");
        }

        [Test]
        public void RestartAndNewLayoutRemoveTowersAndResetCoins()
        {
            var game = Ready(Config());
            game.PlaceTower(0, new Vector3(0.2f, 0f, 0.1f));
            game.Restart();
            Assert.That(game.TowerCount, Is.EqualTo(0));
            Assert.That(game.Coins, Is.EqualTo(60));
            Assert.That(game.Phase, Is.EqualTo(DefensePhase.Ready));

            game.PlaceTower(0, new Vector3(0.2f, 0f, 0.1f));
            game.ClearLayout();
            Assert.That(game.TowerCount, Is.EqualTo(0));
            Assert.That(game.Coins, Is.EqualTo(60));
            Assert.That(game.Phase, Is.EqualTo(DefensePhase.Setup));
        }

        [Test]
        public void TowersBoughtBeforeStartSurviveTheStart()
        {
            var game = Ready(Config());
            game.PlaceTower(0, new Vector3(0.2f, 0f, 0.1f));
            Assert.That(game.StartGame(), Is.True);
            Assert.That(game.TowerCount, Is.EqualTo(1));
            Assert.That(game.Coins, Is.EqualTo(30));
        }

        [Test]
        public void ATowerShootsAndAKillPaysTheBounty()
        {
            var game = Ready(Config());
            game.PlaceTower(0, new Vector3(0.2f, 0f, 0.08f));
            game.StartGame();
            RunUntil(game, () => game.Phase != DefensePhase.Wave, 5f);
            Assert.That(game.Towers[0].Shots, Is.GreaterThan(0));
            Assert.That(game.Kills, Is.EqualTo(1));
            Assert.That(game.Leaks, Is.EqualTo(0));
            Assert.That(game.Coins, Is.EqualTo(30 + 5 + 20), "the bounty and the wave bonus");
            Assert.That(game.Phase, Is.EqualTo(DefensePhase.Intermission));
        }

        [Test]
        public void ATowerShootsTheEnemyNearestTheCore()
        {
            var a = Enemy("a", 1000f, 0.1f);
            var config = Config();
            config.SetContent(config.Archetypes, new[]
            {
                new WaveDefinition("1", new SpawnGroup(a, 2, 0f, 1f)),
                new WaveDefinition("2", new SpawnGroup(a, 1, 0f, 1f)),
                new WaveDefinition("3", new SpawnGroup(a, 1, 0f, 1f)),
                new WaveDefinition("4", new SpawnGroup(a, 1, 0f, 1f)),
                new WaveDefinition("5", new SpawnGroup(a, 1, 0f, 1f)),
            });
            var game = Ready(config);
            game.PlaceTower(1, new Vector3(0.25f, 0f, 0.05f));
            game.StartGame();
            Run(game, 2.3f);
            Assert.That(game.ActiveEnemyCount, Is.EqualTo(2));
            Assert.That(game.Towers[0].Shots, Is.GreaterThanOrEqualTo(3));
            Assert.That(game.Enemies[0].Health, Is.LessThan(1000f - 80f), "every shot went to the enemy ahead");
            Assert.That(game.Enemies[1].Health, Is.EqualTo(1000f), "the one behind was never the target");
        }

        // ---- Fully blocked route ----

        [Test]
        public void AFullyBlockedEnemyWaitsThenLaunchesItselfAtTheCore()
        {
            _field.Blocked = true;
            var game = Ready(Config());
            game.StartGame();
            Run(game, 1f);
            Assert.That(game.WaitingCount, Is.EqualTo(1));
            Assert.That(game.Leaks, Is.EqualTo(0));
            Run(game, 2.5f);
            Assert.That(game.Breaches, Is.EqualTo(1));
            Assert.That(game.Leaks, Is.EqualTo(1));
            Assert.That(game.CoreHealth, Is.EqualTo(90f).Within(1e-4f));
        }

        [Test]
        public void AnOpeningResetsTheBreachTimer()
        {
            _field.Blocked = true;
            var game = Ready(Config(speed: 0.01f));
            game.StartGame();
            Run(game, 2f);
            _field.Blocked = false;
            _field.Version++;
            Run(game, 0.5f);
            _field.Blocked = true;
            _field.Version++;
            Run(game, 2f);
            Assert.That(game.Breaches, Is.EqualTo(0), "2 + 2 s blocked, but not 3 s in a row");
            Assert.That(game.ActiveEnemyCount, Is.EqualTo(1));
        }

        // ---- Picking real objects ----

        [Test]
        public void PickingFindsTheObjectUnderTheRayAndItsTop()
        {
            var registry = new ObjectRegistry(new WorldSettings());
            var manual = new ManualObjects(registry);
            var scratch = new List<RealWorldObjectEntity>();
            Assert.That(DefenseController.TryPickObject(registry, new Ray(new Vector3(0f, 1f, 0f), Vector3.down), scratch, out _, out _), Is.False, "nothing there");

            manual.Add(Vector3.zero, new Vector3(0.1f, 0.1f, 0.1f));
            for (var now = 0.05; now < 0.6; now += 0.05)
            {
                manual.Feed(Vector3.up, now);
                registry.Tick(now);
            }

            var active = new List<RealWorldObjectEntity>();
            registry.GetObjects(active, ObjectQuery.Active);
            Assert.That(active.Count, Is.EqualTo(1), "setup: the marked block is in the world");

            Assert.That(DefenseController.TryPickObject(registry, new Ray(new Vector3(0.02f, 1f, 0f), Vector3.down), scratch, out var id, out var top), Is.True);
            Assert.That(id, Is.EqualTo(active[0].StableId));
            Assert.That(top.y, Is.EqualTo(0.1f).Within(2e-3f), "the top face");
            Assert.That(DefenseController.TryPickObject(registry, new Ray(new Vector3(0.2f, 1f, 0f), Vector3.down), scratch, out _, out _), Is.False, "beside it");
        }

        // ---- Shipped content ----

        [Test]
        public void TheShippedContentIsValid()
        {
            var config = UnityEditor.AssetDatabase.LoadAssetAtPath<DefenseConfig>(ConfigPath);
            Assert.That(config, Is.Not.Null, "Generate Scenes builds the content");
            var errors = new List<string>();
            Assert.That(config.Validate(errors), Is.True, string.Join(" ", errors));
            Assert.That(config.Towers.Count, Is.EqualTo(DefenseConfig.RequiredTowerKinds));
            foreach (var t in config.Towers) Assert.That(t.Prefab, Is.Not.Null, t.Id + " has a prefab");
            foreach (var a in config.Archetypes) Assert.That(a.Prefab, Is.Not.Null, a.Id + " has a prefab");
        }
    }
}
