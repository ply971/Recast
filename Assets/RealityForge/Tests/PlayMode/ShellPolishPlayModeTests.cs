using System;
using System.Collections;
using NUnit.Framework;
using RealityForge.Audio;
using RealityForge.Bootstrap;
using RealityForge.Core;
using RealityForge.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>
    /// S7-T04: the product shell on the real generated scenes: the menu without Reality Puzzle, the mode intro card
    /// with "don't show again", settings that hide developer items, and the code-generated sounds.
    /// </summary>
    public class ShellPolishPlayModeTests
    {
        const float StepTimeout = 15f;

        AppFlow _flow;
        SettingsService _settings;
        bool _debugBefore;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Services.ResetForTests();
            SceneManager.LoadScene("Bootstrap", LoadSceneMode.Single);
            yield return WaitFor(() => Services.Current.TryGet(out _flow) && SceneLoaded(SceneModeLoader.MenuScene), "menu to appear");
            Services.Current.TryGet(out _settings);
            _debugBefore = _settings.Current.debugOverlayEnabled;
            ForgetIntros();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_settings != null)
            {
                ForgetIntros();
                _settings.Update(s => s.debugOverlayEnabled = _debugBefore);
            }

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

        static IEnumerator WaitFor(Func<bool> condition, string what)
        {
            var end = Time.realtimeSinceStartup + StepTimeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out waiting for " + what);
                yield return null;
            }
        }

        IEnumerator Enter(GameMode mode)
        {
            Assert.That(_flow.SelectMode(mode), Is.True);
            yield return WaitFor(() => _flow.State == AppState.ModePlaying, mode + " playing");
            yield return null;
        }

        IEnumerator BackToMenu()
        {
            Assert.That(_flow.Pause(), Is.True);
            Assert.That(_flow.RequestReturnToMenu(), Is.True);
            Assert.That(_flow.ConfirmReturnToMenu(), Is.True);
            yield return WaitFor(() => _flow.State == AppState.MainMenu && SceneLoaded(SceneModeLoader.MenuScene), "menu");
            yield return null;
        }

        static ModeIntroView Intro() => Object.FindFirstObjectByType<ModeIntroView>(FindObjectsInactive.Include);

        [UnityTest]
        public IEnumerator TheMenuOffersThreeModesAndNoPuzzle()
        {
            Assert.That(GameObject.Find("FreeBuilder"), Is.Not.Null);
            Assert.That(GameObject.Find("TinyWorld"), Is.Not.Null);
            Assert.That(GameObject.Find("RealityDefense"), Is.Not.Null);
            Assert.That(GameObject.Find("RealityPuzzle"), Is.Null, "Reality Puzzle is cut");
#if UNITY_EDITOR
            foreach (var s in UnityEditor.EditorBuildSettings.scenes) Assert.That(s.path, Does.Not.Contain("Puzzle"), "no Puzzle scene in the build");
#endif
            yield return null;
        }

        [UnityTest]
        public IEnumerator EachModeOpensWithItsIntroAndDontShowAgainSticks()
        {
            foreach (var mode in new[] { GameMode.FreeBuilder, GameMode.TinyWorld, GameMode.RealityDefense })
            {
                yield return Enter(mode);
                var intro = Intro();
                Assert.That(intro, Is.Not.Null, mode + ": intro in the scene");
                Assert.That(intro.Mode, Is.EqualTo(mode));
                Assert.That(intro.Showing, Is.True, mode + ": intro shows on entry");
                Assert.That(GameObject.Find("FinishDebug"), Is.Null, mode + ": no debug Finish button");

                _flow.Pause();
                yield return null;
                Assert.That(intro.Showing, Is.False, mode + ": the pause menu hides the card");
                _flow.Resume();
                yield return null;
                Assert.That(intro.Showing, Is.True, mode + ": back after resume");
                yield return BackToMenu();
            }

            yield return Enter(GameMode.TinyWorld);
            var card = Intro();
            var toggle = GameObject.Find("DontShowAgain").GetComponent<UnityEngine.UI.Toggle>();
            toggle.isOn = true;
            for (var i = 0; i < ModeIntroView.StepCount; i++) card.Next();
            Assert.That(card.Showing, Is.False, "Play closes the card");
            Assert.That(_settings.Current.completedTutorials, Does.Contain(ModeIntroView.KeyFor(GameMode.TinyWorld)));
            yield return BackToMenu();

            yield return Enter(GameMode.TinyWorld);
            Assert.That(Intro().Showing, Is.False, "not shown again");
            yield return BackToMenu();

            yield return Enter(GameMode.RealityDefense);
            Assert.That(Intro().Showing, Is.True, "other modes keep their intro");
            yield return BackToMenu();
        }

        [UnityTest]
        public IEnumerator SettingsHideDeveloperItemsUnlessTheDebugOverlayIsOn()
        {
            _settings.Update(s => s.debugOverlayEnabled = false);
            Assert.That(_flow.OpenSettings(), Is.True);
            yield return null;
            var model = GameObject.Find("DetectorModel");
            Assert.That(model, Is.Null, "the detector model is a developer item");
            Assert.That(GameObject.Find("AiObjects"), Is.Null, "AI objects in game is a developer item since S7-T06");

            // S7-T06: Play area is a player setting; the button cycles Desk and Ground and says which is on.
            var playArea = GameObject.Find("PlayArea");
            Assert.That(playArea, Is.Not.Null, "Play area is a player setting");
            var areaBefore = _settings.Current.playArea;
            playArea.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.That(_settings.Current.playArea, Is.Not.EqualTo(areaBefore), "the button changes the play area");
            Assert.That(playArea.GetComponentInChildren<UnityEngine.UI.Text>().text, Is.EqualTo(SettingsView.Label(_settings.Current.playArea)));
            _settings.Update(s => s.playArea = areaBefore);

            _settings.Update(s => s.debugOverlayEnabled = true);
            yield return null;
            Assert.That(GameObject.Find("DetectorModel"), Is.Not.Null);
            Assert.That(GameObject.Find("ExportLog"), Is.Not.Null);

            // With every item showing, the list still ends above the Reset and Close buttons.
            Canvas.ForceUpdateCanvases();
            var corners = new Vector3[4];
            ((RectTransform)GameObject.Find("ExportStatus").transform).GetWorldCorners(corners);
            var listBottom = corners[0].y;
            ((RectTransform)GameObject.Find("Reset").transform).GetWorldCorners(corners);
            Assert.That(listBottom, Is.GreaterThanOrEqualTo(corners[1].y), "the settings list overlaps the bottom buttons");

            var aiObjects = GameObject.Find("AiObjects").GetComponent<UnityEngine.UI.Toggle>();
            var before = _settings.Current.aiObjectsInGame;
            aiObjects.isOn = !before;
            Assert.That(_settings.Current.aiObjectsInGame, Is.EqualTo(!before), "the toggle changes the setting");
            aiObjects.isOn = before;
            _flow.CloseModal();
            yield return null;
        }

        [UnityTest]
        public IEnumerator SoundsAreGeneratedAndThrottled()
        {
            Assert.That(Services.Current.TryGet(out ISoundPlayer registered), Is.True, "the app root registers a sound player");
            var player = (ProceduralSoundPlayer)registered;
            var before = player.PlayedCount;
            var volume = _settings.Current.masterVolume;
            _settings.Update(s => s.masterVolume = 1f);
            try
            {
                foreach (SoundId id in Enum.GetValues(typeof(SoundId))) player.Play(id);
                Assert.That(player.PlayedCount - before, Is.EqualTo(Enum.GetValues(typeof(SoundId)).Length), "every sound plays");
                player.Play(SoundId.MarkerFound);
                Assert.That(player.PlayedCount - before, Is.EqualTo(Enum.GetValues(typeof(SoundId)).Length), "a repeat inside the gap is dropped");

                _settings.Update(s => s.masterVolume = 0f);
                yield return new WaitForSecondsRealtime(0.9f);
                var muted = player.PlayedCount;
                player.Play(SoundId.Win);
                Assert.That(player.PlayedCount, Is.EqualTo(muted), "volume zero plays nothing");
            }
            finally
            {
                _settings.Update(s => s.masterVolume = volume);
            }
        }
    }
}
