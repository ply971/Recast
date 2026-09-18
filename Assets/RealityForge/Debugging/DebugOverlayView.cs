using System.Text;
using RealityForge.Core;
using UnityEngine;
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

        readonly StringBuilder _sb = new StringBuilder(512);
        SettingsService _settings;
        float _nextRefresh;

        public bool IsShown => _root != null && _root.activeSelf;

        void OnEnable()
        {
            Services.Current.TryGet(out _settings);
            if (_settings != null)
            {
                _settings.Changed += OnSettingsChanged;
                Show(_settings.Current.debugOverlayEnabled);
            }
            else
            {
                Show(false);
            }
        }

        void OnDisable()
        {
            if (_settings != null) _settings.Changed -= OnSettingsChanged;
            _settings = null;
        }

        void OnSettingsChanged(AppSettings s) => Show(s.debugOverlayEnabled);

        void Show(bool visible)
        {
            _root.SetActive(visible);
            if (visible)
            {
                _nextRefresh = 0f;
                Refresh();
            }
        }

        void Update()
        {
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

            _sb.Append("Mem ").Append((Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024)).ToString())
                .Append(" MB  mono ").Append((Profiler.GetMonoUsedSizeLong() / (1024 * 1024)).ToString()).Append(" MB\n");
            _sb.Append("Build ").Append(BuildMetadata.Current.ShortHash).Append("  ").Append(BuildMetadata.Current.version);

            _text.text = _sb.ToString();
        }
    }
}
