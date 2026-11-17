using System.Text;
using RealityForge.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RealityForge.Debugging
{
    /// <summary>
    /// AI Vision: shows what the perception system thinks (S2-T05). Boxes with labels, then IDs and states, then
    /// 3D proxies and timings, depending on the setting. It is off by default, does nothing while off, draws through
    /// a pool so it does not allocate while running, and keeps labels stable so text is only rebuilt when it changes.
    /// State is shown by marker and word as well as colour, and high contrast widens the outlines.
    /// </summary>
    public sealed class AiVisionView : MonoBehaviour
    {
        public const int MaxBoxes = 64;

        [SerializeField] RectTransform _boxRoot;
        [SerializeField] GameObject _panelRoot;
        [SerializeField] Text _timingText;
        [SerializeField] AiVisionGizmos _gizmos;
        [SerializeField, Min(0.01f)] float _refreshSeconds = 1f / 30f;

        sealed class Widget
        {
            public RectTransform Root;
            public DetectionBoxGraphic Box;
            public Text Label;
            public long Key;
            public bool Shown;
        }

        readonly Widget[] _pool = new Widget[MaxBoxes];
        readonly StringBuilder _sb = new StringBuilder(128);
        SettingsService _settings;
        AiVisionMode _mode;
        bool _highContrast;
        float _next;
        long _timingKey;
        Font _font;

        public int ActiveBoxCount { get; private set; }
        public int PoolSize => _pool.Length;
        public AiVisionMode Mode => _mode;

        void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            for (var i = 0; i < _pool.Length; i++) _pool[i] = CreateWidget(i);
        }

        void OnEnable()
        {
            Services.Current.TryGet(out _settings);
            if (_settings != null)
            {
                _settings.Changed += OnSettingsChanged;
                Apply(_settings.Current);
            }
            else
            {
                Apply(new AppSettings());
            }
        }

        void OnDisable()
        {
            if (_settings != null) _settings.Changed -= OnSettingsChanged;
            _settings = null;
            HideAll();
        }

        void OnSettingsChanged(AppSettings s) => Apply(s);

        void Apply(AppSettings s)
        {
            _mode = s.aiVisionMode;
            _highContrast = s.highContrast;
            _timingKey = 0;
            for (var i = 0; i < _pool.Length; i++) _pool[i].Key = 0;
            if (_mode == AiVisionMode.Off) HideAll();
            // The timing panel shows once a mode's tracker is there (Draw), not as an empty box on the menu (S7-T07).
            if (_panelRoot != null && _mode != AiVisionMode.Full) _panelRoot.SetActive(false);
        }

        void LateUpdate()
        {
            if (_mode == AiVisionMode.Off) return;
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + _refreshSeconds;
            Draw();
        }

        void Draw()
        {
            var services = Services.Current;
            if (!services.TryGet<IObjectTracker>(out var tracker) || !services.TryGet<IViewProjector>(out var projector))
            {
                HideAll();
                if (_panelRoot != null) _panelRoot.SetActive(false);
                return;
            }

            if (_panelRoot != null && _panelRoot.activeSelf != (_mode == AiVisionMode.Full)) _panelRoot.SetActive(_mode == AiVisionMode.Full);

            services.TryGet<ObservationStore>(out var store);
            services.TryGet<ICameraProvider>(out var camera);

            var used = 0;
            var gizmos = 0;
            var tracks = tracker.Tracks;
            for (var i = 0; i < tracks.Count && used < MaxBoxes; i++)
            {
                var t = tracks[i];
                if (!TryViewportRect(projector, t.Box, out var min, out var max)) continue;

                var w = _pool[used++];
                Place(w, t, min, max, store, camera);

                if (_mode == AiVisionMode.Full && _gizmos != null && store != null && t.State != TrackState.Candidate
                    && store.TryGet(t.TrackId, out var obs))
                {
                    var style = TrackStyle.For(t.State, TrackStyle.IsMoving(t), _highContrast);
                    _gizmos.Show(gizmos++, obs.Position, obs.Orientation, obs.Extents, style.Color);
                }
            }

            for (var i = used; i < _pool.Length; i++) Hide(_pool[i]);
            ActiveBoxCount = used;
            _gizmos?.HideFrom(gizmos);

            if (_mode == AiVisionMode.Full && _timingText != null) DrawTimings(services, tracker);
        }

        static bool TryViewportRect(IViewProjector projector, Rect box, out Vector2 min, out Vector2 max)
        {
            min = default;
            max = default;

            // The box is image space, y down. Image UV has its origin at the bottom left.
            var a = new Vector2(box.xMin, 1f - box.yMin);
            var b = new Vector2(box.xMax, 1f - box.yMax);
            if (!projector.TryImageUvToViewport(a, out var va) || !projector.TryImageUvToViewport(b, out var vb)) return false;

            // A rotated or mirrored screen swaps which corner is which, so take the bounds.
            min = new Vector2(Mathf.Min(va.x, vb.x), Mathf.Min(va.y, vb.y));
            max = new Vector2(Mathf.Max(va.x, vb.x), Mathf.Max(va.y, vb.y));
            return true;
        }

        void Place(Widget w, TrackedObject2D t, Vector2 min, Vector2 max, ObservationStore store, ICameraProvider camera)
        {
            var moving = TrackStyle.IsMoving(t);
            var style = TrackStyle.For(t.State, moving, _highContrast);

            w.Root.anchorMin = min;
            w.Root.anchorMax = max;
            w.Root.offsetMin = Vector2.zero;
            w.Root.offsetMax = Vector2.zero;
            w.Box.color = style.Color;
            w.Box.OutlineWidth = style.OutlineWidth;
            w.Label.color = style.Color;
            if (!w.Shown)
            {
                w.Root.gameObject.SetActive(true);
                w.Shown = true;
            }

            var percent = Mathf.RoundToInt(t.Confidence * 100f);
            var distanceCm = -1;
            var quality = DepthQuality.None;
            if (_mode == AiVisionMode.Full && store != null && camera != null && camera.HasCamera && store.TryGet(t.TrackId, out var obs))
            {
                distanceCm = Mathf.RoundToInt(Vector3.Distance(camera.CameraTransform.position, obs.Position) * 100f);
                quality = obs.DepthQuality;
            }

            // Only rebuild the text when something the player can read has changed.
            var key = ((long)t.TrackId << 40) ^ ((long)(int)t.State << 36) ^ ((moving ? 1L : 0L) << 35)
                      ^ ((long)percent << 24) ^ ((long)(distanceCm + 1) << 4) ^ (long)quality ^ ((long)_mode << 60);
            if (key == w.Key) return;
            w.Key = key;

            _sb.Clear();
            _sb.Append(style.Marker).Append(' ');
            if (_mode != AiVisionMode.Labels) _sb.Append('#').Append(t.TrackId).Append(' ');
            _sb.Append(t.Label).Append(' ').Append(percent).Append('%');
            if (_mode != AiVisionMode.Labels) _sb.Append(' ').Append(style.StateWord);
            if (_mode == AiVisionMode.Full && distanceCm >= 0) _sb.Append(' ').Append(distanceCm).Append(" cm ").Append(QualityWord(quality));
            w.Label.text = _sb.ToString();
        }

        static string QualityWord(DepthQuality q)
        {
            switch (q)
            {
                case DepthQuality.Good: return "depth good";
                case DepthQuality.Ok: return "depth ok";
                case DepthQuality.Low: return "depth low";
                default: return "plane only";
            }
        }

        void DrawTimings(ServiceRegistry services, IObjectTracker tracker)
        {
            services.TryGet<IPerceptionStatus>(out var status);
            services.TryGet<PerformanceCounters>(out var counters);
            services.TryGet<IDepthProvider>(out var depth);

            var hz = status != null ? Mathf.RoundToInt(status.MeasuredDetectorHz * 10f) : 0;
            var inference = counters != null && counters.Count > 1 ? Mathf.RoundToInt(AverageOf(counters, "inference_ms")) : 0;
            var latency = counters != null ? Mathf.RoundToInt(AverageOf(counters, "detect_latency_ms")) : 0;
            var fusion = counters != null ? Mathf.RoundToInt(AverageOf(counters, "fusion_ms") * 10f) : 0;
            var key = ((long)hz << 48) ^ ((long)inference << 36) ^ ((long)latency << 24) ^ ((long)fusion << 12)
                      ^ ((long)tracker.ConfirmedCount << 6) ^ (long)(status != null ? (int)status.State : 0) ^ (depth != null && depth.IsAvailable ? 1L << 62 : 0L);
            if (key == _timingKey) return;
            _timingKey = key;

            _sb.Clear();
            _sb.Append("Model ").Append(status?.ModelName ?? "none");
            if (status != null && status.ModelName == "synthetic") _sb.Append("  SIMULATED");
            _sb.Append('\n');
            if (status != null && status.State == PerceptionState.Failed) _sb.Append("Detector failed: ").Append(status.Message).Append('\n');
            else _sb.Append("Detector ").Append((hz / 10f).ToString("0.0")).Append(" Hz  infer ").Append(inference).Append(" ms  latency ").Append(latency).Append(" ms\n");
            _sb.Append("Tracks ").Append(tracker.ConfirmedCount).Append(" / ").Append(tracker.Tracks.Count)
                .Append("  created ").Append(tracker.TracksCreated).Append("  lost ").Append(tracker.TracksLost).Append('\n');
            _sb.Append("Depth ").Append(depth != null && depth.IsAvailable ? depth.Quality.ToString() : "unavailable")
                .Append("  fusion ").Append((fusion / 10f).ToString("0.0")).Append(" ms");
            _timingText.text = _sb.ToString();
        }

        static float AverageOf(PerformanceCounters counters, string name)
        {
            var handle = counters.Register(name);
            return counters.Average(handle);
        }

        void HideAll()
        {
            for (var i = 0; i < _pool.Length; i++)
                if (_pool[i] != null) Hide(_pool[i]);
            ActiveBoxCount = 0;
            _gizmos?.HideFrom(0);
        }

        static void Hide(Widget w)
        {
            if (!w.Shown) return;
            w.Root.gameObject.SetActive(false);
            w.Shown = false;
        }

        Widget CreateWidget(int index)
        {
            var root = new GameObject("Box" + index, typeof(RectTransform), typeof(DetectionBoxGraphic));
            root.transform.SetParent(_boxRoot, false);
            var box = root.GetComponent<DetectionBoxGraphic>();
            box.raycastTarget = false;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(root.transform, false);
            var label = labelGo.GetComponent<Text>();
            label.font = _font;
            label.fontSize = 26;
            label.alignment = TextAnchor.LowerLeft;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            var lrt = label.rectTransform;
            lrt.anchorMin = new Vector2(0f, 1f);
            lrt.anchorMax = new Vector2(1f, 1f);
            lrt.pivot = new Vector2(0f, 0f);
            lrt.anchoredPosition = new Vector2(0f, 4f);
            lrt.sizeDelta = new Vector2(0f, 34f);

            root.SetActive(false);
            return new Widget { Root = (RectTransform)root.transform, Box = box, Label = label };
        }
    }
}
