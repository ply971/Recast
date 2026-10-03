using System.Diagnostics;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Perception
{
    /// <summary>
    /// Runs perception inside a mode scene: detector, tracker and 3D fusion (S2-T01, T03, T04).
    /// It waits for the AR session, then starts on the device path. In the editor, when there is no AR device,
    /// it runs a simulated scene so AI Vision can be seen without a phone. It stays idle unless AI Vision or
    /// another consumer needs it. Only confirmed, currently seen objects are re-placed in 3D. Occluded objects
    /// keep their last position instead of being measured against whatever hides them.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class PerceptionDriver : MonoBehaviour, IPerceptionStatus
    {
        enum Mode
        {
            Waiting,
            Device,
            Simulated,
        }

        [SerializeField] bool _simulateInEditor = true;

#if UNITY_EDITOR
        /// <summary>
        /// Editor only: wraps the device detector when perception starts, for example SimLab's phone emulation (rate,
        /// latency, jitter, drops). Not compiled into builds, so phones always run the detector unwrapped.
        /// </summary>
        public static System.Func<IObjectDetector, IObjectDetector> EditorDetectorDecorator;
#endif

        /// <summary>Run the detector only when the surprise gate expects it to reduce map error (PERCEPTION_METHOD.md).</summary>
        [SerializeField] bool _adaptiveDetection = true;

        [SerializeField] SurpriseSettings _surprise = new SurpriseSettings();

        /// <summary>Look at overlapping tiles of the camera picture as well as the whole frame, so small objects are found.</summary>
        [SerializeField] bool _tiledDetection = true;

        Mode _mode = Mode.Waiting;
        // Two serial ~170 ms A73 detections plus frame quantization exceed the old 350 ms occlusion grace.
        // Keep the 1.2 s loss timeout; this grace only prevents flicker between healthy results.
        readonly TrackerSettings _tracking = new TrackerSettings { OccludeAfterSeconds = 0.5f };
        ObjectTracker _tracker;
        PerceptionPipeline _pipeline;
        DepthFusion _fusion;
        ObservationStore _store;
        PerceptionDemand _demand;
        IObjectDetector _detector;
        IFrameSource _frames;
        IViewProjector _projector;
        IDepthProvider _depth;
        IPlaneProvider _planes;
        ISessionProvider _session;
        ICameraProvider _camera;
        PerformanceCounters _counters;
        SettingsService _settings;
        PoseHistory _simPoses;
        readonly PoseHistory _gatePoses = new PoseHistory(120);
        SurpriseGate _gate;
        int _fusionMs;
        double _nextFusion;
        double _nextPerfLog;
        ClassMap _classes;
        DetectorModel _model;
        bool _registered;
        bool _ownsProjector;

        // ---- IPerceptionStatus ----

        public PerceptionState State => _pipeline?.State ?? PerceptionState.Idle;
        public string Message => _pipeline?.Message ?? (_mode == Mode.Waiting ? "Waiting for the camera." : string.Empty);
        public string ModelName => _pipeline?.ModelName ?? "none";
        public float DetectorHz => _pipeline?.DetectorHz ?? 0f;
        public float MeasuredDetectorHz => _pipeline?.MeasuredDetectorHz ?? 0f;
        public long FramesSubmitted => _pipeline?.FramesSubmitted ?? 0;
        public long ResultsCollected => _pipeline?.ResultsCollected ?? 0;
        public long FramesDropped => _pipeline?.FramesDropped ?? 0;
        public long Stalls => _pipeline?.Stalls ?? 0;

        public bool IsSimulated => _mode == Mode.Simulated;

        void OnEnable()
        {
            var services = Services.Current;
            services.TryGet(out _session);
            services.TryGet(out _camera);
            services.TryGet(out _counters);
            services.TryGet(out _settings);
            services.TryGet(out _planes);

            if (!services.TryGet(out _demand))
            {
                _demand = new PerceptionDemand();
                services.Register(_demand);
            }

            _classes = ClassMap.LoadFromResources();
            _tracker = new ObjectTracker(_tracking);
            _store = new ObservationStore();
            _tracker.Changed += OnTrackChanged;
            if (_counters != null) _fusionMs = _counters.Register("fusion_ms");

            services.Unregister<IObjectTracker>();
            services.Unregister<ObservationStore>();
            services.Unregister<IPerceptionStatus>();
            services.Register<IObjectTracker>(_tracker);
            services.Register(_store);
            services.Register<IPerceptionStatus>(this);
            _registered = true;

            _mode = Mode.Waiting;
        }

        void OnDisable()
        {
            if (_tracker != null) _tracker.Changed -= OnTrackChanged;

            if (_registered)
            {
                var services = Services.Current;
                if (services.TryGet<IObjectTracker>(out var t) && ReferenceEquals(t, _tracker)) services.Unregister<IObjectTracker>();
                if (services.TryGet<ObservationStore>(out var s) && ReferenceEquals(s, _store)) services.Unregister<ObservationStore>();
                if (services.TryGet<IPerceptionStatus>(out var p) && ReferenceEquals(p, this)) services.Unregister<IPerceptionStatus>();
                _registered = false;
            }

            if (_ownsProjector)
            {
                var services = Services.Current;
                if (services.TryGet<IViewProjector>(out var vp) && ReferenceEquals(vp, _projector)) services.Unregister<IViewProjector>();
                _ownsProjector = false;
            }

            _detector?.Dispose();
            _detector = null;
            _pipeline = null;
            _fusion = null;
            _mode = Mode.Waiting;
        }

        // Frame acquisition and AR pose history use this clock too. A per-mode Stopwatch
        // changes the origin and breaks latency, track aging and pose lookup after menu time.
        double Now => Time.realtimeSinceStartupAsDouble;

        void Update()
        {
            if (!Wanted())
            {
                return;
            }

            if (_mode == Mode.Waiting) TryStart();
            if (_mode == Mode.Waiting) return;

            var now = Now;
            if (_mode == Mode.Simulated && _camera != null && _camera.HasCamera)
                _simPoses.Record(now, _camera.CameraTransform.position, _camera.CameraTransform.rotation);
            if (_camera != null && _camera.HasCamera)
                _gatePoses.Record(now, _camera.CameraTransform.position, _camera.CameraTransform.rotation);

            var preset = _settings != null ? _settings.Current.performancePreset : PerformancePreset.Balanced;
            _pipeline.DetectorHz = PerformancePresets.DetectorHz(preset);
            _tracking.Model = _settings != null ? _settings.Current.trackingModel : TrackingModel.Legacy;
            if (_tracker.Predictor is ReprojectionPredictor reprojection) reprojection.AbsoluteFallback = _tracking.Model == TrackingModel.WorldSpace;

            // The player can switch models in Settings. Restart perception on the other one.
            if (_mode == Mode.Device && _settings != null && _settings.Current.detectorModel != _model)
            {
                Restart();
                return;
            }

            _pipeline.Tick(now);
            if (now >= _nextPerfLog && _pipeline.State == PerceptionState.Running)
            {
                _nextPerfLog = now + 10.0;
                LogPerformance(preset);
            }

            if (_pipeline.State == PerceptionState.Running && now >= _nextFusion)
            {
                _nextFusion = now + 1.0 / PerformancePresets.FusionHz(preset);
                Fuse(now);
            }
        }

        bool Wanted()
        {
            var aiVision = _settings != null && _settings.Current.aiVisionMode != AiVisionMode.Off;
            return aiVision || (_demand != null && _demand.Any);
        }

        void TryStart()
        {
            if (_session == null) return;

            if (_session.Status == SessionStatus.Tracking && Services.Current.TryGet(out _frames) && Services.Current.TryGet(out _projector))
            {
                Services.Current.TryGet(out _depth);
                _model = _settings != null ? _settings.Current.detectorModel : DetectorModel.Nano;
                _detector = DetectorFactory.CreateForDevice(_classes, _model);
#if UNITY_EDITOR
                if (EditorDetectorDecorator != null) _detector = EditorDetectorDecorator(_detector);
#endif
                Build(Mode.Device);
                return;
            }

            var noDevice = _session.Status == SessionStatus.Unsupported || _session.Status == SessionStatus.Failed;
            if (Application.isEditor && _simulateInEditor && noDevice) StartSimulated();
        }

        void StartSimulated()
        {
            var cam = Camera.main;
            _simPoses = new PoseHistory(120);
            var clock = (System.Func<double>)(() => Now);
            _projector = new PinholeProjector(_simPoses, cam != null ? cam.fieldOfView : 60f, cam != null ? cam.aspect : 16f / 9f);
            _depth = new FunctionDepth(_ => 1.4f);
            _frames = new SyntheticFrameSource(clock);
            _detector = new SyntheticDetector(SyntheticScene.CreateDemo(), clock);
            if (_camera != null && _camera.HasCamera) _simPoses.Record(Now, _camera.CameraTransform.position, _camera.CameraTransform.rotation);
            Build(Mode.Simulated);
        }

        void Build(Mode mode)
        {
            _fusion = new DepthFusion(_projector, _depth) { Surfaces = _planes as ISupportSurfaceRaycaster };
            _tracker.Predictor = new ReprojectionPredictor(_store, _projector);
            _tracker.Locator = new DetectionLocator(_fusion, _planes);
            _pipeline = new PerceptionPipeline(_frames, _detector, _tracker, _counters);
            _gate = _adaptiveDetection ? new SurpriseGate(_tracker, _store, _gatePoses, _surprise, tracking: _tracking) : null;
            _pipeline.Gate = _gate;
            _pipeline.Tiles = _tiledDetection ? new TilePlanner() : null;
            _mode = mode;
            Log.Info(LogCategory.ML, "perception started: " + mode + ", model " + _detector.ModelName + ", frames from " + _frames.Description);

            if (mode != Mode.Simulated) return;

            // The simulated camera has its own projector. Replace the AR rig's, which has no real matrices in the editor.
            var services = Services.Current;
            services.Unregister<IViewProjector>();
            services.Register(_projector);
            _ownsProjector = true;
        }

        void Restart()
        {
            _detector?.Dispose();
            _detector = null;
            _pipeline = null;
            _fusion = null;
            _tracker.Reset();
            _store.Clear();
            _mode = Mode.Waiting;
        }

        void LogPerformance(PerformancePreset preset)
        {
            // One line every ten seconds. The exported log is the record of an on-device benchmark run.
            var inference = _counters != null ? _counters.Average(_counters.Register("inference_ms")) : 0f;
            var latency = _counters != null ? _counters.Average(_counters.Register("detect_latency_ms")) : 0f;
            var fusion = _counters != null ? _counters.Average(_fusionMs) : 0f;
            var frame = _counters != null ? _counters.Average(_counters.FrameMs) : 0f;
            Log.Info(LogCategory.ML,
                "perf model=" + _pipeline.ModelName + " tracking=" + _tracking.Model + " preset=" + preset + " hz=" + _pipeline.MeasuredDetectorHz.ToString("0.0")
                + " infer_ms=" + inference.ToString("0.0") + " latency_ms=" + latency.ToString("0.0") + " fusion_ms=" + fusion.ToString("0.00")
                + " frame_ms=" + frame.ToString("0.0") + " dropped=" + _pipeline.FramesDropped + " stalls=" + _pipeline.Stalls
                + " tracks=" + _tracker.ConfirmedCount + " created=" + _tracker.TracksCreated + " lost=" + _tracker.TracksLost
                + " tile_passes=" + _pipeline.TilePasses + " excused=" + _tracker.ExcusedMisses
                + " cand_dropped=" + _tracker.CandidatesDropped + " weak_matches=" + _tracker.LowConfidenceMatches
                + " lost_evidence=" + _tracker.LostByEvidence + " lost_timeout=" + _tracker.LostByTimeout
                + " gated=" + _tracker.GatedPairs + " world_matches=" + _tracker.WorldMatches + " support=" + _tracker.SupportMatches
                + " merged=" + _tracker.MergedDuplicates
                + " cross_class=" + _tracker.CrossClassMatches + " class_switches=" + _tracker.ClassSwitches
                + (_gate != null ? " gate_runs=" + _gate.Runs + " gate_skips=" + _gate.Skips + " gate_cost_ms=" + _gate.CostMs.ToString("0") : " gate=off"));
        }

        void Fuse(double now)
        {
            var ticks = Stopwatch.GetTimestamp();
            Plane? support = null;
            if (_planes != null && _planes.TryGetSupportPlane(out var plane)) support = plane;

            var worldSpace = _tracking.Model == TrackingModel.WorldSpace;
            var tracks = _tracker.Tracks;
            for (var i = 0; i < tracks.Count; i++)
            {
                var t = tracks[i];
                if (t.State != TrackState.Tracked) continue;
                if (!worldSpace)
                {
                    if (_fusion.TryFuse(t, now, support, out var obs)) _store.Set(obs);
                    continue;
                }

                // WorldSpace: geometry changes only with measurements (section 7). Place the measured box with the camera
                // pose of its own frame, once per measurement. Fusing the coasting prediction at the current pose dragged
                // objects away along wrong rays when the camera turned (SimLab S4), and that wrong position then fed the
                // predictor and the visibility test.
                if (_store.TryGet(t.TrackId, out var last) && last.Timestamp >= t.LastSeen) continue;
                if (DepthFusion.IsCutOff(t.MeasuredBox)) continue;
                var predicted = t.Box;
                t.Box = t.MeasuredBox;
                var placed = _fusion.TryFuse(t, t.LastSeen, support, out var measured);
                t.Box = predicted;
                if (placed) _store.Set(measured);
            }

            if (_counters != null)
                _counters.Record(_fusionMs, (float)((Stopwatch.GetTimestamp() - ticks) * 1000.0 / Stopwatch.Frequency));
        }

        void OnTrackChanged(TrackEvent e)
        {
            if (e.Change == TrackChange.Lost) _store.Remove(e.Track.TrackId);
            Log.Trace(LogCategory.ML, "track " + e.Track.TrackId + " " + e.Change);
        }
    }
}
