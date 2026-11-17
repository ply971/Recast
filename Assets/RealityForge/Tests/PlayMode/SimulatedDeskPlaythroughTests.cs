using System;
using System.Collections;
using NUnit.Framework;
using RealityForge.AR;
using RealityForge.Audio;
using RealityForge.Bootstrap;
using RealityForge.Core;
using RealityForge.Gameplay.Builder;
using RealityForge.Gameplay.Defense;
using RealityForge.Gameplay.TinyWorld;
using RealityForge.Shell;
using RealityForge.UI;
using RealityForge.WorldModel;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>
    /// S7-T05: the whole app, end to end, on the simulated desk: the real Bootstrap, menu and mode scenes, the real
    /// world model, physics, navigation, games and UI. Only the AR providers are simulated (desk plane, camera and two
    /// virtual marker cards on boxes). Each test plays a mode from the menu through its intro to its result and back.
    /// This is the phone-free check that the pieces work together; it is not device evidence.
    /// </summary>
    public class SimulatedDeskPlaythroughTests
    {
        const float StepTimeout = 20f;

        AppFlow _flow;
        SettingsService _settings;
        float _timeScale;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _timeScale = Time.timeScale;
            SimulatedDesk.Requested = true;
            Services.ResetForTests();
            SceneManager.LoadScene("Bootstrap", LoadSceneMode.Single);
            yield return WaitFor(() => Services.Current.TryGet(out _flow) && SceneLoaded(SceneModeLoader.MenuScene), "menu to appear");
            Services.Current.TryGet(out _settings);
            ForgetIntros();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = _timeScale;
            SimulatedDesk.Requested = false;
            if (_settings != null)
            {
                ForgetIntros();
                _settings.Update(s => s.playArea = PlayArea.Desk);
            }

            PlaySpace.Area = PlayArea.Desk;
            foreach (var root in Object.FindObjectsByType<AppRoot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.Destroy(root.gameObject);
            yield return null;
            yield return null;
            yield return TestScenes.UnloadAll();
            Services.ResetForTests();
        }

        void ForgetIntros() => _settings.Update(s => s.completedTutorials.RemoveAll(t => t.StartsWith(ModeIntroView.KeyPrefix, StringComparison.Ordinal)));

        static bool SceneLoaded(string name)
        {
            var s = SceneManager.GetSceneByName(name);
            return s.IsValid() && s.isLoaded;
        }

        static IEnumerator WaitFor(Func<bool> condition, string what, float timeout = StepTimeout, Action everyFrame = null)
        {
            var end = Time.realtimeSinceStartup + timeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out waiting for " + what);
                everyFrame?.Invoke();
                yield return null;
            }
        }

        /// <summary>Opens the mode from the menu, checks the simulated desk took over, and clicks through the intro.</summary>
        IEnumerator Enter(GameMode mode)
        {
            Assert.That(_flow.SelectMode(mode), Is.True);
            yield return WaitFor(() => _flow.State == AppState.ModePlaying, mode + " playing");
            yield return null;
            Assert.That(Services.Current.TryGet(out IPlaneProvider planes) && planes is SimulatedDesk, Is.True, "the rig uses the simulated desk");

            var intro = Object.FindFirstObjectByType<ModeIntroView>();
            Assert.That(intro != null && intro.Showing, Is.True, mode + ": the intro card shows");
            for (var i = 0; i < ModeIntroView.StepCount; i++) intro.Next();
            Assert.That(intro.Showing, Is.False, mode + ": Play closes the intro");

            // Cards A and B are on the desk: two blocks in the world model.
            yield return WaitFor(() => ActiveObjects() >= 2, "the two visible marker cards to become blocks");
        }

        IEnumerator BackToMenu()
        {
            if (_flow.State == AppState.ModePlaying) Assert.That(_flow.Pause(), Is.True);
            Assert.That(_flow.RequestReturnToMenu(), Is.True);
            Assert.That(_flow.ConfirmReturnToMenu(), Is.True);
            yield return WaitFor(() => _flow.State == AppState.MainMenu && SceneLoaded(SceneModeLoader.MenuScene), "the menu");
        }

        static SimulatedDesk Desk() => Object.FindFirstObjectByType<SimulatedDesk>();

        static int ActiveObjects()
        {
            if (!Services.Current.TryGet(out IRealityWorld world)) return 0;
            var n = 0;
            foreach (var o in world.Objects)
                if (o.State == ObjectState.TrackedStatic || o.State == ObjectState.TrackedMoving || o.State == ObjectState.Occluded) n++;
            return n;
        }

        static Vector2 Screen(Vector3 world) => Desk().View.WorldToScreenPoint(world);

        [UnityTest]
        public IEnumerator TinyWorldIsPlayedToTheEndAroundAMarkerCardBlock()
        {
            yield return Enter(GameMode.TinyWorld);
            Assert.That(Object.FindFirstObjectByType<ArRigController>().UnitsPerMeter, Is.EqualTo(1f), "a desk is played at real size");
            yield return PlayTinyWorld();
        }

        [UnityTest]
        public IEnumerator GroundModeScalesTheWorldFourTimesAndTinyWorldStillPlays()
        {
            // S7-T06: the rig shrinks the XR Origin, so the same level fits 4 m of lawn and every piece looks 4x bigger.
            _settings.Update(s => s.playArea = PlayArea.Ground);
            yield return Enter(GameMode.TinyWorld);
            var rig = Object.FindFirstObjectByType<ArRigController>();
            Assert.That(rig.UnitsPerMeter, Is.EqualTo(0.25f));
            Transform origin = null;
            foreach (var t in rig.GetComponentsInChildren<Transform>(true))
                if (t.name == "XR Origin") origin = t;
            Assert.That(origin, Is.Not.Null, "setup: the rig has an XR Origin");
            Assert.That(origin.localScale.x, Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(PlaySpace.Area, Is.EqualTo(PlayArea.Ground));
            Assert.That(ModeIntroView.Content(GameMode.TinyWorld, 0).title, Is.EqualTo("Find the ground"));
            var world = Object.FindFirstObjectByType<TinyWorldController>();
            Assert.That(world.Hint, Does.Contain("ground").And.Not.Contain("desk"), "hints talk about the ground");
            yield return PlayTinyWorld();
        }

        IEnumerator PlayTinyWorld()
        {
            var world = Object.FindFirstObjectByType<TinyWorldController>();
            var card = Desk().Cards[0];
            Assert.That(world.TapAt(Screen(new Vector3(-0.45f, 0f, card.Base.z))), Is.True, "tap places the robot");
            Assert.That(world.TapAt(Screen(new Vector3(0.45f, 0f, card.Base.z))), Is.True, "tap places the flag");

            Time.timeScale = 4f;
            yield return WaitFor(() => _flow.State == AppState.Results, "the level to finish", 60f, () =>
            {
                var robot = world.Robot;
                if (robot == null) return;
                var p = robot.transform.position;
                var half = SimulatedDesk.CardSize * 0.5f;
                Assert.That(Mathf.Abs(p.x - card.Base.x) < half && Mathf.Abs(p.z - card.Base.z) < half, Is.False, $"the robot walked through the card's box at {p}");
            });
            Time.timeScale = 1f;

            Services.Current.TryGet(out ModeResults results);
            Assert.That(results.Headline, Is.EqualTo("The robot made it!"));
            yield return BackToMenu();
        }

        [UnityTest]
        public IEnumerator RealityDefenseIsWonWithATowerRidingAMarkerCard()
        {
            yield return Enter(GameMode.RealityDefense);
            var defense = Object.FindFirstObjectByType<DefenseController>();
            var desk = Desk();
            var card = desk.Cards[0];
            Assert.That(defense.TapAt(Screen(new Vector3(-0.45f, 0f, 0f))), Is.True, "tap places the Core");
            Assert.That(defense.TapAt(Screen(new Vector3(0.45f, 0f, 0f))), Is.True, "tap places the portal");

            defense.SelectTower(1);
            var top = card.Base + Vector3.up * card.ObjectHeight;
            Assert.That(defense.TapAt(Screen(top)), Is.True, "tap on the card's box buys a sniper on it");
            var tower = defense.Game.Towers[0];
            Assert.That(tower.IsBound, Is.True, "the tower stands on the card's block");
            Assert.That(tower.Position.y, Is.EqualTo(card.ObjectHeight).Within(0.01f));

            // Slide the card's box 10 cm; the tower rides along.
            desk.SetCard(0, card.Base + new Vector3(0.1f, 0f, -0.1f), card.Yaw, card.ObjectHeight, true);
            var target = card.Base;
            yield return WaitFor(() => Vector3.Distance(Flat(tower.Position), Flat(target)) < 0.02f, "the tower to follow the moved card");

            Services.Current.TryGet(out ISoundPlayer sounds);
            var soundsBefore = ((ProceduralSoundPlayer)sounds).PlayedCount;
            Assert.That(defense.StartOrNextWave(), Is.True);
            Time.timeScale = 4f;
            yield return WaitFor(() => _flow.State == AppState.Results, "the five waves", 150f, () => Defend(defense));
            Time.timeScale = 1f;

            Assert.That(defense.Game.LastResult.Won, Is.True, $"core {defense.Game.CoreHealth}, wave {defense.Game.Wave}");
            Services.Current.TryGet(out ModeResults results);
            Assert.That(results.Headline, Is.EqualTo("The Core held!"));
            Assert.That(((ProceduralSoundPlayer)sounds).PlayedCount, Is.GreaterThan(soundsBefore), "shots and hits made sounds");
            yield return BackToMenu();
        }

        [UnityTest]
        public IEnumerator FreeBuilderDropsAPropOntoAMarkerCardBoxAndMarksAnObject()
        {
            yield return Enter(GameMode.FreeBuilder);
            var builder = Object.FindFirstObjectByType<BuilderController>();
            var card = Desk().Cards[0];

            PropDefinition crate = null;
            foreach (var p in builder.Catalog.Props)
                if (p.Dynamic)
                {
                    crate = p;
                    break;
                }

            Assert.That(crate, Is.Not.Null, "setup: a dynamic prop");
            var prop = builder.PlaceAt(crate, card.Base + Vector3.up * (card.ObjectHeight + 0.15f), 0f);
            Assert.That(prop, Is.Not.Null);
            yield return new WaitForSeconds(2.5f);
            Assert.That(prop.transform.position.y, Is.GreaterThan(card.ObjectHeight - 0.01f), "it rests on the card's box, not inside it");

            var tool = Object.FindFirstObjectByType<MarkObjectTool>();
            var before = ActiveObjects();
            tool.SetActive(true);
            tool.TapDesk(new Vector3(0.35f, 0f, -0.2f), Vector3.forward);
            yield return WaitFor(() => ActiveObjects() == before + 1, "the marked block to join the world");
            tool.SetActive(false);
            yield return BackToMenu();
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        static readonly Vector3[] BlasterSpots =
        {
            new Vector3(0.15f, 0f, -0.12f), new Vector3(-0.15f, 0f, -0.12f), new Vector3(0.3f, 0f, -0.1f), new Vector3(-0.32f, 0f, -0.1f),
            new Vector3(0f, 0f, -0.17f),
        };

        /// <summary>
        /// Skips the countdown, builds a blaster beside the route whenever coins allow and zaps the enemy nearest the
        /// Core, as an attentive player would.
        /// </summary>
        static void Defend(DefenseController defense)
        {
            var g = defense.Game;
            if (g.Phase == DefensePhase.Intermission) g.StartNextWave();
            for (var i = 0; i < BlasterSpots.Length && g.CanAfford(0) && g.TowerCount < g.Config.MaxTowers; i++)
                defense.PlaceTowerAt(0, BlasterSpots[i]);
            if (!g.ZapReady) return;
            var best = -1;
            var bestDistance = float.MaxValue;
            for (var i = 0; i < g.Enemies.Count; i++)
            {
                var e = g.Enemies[i];
                if (!e.Active) continue;
                var d = DefenseGame.PlanarDistance(e.Position, g.CorePosition);
                if (d >= bestDistance) continue;
                best = i;
                bestDistance = d;
            }

            if (best >= 0) g.ZapEnemy(best);
        }
    }
}
