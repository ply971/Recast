using System;
using System.Collections.Generic;
using System.IO;
using RealityForge.Bootstrap;
using RealityForge.Core;
using RealityForge.Debugging;
using RealityForge.Gameplay.Builder;
using RealityForge.Shell;
using RealityForge.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RealityForge.Editor
{
    /// <summary>
    /// Generates every scene from code so the project can be rebuilt without manual editor work.
    /// Menu: RealityForge > Setup > Generate Scenes.
    /// Batch: Unity -batchmode -quit -projectPath . -executeMethod RealityForge.Editor.SceneGenerator.GenerateScenesBatch
    /// </summary>
    public static partial class SceneGenerator
    {
        public const string SceneDir = "Assets/RealityForge/Scenes";

        struct ModeScene
        {
            public GameMode Mode;
            public string SceneName;
            public int Sprint;
        }

        static readonly ModeScene[] Modes =
        {
            new ModeScene { Mode = GameMode.FreeBuilder, SceneName = "Mode_FreeBuilder", Sprint = 4 },
            new ModeScene { Mode = GameMode.TinyWorld, SceneName = "Mode_TinyWorld", Sprint = 4 },
            new ModeScene { Mode = GameMode.RealityDefense, SceneName = "Mode_RealityDefense", Sprint = 5 },
        };

        [MenuItem("RealityForge/Setup/Generate Scenes")]
        public static void GenerateScenes()
        {
            Directory.CreateDirectory(SceneDir);
            ProjectSetup.ApplyAndroidSettings();
            ArAssetBuilder.BuildAll();
            BuilderAssetGenerator.BuildAll();
            TinyWorldAssetGenerator.BuildAll();
            DefenseAssetGenerator.BuildAll();
            var paths = new List<string>();

            paths.Add(BuildBootstrap());
            paths.Add(BuildMainMenu());
            foreach (var m in Modes) paths.Add(BuildModeShell(m));

            var settings = new List<EditorBuildSettingsScene>();
            foreach (var p in paths) settings.Add(new EditorBuildSettingsScene(p, true));
            EditorBuildSettings.scenes = settings.ToArray();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Leave the editor on the entry scene, so pressing Play starts the app the way a phone does.
            EditorSceneManager.OpenScene(paths[0], OpenSceneMode.Single);
            Debug.Log($"[RealityForge] Generated {paths.Count} scenes.");
        }

        public static void GenerateScenesBatch()
        {
            try
            {
                GenerateScenes();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[RealityForge] Scene generation failed: " + e);
                EditorApplication.Exit(1);
            }
        }

        // ---- Bootstrap: persistent services, event system and loading cover ----

        static string BuildBootstrap()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            new GameObject("AppRoot").AddComponent<AppRoot>();
            new GameObject("InteractionInput").AddComponent<RealityForge.Interaction.InteractionInput>();

            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            es.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();

            var canvas = UiBuilder.CreateCanvas("LoadingCanvas", 100);
            var panel = UiBuilder.Stretch(canvas.transform, "LoadingPanel", UiBuilder.Background);
            var label = UiBuilder.Label(panel, "Text", "Loading...", 64, TextAnchor.MiddleCenter);
            Stretch(label.rectTransform);
            panel.gameObject.SetActive(false);

            var view = canvas.gameObject.AddComponent<LoadingView>();
            Set(view, "_panel", panel.gameObject);

            BuildAiVision();
            BuildDebugOverlay();

            return Save(scene, "Bootstrap");
        }

        static void BuildAiVision()
        {
            var canvas = UiBuilder.CreateCanvas("AiVisionCanvas", 80);
            var boxRoot = UiBuilder.Stretch(canvas.transform, "Boxes", Color.clear);
            boxRoot.GetComponent<Image>().raycastTarget = false;

            // Timing panel, shown in Full mode only. Right edge, middle: the one place no mode HUD uses. Top left hid the
            // game status line and the Builder palette (S7-T07 quality tour).
            var panel = UiBuilder.Box(canvas.transform, "TimingPanel", new Vector2(700f, 186f), new Color(0f, 0f, 0f, 0.55f));
            Anchor(panel, new Vector2(1f, 0.5f), new Vector2(-30f, 60f), new Vector2(700f, 186f));
            var timing = UiBuilder.Label(panel, "TimingText", "", 30, TextAnchor.UpperLeft);
            var trt = timing.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(16f, 8f);
            trt.offsetMax = new Vector2(-16f, -8f);
            panel.GetComponent<Image>().raycastTarget = false;
            panel.gameObject.SetActive(false);

            var gizmoRoot = new GameObject("AiVisionGizmos").AddComponent<AiVisionGizmos>();
            Set(gizmoRoot, "_material", AssetDatabase.LoadAssetAtPath<Material>("Assets/RealityForge/AR/Materials/ArPlane.mat"));

            var view = new GameObject("AiVisionHolder").AddComponent<AiVisionView>();
            view.transform.SetParent(canvas.transform, false);
            Set(view, "_boxRoot", boxRoot);
            Set(view, "_panelRoot", panel.gameObject);
            Set(view, "_timingText", timing);
            Set(view, "_gizmos", gizmoRoot);
        }

        static void BuildDebugOverlay()
        {
            var canvas = UiBuilder.CreateCanvas("DebugOverlayCanvas", 90);
            var panel = UiBuilder.Box(canvas.transform, "DebugPanel", new Vector2(760f, 330f), new Color(0f, 0f, 0f, 0.62f));
            Anchor(panel, new Vector2(1f, 0.5f), new Vector2(-20f, 0f), new Vector2(760f, 330f));
            var text = UiBuilder.Label(panel, "DebugText", "", 28, TextAnchor.UpperLeft);
            var rt = text.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(16f, 84f);
            rt.offsetMax = new Vector2(-16f, -10f);

            // Two switches to correct a mirrored camera mapping while looking at the phone (device test D22).
            var flipX = UiBuilder.Button(panel, "FlipX", "Flip X: off", 60f, UiBuilder.AccentDark, 26);
            Anchor((RectTransform)flipX.transform, new Vector2(0f, 0f), new Vector2(16f, 12f), new Vector2(240f, 60f));
            var flipY = UiBuilder.Button(panel, "FlipY", "Flip Y: off", 60f, UiBuilder.AccentDark, 26);
            Anchor((RectTransform)flipY.transform, new Vector2(0f, 0f), new Vector2(272f, 12f), new Vector2(240f, 60f));

            // Switches the tracking model for A/B on the phone (S3-T09, device steps in Docs/QA/SIMLAB/S3-T09-RESULTS.md).
            var tracking = UiBuilder.Button(panel, "TrackingModel", "Tracking: Legacy", 60f, UiBuilder.AccentDark, 26);
            Anchor((RectTransform)tracking.transform, new Vector2(0f, 0f), new Vector2(528f, 12f), new Vector2(216f, 60f));

            var view = new GameObject("DebugOverlayHolder").AddComponent<DebugOverlayView>();
            view.transform.SetParent(canvas.transform, false);
            Set(view, "_root", panel.gameObject);
            Set(view, "_text", text);
            Set(view, "_flipX", flipX);
            Set(view, "_flipY", flipY);
            Set(view, "_flipXLabel", flipX.GetComponentInChildren<Text>());
            Set(view, "_flipYLabel", flipY.GetComponentInChildren<Text>());
            Set(view, "_tracking", tracking);
            Set(view, "_trackingLabel", tracking.GetComponentInChildren<Text>());
            panel.gameObject.SetActive(false);
        }

        // ---- Main menu ----

        static string BuildMainMenu()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AddCamera();

            var canvas = UiBuilder.CreateCanvas("MenuCanvas", 0);
            var view = canvas.gameObject.AddComponent<MainMenuView>();

            // Title and buttons are both anchored to the top, so the buttons always start below the title on any
            // aspect ratio. Landscape phones are about 2.2:1, which leaves roughly 960 canvas units of height.
            UiBuilder.Label(canvas.transform, "Title", "RealityForge AR", 84, TextAnchor.UpperCenter, 0f);
            var titleRt = canvas.transform.Find("Title") as RectTransform;
            titleRt.anchorMin = new Vector2(0f, 1f);
            titleRt.anchorMax = new Vector2(1f, 1f);
            titleRt.pivot = new Vector2(0.5f, 1f);
            titleRt.anchoredPosition = new Vector2(0f, -40f);
            titleRt.sizeDelta = new Vector2(0f, 110f);

            var column = UiBuilder.Column(canvas.transform, "Buttons", new Vector2(900f, 560f), 18f, 0);
            column.anchorMin = column.anchorMax = new Vector2(0.5f, 1f);
            column.pivot = new Vector2(0.5f, 1f);
            column.anchoredPosition = new Vector2(0f, -175f);

            var free = UiBuilder.Button(column, "FreeBuilder", "Free Builder", 112f, UiBuilder.Accent);
            var tiny = UiBuilder.Button(column, "TinyWorld", "Tiny World", 112f, UiBuilder.Accent);
            var defense = UiBuilder.Button(column, "RealityDefense", "Reality Defense", 112f, UiBuilder.Accent);
            var row = UiBuilder.Row(column, "SecondaryRow", 112f, 18f);
            var settings = UiBuilder.Button(row, "Settings", "Settings", 112f, UiBuilder.AccentDark);
            var exit = UiBuilder.Button(row, "Exit", "Exit", 112f, UiBuilder.AccentDark);

            var error = UiBuilder.Label(canvas.transform, "Error", string.Empty, 36, TextAnchor.LowerCenter);
            error.color = new Color(1f, 0.6f, 0.5f);
            PlaceBottom(error.rectTransform, 90f, 70f);
            error.gameObject.SetActive(false);

            var build = UiBuilder.Label(canvas.transform, "Build", "dev-local", 30, TextAnchor.LowerRight);
            build.color = new Color(1f, 1f, 1f, 0.55f);
            var brt = build.rectTransform;
            brt.anchorMin = brt.anchorMax = new Vector2(1f, 0f);
            brt.pivot = new Vector2(1f, 0f);
            brt.anchoredPosition = new Vector2(-30f, 20f);
            brt.sizeDelta = new Vector2(900f, 50f);

            Set(view, "_freeBuilder", free);
            Set(view, "_tinyWorld", tiny);
            Set(view, "_defense", defense);
            Set(view, "_settings", settings);
            Set(view, "_exit", exit);
            Set(view, "_errorText", error);
            Set(view, "_buildText", build);

            BuildSettingsModal(canvas.transform);
            BuildConfirm(canvas.transform, Modal.ExitConfirm, "ExitDialog", "Exit RealityForge?", "Exit", "Stay");

            return Save(scene, SceneModeLoader.MenuScene);
        }

        /// <summary>S7-T04: the setup card a mode opens with. Above the HUD, below the AR blocking screen and the pause menu.</summary>
        static void BuildModeIntro(Transform canvas, GameMode mode)
        {
            var overlay = UiBuilder.Stretch(canvas, "IntroOverlay", UiBuilder.Dim);
            var panel = UiBuilder.Box(overlay, "IntroPanel", new Vector2(1100f, 600f), UiBuilder.Panel);
            var title = UiBuilder.Label(panel, "Title", "", 60, TextAnchor.UpperCenter);
            TopBar(title.rectTransform, 100f);
            var body = UiBuilder.Label(panel, "Body", "", 40, TextAnchor.UpperCenter);
            var brt = body.rectTransform;
            brt.anchorMin = new Vector2(0f, 1f);
            brt.anchorMax = new Vector2(1f, 1f);
            brt.pivot = new Vector2(0.5f, 1f);
            brt.anchoredPosition = new Vector2(0f, -120f);
            brt.sizeDelta = new Vector2(-100f, 230f);
            var progress = UiBuilder.Label(panel, "Progress", "", 32, TextAnchor.MiddleLeft);
            Anchor(progress.rectTransform, new Vector2(0f, 0f), new Vector2(50f, 165f), new Vector2(300f, 50f));
            progress.color = new Color(1f, 1f, 1f, 0.7f);
            var dontShow = UiBuilder.Toggle(panel, "DontShowAgain", "Don't show again", 60f);
            Anchor((RectTransform)dontShow.transform, new Vector2(0f, 0f), new Vector2(40f, 40f), new Vector2(560f, 110f));
            var next = UiBuilder.Button(panel, "Next", "Next", 110f, UiBuilder.Accent, 40);
            Anchor((RectTransform)next.transform, new Vector2(1f, 0f), new Vector2(-40f, 40f), new Vector2(360f, 110f));

            var view = new GameObject("ModeIntroViewHolder").AddComponent<ModeIntroView>();
            view.transform.SetParent(canvas, false);
            SetEnum(view, "_mode", (int)mode);
            Set(view, "_panel", overlay.gameObject);
            Set(view, "_title", title);
            Set(view, "_body", body);
            Set(view, "_progress", progress);
            Set(view, "_next", next);
            Set(view, "_nextLabel", next.GetComponentInChildren<Text>());
            Set(view, "_dontShowAgain", dontShow);
            overlay.gameObject.SetActive(false);
        }

        static void BuildSettingsModal(Transform canvas)
        {
            var overlay = UiBuilder.Stretch(canvas, "SettingsOverlay", UiBuilder.Dim);
            var panel = UiBuilder.Box(overlay, "SettingsPanel", new Vector2(1860f, 1040f), UiBuilder.Panel);
            var title = UiBuilder.Label(panel, "Title", "Settings", 60, TextAnchor.UpperCenter);
            var trt = title.rectTransform;
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(0.5f, 1f);
            trt.anchoredPosition = new Vector2(0f, -16f);
            trt.sizeDelta = new Vector2(0f, 80f);

            // Three columns of 112 unit rows, about 43 dp on a 2400x1080 phone: game, comfort, and the developer items
            // that show only while the debug overlay is on (S7-T04). One long list of 50 unit rows did not fit a 20:9
            // phone and its toggles were too small to hit (S7-T07 quality tour).
            const float rowHeight = 112f;
            var game = SettingsColumn(panel, "GameColumn", -615f);
            var comfort = SettingsColumn(panel, "ComfortColumn", 0f);
            var developerColumn = SettingsColumn(panel, "DeveloperColumn", 615f);

            var playArea = UiBuilder.Button(game, "PlayArea", "Play area: Desk", rowHeight, UiBuilder.Accent, 34);
            var preset = UiBuilder.Button(game, "Preset", "Performance: Balanced", rowHeight, UiBuilder.Accent, 34);
            var ai = UiBuilder.Button(game, "AiVision", "AI Vision: Off", rowHeight, UiBuilder.Accent, 34);
            var intros = UiBuilder.Button(game, "ShowIntros", "Show mode intros again", rowHeight, UiBuilder.AccentDark, 34);

            var volume = UiBuilder.Slider(comfort, "MasterVolume", "Volume", rowHeight, out _, 190f);
            var textScale = UiBuilder.Slider(comfort, "TextSize", "Text size", rowHeight, out _, 190f);
            var motion = UiBuilder.Toggle(comfort, "ReduceMotion", "Reduce motion", rowHeight);
            var contrast = UiBuilder.Toggle(comfort, "HighContrast", "High-contrast outlines", rowHeight);
            var haptics = UiBuilder.Toggle(comfort, "Haptics", "Haptics", rowHeight);
            var debug = UiBuilder.Toggle(comfort, "DebugOverlay", "Developer options", rowHeight);

            var aiObjects = UiBuilder.Toggle(developerColumn, "AiObjects", "AI objects in game", rowHeight);
            var model = UiBuilder.Button(developerColumn, "DetectorModel", "Detector model: Nano", rowHeight, UiBuilder.AccentDark, 34);
            var hand = UiBuilder.Toggle(developerColumn, "HandTracking", "Hand tracking (beta)", rowHeight);
            var export = UiBuilder.Button(developerColumn, "ExportLog", "Export log", rowHeight, UiBuilder.AccentDark, 34);
            var exportStatus = UiBuilder.Label(developerColumn, "ExportStatus", "", 28, TextAnchor.MiddleCenter, 60f);
            exportStatus.color = new Color(1f, 1f, 1f, 0.75f);

            var bottom = UiBuilder.Row(panel, "Bottom", 110f, 24f);
            var brt = (RectTransform)bottom;
            brt.anchorMin = new Vector2(0f, 0f);
            brt.anchorMax = new Vector2(1f, 0f);
            brt.pivot = new Vector2(0.5f, 0f);
            brt.anchoredPosition = new Vector2(0f, 30f);
            brt.sizeDelta = new Vector2(-100f, 110f);
            var reset = UiBuilder.Button(bottom, "Reset", "Reset settings", 110f, UiBuilder.Danger, 38);
            var close = UiBuilder.Button(bottom, "Close", "Close", 110f, UiBuilder.Accent, 38);

            // Version and build hash, top right, for bug reports (S7-T06 release).
            var version = UiBuilder.Label(panel, "Version", "", 30, TextAnchor.UpperRight);
            version.color = new Color(1f, 1f, 1f, 0.7f);
            var vrt = version.rectTransform;
            vrt.anchorMin = vrt.anchorMax = new Vector2(1f, 1f);
            vrt.pivot = new Vector2(1f, 1f);
            vrt.anchoredPosition = new Vector2(-40f, -30f);
            vrt.sizeDelta = new Vector2(560f, 50f);
            version.raycastTarget = false;

            // The view lives on an always-active holder so it keeps observing the flow while its panel is hidden.
            var view = new GameObject("SettingsViewHolder").AddComponent<SettingsView>();
            view.transform.SetParent(canvas, false);
            Set(view, "_panel", overlay.gameObject);
            Set(view, "_close", close);
            Set(view, "_preset", preset);
            Set(view, "_presetLabel", preset.GetComponentInChildren<Text>());
            Set(view, "_aiVision", ai);
            Set(view, "_aiVisionLabel", ai.GetComponentInChildren<Text>());
            Set(view, "_model", model);
            Set(view, "_modelLabel", model.GetComponentInChildren<Text>());
            Set(view, "_handTracking", hand);
            Set(view, "_reduceMotion", motion);
            Set(view, "_highContrast", contrast);
            Set(view, "_haptics", haptics);
            Set(view, "_debugOverlay", debug);
            Set(view, "_exportLog", export);
            Set(view, "_exportStatus", exportStatus);
            Set(view, "_masterVolume", volume);
            Set(view, "_textScale", textScale);
            Set(view, "_reset", reset);
            Set(view, "_aiObjects", aiObjects);
            Set(view, "_showIntros", intros);
            Set(view, "_playArea", playArea);
            Set(view, "_playAreaLabel", playArea.GetComponentInChildren<Text>());
            Set(view, "_version", version);
            SetArray(view, "_developerItems", new Object[] { aiObjects.gameObject, model.gameObject, hand.gameObject, export.gameObject, exportStatus.gameObject });
            overlay.gameObject.SetActive(false);
        }

        /// <summary>One settings column, 580 wide, hanging from below the title.</summary>
        static RectTransform SettingsColumn(RectTransform panel, string name, float x)
        {
            var column = UiBuilder.Column(panel, name, new Vector2(580f, 760f), 14f, 0);
            column.anchorMin = column.anchorMax = new Vector2(0.5f, 1f);
            column.pivot = new Vector2(0.5f, 1f);
            column.anchoredPosition = new Vector2(x, -110f);
            return column;
        }

        static void BuildConfirm(Transform canvas, Modal modal, string name, string message, string yesLabel, string noLabel)
        {
            var overlay = UiBuilder.Stretch(canvas, name + "Overlay", UiBuilder.Dim);
            var panel = UiBuilder.Box(overlay, name, new Vector2(1000f, 460f), UiBuilder.Panel);
            var text = UiBuilder.Label(panel, "Message", message, 56, TextAnchor.MiddleCenter);
            var trt = text.rectTransform;
            trt.anchorMin = new Vector2(0f, 0.45f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.offsetMin = new Vector2(30f, 0f);
            trt.offsetMax = new Vector2(-30f, -20f);

            var row = UiBuilder.Row(panel, "Buttons", 110f, 30f);
            var rrt = (RectTransform)row;
            rrt.anchorMin = new Vector2(0f, 0f);
            rrt.anchorMax = new Vector2(1f, 0f);
            rrt.pivot = new Vector2(0.5f, 0f);
            rrt.anchoredPosition = new Vector2(0f, 40f);
            rrt.sizeDelta = new Vector2(-80f, 110f);
            var yes = UiBuilder.Button(row, "Yes", yesLabel, 110f, UiBuilder.Danger);
            var no = UiBuilder.Button(row, "No", noLabel, 110f, UiBuilder.AccentDark);

            var view = new GameObject(name + "Holder").AddComponent<ConfirmDialogView>();
            view.transform.SetParent(canvas, false);
            Set(view, "_panel", overlay.gameObject);
            SetEnum(view, "_modal", (int)modal);
            Set(view, "_yes", yes);
            Set(view, "_no", no);
            overlay.gameObject.SetActive(false);
        }

        // ---- Mode shells: one per game mode, replaced by real gameplay in later sprints ----

        static string BuildModeShell(ModeScene m)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var rig = AssetDatabase.LoadAssetAtPath<GameObject>(ArAssetBuilder.RigPrefabPath);
            PrefabUtility.InstantiatePrefab(rig);
            var markerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ArAssetBuilder.MarkerPrefabPath);

            // The live world model and the invisible colliders of real objects and the desk (S3-T01 to T03).
            var world = new GameObject("World");
            world.AddComponent<RealityForge.WorldModel.WorldRuntime>();
            var proxies = world.AddComponent<RealityForge.PhysicsProxies.ProxyManager>();
            world.AddComponent<RealityForge.PhysicsProxies.BindingRuntime>();
            var lineMaterial = AssetDatabase.LoadAssetAtPath<Material>(ArAssetBuilder.DebugLineMaterialPath);
            var navigation = world.AddComponent<RealityForge.Navigation.NavigationField>();
            var navigationView = world.AddComponent<RealityForge.Navigation.NavigationDebugView>();
            Set(navigationView, "_field", navigation);
            Set(navigationView, "_material", lineMaterial);
            Set(proxies, "_debugMaterial", AssetDatabase.LoadAssetAtPath<Material>("Assets/RealityForge/AR/Materials/ArPlane.mat"));

            var canvas = UiBuilder.CreateCanvas("ModeCanvas", 0);
            var view = new GameObject("ModeHudHolder").AddComponent<ModeHudView>();
            view.transform.SetParent(canvas.transform, false);

            var title = UiBuilder.Label(canvas.transform, "Title", "", 44, TextAnchor.UpperLeft);
            Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -30f), new Vector2(900f, 60f));
            var sub = UiBuilder.Label(canvas.transform, "Subtitle", "", 30, TextAnchor.UpperLeft);
            sub.color = new Color(1f, 1f, 1f, 0.75f);
            Anchor(sub.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -90f), new Vector2(900f, 44f));

            // HUD: pause button (top right). Each mode fills the results panel itself (S7-T04 removed the debug Finish button).
            var hud = new GameObject("Hud", typeof(RectTransform));
            hud.transform.SetParent(canvas.transform, false);
            Stretch((RectTransform)hud.transform);
            var pause = UiBuilder.Button(hud.transform, "Pause", "Pause", 110f, UiBuilder.AccentDark, 40);
            Anchor((RectTransform)pause.transform, new Vector2(1f, 1f), new Vector2(-40f, -35f), new Vector2(280f, 110f));

            // AR shell: coaching text, tracking indicator, marker buttons and the blocking screen.
            var coachBox = UiBuilder.Box(hud.transform, "CoachingBox", new Vector2(1180f, 96f), new Color(0f, 0f, 0f, 0.55f));
            Anchor(coachBox, new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(1180f, 96f));
            var indicator = UiBuilder.Box(coachBox, "Indicator", new Vector2(36f, 36f), Color.red);
            indicator.anchorMin = indicator.anchorMax = indicator.pivot = new Vector2(0f, 0.5f);
            indicator.anchoredPosition = new Vector2(28f, 0f);
            var coaching = UiBuilder.Label(coachBox, "CoachingText", "", 38, TextAnchor.MiddleCenter);
            var crt = coaching.rectTransform;
            crt.anchorMin = Vector2.zero;
            crt.anchorMax = Vector2.one;
            crt.offsetMin = new Vector2(90f, 0f);
            crt.offsetMax = new Vector2(-30f, 0f);

            // Free Builder owns placement (S4-T01). The other modes keep the shell's test tools until their own sprint.
            var builder = m.Mode == GameMode.FreeBuilder;
            var resetAr = UiBuilder.Button(hud.transform, "ResetAr", "Reset AR", 110f, UiBuilder.AccentDark, 34);
            Anchor((RectTransform)resetAr.transform, new Vector2(0f, 0f), new Vector2(builder ? 300f : 520f, 30f), new Vector2(builder ? 220f : 260f, 110f));

            BuildModeIntro(canvas.transform, m.Mode);

            var blocking = UiBuilder.Stretch(canvas.transform, "ArBlockingOverlay", new Color(0.02f, 0.04f, 0.08f, 0.94f));
            var blockPanel = UiBuilder.Box(blocking, "Panel", new Vector2(1200f, 640f), UiBuilder.Panel);
            var blockTitle = UiBuilder.Label(blockPanel, "Title", "", 64, TextAnchor.UpperCenter);
            TopBar(blockTitle.rectTransform, 100f);
            var blockMessage = UiBuilder.Label(blockPanel, "Message", "", 44, TextAnchor.MiddleCenter);
            var bmrt = blockMessage.rectTransform;
            bmrt.anchorMin = new Vector2(0f, 0.3f);
            bmrt.anchorMax = new Vector2(1f, 0.82f);
            bmrt.offsetMin = new Vector2(60f, 0f);
            bmrt.offsetMax = new Vector2(-60f, 0f);
            var blockRow = UiBuilder.Row(blockPanel, "Buttons", 110f, 30f);
            var brrt = (RectTransform)blockRow;
            brrt.anchorMin = new Vector2(0f, 0f);
            brrt.anchorMax = new Vector2(1f, 0f);
            brrt.pivot = new Vector2(0.5f, 0f);
            brrt.anchoredPosition = new Vector2(0f, 40f);
            brrt.sizeDelta = new Vector2(-100f, 110f);
            var primary = UiBuilder.Button(blockRow, "Primary", "Primary", 110f, UiBuilder.Accent);
            var secondary = UiBuilder.Button(blockRow, "Secondary", "Secondary", 110f, UiBuilder.AccentDark);
            blocking.gameObject.SetActive(false);

            var shell = new GameObject("ArShellHolder");
            shell.transform.SetParent(canvas.transform, false);
            if (builder) BuildBuilder(hud.transform, proxies, lineMaterial);
            else if (m.Mode == GameMode.TinyWorld) BuildTinyWorld(hud.transform);
            else if (m.Mode == GameMode.RealityDefense) BuildDefense(hud.transform);
            else BuildShellTools(hud.transform, shell, markerPrefab, lineMaterial);
            var arShell = shell.AddComponent<ArShellController>();
            Set(arShell, "_coaching", coaching);
            Set(arShell, "_indicator", indicator.GetComponent<Image>());
            Set(arShell, "_blocking", blocking.gameObject);
            Set(arShell, "_title", blockTitle);
            Set(arShell, "_message", blockMessage);
            Set(arShell, "_primary", primary);
            Set(arShell, "_primaryLabel", primary.GetComponentInChildren<Text>());
            Set(arShell, "_secondary", secondary);
            Set(arShell, "_secondaryLabel", secondary.GetComponentInChildren<Text>());
            Set(arShell, "_resetAr", resetAr);

            // Pause menu
            var pauseOverlay = UiBuilder.Stretch(canvas.transform, "PauseOverlay", UiBuilder.Dim);
            var pausePanel = UiBuilder.Box(pauseOverlay, "PausePanel", new Vector2(900f, 720f), UiBuilder.Panel);
            var pauseTitle = UiBuilder.Label(pausePanel, "Title", "Paused", 72, TextAnchor.UpperCenter);
            TopBar(pauseTitle.rectTransform, 110f);
            var pcol = UiBuilder.Column(pausePanel, "Buttons", new Vector2(760f, 520f), 24f, 0);
            pcol.anchoredPosition = new Vector2(0f, -70f);
            var resume = UiBuilder.Button(pcol, "Resume", "Resume", 120f, UiBuilder.Accent);
            var restart = UiBuilder.Button(pcol, "Restart", "Restart", 120f, UiBuilder.AccentDark);
            var toMenu = UiBuilder.Button(pcol, "ReturnToMenu", "Main menu", 120f, UiBuilder.Danger);
            pauseOverlay.gameObject.SetActive(false);

            // Results
            var resultsOverlay = UiBuilder.Stretch(canvas.transform, "ResultsOverlay", UiBuilder.Dim);
            var resultsPanel = UiBuilder.Box(resultsOverlay, "ResultsPanel", new Vector2(900f, 620f), UiBuilder.Panel);
            var resultsTitle = UiBuilder.Label(resultsPanel, "Title", "Results", 72, TextAnchor.UpperCenter);
            TopBar(resultsTitle.rectTransform, 110f);
            var resultsDetails = UiBuilder.Label(resultsPanel, "Details", "", 38, TextAnchor.UpperCenter);
            var rdrt = resultsDetails.rectTransform;
            rdrt.anchorMin = new Vector2(0f, 1f);
            rdrt.anchorMax = new Vector2(1f, 1f);
            rdrt.pivot = new Vector2(0.5f, 1f);
            rdrt.anchoredPosition = new Vector2(0f, -120f);
            rdrt.sizeDelta = new Vector2(-80f, 190f);
            resultsDetails.raycastTarget = false;
            var rcol = UiBuilder.Column(resultsPanel, "Buttons", new Vector2(760f, 270f), 24f, 0);
            rcol.anchoredPosition = new Vector2(0f, -170f);
            var rRestart = UiBuilder.Button(rcol, "Replay", "Play again", 120f, UiBuilder.Accent);
            var rMenu = UiBuilder.Button(rcol, "ReturnToMenu", "Main menu", 120f, UiBuilder.AccentDark);
            resultsOverlay.gameObject.SetActive(false);

            SetEnum(view, "_mode", (int)m.Mode);
            SetInt(view, "_comingInSprint", builder || m.Mode == GameMode.TinyWorld || m.Mode == GameMode.RealityDefense ? 0 : m.Sprint);
            Set(view, "_title", title);
            Set(view, "_subtitle", sub);
            Set(view, "_hud", hud);
            Set(view, "_pause", pause);
            Set(view, "_pausePanel", pauseOverlay.gameObject);
            Set(view, "_resume", resume);
            Set(view, "_restart", restart);
            Set(view, "_returnToMenu", toMenu);
            Set(view, "_resultsPanel", resultsOverlay.gameObject);
            Set(view, "_resultsRestart", rRestart);
            Set(view, "_resultsReturn", rMenu);
            Set(view, "_resultsHeadline", resultsTitle);
            Set(view, "_resultsDetails", resultsDetails);

            BuildConfirm(canvas.transform, Modal.ReturnConfirm, "ReturnDialog", "Leave and return to the main menu?", "Leave", "Stay");

            return Save(scene, m.SceneName);
        }

        /// <summary>The Sprint 1 test tools: tap-to-place markers, the path probe between them and the ball dropper.</summary>
        static void BuildShellTools(Transform hud, GameObject shell, GameObject markerPrefab, Material lineMaterial)
        {
            var undo = UiBuilder.Button(hud, "Undo", "Undo", 110f, UiBuilder.AccentDark, 34);
            Anchor((RectTransform)undo.transform, new Vector2(0f, 0f), new Vector2(40f, 30f), new Vector2(220f, 110f));
            var clear = UiBuilder.Button(hud, "Clear", "Clear", 110f, UiBuilder.AccentDark, 34);
            Anchor((RectTransform)clear.transform, new Vector2(0f, 0f), new Vector2(280f, 30f), new Vector2(220f, 110f));
            var dropBall = UiBuilder.Button(hud, "DropBall", "Drop ball", 110f, UiBuilder.AccentDark, 34);
            Anchor((RectTransform)dropBall.transform, new Vector2(0f, 0f), new Vector2(820f, 30f), new Vector2(300f, 110f));
            var clearBalls = UiBuilder.Button(hud, "ClearBalls", "Clear balls", 110f, UiBuilder.AccentDark, 34);
            Anchor((RectTransform)clearBalls.transform, new Vector2(0f, 0f), new Vector2(1140f, 30f), new Vector2(300f, 110f));

            var place = shell.AddComponent<TapPlaceController>();
            Set(place, "_markerPrefab", markerPrefab);
            Set(place, "_undo", undo);
            Set(place, "_clear", clear);
            var dropper = shell.AddComponent<BallDropper>();
            Set(dropper, "_drop", dropBall);
            Set(dropper, "_clear", clearBalls);
            Set(dropper, "_material", AssetDatabase.LoadAssetAtPath<Material>("Assets/RealityForge/Shell/Materials/PlacedMarker.mat"));
            var probe = shell.AddComponent<PathProbe>();
            Set(probe, "_markers", place);
            Set(probe, "_material", lineMaterial);
        }

        /// <summary>
        /// Free Builder (S4-T01): the controller in the scene, the palette on the left, the edit panel for the
        /// selected prop on the right, scene and view controls along the bottom and a hint line above them.
        /// </summary>
        static void BuildBuilder(Transform hud, RealityForge.PhysicsProxies.ProxyManager proxies, Material lineMaterial)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PropCatalog>(BuilderAssetGenerator.CatalogPath);
            if (catalog == null) throw new InvalidOperationException("Builder palette missing. Run BuilderAssetGenerator.BuildAll first.");

            var controller = new GameObject("Builder").AddComponent<BuilderController>();
            Set(controller, "_catalog", catalog);
            Set(controller, "_proxies", proxies);
            Set(controller, "_selectionMaterial", AssetDatabase.LoadAssetAtPath<Material>(BuilderAssetGenerator.SelectionMaterialPath));
            Set(controller, "_lineMaterial", lineMaterial);

            var holder = new GameObject("BuilderViewHolder", typeof(RectTransform));
            holder.transform.SetParent(hud, false);
            Stretch((RectTransform)holder.transform);
            var view = holder.AddComponent<BuilderView>();
            Set(view, "_controller", controller);

            // Palette: two columns under the mode title.
            var props = catalog.Props;
            var palette = new Object[props.Count];
            for (var i = 0; i < props.Count; i++)
            {
                var b = UiBuilder.Button(holder.transform, "Prop_" + props[i].Id, props[i].DisplayName, 110f, UiBuilder.AccentDark, 32);
                Anchor((RectTransform)b.transform, new Vector2(0f, 1f), new Vector2(40f + (i % 2) * 182f, -150f - (i / 2) * 120f), new Vector2(170f, 110f));
                palette[i] = b;
            }

            SetArray(view, "_palette", palette);

            // Hint line above the bottom row.
            var hintBox = UiBuilder.Box(holder.transform, "HintBox", new Vector2(1180f, 96f), new Color(0f, 0f, 0f, 0.55f));
            Anchor(hintBox, new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(1180f, 96f));
            hintBox.GetComponent<Image>().raycastTarget = false;
            var hint = UiBuilder.Label(hintBox, "Hint", "", 30, TextAnchor.MiddleCenter);
            Stretch(hint.rectTransform);
            hint.rectTransform.offsetMin = new Vector2(16f, 4f);
            hint.rectTransform.offsetMax = new Vector2(-16f, -4f);
            hint.resizeTextForBestFit = true;
            hint.resizeTextMinSize = 18;
            hint.resizeTextMaxSize = 30;
            hint.raycastTarget = false;
            Set(view, "_hint", hint);

            // Edit panel for the selected prop: the button fallback for every gesture.
            var panel = UiBuilder.Box(holder.transform, "EditPanel", new Vector2(340f, 730f), new Color(0f, 0f, 0f, 0.5f));
            Anchor(panel, new Vector2(1f, 1f), new Vector2(-40f, -160f), new Vector2(340f, 730f));
            var selected = UiBuilder.Label(panel, "Selected", "", 32, TextAnchor.MiddleCenter);
            Anchor(selected.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(320f, 50f));
            Set(view, "_editPanel", panel.gameObject);
            Set(view, "_selectedLabel", selected);

            var row = 0;
            var bind = EditButton(panel, "Bind", "Bind", row++, 0, wide: true);
            Set(view, "_bind", bind);
            Set(view, "_bindLabel", bind.GetComponentInChildren<Text>());
            Set(view, "_duplicate", EditButton(panel, "Duplicate", "Copy", row, 0));
            Set(view, "_delete", EditButton(panel, "Delete", "Delete", row++, 1, UiBuilder.Danger));
            Set(view, "_rotateLeft", EditButton(panel, "RotateLeft", "Turn left", row, 0));
            Set(view, "_rotateRight", EditButton(panel, "RotateRight", "Turn right", row++, 1));
            Set(view, "_smaller", EditButton(panel, "Smaller", "Smaller", row, 0));
            Set(view, "_bigger", EditButton(panel, "Bigger", "Bigger", row++, 1));
            Set(view, "_nudgeLeft", EditButton(panel, "NudgeLeft", "Left", row, 0));
            Set(view, "_nudgeRight", EditButton(panel, "NudgeRight", "Right", row++, 1));
            Set(view, "_nudgeAway", EditButton(panel, "NudgeAway", "Away", row, 0));
            Set(view, "_nudgeToward", EditButton(panel, "NudgeToward", "Closer", row++, 1));
            Set(view, "_deselect", EditButton(panel, "Deselect", "Done", row, 0, wide: true));
            panel.gameObject.SetActive(false);

            // Bottom row: scene reset and the demonstration toggles. Reset AR is the shell's button beside them.
            Set(view, "_resetScene", BottomButton(holder.transform, "ResetScene", "Reset scene", 40f, 240f, out _));
            Set(view, "_aiVision", BottomButton(holder.transform, "AiVision", "AI Vision: off", 540f, 300f, out var aiLabel));
            Set(view, "_aiVisionLabel", aiLabel);
            Set(view, "_proxies", BottomButton(holder.transform, "Proxies", "Proxies: off", 860f, 240f, out var proxiesLabel));
            Set(view, "_proxiesLabel", proxiesLabel);
            Set(view, "_axes", BottomButton(holder.transform, "Axes", "Axes: off", 1120f, 200f, out var axesLabel));
            Set(view, "_axesLabel", axesLabel);
            Set(view, "_status", BottomButton(holder.transform, "Status", "Status: off", 1340f, 200f, out var statusLabel));
            Set(view, "_statusLabel", statusLabel);

            BuildSavePanel(holder.transform, controller, props.Count);

            // Mark object (S7-T04), at the right end of the bottom row.
            BuildMarkTool(hud, 1560f, 320f);
        }

        /// <summary>S4-T02: the Saves button under the palette and the slot list it opens.</summary>
        static void BuildSavePanel(Transform holder, BuilderController controller, int paletteCount)
        {
            var rows = (paletteCount + 1) / 2;
            var open = UiBuilder.Button(holder, "Saves", "Saves", 110f, UiBuilder.Accent, 32);
            Anchor((RectTransform)open.transform, new Vector2(0f, 1f), new Vector2(40f, -150f - rows * 120f - 10f), new Vector2(352f, 110f));

            var panel = UiBuilder.Box(holder, "SavePanel", new Vector2(1180f, 800f), UiBuilder.Panel);
            Anchor(panel, new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(1180f, 800f));
            var title = UiBuilder.Label(panel, "Title", "Saves", 48, TextAnchor.MiddleLeft);
            Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -20f), new Vector2(600f, 64f));
            var close = UiBuilder.Button(panel, "Close", "Close", 70f, UiBuilder.AccentDark, 30);
            Anchor((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(-20f, -20f), new Vector2(180f, 70f));
            var help = UiBuilder.Label(panel, "Help", "", 26, TextAnchor.UpperLeft);
            Anchor(help.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -96f), new Vector2(1120f, 110f));
            help.color = new Color(1f, 1f, 1f, 0.8f);

            var slotCount = BuilderSaveSlots.SlotCount;
            var labels = new Object[slotCount];
            var save = new Object[slotCount];
            var load = new Object[slotCount];
            var rename = new Object[slotCount];
            var delete = new Object[slotCount];
            for (var i = 0; i < slotCount; i++)
            {
                var y = -215f - i * 100f;
                var label = UiBuilder.Label(panel, "Slot" + (i + 1), "", 28, TextAnchor.MiddleLeft);
                Anchor(label.rectTransform, new Vector2(0f, 1f), new Vector2(30f, y), new Vector2(500f, 86f));
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 18;
                label.resizeTextMaxSize = 28;
                labels[i] = label;
                save[i] = SlotButton(panel, "Save" + (i + 1), "Save", 540f, y, UiBuilder.Accent);
                load[i] = SlotButton(panel, "Load" + (i + 1), "Load", 695f, y, UiBuilder.AccentDark);
                rename[i] = SlotButton(panel, "Rename" + (i + 1), "Rename", 850f, y, UiBuilder.AccentDark);
                delete[i] = SlotButton(panel, "Delete" + (i + 1), "Delete", 1005f, y, UiBuilder.Danger);
            }

            var renameRow = new GameObject("RenameRow", typeof(RectTransform));
            renameRow.transform.SetParent(panel, false);
            Stretch((RectTransform)renameRow.transform);
            var field = UiBuilder.InputField(renameRow.transform, "Name", "Scene name", 32, BuilderSaveCodec.MaxNameLength);
            Anchor((RectTransform)field.transform, new Vector2(0f, 1f), new Vector2(30f, -620f), new Vector2(700f, 86f));
            var ok = SlotButton((RectTransform)renameRow.transform, "RenameOk", "OK", 750f, -620f, UiBuilder.Accent, 180f);
            var cancel = SlotButton((RectTransform)renameRow.transform, "RenameCancel", "Cancel", 950f, -620f, UiBuilder.AccentDark, 200f);

            var status = UiBuilder.Label(panel, "Status", "", 28, TextAnchor.MiddleLeft);
            Anchor(status.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -720f), new Vector2(1120f, 60f));
            status.resizeTextForBestFit = true;
            status.resizeTextMinSize = 18;
            status.resizeTextMaxSize = 28;

            var view = holder.gameObject.AddComponent<BuilderSavePanel>();
            Set(view, "_controller", controller);
            Set(view, "_open", open);
            Set(view, "_panel", panel.gameObject);
            Set(view, "_help", help);
            Set(view, "_status", status);
            Set(view, "_close", close);
            SetArray(view, "_slotLabels", labels);
            SetArray(view, "_save", save);
            SetArray(view, "_load", load);
            SetArray(view, "_rename", rename);
            SetArray(view, "_delete", delete);
            Set(view, "_renameRow", renameRow);
            Set(view, "_renameField", field);
            Set(view, "_renameOk", ok);
            Set(view, "_renameCancel", cancel);
            renameRow.SetActive(false);
            panel.gameObject.SetActive(false);
        }

        static Button SlotButton(RectTransform panel, string name, string label, float x, float y, Color color, float width = 145f)
        {
            var b = UiBuilder.Button(panel, name, label, 86f, color, 28);
            Anchor((RectTransform)b.transform, new Vector2(0f, 1f), new Vector2(x, y), new Vector2(width, 86f));
            return b;
        }

        static Button EditButton(RectTransform panel, string name, string label, int row, int column, Color? color = null, bool wide = false)
        {
            var b = UiBuilder.Button(panel, name, label, 78f, color ?? UiBuilder.AccentDark, 30);
            var width = wide ? 320f : 155f;
            Anchor((RectTransform)b.transform, new Vector2(0f, 1f), new Vector2(10f + column * 165f, -70f - row * 88f), new Vector2(width, 78f));
            return b;
        }

        static Button BottomButton(Transform parent, string name, string label, float x, float width, out Text text)
        {
            // 110 units is about 42 dp on a 2400x1080 phone; 90 was 34 dp (S7-T07 quality tour).
            var b = UiBuilder.Button(parent, name, label, 110f, UiBuilder.AccentDark, 32);
            Anchor((RectTransform)b.transform, new Vector2(0f, 0f), new Vector2(x, 30f), new Vector2(width, 110f));
            text = b.GetComponentInChildren<Text>();
            return b;
        }

        // ---- Helpers ----

        static void AddCamera()
        {
            var go = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            go.tag = "MainCamera";
            var cam = go.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = UiBuilder.Background;
            cam.orthographic = false;
            cam.transform.position = new Vector3(0f, 1f, -10f);
        }

        static string Save(Scene scene, string name)
        {
            var path = $"{SceneDir}/{name}.unity";
            if (!EditorSceneManager.SaveScene(scene, path)) throw new IOException("Could not save " + path);
            return path;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static void Center(RectTransform rt, Vector2 size, float y)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = new Vector2(0f, y);
        }

        static void Anchor(RectTransform rt, Vector2 corner, Vector2 offset, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = corner;
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
        }

        static void TopBar(RectTransform rt, float height)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -30f);
            rt.sizeDelta = new Vector2(0f, height);
        }

        static void PlaceBottom(RectTransform rt, float bottom, float height)
        {
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, bottom);
            rt.sizeDelta = new Vector2(0f, height);
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) throw new InvalidOperationException($"{target.GetType().Name} has no serialized field '{field}'.");
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null || !prop.isArray) throw new InvalidOperationException($"{target.GetType().Name} has no serialized array '{field}'.");
            prop.arraySize = values.Length;
            for (var i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetEnum(Object target, string field, int index)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) throw new InvalidOperationException($"{target.GetType().Name} has no serialized field '{field}'.");
            prop.enumValueIndex = index;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetInt(Object target, string field, int value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) throw new InvalidOperationException($"{target.GetType().Name} has no serialized field '{field}'.");
            prop.intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
