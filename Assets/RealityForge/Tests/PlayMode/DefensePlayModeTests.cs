using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Gameplay.Defense;
using RealityForge.Interaction;
using RealityForge.Navigation;
using RealityForge.WorldModel;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>
    /// S7-T03: Reality Defense on the real navigation field, fed by the scripted mock world, in real frames. The desk
    /// is 1.2 m by 0.8 m centred on the origin; the Core is on the left, the portal on the right. The game runs on a
    /// fixed step (AutoTick off) so a whole session fits in a few seconds of test time. No camera feed and no ML.
    /// </summary>
    public class DefensePlayModeTests
    {
        const string ConfigPath = "Assets/RealityForge/Gameplay/Defense/Data/DefenseConfig.asset";
        const int BookClass = 73;
        const float Dt = 0.05f;
        static readonly Vector3 CorePoint = new Vector3(-0.35f, 0f, 0f);
        static readonly Vector3 PortalPoint = new Vector3(0.35f, 0f, 0f);
        static readonly Vector3 WallSize = new Vector3(0.08f, 0.05f, 0.3f);

        /// <summary>Where the scripted defender builds, in order, and which kind.</summary>
        static readonly Vector3[] Spots =
        {
            new Vector3(0.1f, 0f, 0.08f), new Vector3(-0.1f, 0f, -0.08f), new Vector3(0.2f, 0f, -0.08f), new Vector3(-0.2f, 0f, 0.08f),
            new Vector3(0f, 0f, -0.1f), new Vector3(0.15f, 0f, 0.1f), new Vector3(-0.15f, 0f, -0.1f), new Vector3(0.05f, 0f, 0.12f),
        };

        static readonly int[] SpotKinds = { 0, 0, 1, 2, 1, 0, 2, 1 };

        sealed class FakeSession : ISessionProvider
        {
            public SessionStatus Status { get; set; } = SessionStatus.Tracking;
            public LimitedReason Reason => LimitedReason.None;
            public event Action<SessionStatus> StatusChanged { add { } remove { } }
            public void Begin() { }
            public void End() { }
            public void ResetSession() { }
        }

        sealed class FakeInput : IInteractionInput
        {
            public event Action<InteractionEvent> Gesture;
            public InputSource LastSource => InputSource.Simulated;
            public bool HandActive => false;
            public void Tap(Vector2 screen) => Gesture?.Invoke(new InteractionEvent { Kind = GestureKind.Select, Position = screen });
        }

        static ClassMap Classes() => ClassMap.Parse("{\"version\":1,\"classes\":[{\"id\":73,\"label\":\"book\",\"roles\":[\"obstacle\"]}]}");

        readonly List<Object> _owned = new List<Object>();
        MockWorldProvider _mock;
        FakeInput _input;
        ModeResults _results;
        MarkingState _marking;
        GameObject _navHost, _host;
        NavigationField _field;
        DefenseController _controller;
        string _progressPath;
        int _nextSpot;

        [SetUp]
        public void SetUp()
        {
            Services.ResetForTests();
            _mock = new MockWorldProvider(new WorldSettings(), Classes());
            _mock.Surface(0, 1, Vector3.zero, new Vector2(1.2f, 0.8f));
            _input = new FakeInput();
            _results = new ModeResults();
            _marking = new MarkingState();
            Services.Current.Register<IRealityWorld>(_mock.World);
            Services.Current.Register<ISessionProvider>(new FakeSession());
            Services.Current.Register<IInteractionInput>(_input);
            Services.Current.Register(_results);
            Services.Current.Register(_marking);
            _navHost = new GameObject("Navigation");
            _field = _navHost.AddComponent<NavigationField>();
            _progressPath = Path.Combine(Application.temporaryCachePath, "defense-playmode-progress.json");
            if (File.Exists(_progressPath)) File.Delete(_progressPath);
            _nextSpot = 0;
        }

        [TearDown]
        public void TearDown()
        {
            if (_host != null) Object.Destroy(_host);
            if (_navHost != null) Object.Destroy(_navHost);
            foreach (var o in _owned) Object.Destroy(o);
            _owned.Clear();
            if (File.Exists(_progressPath)) File.Delete(_progressPath);
            Services.ResetForTests();
        }

        DefenseConfig ShippedContent()
        {
            DefenseConfig asset = null;
#if UNITY_EDITOR
            asset = UnityEditor.AssetDatabase.LoadAssetAtPath<DefenseConfig>(ConfigPath);
#endif
            if (asset == null) Assert.Ignore("The Defense content is only loadable in the editor.");
            var copy = Object.Instantiate(asset);
            _owned.Add(copy);
            return copy;
        }

        /// <summary>One slow, nearly unkillable enemy per wave: for watching routes.</summary>
        DefenseConfig OneSlowEnemy()
        {
            var config = ShippedContent();
            var walker = ScriptableObject.CreateInstance<EnemyArchetype>();
            walker.Setup("walker", "Walker", 1e6f, 0.05f, 10f, 0.02f, 1);
            _owned.Add(walker);
            var waves = new WaveDefinition[DefenseConfig.RequiredWaves];
            for (var i = 0; i < waves.Length; i++) waves[i] = new WaveDefinition("w", new SpawnGroup(walker, 1, 0f, 1f));
            config.SetContent(new[] { walker }, waves);
            return config;
        }

        IEnumerator StartDefense(DefenseConfig config)
        {
            _mock.Update(0.1);
            yield return null;
            yield return null;
            Assert.That(_field.IsReady, Is.True, "setup: the field knows the desk");

            _host = new GameObject("Defense");
            _host.SetActive(false);
            _controller = _host.AddComponent<DefenseController>();
            _controller.Configure(config);
            _controller.ConfigureProgress(_progressPath);
            _controller.AutoTick = false;
            _controller.ResultsDelay = 0f;
            _host.SetActive(true);
            yield return null;

            Assert.That(_controller.PlaceCoreAt(CorePoint), Is.EqualTo(PlacementResult.Ok));
            Assert.That(_controller.PlacePortalAt(PortalPoint), Is.EqualTo(PlacementResult.Ok));
        }

        DefenseGame Game => _controller.Game;

        /// <summary>Runs the game on a fixed step, the mock world with it, a number of steps per frame.</summary>
        IEnumerator Simulate(Func<bool> done, float seconds, Action everyStep = null, int stepsPerFrame = 20)
        {
            var t = 0f;
            while (!done() && t < seconds)
            {
                for (var i = 0; i < stepsPerFrame && !done() && t < seconds; i++)
                {
                    _mock.Update(_mock.Now + Dt);
                    everyStep?.Invoke();
                    _controller.Step(Dt);
                    t += Dt;
                }

                yield return null;
            }
        }

        /// <summary>Skips the countdown, builds the next tower it can afford and zaps the enemy nearest the Core.</summary>
        void Defend()
        {
            var g = Game;
            if (g.Phase == DefensePhase.Intermission) g.StartNextWave();
            if (_nextSpot < Spots.Length && g.CanAfford(SpotKinds[_nextSpot]) && g.PlaceTower(SpotKinds[_nextSpot], Spots[_nextSpot]) == PlacementResult.Ok) _nextSpot++;
            if (!g.ZapReady) return;
            var best = -1;
            var bestDistance = float.MaxValue;
            for (var i = 0; i < g.Enemies.Count; i++)
            {
                var e = g.Enemies[i];
                if (!e.Active) continue;
                var d = DefenseGame.PlanarDistance(e.Position, CorePoint);
                if (d >= bestDistance) continue;
                best = i;
                bestDistance = d;
            }

            if (best >= 0) g.ZapEnemy(best);
        }

        static void AssertRouteAvoids(IReadOnlyList<Vector3> route, Vector3 center, Vector3 size, string label)
        {
            Assert.That(route.Count, Is.GreaterThan(1), label + ": the enemy has a route");
            for (var i = 1; i < route.Count; i++)
            {
                var a = route[i - 1];
                var b = route[i];
                var steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / 0.005f));
                for (var k = 0; k <= steps; k++)
                {
                    var p = Vector3.Lerp(a, b, k / (float)steps);
                    var inside = Mathf.Abs(p.x - center.x) < size.x * 0.5f && Mathf.Abs(p.z - center.z) < size.z * 0.5f;
                    Assert.That(inside, Is.False, $"{label}: the route crosses the object at {p}");
                }
            }
        }

        [UnityTest]
        public IEnumerator AScriptedDefenderWinsAllFiveWaves()
        {
            yield return StartDefense(ShippedContent());
            Assert.That(_controller.StartOrNextWave(), Is.True);
            yield return Simulate(() => Game.Phase == DefensePhase.Won || Game.Phase == DefensePhase.Lost, 600f, Defend);

            Assert.That(Game.Phase, Is.EqualTo(DefensePhase.Won), $"wave {Game.Wave}, core {Game.CoreHealth}, kills {Game.Kills}, leaks {Game.Leaks}, towers {Game.TowerCount}");
            Assert.That(Game.LastResult.Won, Is.True);
            Assert.That(Game.LastResult.WaveReached, Is.EqualTo(DefenseConfig.RequiredWaves));
            Assert.That(Game.TowerCount, Is.GreaterThan(0), "the defender bought towers with coins from kills");
            Assert.That(Game.Score, Is.GreaterThan(0));

            yield return null;
            Assert.That(_results.Headline, Is.EqualTo("The Core held!"));
            Assert.That(_controller.Progress.Current.gamesPlayed, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator WithoutADefenderTheCoreFallsAndRestartResetsEverything()
        {
            yield return StartDefense(ShippedContent());
            Assert.That(Game.PlaceTower(0, Spots[0]), Is.EqualTo(PlacementResult.Ok), "a tower that will be removed by the restart");
            _controller.StartOrNextWave();
            yield return Simulate(() => Game.Phase == DefensePhase.Lost, 300f, () =>
            {
                if (Game.Phase == DefensePhase.Intermission) Game.StartNextWave();
            });

            Assert.That(Game.Phase, Is.EqualTo(DefensePhase.Lost));
            Assert.That(Game.CoreHealth, Is.EqualTo(0f));
            Assert.That(Game.LastResult.Won, Is.False);
            yield return null;
            Assert.That(_results.Headline, Is.EqualTo("The Core fell"));

            _controller.Restart();
            yield return null;
            Assert.That(Game.Phase, Is.EqualTo(DefensePhase.Ready), "the layout stays");
            Assert.That(Game.CoreHealth, Is.EqualTo(Game.CoreMaxHealth));
            Assert.That(Game.Score, Is.EqualTo(0));
            Assert.That(Game.Wave, Is.EqualTo(0));
            Assert.That(Game.Leaks, Is.EqualTo(0));
            Assert.That(Game.Coins, Is.EqualTo(Game.Config.StartingCoins));
            Assert.That(Game.TowerCount, Is.EqualTo(0));
            Assert.That(Game.ActiveEnemyCount, Is.EqualTo(0));
            Assert.That(Game.ActiveProjectileCount, Is.EqualTo(0));
            Assert.That(_controller.ShownEnemyViews, Is.EqualTo(0));
            Assert.That(_controller.StartOrNextWave(), Is.True, "a new game starts at once");
        }

        [UnityTest]
        public IEnumerator EnemiesRepathAroundABlockThatAppearsAndMoves()
        {
            yield return StartDefense(OneSlowEnemy());
            _controller.StartOrNextWave();
            yield return Simulate(() => Game.ActiveEnemyCount == 1 && Game.Enemies[0].Route.Count > 1, 2f, null, 2);
            var enemy = Game.Enemies[0];
            Assert.That(enemy.Route.Count, Is.GreaterThan(1), "setup: a straight route");

            // A block lands across the route ahead of the enemy.
            var first = new Vector3(0f, WallSize.y * 0.5f, 0f);
            var now = _mock.Now;
            _mock.Hold(now, now + 1.95, 1, "book", first, WallSize, BookClass);
            var version = _field.Version;
            yield return Simulate(() => false, 2f, null, 2);
            Assert.That(_field.Version, Is.Not.EqualTo(version), "the field saw the block");
            AssertRouteAvoids(enemy.Route, first, WallSize, "first place");

            // It moves toward the Core; the enemy plans again around the new place.
            var second = new Vector3(-0.18f, WallSize.y * 0.5f, 0f);
            now = _mock.Now;
            _mock.Slide(now, now + 0.5, 1, "book", first, second, WallSize, BookClass);
            _mock.Hold(now + 0.5, now + 60.0, 1, "book", second, WallSize, BookClass);
            version = _field.Version;
            yield return Simulate(() => false, 3f, null, 2);
            Assert.That(_field.Version, Is.Not.EqualTo(version), "the field saw the move");
            Assert.That(Game.WaitingCount, Is.EqualTo(0), "a way around exists");
            AssertRouteAvoids(enemy.Route, second, WallSize, "second place");
        }

        [UnityTest]
        public IEnumerator ATowerOnABlockRidesAlongWhenTheBlockMoves()
        {
            yield return StartDefense(OneSlowEnemy());
            var from = new Vector3(0f, WallSize.y * 0.5f, 0.25f);
            var to = new Vector3(0.1f, WallSize.y * 0.5f, 0.25f);
            var start = _mock.Now;
            _mock.Hold(start, start + 1.9, 1, "book", from, WallSize, BookClass);
            yield return Simulate(() => _mock.Now >= start + 1.85 && _mock.World.Objects.Count > 0 && _mock.World.Objects[0].State != ObjectState.Candidate, 3f, null, 2);
            var block = _mock.World.Objects[0];
            Assert.That(block.State, Is.Not.EqualTo(ObjectState.Candidate), "setup: the block is in the world");

            Assert.That(_controller.PlaceTowerAt(0, DefenseController.TopOf(block), block.StableId), Is.EqualTo(PlacementResult.Ok));
            var tower = Game.Towers[0];
            Assert.That(tower.Position.y, Is.EqualTo(WallSize.y).Within(5e-3f), "it stands on the top face");

            var now = _mock.Now;
            _mock.Slide(now, now + 0.5, 1, "book", from, to, WallSize, BookClass);
            _mock.Hold(now + 0.5, now + 60.0, 1, "book", to, WallSize, BookClass);
            yield return Simulate(() => false, 2f, null, 2);
            Assert.That(tower.Position.x, Is.EqualTo(to.x).Within(0.02f), "the tower followed the block");
            Assert.That(tower.Position.z, Is.EqualTo(to.z).Within(0.02f));
        }

        [UnityTest]
        public IEnumerator TapsAreIgnoredWhileMarkingObjects()
        {
            yield return StartDefense(OneSlowEnemy());
            _controller.SelectTower(0);
            var hint = _controller.Hint;

            _marking.Set(true);
            _input.Tap(new Vector2(100f, 100f));
            Assert.That(_controller.Hint, Is.EqualTo(hint), "the tap went to the Mark object tool");
            Assert.That(_controller.SelectedTower, Is.EqualTo(0));

            _marking.Set(false);
            _input.Tap(new Vector2(100f, 100f));
            Assert.That(_controller.Hint, Is.Not.EqualTo(hint), "without a desk under the tap the controller says so");
            Assert.That(Game.TowerCount, Is.EqualTo(0));
        }
    }
}
