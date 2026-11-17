using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>
    /// S7-T07 quality tour: plays every mode on the simulated desk like a player would and writes a report with
    /// screenshots, a UI audit of every screen (clipped text, small text, small or covered buttons, overlaps, controls off
    /// screen) at phone and tablet sizes, and gameplay numbers (robot route, Defense balance with three player styles,
    /// Builder physics). It judges quality, it does not gate: it runs only with RF_QUALITY=1 and a graphics device,
    /// and writes to Docs/TestResults/Quality. Editor numbers are not phone numbers.
    /// </summary>
    public class QualityTourTests
    {
        const float StepTimeout = 30f;

        // Galaxy A73 (2400x1080, 420 dpi: 2.625 px per dp) and an iPad (2048x1536, 2 px per point).
        static readonly (string name, int w, int h, float pxPerDp)[] Screens =
        {
            ("phone", 2400, 1080, 2.625f),
            ("tablet", 2048, 1536, 2f),
        };

        const float MinTouchDp = 40f;

        // Robot slower than this while walking counts as stuck.
        const float StuckSpeed = 0.01f;
        const float MinTextSp = 11f;

        AppFlow _flow;
        SettingsService _settings;
        AiVisionMode _aiVisionBefore;
        string _out;
        readonly StringBuilder _report = new StringBuilder();
        readonly List<string> _issues = new List<string>();
        readonly HashSet<string> _seenIssues = new HashSet<string>();
        readonly List<float> _frameTimes = new List<float>(4096);

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            if (Environment.GetEnvironmentVariable("RF_QUALITY") != "1") Assert.Ignore("Quality tour: run with RF_QUALITY=1.");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Quality tour: needs a graphics device.");
            _out = Path.Combine(Directory.GetCurrentDirectory(), "Docs", "TestResults", "Quality");
            if (Directory.Exists(_out)) Directory.Delete(_out, true);
            Directory.CreateDirectory(_out);

            SimulatedDesk.Requested = true;
            Services.ResetForTests();
            SceneManager.LoadScene("Bootstrap", LoadSceneMode.Single);
            yield return WaitFor(() => Services.Current.TryGet(out _flow) && SceneLoaded(SceneModeLoader.MenuScene), "menu");
            Services.Current.TryGet(out _settings);
            ForgetIntros();
            _aiVisionBefore = _settings.Current.aiVisionMode;
            _settings.Update(s =>
            {
                s.playArea = PlayArea.Desk;
                s.debugOverlayEnabled = false;
                s.aiVisionMode = AiVisionMode.Off;
            });
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            SimulatedDesk.Requested = false;
            if (_settings != null)
            {
                ForgetIntros();
                _settings.Update(s =>
                {
                    s.playArea = PlayArea.Desk;
                    s.aiVisionMode = _aiVisionBefore;
                });
            }

            PlaySpace.Area = PlayArea.Desk;
            foreach (var root in Object.FindObjectsByType<AppRoot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.Destroy(root.gameObject);
            yield return null;
            yield return null;
            yield return TestScenes.UnloadAll();
            Services.ResetForTests();
        }

        [UnityTest]
        public IEnumerator QualityTour()
        {
            _report.AppendLine("# Quality tour");
            _report.AppendLine();
            _report.AppendLine("Simulated desk in the editor (not the phone). Screenshots are phone size (2400x1080). The UI audit runs at phone and tablet size.");
            _report.AppendLine();

            yield return Menu();
            yield return TinyWorld(PlayArea.Desk);
            yield return Defense("idle player (no towers, no zaps)", buyTowers: false, zap: false);
            yield return Defense("zaps only", buyTowers: false, zap: true);
            yield return Defense("towers only", buyTowers: true, zap: false);
            yield return Defense("towers and zaps", buyTowers: true, zap: true);
            yield return Builder();
            yield return TinyWorld(PlayArea.Ground);

            _report.AppendLine("## Frame time (editor)");
            _report.AppendLine();
            _report.AppendLine(FrameSummary(_frameTimes));
            _report.AppendLine();
            _report.AppendLine("## UI issues");
            _report.AppendLine();
            if (_issues.Count == 0) _report.AppendLine("None found.");
            foreach (var issue in _issues) _report.AppendLine("- " + issue);
            File.WriteAllText(Path.Combine(_out, "report.md"), _report.ToString());
            Debug.Log("[Quality] report written to " + Path.Combine(_out, "report.md") + " with " + _issues.Count + " UI issues");
        }

        // ---------------------------------------------------------------- screens

        IEnumerator Menu()
        {
            _report.AppendLine("## Menu and settings");
            _report.AppendLine();
            yield return Capture("01-menu");
            Assert.That(_flow.OpenSettings(), Is.True);
            yield return null;
            yield return Capture("02-settings");
            _settings.Update(s => s.debugOverlayEnabled = true);
            yield return null;
            yield return Capture("03-settings-developer");
            _settings.Update(s => s.debugOverlayEnabled = false);
            _flow.CloseModal();
            yield return null;
        }

        IEnumerator Enter(GameMode mode, string shotPrefix)
        {
            Assert.That(_flow.SelectMode(mode), Is.True);
            yield return WaitFor(() => _flow.State == AppState.ModePlaying, mode + " playing");
            yield return null;
            var intro = Object.FindFirstObjectByType<ModeIntroView>();
            Assert.That(intro != null && intro.Showing, Is.True, mode + ": intro");
            if (shotPrefix != null) yield return Capture(shotPrefix + "-intro");
            for (var i = 0; i < ModeIntroView.StepCount; i++) intro.Next();
            yield return WaitFor(() => ActiveObjects() >= 2, "marker card blocks");
            yield return null;
        }

        IEnumerator BackToMenu()
        {
            Time.timeScale = 1f;
            if (_flow.State == AppState.ModePlaying) Assert.That(_flow.Pause(), Is.True);
            Assert.That(_flow.RequestReturnToMenu(), Is.True);
            Assert.That(_flow.ConfirmReturnToMenu(), Is.True);
            yield return WaitFor(() => _flow.State == AppState.MainMenu && SceneLoaded(SceneModeLoader.MenuScene), "menu");
        }

        // ---------------------------------------------------------------- Tiny World

        IEnumerator TinyWorld(PlayArea area)
        {
            var tag = area == PlayArea.Ground ? "ground" : "desk";
            _report.AppendLine("## Tiny World (" + tag + ")");
            _report.AppendLine();
            _settings.Update(s => s.playArea = area);
            var prefix = area == PlayArea.Ground ? "30-ground" : "10-tinyworld";
            yield return Enter(GameMode.TinyWorld, prefix);
            var world = Object.FindFirstObjectByType<TinyWorldController>();
            var mission = Object.FindFirstObjectByType<TinyWorldMission>();
            var card = Desk().Cards[0];
            var start = new Vector3(-0.45f, 0f, card.Base.z);
            var flag = new Vector3(0.45f, 0f, card.Base.z);
            yield return Capture(prefix + "-empty");
            Assert.That(world.TapAt(ScreenPoint(start)), Is.True);
            Assert.That(world.TapAt(ScreenPoint(flag)), Is.True);
            yield return null;
            yield return Capture(prefix + "-placed");

            var path = 0f;
            var last = world.RobotPosition;
            var minClearance = float.MaxValue;
            var stuck = 0f;
            var blockedEvents = 0;
            var lastState = world.Robot != null ? world.Robot.State : RobotState.Idle;
            var midShot = false;
            var startTime = Time.time;
            Time.timeScale = 2f;
            var end = Time.realtimeSinceStartup + 90f;
            while (_flow.State != AppState.Results)
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Tiny World did not finish");
                _frameTimes.Add(Time.unscaledDeltaTime);
                var p = world.RobotPosition;
                var step = Vector3.Distance(Flat(p), Flat(last));
                path += step;
                if (world.Robot != null)
                {
                    var state = world.Robot.State;
                    if (state == RobotState.Walking && Time.deltaTime > 0f && step / Time.deltaTime < StuckSpeed) stuck += Time.deltaTime;
                    if (state == RobotState.Blocked && lastState != RobotState.Blocked) blockedEvents++;
                    lastState = state;
                }

                minClearance = Mathf.Min(minClearance, Clearance(p));
                last = p;
                if (!midShot && Time.time - startTime > 3f)
                {
                    midShot = true;
                    yield return Capture(prefix + "-walking");
                }

                yield return null;
            }

            Time.timeScale = 1f;
            var seconds = mission.Level.Elapsed;
            Services.Current.TryGet(out ModeResults results);
            yield return Capture(prefix + "-results");
            var straight = Vector3.Distance(Flat(start), Flat(flag));
            Row("Result", results.Headline + " / " + results.Details.Replace("\n", " "));
            Row("Level time", seconds.ToString("F1", CultureInfo.InvariantCulture) + " s, stars " + mission.Level.Stars + ", cells " + mission.Level.Collected + "/" + mission.Level.PickupTotal);
            Row("Route", $"{path:F2} m walked for {straight:F2} m start-to-flag ({path / straight:F2}x, it also fetches the cells)");
            Row("Closest approach to a real-object block", $"{minClearance * 100f:F1} cm (negative = inside)");
            Row("Time stuck while walking", $"{stuck:F1} s; blocked {blockedEvents} times");
            _report.AppendLine();
            yield return BackToMenu();
            _settings.Update(s => s.playArea = PlayArea.Desk);
        }

        /// <summary>Distance from a point to the nearest active real-object block's footprint, in meters.</summary>
        static float Clearance(Vector3 p)
        {
            if (!Services.Current.TryGet(out IRealityWorld world)) return float.MaxValue;
            var best = float.MaxValue;
            foreach (var e in world.Objects)
            {
                if (e.State != ObjectState.TrackedStatic && e.State != ObjectState.TrackedMoving && e.State != ObjectState.Occluded) continue;
                var local = Quaternion.Inverse(e.Rotation) * (p - e.Position);
                var dx = Mathf.Abs(local.x) - e.Extents.x * 0.5f;
                var dz = Mathf.Abs(local.z) - e.Extents.z * 0.5f;
                var d = dx > 0f || dz > 0f ? new Vector2(Mathf.Max(dx, 0f), Mathf.Max(dz, 0f)).magnitude : Mathf.Max(dx, dz);
                best = Mathf.Min(best, d);
            }

            return best;
        }

        // ---------------------------------------------------------------- Defense

        static readonly Vector3[] TowerSpots =
        {
            new Vector3(0.15f, 0f, -0.12f), new Vector3(-0.15f, 0f, -0.12f), new Vector3(-0.32f, 0f, -0.1f),
            new Vector3(0.3f, 0f, -0.1f), new Vector3(0f, 0f, -0.17f), new Vector3(-0.15f, 0f, 0.13f),
            new Vector3(0.15f, 0f, 0.15f), new Vector3(-0.32f, 0f, 0.08f),
        };

        static readonly int[] TowerOrder = { 0, 1, 2, 0, 1, 2, 0, 1 };

        int _defenseRun;

        IEnumerator Defense(string style, bool buyTowers, bool zap)
        {
            _defenseRun++;
            _report.AppendLine("## Reality Defense: " + style);
            _report.AppendLine();
            var prefix = "2" + _defenseRun + "-defense";
            yield return Enter(GameMode.RealityDefense, _defenseRun == 1 ? prefix : null);
            var defense = Object.FindFirstObjectByType<DefenseController>();
            var g = defense.Game;
            Assert.That(defense.PlaceCoreAt(new Vector3(-0.45f, 0f, 0f)), Is.EqualTo(PlacementResult.Ok));
            Assert.That(defense.PlacePortalAt(new Vector3(0.45f, 0f, 0f)), Is.EqualTo(PlacementResult.Ok));

            int fired = 0, hits = 0, blocked = 0, zaps = 0, spent = 0, built = 0, nextSpot = 0;
            void OnFired(DefenseProjectile _) => fired++;
            void OnEnded(DefenseProjectile _, ProjectileEnd how)
            {
                if (how == ProjectileEnd.Hit) hits++;
                else if (how == ProjectileEnd.Blocked) blocked++;
            }

            g.ProjectileFired += OnFired;
            g.ProjectileEnded += OnEnded;

            void Buy()
            {
                while (buyTowers && nextSpot < TowerSpots.Length && built < TowerOrder.Length)
                {
                    var kind = TowerOrder[built];
                    var cost = g.Config.Towers[kind].Cost;
                    if (g.Coins < cost) return;
                    var r = defense.PlaceTowerAt(kind, TowerSpots[nextSpot++]);
                    if (r != PlacementResult.Ok) continue;
                    built++;
                    spent += cost;
                }
            }

            Buy();
            yield return null;
            yield return Capture(prefix + "-layout");
            Assert.That(defense.StartOrNextWave(), Is.True);
            Time.timeScale = 3f;
            var midShot = false;
            var end = Time.realtimeSinceStartup + 240f;
            while (_flow.State != AppState.Results)
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Defense did not finish: " + style);
                _frameTimes.Add(Time.unscaledDeltaTime);
                if (g.Phase == DefensePhase.Intermission) g.StartNextWave();
                Buy();
                if (zap && g.ZapReady)
                {
                    var target = NearestToCore(g);
                    if (target >= 0)
                    {
                        g.ZapEnemy(target);
                        zaps++;
                    }
                }

                if (!midShot && g.Wave >= 2 && g.ActiveEnemyCount >= 3)
                {
                    midShot = true;
                    yield return Capture(prefix + "-wave" + g.Wave);
                }

                yield return null;
            }

            Time.timeScale = 1f;
            g.ProjectileFired -= OnFired;
            g.ProjectileEnded -= OnEnded;
            var result = g.LastResult;
            Services.Current.TryGet(out ModeResults results);
            yield return Capture(prefix + "-results");
            Row("Result", (result.Won ? "won" : "lost") + $", reached wave {g.Wave}/{g.WaveCount}, Core {g.CoreHealth:F0}/{g.CoreMaxHealth:F0}");
            Row("Headline", results.Headline + " / " + results.Details.Replace("\n", " "));
            Row("Enemies", $"{g.Kills} killed, {g.Leaks} leaked ({g.Breaches} by the blocked-route rule)");
            Row("Towers", $"{built} built for {spent} coins, {g.Coins} coins left");
            Row("Tower shots", fired == 0 ? "none" : $"{fired} fired, {hits} hit ({100f * hits / fired:F0}%), {blocked} stopped by cover");
            Row("Zaps", zaps.ToString());
            Row("Session", $"{g.SessionSeconds:F0} s game time, score {g.Score}");
            _report.AppendLine();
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

        // ---------------------------------------------------------------- Builder

        IEnumerator Builder()
        {
            _report.AppendLine("## Free Builder");
            _report.AppendLine();
            yield return Enter(GameMode.FreeBuilder, "40-builder");
            var builder = Object.FindFirstObjectByType<BuilderController>();
            var cards = Desk().Cards;
            var props = new List<PlacedProp>();
            var defs = builder.Catalog.Props;
            var dynamicCount = 0;
            for (var i = 0; i < defs.Count && props.Count < 8; i++)
            {
                var d = defs[i];
                Vector3 at;
                if (d.Dynamic)
                {
                    // Drop dynamic props onto the two card boxes, stacked.
                    var c = cards[dynamicCount % 2];
                    at = c.Base + Vector3.up * (c.ObjectHeight + 0.12f + 0.08f * (dynamicCount / 2));
                    dynamicCount++;
                }
                else
                {
                    at = new Vector3(-0.4f + 0.14f * props.Count, 0f, -0.25f);
                }

                var prop = builder.PlaceAt(d, at, 20f * i);
                if (prop != null) props.Add(prop);
            }

            yield return Capture("40-builder-dropping");
            var settle = 0f;
            var end = Time.time + 6f;
            while (Time.time < end)
            {
                _frameTimes.Add(Time.unscaledDeltaTime);
                var moving = false;
                foreach (var p in props)
                {
                    var rb = p != null ? p.GetComponent<Rigidbody>() : null;
                    if (rb != null && !rb.isKinematic && rb.linearVelocity.magnitude > 0.01f) moving = true;
                }

                if (moving) settle = 6f - (end - Time.time);
                yield return null;
            }

            yield return Capture("41-builder-settled");
            _settings.Update(s => s.aiVisionMode = AiVisionMode.Full);
            yield return new WaitForSeconds(0.5f);
            yield return Capture("43-builder-aivision-full");
            _settings.Update(s => s.aiVisionMode = AiVisionMode.Off);

            var tool = Object.FindFirstObjectByType<MarkObjectTool>();
            tool.SetActive(true);
            tool.TapDesk(new Vector3(0.35f, 0f, -0.2f), Vector3.forward);
            yield return new WaitForSeconds(0.5f);
            yield return Capture("44-builder-mark-object");
            tool.SetActive(false);
            var fell = 0;
            var sunk = new List<string>();
            foreach (var p in props)
            {
                if (p == null) continue;
                var pos = p.transform.position;
                if (pos.y < -0.05f) fell++;
                foreach (var c in cards)
                {
                    if (!c.Visible) continue;
                    var local = Quaternion.Inverse(Quaternion.Euler(0f, c.Yaw, 0f)) * (pos - c.Base);
                    var half = SimulatedDesk.CardSize * 0.5f;
                    if (Mathf.Abs(local.x) < half && Mathf.Abs(local.z) < half && pos.y < c.ObjectHeight - 0.01f)
                        sunk.Add(p.DisplayName + " inside " + c.Name);
                }
            }

            Row("Props placed", $"{props.Count} ({dynamicCount} dropped on card boxes)");
            Row("Settled after", $"{settle:F1} s");
            Row("Fell off the desk", fell.ToString());
            Row("Inside a real-object block", sunk.Count == 0 ? "none" : string.Join(", ", sunk));
            _report.AppendLine();

            Assert.That(_flow.Pause(), Is.True);
            yield return null;
            yield return Capture("42-pause");
            Assert.That(_flow.Resume(), Is.True);
            yield return BackToMenu();
        }

        // ---------------------------------------------------------------- capture and UI audit

        IEnumerator Capture(string name)
        {
            var scale = Time.timeScale;
            Time.timeScale = 0f;
            var cam = CaptureCamera(out var temporary);
            var canvases = new List<Canvas>();
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay && c.isActiveAndEnabled) canvases.Add(c);

            var oldTarget = cam.targetTexture;
            foreach (var screen in Screens)
            {
                var rt = new RenderTexture(screen.w, screen.h, 24, RenderTextureFormat.ARGB32);
                foreach (var c in canvases)
                {
                    c.renderMode = RenderMode.ScreenSpaceCamera;
                    c.worldCamera = cam;
                    c.planeDistance = cam.nearClipPlane + 0.01f;
                }

                cam.targetTexture = rt;
                yield return null;
                yield return null;
                Canvas.ForceUpdateCanvases();
                Audit(name, screen.name, screen.w, screen.h, screen.pxPerDp, cam);
                if (screen.name == "phone")
                {
                    cam.Render();
                    var previous = RenderTexture.active;
                    RenderTexture.active = rt;
                    var tex = new Texture2D(screen.w, screen.h, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, screen.w, screen.h), 0, 0);
                    tex.Apply();
                    RenderTexture.active = previous;
                    File.WriteAllBytes(Path.Combine(_out, name + ".png"), tex.EncodeToJPG(85));
                    Object.Destroy(tex);
                }

                cam.targetTexture = oldTarget;
                foreach (var c in canvases)
                {
                    if (c == null) continue;
                    c.renderMode = RenderMode.ScreenSpaceOverlay;
                    c.worldCamera = null;
                }

                rt.Release();
                Object.Destroy(rt);
            }

            if (temporary) Object.Destroy(cam.gameObject);
            Time.timeScale = scale;
            yield return null;
        }

        static Camera CaptureCamera(out bool temporary)
        {
            temporary = false;
            var desk = Desk();
            if (desk != null && desk.View != null) return desk.View;
            if (Camera.main != null) return Camera.main;
            temporary = true;
            var cam = new GameObject("QualityCaptureCamera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.18f, 0.22f);
            cam.nearClipPlane = 0.02f;
            cam.enabled = false;
            return cam;
        }

        void Audit(string shot, string screen, int width, int height, float pxPerDp, Camera cam)
        {
            var bounds = new Rect(0f, 0f, width, height);
            var panels = new List<(string name, int order, Rect r)>();
            foreach (var image in Object.FindObjectsByType<Image>(FindObjectsSortMode.None))
            {
                if (!image.isActiveAndEnabled || image.canvas == null || image.color.a < 0.3f || Hidden(image.transform)) continue;
                var r = ScreenRect(image.rectTransform, cam);
                if (!Visible(r) || r.width * r.height > 0.8f * width * height) continue;
                panels.Add((Describe(image.transform), image.canvas.rootCanvas.sortingOrder, r));
            }

            foreach (var text in Object.FindObjectsByType<Text>(FindObjectsSortMode.None))
            {
                if (!text.isActiveAndEnabled || text.canvas == null || string.IsNullOrWhiteSpace(text.text) || text.color.a < 0.05f || Hidden(text.transform)) continue;
                var r = text.rectTransform.rect;
                var settings = text.GetGenerationSettings(r.size);
                var generator = new TextGenerator();
                var size = text.fontSize;
                if (text.resizeTextForBestFit)
                {
                    generator.Populate(text.text, settings);
                    size = generator.fontSizeUsedForBestFit;
                    settings.resizeTextForBestFit = false;
                    settings.fontSize = size;
                }

                var ppu = Mathf.Max(text.pixelsPerUnit, 1e-3f);
                var preferredHeight = generator.GetPreferredHeight(text.text, settings) / ppu;
                var label = Describe(text.transform) + " \"" + Short(text.text) + "\"";
                if (preferredHeight > r.height + 2f)
                    Issue(shot, screen, (text.verticalOverflow == VerticalWrapMode.Truncate ? "text cut off: " : "text spills out of its box: ") + label);
                if (text.horizontalOverflow == HorizontalWrapMode.Overflow && generator.GetPreferredWidth(text.text, settings) / ppu > r.width + 2f)
                    Issue(shot, screen, "text wider than its box: " + label);

                var sp = size * text.canvas.scaleFactor / pxPerDp;
                if (sp < MinTextSp) Issue(shot, screen, $"small text ({sp:F0} sp): " + label);
                var sr = ScreenRect(text.rectTransform, cam);
                if (Visible(sr) && !Inside(bounds, sr)) Issue(shot, screen, "text off screen: " + label);

                // A panel of a canvas drawn above this text's canvas, smaller than a full-screen dim, over the text.
                var order = text.canvas.rootCanvas.sortingOrder;
                foreach (var panel in panels)
                {
                    if (panel.order <= order) continue;
                    var x = Mathf.Min(sr.xMax, panel.r.xMax) - Mathf.Max(sr.xMin, panel.r.xMin);
                    var y = Mathf.Min(sr.yMax, panel.r.yMax) - Mathf.Max(sr.yMin, panel.r.yMin);
                    if (x > 0f && y > 0f && x * y > 0.3f * sr.width * sr.height)
                    {
                        Issue(shot, screen, "text hidden behind " + panel.name + ": " + label);
                        break;
                    }
                }
            }

            var reachable = new List<(Selectable s, Rect r)>();
            foreach (var s in Object.FindObjectsByType<Selectable>(FindObjectsSortMode.None))
            {
                if (!s.isActiveAndEnabled || !s.IsInteractable() || Hidden(s.transform)) continue;
                var rt = (RectTransform)s.transform;
                var sr = ScreenRect(rt, cam);
                var label = Describe(s.transform);
                if (!Inside(bounds, sr)) Issue(shot, screen, "control off screen: " + label);
                var minDp = Mathf.Min(sr.width, sr.height) / pxPerDp;
                if (minDp < MinTouchDp) Issue(shot, screen, $"small touch target ({minDp:F0} dp): " + label);

                var top = TopHit(sr.center);
                if (top == null) continue;
                if (top.transform.IsChildOf(s.transform))
                {
                    reachable.Add((s, sr));
                    continue;
                }

                // A full-screen dim or card in front (a modal, the intro) is expected; anything smaller is a layout bug.
                var cover = ScreenRect((RectTransform)top.transform, cam);
                if (cover.width * cover.height < 0.8f * width * height)
                    Issue(shot, screen, "control covered by " + Describe(top.transform) + ": " + label);
            }

            for (var i = 0; i < reachable.Count; i++)
                for (var j = i + 1; j < reachable.Count; j++)
                {
                    var a = reachable[i];
                    var b = reachable[j];
                    if (a.s.transform.IsChildOf(b.s.transform) || b.s.transform.IsChildOf(a.s.transform)) continue;
                    var x = Mathf.Min(a.r.xMax, b.r.xMax) - Mathf.Max(a.r.xMin, b.r.xMin);
                    var y = Mathf.Min(a.r.yMax, b.r.yMax) - Mathf.Max(a.r.yMin, b.r.yMin);
                    if (x > 4f && y > 4f) Issue(shot, screen, "controls overlap: " + Describe(a.s.transform) + " and " + Describe(b.s.transform));
                }
        }

        static GameObject TopHit(Vector2 point)
        {
            var events = EventSystem.current;
            if (events == null) return null;
            var results = new List<RaycastResult>();
            events.RaycastAll(new PointerEventData(events) { position = point }, results);
            return results.Count > 0 ? results[0].gameObject : null;
        }

        static bool Hidden(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
            {
                var group = p.GetComponent<CanvasGroup>();
                if (group != null && group.alpha < 0.05f) return true;
            }

            return false;
        }

        static Rect ScreenRect(RectTransform rt, Camera cam)
        {
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            foreach (var c in corners)
            {
                var p = RectTransformUtility.WorldToScreenPoint(cam, c);
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }

            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        static bool Visible(Rect r) => r.width > 1f && r.height > 1f;

        static bool Inside(Rect outer, Rect r) =>
            r.xMin >= outer.xMin - 2f && r.yMin >= outer.yMin - 2f && r.xMax <= outer.xMax + 2f && r.yMax <= outer.yMax + 2f;

        void Issue(string shot, string screen, string what)
        {
            // Report each problem once, with the first screen it was seen on.
            if (!_seenIssues.Add(screen + "|" + what)) return;
            _issues.Add($"[{screen}] {what} (first seen: {shot})");
        }

        static string Describe(Transform t)
        {
            var path = t.name;
            var p = t.parent;
            for (var i = 0; i < 2 && p != null; i++, p = p.parent) path = p.name + "/" + path;
            return path;
        }

        static string Short(string s)
        {
            s = s.Replace("\n", " ");
            return s.Length > 50 ? s.Substring(0, 50) + "..." : s;
        }

        // ---------------------------------------------------------------- helpers

        void Row(string what, string value) => _report.AppendLine("- **" + what + ":** " + value);

        static string FrameSummary(List<float> frames)
        {
            if (frames.Count == 0) return "no frames";
            var sorted = new List<float>(frames);
            sorted.Sort();
            var mean = 0f;
            foreach (var f in sorted) mean += f;
            mean /= sorted.Count;
            var p95 = sorted[Mathf.Min(sorted.Count - 1, (int)(sorted.Count * 0.95f))];
            return $"{sorted.Count} frames: mean {mean * 1000f:F1} ms, 95th percentile {p95 * 1000f:F1} ms, worst {sorted[sorted.Count - 1] * 1000f:F1} ms (editor with capture pauses excluded only roughly).";
        }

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

        static Vector2 ScreenPoint(Vector3 world) => Desk().View.WorldToScreenPoint(world);

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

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
