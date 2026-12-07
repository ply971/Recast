using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using RealityForge.AR;
using RealityForge.Bootstrap;
using RealityForge.Core;
using RealityForge.Gameplay.Builder;
using RealityForge.Gameplay.Defense;
using RealityForge.Gameplay.TinyWorld;
using RealityForge.Shell;
using RealityForge.UI;
using RealityForge.WorldModel;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>
    /// Records the fallback demo video for the seminar: the menu, then Tiny World, Reality Defense and Free Builder played
    /// on the simulated desk with the real game code. Every rendered frame is saved as a numbered JPEG at a fixed 30 FPS
    /// game clock (Time.captureFramerate), plus captions.txt with the frame each caption starts at;
    /// any encoder (for example ffmpeg) joins them into a 30 FPS video. Runs only with RF_DEMO=1 and a graphics device. Output goes to
    /// RF_DEMO_OUT, else Docs/TestResults/DemoVideo. This is a simulation, not footage from the phone.
    /// </summary>
    public class DemoVideoTests
    {
        const int Fps = 30;
        const int Width = 1600;
        const int Height = 720;
        const float StepTimeout = 30f;

        AppFlow _flow;
        SettingsService _settings;
        string _out;
        RenderTexture _rt;
        Texture2D _frame;
        int _frameIndex;
        readonly StringBuilder _captions = new StringBuilder();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            if (Environment.GetEnvironmentVariable("RF_DEMO") != "1") Assert.Ignore("Demo video: run with RF_DEMO=1.");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Demo video: needs a graphics device.");
            _out = Environment.GetEnvironmentVariable("RF_DEMO_OUT");
            if (string.IsNullOrEmpty(_out)) _out = Path.Combine(Directory.GetCurrentDirectory(), "Docs", "TestResults", "DemoVideo");
            if (Directory.Exists(_out)) Directory.Delete(_out, true);
            Directory.CreateDirectory(_out);

            SimulatedDesk.Requested = true;
            Services.ResetForTests();
            SceneManager.LoadScene("Bootstrap", LoadSceneMode.Single);
            yield return WaitFor(() => Services.Current.TryGet(out _flow) && SceneLoaded(SceneModeLoader.MenuScene), "menu");
            Services.Current.TryGet(out _settings);
            ForgetIntros();
            _settings.Update(s =>
            {
                s.playArea = PlayArea.Desk;
                s.debugOverlayEnabled = false;
                s.aiVisionMode = AiVisionMode.Off;
            });
            _rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            _frame = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            Time.captureFramerate = Fps;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureFramerate = 0;
            Time.timeScale = 1f;
            SimulatedDesk.Requested = false;
            ReleaseCanvases();
            if (_settings != null) ForgetIntros();
            PlaySpace.Area = PlayArea.Desk;
            foreach (var root in Object.FindObjectsByType<AppRoot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.Destroy(root.gameObject);
            if (_rt != null)
            {
                _rt.Release();
                Object.Destroy(_rt);
            }

            if (_frame != null) Object.Destroy(_frame);
            yield return null;
            yield return null;
            yield return TestScenes.UnloadAll();
            Services.ResetForTests();
        }

        [UnityTest]
        public IEnumerator RecordDemo()
        {
            Caption("Recast: real objects shape the game  (simulated desk, real game code)");
            yield return Record(60);

            yield return TinyWorld();
            yield return Defense();
            yield return Builder();

            Caption("Recast");
            yield return Record(45);
            File.WriteAllText(Path.Combine(_out, "captions.txt"), _captions.ToString());
            Debug.Log("[Demo] " + _frameIndex + " frames written to " + _out);
        }

        // ---------------------------------------------------------------- scenes

        IEnumerator Enter(GameMode mode)
        {
            Assert.That(_flow.SelectMode(mode), Is.True);
            yield return WaitRecording(() => _flow.State == AppState.ModePlaying, mode + " playing");
            yield return Record(2);
            var intro = Object.FindFirstObjectByType<ModeIntroView>();
            if (intro != null && intro.Showing)
            {
                yield return Record(50);
                for (var i = 0; i < ModeIntroView.StepCount; i++)
                {
                    intro.Next();
                    yield return Record(i == ModeIntroView.StepCount - 1 ? 2 : 30);
                }
            }

            yield return WaitRecording(() => ActiveObjects() >= 2, "marker card blocks");
            yield return Record(20);
        }

        IEnumerator BackToMenu()
        {
            Time.timeScale = 1f;
            if (_flow.State == AppState.ModePlaying) Assert.That(_flow.Pause(), Is.True);
            Assert.That(_flow.RequestReturnToMenu(), Is.True);
            Assert.That(_flow.ConfirmReturnToMenu(), Is.True);
            yield return WaitRecording(() => _flow.State == AppState.MainMenu && SceneLoaded(SceneModeLoader.MenuScene), "menu");
            yield return Record(10);
        }

        IEnumerator TinyWorld()
        {
            Caption("Tiny World: blocks A and B are real objects with marker cards on them");
            yield return Enter(GameMode.TinyWorld);
            var world = Object.FindFirstObjectByType<TinyWorldController>();
            var desk = Desk();
            var card = desk.Cards[0];
            var start = new Vector3(-0.45f, 0f, card.Base.z);
            var flag = new Vector3(0.45f, 0f, card.Base.z);
            Caption("Place the robot and the flag on either side of a real object");
            Assert.That(world.PlaceRobot(start), Is.True);
            yield return Record(25);
            Assert.That(world.PlaceGoal(flag), Is.True);
            yield return Record(20);

            Caption("The robot plans a path around the real objects and collects the energy cells");
            var moved = false;
            var startFrame = _frameIndex;
            var limit = _frameIndex + 60 * Fps;
            while (_flow.State != AppState.Results && _frameIndex < limit)
            {
                if (!moved && _frameIndex - startFrame > 5 * Fps)
                {
                    moved = true;
                    Caption("Moving a real object: its block follows the card and the path updates");
                    yield return SlideCard(0, new Vector3(0f, 0f, 0.1f), 1.5f);
                    Caption("The robot plans a path around the real objects and collects the energy cells");
                }

                yield return Record(1);
            }

            Caption("Level complete");
            yield return Record(75);
            yield return BackToMenu();
        }

        IEnumerator SlideCard(int index, Vector3 delta, float seconds)
        {
            var desk = Desk();
            var c = desk.Cards[index];
            var from = c.Base;
            var frames = Mathf.Max(1, Mathf.RoundToInt(seconds * Fps));
            for (var i = 1; i <= frames; i++)
            {
                var p = Vector3.Lerp(from, from + delta, i / (float)frames);
                desk.SetCard(index, p, c.Yaw, c.ObjectHeight, c.Visible);
                yield return Record(1);
            }
        }

        static readonly Vector3[] TowerSpots =
        {
            new Vector3(0.15f, 0f, -0.12f), new Vector3(-0.15f, 0f, -0.12f), new Vector3(-0.32f, 0f, -0.1f),
            new Vector3(0.3f, 0f, -0.1f), new Vector3(0f, 0f, -0.17f), new Vector3(-0.15f, 0f, 0.13f),
            new Vector3(0.15f, 0f, 0.15f), new Vector3(-0.32f, 0f, 0.08f),
        };

        static readonly int[] TowerOrder = { 0, 1, 2, 0, 1, 2, 0, 1 };

        IEnumerator Defense()
        {
            Caption("Reality Defense: enemies walk around real objects to reach the Core");
            yield return Enter(GameMode.RealityDefense);
            var defense = Object.FindFirstObjectByType<DefenseController>();
            var g = defense.Game;
            Assert.That(defense.PlaceCoreAt(new Vector3(-0.45f, 0f, 0f)), Is.EqualTo(PlacementResult.Ok));
            yield return Record(20);
            Assert.That(defense.PlacePortalAt(new Vector3(0.45f, 0f, 0f)), Is.EqualTo(PlacementResult.Ok));
            yield return Record(20);

            int built = 0, nextSpot = 0;
            bool Buy()
            {
                var any = false;
                while (nextSpot < TowerSpots.Length && built < TowerOrder.Length)
                {
                    var kind = TowerOrder[built];
                    if (g.Coins < g.Config.Towers[kind].Cost) return any;
                    var r = defense.PlaceTowerAt(kind, TowerSpots[nextSpot++]);
                    if (r != PlacementResult.Ok) continue;
                    built++;
                    any = true;
                }

                return any;
            }

            Caption("Build towers with coins");
            Buy();
            yield return Record(40);
            Assert.That(defense.StartOrNextWave(), Is.True);
            Caption("Five waves. Tap enemies to zap them  (2x speed)");
            Time.timeScale = 2f;
            var zapEvery = 0;
            var limit = _frameIndex + 70 * Fps;
            while (_flow.State != AppState.Results && _frameIndex < limit)
            {
                if (g.Phase == DefensePhase.Intermission) g.StartNextWave();
                Buy();
                if (g.ZapReady && ++zapEvery % 2 == 0)
                {
                    var target = NearestToCore(g);
                    if (target >= 0) g.ZapEnemy(target);
                }

                yield return Record(1);
            }

            Time.timeScale = 1f;
            Caption("Results");
            yield return Record(75);
            yield return BackToMenu();
        }

        static int NearestToCore(DefenseGame g)
        {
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

            return best;
        }

        IEnumerator Builder()
        {
            Caption("Free Builder: props stand on the desk and on real objects");
            yield return Enter(GameMode.FreeBuilder);
            var builder = Object.FindFirstObjectByType<BuilderController>();
            var cards = Desk().Cards;
            var defs = builder.Catalog.Props;
            var statics = 0;
            for (var i = 0; i < defs.Count && statics < 5; i++)
            {
                if (defs[i].Dynamic) continue;
                builder.PlaceAt(defs[i], new Vector3(-0.4f + 0.16f * statics, 0f, -0.25f), 20f * i);
                statics++;
                yield return Record(15);
            }

            Caption("Drop balls and crates: they land on the real objects");
            var drops = 0;
            for (var round = 0; round < 2; round++)
            {
                for (var i = 0; i < defs.Count; i++)
                {
                    if (!defs[i].Dynamic) continue;
                    var c = cards[drops % 2];
                    builder.PlaceAt(defs[i], c.Base + Vector3.up * (c.ObjectHeight + 0.15f + 0.06f * (drops / 2)), 15f * drops);
                    drops++;
                    yield return Record(20);
                }
            }

            yield return Record(90);
            yield return BackToMenu();
        }

        // ---------------------------------------------------------------- recording

        void Caption(string text) => _captions.Append(_frameIndex).Append('\t').Append(text).Append('\n');

        IEnumerator Record(int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                yield return null;
                Grab();
            }
        }

        IEnumerator WaitRecording(Func<bool> condition, string what)
        {
            var end = Time.realtimeSinceStartup + StepTimeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out waiting for " + what);
                yield return null;
                Grab();
            }
        }

        readonly List<Canvas> _switched = new List<Canvas>();

        void Grab()
        {
            var cam = CaptureCamera();
            if (cam == null) return;
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!c.isRootCanvas || !c.isActiveAndEnabled || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = cam;
                c.planeDistance = cam.nearClipPlane + 0.01f;
                _switched.Add(c);
            }

            foreach (var c in _switched)
                if (c != null && c.renderMode == RenderMode.ScreenSpaceCamera && c.worldCamera != cam)
                {
                    c.worldCamera = cam;
                    c.planeDistance = cam.nearClipPlane + 0.01f;
                }

            // The camera keeps drawing into the video frame, so canvases lay out at the video size.
            if (cam != _cam)
            {
                if (_cam != null) _cam.targetTexture = null;
                _cam = cam;
                _cam.targetTexture = _rt;
            }

            Canvas.ForceUpdateCanvases();
            cam.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = _rt;
            _frame.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            _frame.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(Path.Combine(_out, $"f{_frameIndex:D5}.jpg"), _frame.EncodeToJPG(88));
            _frameIndex++;
        }

        Camera _cam;

        void ReleaseCanvases()
        {
            if (_cam != null) _cam.targetTexture = null;
            _cam = null;
            foreach (var c in _switched)
            {
                if (c == null) continue;
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.worldCamera = null;
            }

            _switched.Clear();
        }

        static Camera CaptureCamera()
        {
            var desk = Desk();
            if (desk != null && desk.View != null) return desk.View;
            return Camera.main;
        }

        // ---------------------------------------------------------------- helpers

        void ForgetIntros() => _settings.Update(s => s.completedTutorials.RemoveAll(t => t.StartsWith(ModeIntroView.KeyPrefix, StringComparison.Ordinal)));

        static bool SceneLoaded(string name)
        {
            var s = SceneManager.GetSceneByName(name);
            return s.IsValid() && s.isLoaded;
        }

        static IEnumerator WaitFor(Func<bool> condition, string what, float timeout = StepTimeout)
        {
            var end = Time.realtimeSinceStartup + timeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out waiting for " + what);
                yield return null;
            }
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
    }
}
