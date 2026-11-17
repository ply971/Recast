using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using RealityForge.Bootstrap;
using RealityForge.Core;
using RealityForge.Perception;
using RealityForge.PhysicsProxies;
using RealityForge.SimLab;
using RealityForge.WorldModel;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Management;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.SimLab
{
    /// <summary>
    /// Starts the real app in the virtual test room: Bootstrap, XR Simulation, Free Builder with AI Vision on, and
    /// optionally a phone emulation wrapped around the detector. Tears all of it down again. Needs a GPU and the SimLab
    /// models; otherwise tests report themselves ignored. Simulation results are never device evidence.
    /// </summary>
    [Category("SimLab")]
    [PrebuildSetup("RealityForge.Tests.SimLab.Editor.SimLabTestSetup")]
    [PostBuildCleanup("RealityForge.Tests.SimLab.Editor.SimLabTestSetup")]
    public abstract class SimLabFixture
    {
        const float StepTimeout = 30f;

        /// <summary>Provisional, from the first SimLab runs (cup and bottle within 5 cm). Revisit with the report baseline.</summary>
        protected const float PlacementTolerance = 0.10f;

        AppFlow _flow;
        SettingsService _settings;
        AiVisionMode _savedVision;
        TrackingModel _savedModel;
        bool _savedFlipX;
        bool _savedFlipY;
        bool _savedAiObjects;
        bool _savedRunInBackground;
        bool _started;
        readonly List<GameObject> _spawned = new List<GameObject>();

        /// <summary>Phone emulation for the detector, or null to run it at editor speed.</summary>
        protected virtual PhoneEmulationProfile Emulation => null;

        /// <summary>Tracking model the app runs with during the test. The player's own setting is restored afterwards.</summary>
        protected virtual TrackingModel Model => TrackingModel.Legacy;

        /// <summary>The emulating detector once perception started, when Emulation is set.</summary>
        protected EmulatedPhoneDetector Emulator { get; private set; }

        protected SimLabRoom Room => SimLabRoom.Active;

        /// <summary>One line for the report: what this run simulated.</summary>
        protected string Conditions =>
            "XR Simulation room, " + (Emulation != null
                ? Emulation.Name + " emulation (" + Emulation.MaxHz.ToString("0", CultureInfo.InvariantCulture) + " Hz, "
                  + (Emulation.LatencySeconds * 1000f).ToString("0", CultureInfo.InvariantCulture) + " ms, jitter "
                  + Emulation.BoxJitterPixels.ToString("0", CultureInfo.InvariantCulture) + " px + "
                  + (Emulation.ScaleJitter * 100f).ToString("0", CultureInfo.InvariantCulture) + "%, drop "
                  + (Emulation.DropRate * 100f).ToString("0", CultureInfo.InvariantCulture) + "%, "
                  + (Emulation.StallSeconds * 1000f).ToString("0", CultureInfo.InvariantCulture) + " ms stall per "
                  + Emulation.StallPeriodSeconds.ToString("0", CultureInfo.InvariantCulture) + " s, seed " + Emulation.Seed + ")"
                : "detector at editor speed") + ", depth " + DepthState() + ", tracking model " + Model;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("SimLab renders the room, so it needs a GPU: run Tools/run-unity.ps1 -Tests PlayMode -WithGraphics.");
            if (!UnityEditor.SessionState.GetBool("RealityForge.SimLab.Active", false))
                Assert.Ignore("SimLab models are not installed: python Tools/sim_assets.py");

            _started = true;
            _savedRunInBackground = Application.runInBackground;
            Application.runInBackground = true;

            var profile = Emulation;
            Emulator = null;
            PerceptionDriver.EditorDetectorDecorator = profile == null ? null : (Func<IObjectDetector, IObjectDetector>)(inner =>
            {
                Emulator = new EmulatedPhoneDetector(inner, profile);
                return Emulator;
            });

            Services.ResetForTests();
            SceneManager.LoadScene("Bootstrap", LoadSceneMode.Single);
            yield return WaitFor(() => Services.Current.TryGet(out _flow) && _flow.State == AppState.MainMenu, "the main menu");
            Services.Current.TryGet(out _settings);

            var manager = XRGeneralSettings.Instance.Manager;
            manager.InitializeLoaderSync();
            Assert.That(manager.activeLoader, Is.Not.Null, "XR Simulation loader");
            manager.StartSubsystems();

            _savedVision = _settings.Current.aiVisionMode;
            _savedModel = _settings.Current.trackingModel;
            _savedFlipX = _settings.Current.debugFlipImageX;
            _savedFlipY = _settings.Current.debugFlipImageY;
            _savedAiObjects = _settings.Current.aiObjectsInGame;
            var model = Model;
            _settings.Update(s =>
            {
                s.aiVisionMode = AiVisionMode.Full;
                s.aiObjectsInGame = true;
                s.trackingModel = model;
                s.debugFlipImageX = false;
                s.debugFlipImageY = false;
            });

            Assert.That(_flow.SelectMode(GameMode.FreeBuilder), Is.True);
            yield return WaitFor(() => _flow.State == AppState.ModePlaying && SimLabRoom.Active != null,
                () => "Free Builder in the test room (app " + _flow.State + ", room " + (SimLabRoom.Active != null) + ", AR session "
                    + UnityEngine.XR.ARFoundation.ARSession.state + ", loader " + (manager.activeLoader != null ? manager.activeLoader.name : "none") + ")");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            PerceptionDriver.EditorDetectorDecorator = null;
            if (!_started) yield break;
            _started = false;

            foreach (var go in _spawned)
                if (go != null) Object.Destroy(go);
            _spawned.Clear();

            _settings?.Update(s =>
            {
                s.aiVisionMode = _savedVision;
                s.aiObjectsInGame = _savedAiObjects;
                s.trackingModel = _savedModel;
                s.debugFlipImageX = _savedFlipX;
                s.debugFlipImageY = _savedFlipY;
            });

            var manager = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
            if (manager != null && manager.activeLoader != null)
            {
                manager.StopSubsystems();
                manager.DeinitializeLoader();
            }

            foreach (var root in Object.FindObjectsByType<AppRoot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.Destroy(root.gameObject);
            yield return null;
            yield return null;
            yield return UnloadAllScenes();
            Services.ResetForTests();
            Application.runInBackground = _savedRunInBackground;
        }

        /// <summary>Starts a scorer that samples every frame until the returned flag is turned off.</summary>
        protected GroundTruthScorer StartScoring(out SamplingFlag sampling)
        {
            Assert.That(Services.Current.TryGet(out IRealityWorld world), Is.True, "world model");
            Services.Current.TryGet(out IProxyProvider proxies);
            Services.Current.TryGet(out PerformanceCounters counters);
            var classes = ClassMap.LoadFromResources();
            var scorer = new GroundTruthScorer(Room, world, proxies, counters, Camera.main, label => Tracks(classes, label));
            sampling = new SamplingFlag { On = true };
            Room.StartCoroutine(SampleEveryFrame(scorer, sampling));
            return scorer;
        }

        protected sealed class SamplingFlag
        {
            public bool On;
        }

        static IEnumerator SampleEveryFrame(GroundTruthScorer scorer, SamplingFlag flag)
        {
            var start = Time.timeAsDouble;
            while (flag.On)
            {
                scorer.Sample(Time.timeAsDouble - start);
                yield return null;
            }
        }

        static string DepthState() =>
            Services.Current.TryGet(out IDepthProvider depth) && depth != null && depth.IsAvailable ? "available" : "unavailable";

        static bool Tracks(ClassMap classes, string label)
        {
            if (classes == null) return true;
            foreach (var c in classes.classes)
                if (c.label == label) return true;
            return false;
        }

        protected static bool InTolerance(float error) => error >= 0f && error < PlacementTolerance;

        protected float ProxyError(int stableId, SimLabObject obj)
        {
            if (!Services.Current.TryGet(out IProxyProvider proxies) || stableId <= 0 || !proxies.TryGet(stableId, out var proxy)) return -1f;
            return Room.TryRoomToApp(obj.Center, out var truth) ? Vector3.Distance(proxy.Position, truth) : -1f;
        }

        protected static string Check(string what, bool passed, float measured) =>
            (passed ? "PASS " : "FAIL ") + what + " (measured " + measured.ToString("0.000", CultureInfo.InvariantCulture) + ")";

        protected GameObject DropBall(Vector3 position)
        {
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.transform.position = position;
            ball.transform.localScale = Vector3.one * 0.05f;
            ball.layer = PhysicsLayers.Virtual;
            ball.AddComponent<Rigidbody>().collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _spawned.Add(ball);
            return ball;
        }

        /// <summary>Entities, truths and planes, so a failed run shows where the app put things.</summary>
        protected void LogWorld()
        {
            if (!Services.Current.TryGet(out IRealityWorld world)) return;
            var sb = new System.Text.StringBuilder("[SimLab] world:");
            if (Services.Current.TryGet(out IPlaneProvider planes))
            {
                sb.Append(" planes=").Append(planes.PlaneCount);
                if (planes.TryGetSupportPlane(out var support)) sb.Append(" support y=").Append((-support.distance).ToString("0.00", CultureInfo.InvariantCulture));
            }

            Services.Current.TryGet(out IProxyProvider proxies);
            foreach (var e in world.Objects)
                sb.Append("\n  #").Append(e.StableId).Append(' ').Append(e.Label).Append(' ').Append(e.State).Append(' ').Append(e.Position.ToString("F2"))
                    .Append(" conf ").Append(e.Confidence.ToString("0.00", CultureInfo.InvariantCulture))
                    .Append(proxies != null && proxies.TryGet(e.StableId, out _) ? " proxy" : " no-proxy");
            foreach (var o in Room.Objects)
                if (o.IsDetectable && o.gameObject.activeInHierarchy && Room.TryRoomToApp(o.Center, out var truth))
                    sb.Append("\n  truth ").Append(o.Id).Append(' ').Append(truth.ToString("F2"));
            if (Services.Current.TryGet(out IObjectTracker tracker))
                foreach (var t in tracker.Tracks)
                    sb.Append("\n  track ").Append(t.TrackId).Append(' ').Append(t.Label).Append(' ').Append(t.State)
                        .Append(" exist ").Append(t.Existence.ToString("0.00", CultureInfo.InvariantCulture))
                        .Append(" hits ").Append(t.Hits).Append(" missed ").Append(t.MissedUpdates)
                        .Append(" box ").Append(t.Box.center.ToString("F2")).Append(" measured ").Append(t.MeasuredBox.center.ToString("F2"));
            if (Emulator != null)
                foreach (var d in Emulator.LastDelivered)
                    sb.Append("\n  detection ").Append(d.Label).Append(' ').Append(d.Confidence.ToString("0.00", CultureInfo.InvariantCulture))
                        .Append(" box ").Append(d.Box.center.ToString("F2")).Append(' ').Append(d.Box.size.ToString("F2"));
            if (Emulator != null)
                sb.Append("\n  emulation submitted ").Append(Emulator.Submitted).Append(" dropped ").Append(Emulator.DroppedDetections).Append(" stalls ").Append(Emulator.Stalls);
            Debug.Log(sb.ToString());
        }

        static IEnumerator WaitFor(Func<bool> condition, string what) => WaitFor(condition, () => what);

        static IEnumerator WaitFor(Func<bool> condition, Func<string> what)
        {
            var end = Time.realtimeSinceStartup + StepTimeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out waiting for " + what());
                yield return null;
            }
        }

        static IEnumerator UnloadAllScenes()
        {
            var empty = SceneManager.CreateScene("SimLabEmpty" + Time.frameCount);
            SceneManager.SetActiveScene(empty);
            var others = new List<Scene>();
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s != empty && s.isLoaded) others.Add(s);
            }

            foreach (var s in others)
            {
                var op = SceneManager.UnloadSceneAsync(s);
                if (op != null) yield return op;
            }
        }
    }
}
