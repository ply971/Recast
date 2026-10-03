using System;
using System.Collections;
using NUnit.Framework;
using RealityForge.Bootstrap;
using RealityForge.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>
    /// S1-T03 acceptance: every menu route works, and repeated enter/exit cycles do not leak managers,
    /// cameras or event subscriptions. Uses the real generated scenes and the real scene loader.
    /// </summary>
    public class MenuRouteCycleTests
    {
        const float StepTimeout = 15f;

        AppFlow _flow;
        SettingsService _settings;

        static readonly GameMode[] AllModes =
        {
            GameMode.FreeBuilder, GameMode.TinyWorld, GameMode.RealityDefense, GameMode.RealityPuzzle,
        };

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Services.ResetForTests();
            SceneManager.LoadScene("Bootstrap", LoadSceneMode.Single);
            yield return WaitFor(() => Services.Current.TryGet<AppFlow>(out _flow) && SceneLoaded(SceneModeLoader.MenuScene), "menu to appear");
            Services.Current.TryGet(out _settings);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var root in Object.FindObjectsByType<AppRoot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.Destroy(root.gameObject);
            yield return null;
            yield return null;
            yield return TestScenes.UnloadAll();
            Services.ResetForTests();
        }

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

        static int LoadedSceneCountNamed(string prefix)
        {
            var n = 0;
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s.isLoaded && s.name.StartsWith(prefix)) n++;
            }
            return n;
        }

        [UnityTest]
        public IEnumerator BootstrapStartsInMainMenuWithOneRootAndOneCamera()
        {
            Assert.That(_flow.State, Is.EqualTo(AppState.MainMenu));
            Assert.That(AppRoot.LiveInstanceCount, Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(_settings, Is.Not.Null);
            yield return null;
        }

        [UnityTest]
        public IEnumerator EveryRouteEntersAndLeavesTwentyTimesWithoutLeaks()
        {
            var flowBaseline = _flow.SubscriberCount;
            var settingsBaseline = _settings.SubscriberCount;
            var cameraBaseline = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Length;

            foreach (var mode in AllModes)
            {
                for (var cycle = 0; cycle < 20; cycle++)
                {
                    var label = $"{mode} cycle {cycle}";
                    Assert.That(_flow.SelectMode(mode), Is.True, label);
                    yield return WaitFor(() => _flow.State == AppState.ModePlaying, label + " to start playing");

                    var modeScene = SceneModeLoader.SceneNameFor(mode);
                    Assert.That(SceneLoaded(modeScene), Is.True, label + ": mode scene loaded");
                    Assert.That(SceneLoaded(SceneModeLoader.MenuScene), Is.False, label + ": menu scene unloaded");
                    Assert.That(LoadedSceneCountNamed("Mode_"), Is.EqualTo(1), label + ": exactly one mode scene");
                    Assert.That(AppRoot.LiveInstanceCount, Is.EqualTo(1), label + ": one app root");
                    Assert.That(Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Length, Is.EqualTo(1), label + ": one camera");
                    Assert.That(Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length, Is.EqualTo(1), label + ": one audio listener");
                    Assert.That(Services.Current.TryGet<ISessionProvider>(out _), Is.True, label + ": session provider registered");
                    Assert.That(Services.Current.TryGet<IPlaneProvider>(out _), Is.True, label + ": plane provider registered");
                    Assert.That(Services.Current.TryGet<ICameraPermission>(out _), Is.True, label + ": permission provider registered");
                    Assert.That(Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)[0].CompareTag("MainCamera"), Is.True, label + ": AR camera is the main camera");

                    Assert.That(_flow.Pause(), Is.True, label + ": pause");
                    Assert.That(_flow.RequestReturnToMenu(), Is.True, label + ": request return");
                    Assert.That(_flow.ConfirmReturnToMenu(), Is.True, label + ": confirm return");
                    yield return WaitFor(() => SceneLoaded(SceneModeLoader.MenuScene) && LoadedSceneCountNamed("Mode_") == 0, label + " to return to menu");
                    yield return null;

                    Assert.That(_flow.State, Is.EqualTo(AppState.MainMenu), label);
                    Assert.That(Services.Current.TryGet<ISessionProvider>(out _), Is.False, label + ": session provider unregistered");
                    Assert.That(Services.Current.TryGet<IPlaneProvider>(out _), Is.False, label + ": plane provider unregistered");
                    Assert.That(Services.Current.TryGet<ICameraPermission>(out _), Is.False, label + ": permission provider unregistered");
                    Assert.That(_flow.SubscriberCount, Is.EqualTo(flowBaseline), label + ": flow subscribers");
                    Assert.That(_settings.SubscriberCount, Is.EqualTo(settingsBaseline), label + ": settings subscribers");
                    Assert.That(Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Length, Is.EqualTo(cameraBaseline), label + ": cameras");
                }
            }
        }

        [UnityTest]
        public IEnumerator ModeShellStartsArAndFallsBackCleanlyWithoutArSupport()
        {
            Assert.That(_flow.SelectMode(GameMode.FreeBuilder), Is.True);
            yield return WaitFor(() => _flow.State == AppState.ModePlaying, "playing");

            Assert.That(Services.Current.TryGet<ISessionProvider>(out var session), Is.True);
            // The editor has no AR device, so the session ends up unsupported and the shell shows its own screen.
            yield return WaitFor(() => session.Status == SessionStatus.Unsupported || session.Status == SessionStatus.Failed, "unsupported status");

            var blocking = GameObject.Find("ArBlockingOverlay");
            Assert.That(blocking, Is.Not.Null, "blocking overlay exists");
            yield return WaitFor(() => GameObject.Find("ArBlockingOverlay") != null, "overlay lookup");
            var overlay = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.That(overlay.Length, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator BackButtonWalksCloseModalThenPauseThenMenuConfirmation()
        {
            Assert.That(_flow.HandleBack(), Is.EqualTo(BackResult.ExitConfirmShown));
            Assert.That(_flow.HandleBack(), Is.EqualTo(BackResult.ClosedModal));

            Assert.That(_flow.SelectMode(GameMode.TinyWorld), Is.True);
            yield return WaitFor(() => _flow.State == AppState.ModePlaying, "playing");

            Assert.That(_flow.HandleBack(), Is.EqualTo(BackResult.Paused));
            Assert.That(_flow.HandleBack(), Is.EqualTo(BackResult.ReturnConfirmShown));
            Assert.That(_flow.HandleBack(), Is.EqualTo(BackResult.ClosedModal));
            Assert.That(_flow.State, Is.EqualTo(AppState.Paused));
            yield return null;
        }

        [UnityTest]
        public IEnumerator RestartReloadsTheModeWithoutDuplicatingScenes()
        {
            Assert.That(_flow.SelectMode(GameMode.RealityDefense), Is.True);
            yield return WaitFor(() => _flow.State == AppState.ModePlaying, "playing");
            _flow.Pause();
            Assert.That(_flow.RestartMode(), Is.True);
            yield return WaitFor(() => _flow.State == AppState.ModePlaying, "playing again");
            Assert.That(LoadedSceneCountNamed("Mode_"), Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator SettingsPersistThroughTheSavedFile()
        {
            var original = _settings.Current.reduceMotion;
            _settings.Update(s => s.reduceMotion = !original);
            var reloaded = new SettingsService(new FileSettingsStorage(System.IO.Path.Combine(Application.persistentDataPath, "settings.json")));
            reloaded.Load();
            Assert.That(reloaded.Current.reduceMotion, Is.EqualTo(!original));
            _settings.Update(s => s.reduceMotion = original);
            yield return null;
        }
    }
}
