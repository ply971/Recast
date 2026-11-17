using System.Text;
using RealityForge.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Profiling;
using UnityEngine.UI;

namespace RealityForge.Debugging
{
    /// <summary>
    /// Developer overlay: FPS, app state, AR tracking, planes, memory and the build hash.
    /// Off by default and controlled only by the "debug overlay" setting (CODING_STANDARDS.md section 8).
    /// Nothing in normal play depends on it. It refreshes twice a second.
    /// </summary>
    public sealed class DebugOverlayView : MonoBehaviour
    {
        [SerializeField] GameObject _root;
        [SerializeField] Text _text;
        [SerializeField, Min(0.1f)] float _refreshSeconds = 0.5f;
        [SerializeField] Button _flipX;
        [SerializeField] Button _flipY;
        [SerializeField] Text _flipXLabel;
        [SerializeField] Text _flipYLabel;

        /// <summary>Switches TrackingModel between Legacy and WorldSpace, for A/B on the phone (S3-T09).</summary>
        [SerializeField] Button _tracking;
        [SerializeField] Text _trackingLabel;

        readonly StringBuilder _sb = new StringBuilder(512);
        SettingsService _settings;
        UnityAction _onFlipX, _onFlipY, _onTracking;
        float _nextRefresh;

        public bool IsShown => _root != null && _root.activeSelf;

        void OnEnable()
        {
            Services.Current.TryGet(out _settings);
            if (_settings != null)
            {
                _settings.Changed += OnSettingsChanged;
                if (_flipX != null)
                {
                    _onFlipX = () => _settings.Update(s => s.debugFlipImageX = !s.debugFlipImageX);
                    _onFlipY = () => _settings.Update(s => s.debugFlipImageY = !s.debugFlipImageY);
                    _flipX.onClick.AddListener(_onFlipX);
                    _flipY.onClick.AddListener(_onFlipY);
                }

                if (_tracking != null)
                {
                    _onTracking = () => _settings.Update(s =>
                        s.trackingModel = s.trackingModel == TrackingModel.WorldSpace ? TrackingModel.Legacy : TrackingModel.WorldSpace);
                    _tracking.onClick.AddListener(_onTracking);
                }

                Show(_settings.Current.debugOverlayEnabled);
            }
            else
            {
                Show(false);
            }
        }

        void OnDisable()
        {
            if (_settings != null)
            {
                _settings.Changed -= OnSettingsChanged;
                if (_flipX != null)
                {
                    _flipX.onClick.RemoveListener(_onFlipX);
                    _flipY.onClick.RemoveListener(_onFlipY);
                }

                if (_tracking != null) _tracking.onClick.RemoveListener(_onTracking);
            }

            _settings = null;
        }

        void OnSettingsChanged(AppSettings s)
        {
            Show(s.debugOverlayEnabled);
            OnSettingsChangedLabels(s);
        }

        void Show(bool visible)
        {
            _root.SetActive(visible);
            if (visible)
            {
                _nextRefresh = 0f;
                if (_settings != null) OnSettingsChangedLabels(_settings.Current);
                Refresh();
            }
        }

        void OnSettingsChangedLabels(AppSettings s)
        {
            if (_flipXLabel != null) _flipXLabel.text = "Flip X: " + (s.debugFlipImageX ? "on" : "off");
            if (_flipYLabel != null) _flipYLabel.text = "Flip Y: " + (s.debugFlipImageY ? "on" : "off");
            if (_trackingLabel != null) _trackingLabel.text = "Tracking: " + s.trackingModel;
        }

        void Update()
        {
            // Steps aside while a modal (settings, a confirm) is open: it sat over the settings' developer column and
            // took its taps (S7-T07 quality tour).
            if (_settings != null)
            {
                var modalOpen = Services.Current.TryGet<AppFlow>(out var flow) && flow.Modal != Modal.None;
                var wanted = _settings.Current.debugOverlayEnabled && !modalOpen;
                if (_root.activeSelf != wanted) Show(wanted);
            }

            if (!_root.activeSelf || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + _refreshSeconds;
            Refresh();
        }

        void Refresh()
        {
            var services = Services.Current;
            _sb.Clear();

            if (services.TryGet<PerformanceCounters>(out var counters))
            {
                _sb.Append("FPS ").Append(counters.AverageFps().ToString("0.0"))
                    .Append("  frame ").Append(counters.Average(counters.FrameMs).ToString("0.0"))
                    .Append(" ms (max ").Append(counters.Max(counters.FrameMs).ToString("0.0")).Append(")\n");
            }
            else
            {
                _sb.Append("FPS n/a\n");
            }

            if (services.TryGet<AppFlow>(out var flow))
                _sb.Append("State ").Append(flow.State).Append(" / ").Append(flow.Mode).Append("  modal ").Append(flow.Modal).Append('\n');

            if (services.TryGet<ISessionProvider>(out var session))
            {
                _sb.Append("AR ").Append(session.Status);
                if (session.Reason != LimitedReason.None) _sb.Append(" (").Append(session.Reason).Append(')');
                if (services.TryGet<IPlaneProvider>(out var planes)) _sb.Append("  planes ").Append(planes.PlaneCount);
                _sb.Append('\n');
            }
            else
            {
                _sb.Append("AR not active\n");
            }

            if (services.TryGet<IInteractionStatus>(out var input)) _sb.Append(input.Describe()).Append('\n');

            _sb.Append("Mem ").Append((Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024)).ToString())
                .Append(" MB  mono ").Append((Profiler.GetMonoUsedSizeLong() / (1024 * 1024)).ToString()).Append(" MB\n");
            _sb.Append("Build ").Append(BuildMetadata.Current.ShortHash).Append("  ").Append(BuildMetadata.Current.version);

            _text.text = _sb.ToString();
        }
    }
}
