using RealityForge.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace RealityForge.Shell
{
    /// <summary>
    /// Sprint 1 AR shell for every mode: asks for the camera, starts the AR session, shows coaching text,
    /// a tracking indicator and the permission / unsupported-device screens. It depends only on the provider
    /// interfaces, never on AR Foundation, so it also runs against mocks.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class ArShellController : MonoBehaviour
    {
        [Header("Coaching")]
        [SerializeField] Text _coaching;
        [SerializeField] Image _indicator;

        [Header("Blocking screen")]
        [SerializeField] GameObject _blocking;
        [SerializeField] Text _title;
        [SerializeField] Text _message;
        [SerializeField] Button _primary;
        [SerializeField] Text _primaryLabel;
        [SerializeField] Button _secondary;
        [SerializeField] Text _secondaryLabel;

        [Header("HUD")]
        [SerializeField] Button _resetAr;

        static readonly Color Good = new Color(0.25f, 0.85f, 0.45f);
        static readonly Color Fair = new Color(0.95f, 0.75f, 0.2f);
        static readonly Color Bad = new Color(0.9f, 0.3f, 0.3f);

        ArShellLogic _logic;
        ISessionProvider _session;
        IPlaneProvider _planes;
        TapPlaceController _placement;
        AppFlow _flow;
        UnityAction _onPrimary, _onSecondary, _onReset;
        ScreenCopy _copy;
        string _lastCoaching;
        TrackingIndicator? _lastIndicator;

        void OnEnable()
        {
            var services = Services.Current;
            services.TryGet(out _flow);
            _placement = GetComponent<TapPlaceController>();

            _onPrimary = () => Run(_copy.Primary);
            _onSecondary = () => Run(_copy.Secondary);
            _onReset = () =>
            {
                _logic?.ResetSession();
                _placement?.Clear();
            };
            _primary.onClick.AddListener(_onPrimary);
            _secondary.onClick.AddListener(_onSecondary);
            if (_resetAr != null) _resetAr.onClick.AddListener(_onReset);

            if (!services.TryGet(out _session) || !services.TryGet<ICameraPermission>(out var permission))
            {
                Log.Warning(LogCategory.AR, "ArShellController: AR providers not found. The mode has no AR rig.");
                ShowUnavailable();
                return;
            }

            services.TryGet(out _planes);
            _logic = new ArShellLogic(permission, _session);
            _logic.ScreenChanged += OnScreenChanged;
            ShowScreen(_logic.Screen);
            _logic.Start();
        }

        void OnDisable()
        {
            if (_primary != null) _primary.onClick.RemoveListener(_onPrimary);
            if (_secondary != null) _secondary.onClick.RemoveListener(_onSecondary);
            if (_resetAr != null) _resetAr.onClick.RemoveListener(_onReset);

            if (_logic != null)
            {
                _logic.ScreenChanged -= OnScreenChanged;
                _logic.Stop();
                _logic.Dispose();
                _logic = null;
            }
        }

        void OnApplicationFocus(bool focused)
        {
            if (focused) _logic?.OnFocusReturned();
        }

        void Update()
        {
            if (_logic == null || _logic.Screen != ShellScreen.None) return;

            var planeCount = _planes?.PlaneCount ?? 0;
            var placed = _placement != null ? _placement.Count : 0;
            var text = CoachingText.For(_session.Status, _session.Reason, planeCount, placed, _placement == null);
            if (text != _lastCoaching)
            {
                _lastCoaching = text;
                _coaching.text = text;
            }

            var indicator = CoachingText.Indicator(_session.Status, planeCount);
            if (_lastIndicator != indicator)
            {
                _lastIndicator = indicator;
                _indicator.color = indicator == TrackingIndicator.Good ? Good : indicator == TrackingIndicator.Fair ? Fair : Bad;
            }
        }

        void OnScreenChanged(ShellScreen screen)
        {
            Log.Info(LogCategory.AR, "shell screen " + screen);
            ShowScreen(screen);
        }

        void ShowScreen(ShellScreen screen)
        {
            _copy = ScreenCopy.For(screen);
            var blocking = screen != ShellScreen.None;
            _blocking.SetActive(blocking);
            _coaching.gameObject.SetActive(!blocking);
            _indicator.gameObject.SetActive(!blocking);
            if (!blocking)
            {
                _lastCoaching = null;
                _lastIndicator = null;
                return;
            }

            _title.text = _copy.Title;
            _message.text = _copy.Message;
            SetButton(_primary, _primaryLabel, _copy.PrimaryLabel, _copy.Primary);
            SetButton(_secondary, _secondaryLabel, _copy.SecondaryLabel, _copy.Secondary);
        }

        static void SetButton(Button button, Text label, string text, ScreenAction action)
        {
            var visible = action != ScreenAction.None;
            button.gameObject.SetActive(visible);
            if (visible) label.text = text;
        }

        void ShowUnavailable()
        {
            _copy = ScreenCopy.For(ShellScreen.Unsupported);
            _blocking.SetActive(true);
            _title.text = "AR unavailable";
            _message.text = "This build has no AR rig for this mode.";
            SetButton(_primary, _primaryLabel, string.Empty, ScreenAction.None);
            SetButton(_secondary, _secondaryLabel, _copy.SecondaryLabel, _copy.Secondary);
        }

        void Run(ScreenAction action)
        {
            switch (action)
            {
                case ScreenAction.RequestPermission: _logic?.Retry(); break;
                case ScreenAction.OpenSettings: _logic?.OpenSettings(); break;
                case ScreenAction.RetrySession: _logic?.RetrySession(); break;
                case ScreenAction.BackToMenu: BackToMenu(); break;
            }
        }

        void BackToMenu()
        {
            if (_flow == null) return;
            _flow.Pause();
            _flow.RequestReturnToMenu();
        }
    }
}
