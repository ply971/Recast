using System.Collections;
using System.IO;
using NUnit.Framework;
using RealityForge.Bootstrap;
using RealityForge.Core;
using RealityForge.Debugging;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>S1-T05 acceptance on the real scenes: overlay toggles, logs carry context, export names the build.</summary>
    public class DiagnosticsPlayModeTests
    {
        AppFlow _flow;
        SettingsService _settings;
        bool _originalOverlay;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Services.ResetForTests();
            Log.ResetForTests();
            SceneManager.LoadScene("Bootstrap", LoadSceneMode.Single);
            var end = Time.realtimeSinceStartup + 15f;
            while (!Services.Current.TryGet(out _flow) || !SceneManager.GetSceneByName("MainMenu").isLoaded)
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out waiting for the menu.");
                yield return null;
            }

            Services.Current.TryGet(out _settings);
            _originalOverlay = _settings.Current.debugOverlayEnabled;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_settings != null) _settings.Update(s => s.debugOverlayEnabled = _originalOverlay);
            foreach (var root in Object.FindObjectsByType<AppRoot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.Destroy(root.gameObject);
            yield return null;
            yield return null;
            yield return TestScenes.UnloadAll();
            Services.ResetForTests();
        }

        [UnityTest]
        public IEnumerator OverlayIsOffByDefaultOnAFreshSettingsObject()
        {
            Assert.That(new AppSettings().debugOverlayEnabled, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator OverlayFollowsTheSettingAndShowsBuildAndFps()
        {
            var overlay = Object.FindFirstObjectByType<DebugOverlayView>(FindObjectsInactive.Include);
            Assert.That(overlay, Is.Not.Null, "overlay exists in the Bootstrap scene");

            _settings.Update(s => s.debugOverlayEnabled = false);
            yield return null;
            Assert.That(overlay.IsShown, Is.False);

            _settings.Update(s => s.debugOverlayEnabled = true);
            yield return new WaitForSeconds(0.7f);
            Assert.That(overlay.IsShown, Is.True);

            var text = overlay.GetComponentInParent<Canvas>().GetComponentInChildren<Text>().text;
            Assert.That(text, Does.Contain("FPS"));
            Assert.That(text, Does.Contain("Build " + BuildMetadata.Current.ShortHash));
            Assert.That(text, Does.Contain("State MainMenu"));

            _settings.Update(s => s.debugOverlayEnabled = false);
            yield return null;
            Assert.That(overlay.IsShown, Is.False);
        }

        [UnityTest]
        public IEnumerator FrameTimeIsSampledEveryFrame()
        {
            Assert.That(Services.Current.TryGet<PerformanceCounters>(out var counters), Is.True);
            var before = counters.SampleCount(counters.FrameMs);
            yield return null;
            yield return null;
            yield return null;
            Assert.That(counters.SampleCount(counters.FrameMs), Is.GreaterThan(before));
            Assert.That(counters.Average(counters.FrameMs), Is.GreaterThan(0f));
        }

        [UnityTest]
        public IEnumerator StateChangesAreLoggedWithCategoryAndContext()
        {
            Assert.That(_flow.SelectMode(GameMode.TinyWorld), Is.True);
            var end = Time.realtimeSinceStartup + 15f;
            while (_flow.State != AppState.ModePlaying)
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out entering the mode.");
                yield return null;
            }

            var text = Log.Ring.ToText();
            Assert.That(text, Does.Contain("[Info   ] [App    ] state MainMenu -> ModeLoading (TinyWorld)"));
            Assert.That(text, Does.Contain("state ModeLoading -> ModePlaying (TinyWorld)"));
            Assert.That(text, Does.Contain("[AR     ]"));
        }

        [UnityTest]
        public IEnumerator ExportedLogNamesTheBuildAndKeepsSessionContext()
        {
            _flow.SelectMode(GameMode.RealityDefense);
            var end = Time.realtimeSinceStartup + 15f;
            while (_flow.State != AppState.ModePlaying)
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out entering the mode.");
                yield return null;
            }

            var dir = Path.Combine(Application.temporaryCachePath, "rf-export-test-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var path = LogExporter.Export(Log.Ring, dir, BuildMetadata.Current, LogExporter.DeviceInfo());
                var text = File.ReadAllText(path);
                Assert.That(text, Does.Contain("build: " + BuildMetadata.Current.ShortHash));
                Assert.That(text, Does.Contain("RealityForge started"));
                Assert.That(text, Does.Contain("(RealityDefense)"));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
