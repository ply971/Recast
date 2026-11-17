using System.IO;
using RealityForge.Core;
using RealityForge.Interaction;
using UnityEngine;

namespace RealityForge.Bootstrap
{
    /// <summary>
    /// Composition root. Lives in the persistent Bootstrap scene, builds the app services once,
    /// registers them and drives the back button. Duplicates destroy themselves so entering and leaving
    /// modes can never create a second set of managers.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class AppRoot : MonoBehaviour
    {
        static AppRoot _instance;

        SceneModeLoader _loader;
        AppFlow _flow;
        SettingsService _settings;
        PerformanceCounters _counters;
        IBackInput _back;

        public static int LiveInstanceCount { get; private set; }

        void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            LiveInstanceCount++;
            DontDestroyOnLoad(gameObject);

            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            var path = Path.Combine(Application.persistentDataPath, "settings.json");
            _settings = new SettingsService(new FileSettingsStorage(path), w => Log.Warning(LogCategory.App, w));
            _settings.Load();

            _loader = new SceneModeLoader();
            _flow = new AppFlow(_loader);
            _back = new BackInputSystemAdapter();
            _flow.ExitRequested += OnExitRequested;
            _flow.StateChanged += OnStateChanged;
            _counters = new PerformanceCounters();

            var registry = Services.Current;
            registry.Register(_settings);
            registry.Register(_flow);
            registry.Register(_counters);
            registry.Register(new PerceptionDemand());
            registry.Register(new ModeResults());
            registry.Register(new MarkingState());
            registry.Register<ISoundPlayer>(gameObject.AddComponent<RealityForge.Audio.ProceduralSoundPlayer>());

            Log.Info(LogCategory.App, "RealityForge started. " + BuildMetadata.Current + " on " + LogExporter.DeviceInfo());
        }

        void Start()
        {
            if (_instance == this) _flow.Start();
        }

        void Update()
        {
            if (_instance != this) return;
            _counters.Record(_counters.FrameMs, Time.unscaledDeltaTime * 1000f);
            if (_back.WasPressedThisFrame()) _flow.HandleBack();
        }

        void OnDestroy()
        {
            if (_instance != this) return;
            _flow.ExitRequested -= OnExitRequested;
            _flow.StateChanged -= OnStateChanged;
            _flow.Dispose();
            Services.Current.Unregister<AppFlow>();
            Services.Current.Unregister<SettingsService>();
            Services.Current.Unregister<PerformanceCounters>();
            Services.Current.Unregister<ModeResults>();
            Services.Current.Unregister<MarkingState>();
            Services.Current.Unregister<ISoundPlayer>();
            LiveInstanceCount--;
            _instance = null;
        }

        void OnApplicationPause(bool paused)
        {
            // Backgrounding while playing opens the pause menu so the player never returns mid-action.
            if (paused && _instance == this && _flow != null) _flow.Pause();
        }

        void OnStateChanged(AppState from, AppState to) =>
            Log.Info(LogCategory.App, "state " + from + " -> " + to + " (" + _flow.Mode + ")");

        void OnExitRequested()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
