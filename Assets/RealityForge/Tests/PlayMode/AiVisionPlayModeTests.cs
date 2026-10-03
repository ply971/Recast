using System;
using System.Collections;
using NUnit.Framework;
using RealityForge.Bootstrap;
using RealityForge.Core;
using RealityForge.Debugging;
using RealityForge.Perception;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>
    /// S2-T05 on the real scenes. The editor has no AR device, so perception runs its simulated scene. That still
    /// exercises the driver, tracker, fusion, AI Vision boxes, gizmos, the timing panel, pooling and teardown.
    /// </summary>
    public class AiVisionPlayModeTests
    {
        AppFlow _flow;
        SettingsService _settings;
        AiVisionMode _originalMode;
        bool _originalContrast;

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
            _originalMode = _settings.Current.aiVisionMode;
            _originalContrast = _settings.Current.highContrast;
            _settings.Update(s => s.aiVisionMode = AiVisionMode.Off);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_settings != null)
                _settings.Update(s =>
                {
                    s.aiVisionMode = _originalMode;
                    s.highContrast = _originalContrast;
                });

            foreach (var root in Object.FindObjectsByType<AppRoot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.Destroy(root.gameObject);
            yield return null;
            yield return null;
            yield return TestScenes.UnloadAll();
            Services.ResetForTests();
        }

        static IEnumerator WaitFor(Func<bool> condition, string what, float seconds = 15f)
        {
            var end = Time.realtimeSinceStartup + seconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out waiting for " + what);
                yield return null;
            }
        }

        IEnumerator EnterMode(GameMode mode)
        {
            Assert.That(_flow.SelectMode(mode), Is.True);
            yield return WaitFor(() => _flow.State == AppState.ModePlaying, "playing");
            yield return null;
        }

        static AiVisionView View() => Object.FindFirstObjectByType<AiVisionView>(FindObjectsInactive.Include);

        static AiVisionGizmos Gizmos() => Object.FindFirstObjectByType<AiVisionGizmos>(FindObjectsInactive.Include);

        [UnityTest]
        public IEnumerator PerceptionStaysIdleWhileAiVisionIsOffAndNothingNeedsIt()
        {
            yield return EnterMode(GameMode.FreeBuilder);
            yield return new WaitForSeconds(1.0f);

            Assert.That(Services.Current.TryGet<IPerceptionStatus>(out var status), Is.True);
            Assert.That(status.State, Is.EqualTo(PerceptionState.Idle));
            Assert.That(status.FramesSubmitted, Is.EqualTo(0));
            Assert.That(View().ActiveBoxCount, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator DemandFromAnotherSystemStartsPerceptionEvenWithAiVisionOff()
        {
            yield return EnterMode(GameMode.TinyWorld);
            Services.Current.TryGet<PerceptionDemand>(out var demand);
            Services.Current.TryGet<IPerceptionStatus>(out var status);

            var handle = demand.Acquire();
            yield return WaitFor(() => status.FramesSubmitted > 5, "frames to be submitted");
            handle.Dispose();

            var after = status.FramesSubmitted;
            yield return new WaitForSeconds(0.6f);
            Assert.That(status.FramesSubmitted, Is.EqualTo(after), "no consumer left, so the pipeline stops");
        }

        [UnityTest]
        public IEnumerator FullModeShowsBoxesIdsGizmosAndTimingsForTheSimulatedObjects()
        {
            yield return EnterMode(GameMode.FreeBuilder);
            _settings.Update(s => s.aiVisionMode = AiVisionMode.Full);

            Assert.That(Services.Current.TryGet<IObjectTracker>(out var tracker), Is.True);
            yield return WaitFor(() => tracker.ConfirmedCount == 3, "three confirmed tracks");
            yield return WaitFor(() => Services.Current.TryGet<ObservationStore>(out var st) && st.Count == 3, "three 3D observations");
            yield return new WaitForSeconds(0.3f);

            var view = View();
            Assert.That(view.Mode, Is.EqualTo(AiVisionMode.Full));
            Assert.That(view.ActiveBoxCount, Is.EqualTo(tracker.Tracks.Count));
            Assert.That(view.ActiveBoxCount, Is.GreaterThanOrEqualTo(3));
            Assert.That(Gizmos().ActiveCount, Is.EqualTo(3), "one 3D proxy per confirmed object");

            var texts = view.GetComponentInParent<Canvas>().GetComponentsInChildren<Text>(false);
            var joined = string.Join("\n", Array.ConvertAll(texts, t => t.text));
            Assert.That(joined, Does.Contain("bottle"));
            Assert.That(joined, Does.Contain("cup"));
            Assert.That(joined, Does.Contain("book"));
            Assert.That(joined, Does.Contain("#1"));
            Assert.That(joined, Does.Contain("tracked").Or.Contain("moving"));
            Assert.That(joined, Does.Contain("cm"), "Full mode shows distance");
            Assert.That(joined, Does.Contain("SIMULATED"), "simulated data is always labelled");
            Assert.That(joined, Does.Contain("Detector"));
        }

        [UnityTest]
        public IEnumerator DelayedModeEntryAndReentryUseTheCameraClockForTracksAndFusion()
        {
            // The AR source/pose history use application uptime, including time spent in menus.
            // A scene-local Stopwatch looked correct with mocks but produced negative latency on device.
            yield return new WaitForSecondsRealtime(1.1f);
            _settings.Update(s => s.aiVisionMode = AiVisionMode.Full);

            for (var cycle = 0; cycle < 2; cycle++)
            {
                var enteredAt = Time.realtimeSinceStartupAsDouble;
                yield return EnterMode(GameMode.FreeBuilder);
                Assert.That(Services.Current.TryGet<IObjectTracker>(out var tracker), Is.True);
                yield return WaitFor(() => tracker.ConfirmedCount == 3, "confirmed tracks on the shared clock");
                yield return WaitFor(() => Services.Current.TryGet<ObservationStore>(out var st) && st.Count == 3, "fused observations");

                var now = Time.realtimeSinceStartupAsDouble;
                Services.Current.TryGet<ObservationStore>(out var store);
                for (var i = 0; i < tracker.Tracks.Count; i++)
                {
                    var track = tracker.Tracks[i];
                    Assert.That(track.LastSeen, Is.InRange(enteredAt, now), "capture clock must include menu time, cycle " + cycle);
                    Assert.That(store.TryGet(track.TrackId, out var observation), Is.True);
                    Assert.That(observation.Timestamp, Is.InRange(enteredAt, now), "fusion must query the AR pose-history clock");
                }

                Services.Current.TryGet<PerformanceCounters>(out var counters);
                Assert.That(counters.Average(counters.Register("detect_latency_ms")), Is.GreaterThanOrEqualTo(0f));
                Assert.That(_flow.Pause(), Is.True);
                Assert.That(_flow.RequestReturnToMenu(), Is.True);
                Assert.That(_flow.ConfirmReturnToMenu(), Is.True);
                yield return WaitFor(() => SceneManager.GetSceneByName("MainMenu").isLoaded, "menu before re-entry");
                yield return new WaitForSecondsRealtime(0.2f);
            }
        }

        [UnityTest]
        public IEnumerator EachModeShowsOnlyItsOwnDetail()
        {
            yield return EnterMode(GameMode.FreeBuilder);
            Services.Current.TryGet<IObjectTracker>(out var tracker);

            _settings.Update(s => s.aiVisionMode = AiVisionMode.Labels);
            yield return WaitFor(() => tracker.ConfirmedCount == 3, "tracks");
            yield return new WaitForSeconds(0.3f);
            var texts = Array.ConvertAll(View().GetComponentInParent<Canvas>().GetComponentsInChildren<Text>(false), t => t.text);
            var labels = string.Join("\n", texts);
            Assert.That(labels, Does.Contain("bottle"));
            Assert.That(labels, Does.Not.Contain("#"), "Labels mode has no track IDs");
            Assert.That(Gizmos().ActiveCount, Is.EqualTo(0));
            Assert.That(View().GetComponentInParent<Canvas>().transform.Find("TimingPanel").gameObject.activeSelf, Is.False);

            _settings.Update(s => s.aiVisionMode = AiVisionMode.LabelsAndIds);
            yield return new WaitForSeconds(0.3f);
            var withIds = string.Join("\n", Array.ConvertAll(View().GetComponentInParent<Canvas>().GetComponentsInChildren<Text>(false), t => t.text));
            Assert.That(withIds, Does.Contain("#"));
            Assert.That(Gizmos().ActiveCount, Is.EqualTo(0));

            _settings.Update(s => s.aiVisionMode = AiVisionMode.Off);
            yield return null;
            Assert.That(View().ActiveBoxCount, Is.EqualTo(0));
            Assert.That(Gizmos().ActiveCount, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator DetectionBoxCenterLeavesTheCameraVisible()
        {
            yield return EnterMode(GameMode.FreeBuilder);
            _settings.Update(s => s.aiVisionMode = AiVisionMode.LabelsAndIds);
            yield return WaitFor(() => View().ActiveBoxCount > 0, "a detection box");
            yield return null;
            Canvas.ForceUpdateCanvases();

            var box = View().GetComponentInParent<Canvas>().transform.Find("Boxes").GetChild(0);
            var rect = ((RectTransform)box).rect;
            var sample = rect.center + new Vector2(rect.width * 0.1f, rect.height * 0.07f);
            var renderedMesh = box.GetComponent<Graphic>().canvasRenderer.GetMesh();
            Assert.That(renderedMesh, Is.Not.Null);
            var mesh = Object.Instantiate(renderedMesh);
            try
            {
                var vertices = mesh.vertices;
                var colors = mesh.colors32;
                var triangles = mesh.triangles;
                var covered = false;
                for (var i = 0; i < triangles.Length; i += 3)
                {
                    var a = (Vector2)vertices[triangles[i]];
                    var b = (Vector2)vertices[triangles[i + 1]];
                    var c = (Vector2)vertices[triangles[i + 2]];
                    var area = Cross(b - a, c - a);
                    if (Mathf.Abs(area) < 1e-5f) continue;
                    var u = Cross(b - sample, c - sample) / area;
                    var v = Cross(c - sample, a - sample) / area;
                    var w = 1f - u - v;
                    if (u < 0f || v < 0f || w < 0f) continue;
                    covered = true;
                    var alpha = u * colors[triangles[i]].a + v * colors[triangles[i + 1]].a + w * colors[triangles[i + 2]].a;
                    Assert.That(alpha, Is.InRange(1f, 32f), "Only the faint fill may cover the box interior, never an opaque outline copy.");
                }

                Assert.That(covered, Is.True, "The test must inspect a rendered fill, not an empty mesh.");
            }
            finally
            {
                Object.Destroy(mesh);
            }
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        [UnityTest]
        public IEnumerator HighContrastWidensTheOutlinesAndTheOverlayNeverGrowsItsPool()
        {
            yield return EnterMode(GameMode.FreeBuilder);
            Services.Current.TryGet<IObjectTracker>(out var tracker);
            _settings.Update(s => s.aiVisionMode = AiVisionMode.LabelsAndIds);
            yield return WaitFor(() => tracker.ConfirmedCount == 3, "tracks");
            yield return new WaitForSeconds(0.2f);

            var view = View();
            var poolBefore = view.GetComponentInParent<Canvas>().GetComponentsInChildren<DetectionBoxGraphic>(true).Length;
            var normal = Array.Find(view.GetComponentInParent<Canvas>().GetComponentsInChildren<DetectionBoxGraphic>(false), o => o.gameObject.activeSelf);
            var normalWidth = normal.OutlineWidth;

            _settings.Update(s => s.highContrast = true);
            yield return new WaitForSeconds(0.3f);
            Assert.That(normal.OutlineWidth, Is.GreaterThan(normalWidth));

            yield return new WaitForSeconds(1.5f);
            Assert.That(view.GetComponentInParent<Canvas>().GetComponentsInChildren<DetectionBoxGraphic>(true).Length, Is.EqualTo(poolBefore), "the widget pool never grows");
            Assert.That(view.PoolSize, Is.EqualTo(AiVisionView.MaxBoxes));
        }

        [UnityTest]
        public IEnumerator EnteringAndLeavingWithAiVisionOnTwentyTimesLeavesNothingBehind()
        {
            _settings.Update(s => s.aiVisionMode = AiVisionMode.Full);
            var flowBaseline = _flow.SubscriberCount;

            for (var i = 0; i < 20; i++)
            {
                var label = "cycle " + i;
                yield return EnterMode(i % 2 == 0 ? GameMode.FreeBuilder : GameMode.RealityDefense);
                Assert.That(Object.FindObjectsByType<PerceptionDriver>(FindObjectsSortMode.None).Length, Is.EqualTo(1), label);
                Assert.That(Services.Current.TryGet<IObjectTracker>(out _), Is.True, label);

                Assert.That(_flow.Pause(), Is.True, label);
                Assert.That(_flow.RequestReturnToMenu(), Is.True, label);
                Assert.That(_flow.ConfirmReturnToMenu(), Is.True, label);
                yield return WaitFor(() => SceneManager.GetSceneByName("MainMenu").isLoaded, label + " menu");
                yield return null;

                Assert.That(Object.FindObjectsByType<PerceptionDriver>(FindObjectsSortMode.None).Length, Is.EqualTo(0), label + ": driver gone");
                Assert.That(Services.Current.TryGet<IObjectTracker>(out _), Is.False, label + ": tracker unregistered");
                Assert.That(Services.Current.TryGet<ObservationStore>(out _), Is.False, label + ": store unregistered");
                Assert.That(Services.Current.TryGet<IPerceptionStatus>(out _), Is.False, label + ": status unregistered");
                Assert.That(Services.Current.TryGet<IViewProjector>(out _), Is.False, label + ": projector unregistered");
                Assert.That(Gizmos().ActiveCount, Is.EqualTo(0), label + ": gizmos hidden");
                Assert.That(View().ActiveBoxCount, Is.EqualTo(0), label + ": boxes hidden");
                Assert.That(_flow.SubscriberCount, Is.EqualTo(flowBaseline), label + ": flow subscribers");
            }
        }
    }
}
