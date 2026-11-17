using System;

namespace RealityForge.Core
{
    /// <summary>Which blocking screen the AR shell shows. None means the camera view with coaching text.</summary>
    public enum ShellScreen
    {
        None,
        Starting,
        PermissionNeeded,
        PermissionBlocked,
        Unsupported,
        NeedsInstall,
        Installing,
        Failed,
    }

    public enum TrackingIndicator
    {
        Bad,
        Fair,
        Good,
    }

    /// <summary>
    /// Pure orchestration of camera permission and AR session start (S1-T04).
    /// Decides which screen to show. No Unity types besides the provider interfaces, so it is unit tested with mocks.
    /// </summary>
    public sealed class ArShellLogic : IDisposable
    {
        readonly ICameraPermission _permission;
        readonly ISessionProvider _session;
        bool _begun;
        bool _requesting;
        bool _stopped;

        public ShellScreen Screen { get; private set; } = ShellScreen.Starting;

        public event Action<ShellScreen> ScreenChanged;

        public ArShellLogic(ICameraPermission permission, ISessionProvider session)
        {
            _permission = permission ?? throw new ArgumentNullException(nameof(permission));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _session.StatusChanged += OnStatusChanged;
        }

        public void Dispose()
        {
            _session.StatusChanged -= OnStatusChanged;
        }

        /// <summary>Checks permission and starts the session when it is granted.</summary>
        public void Start()
        {
            _stopped = false;
            _permission.Refresh();
            switch (_permission.State)
            {
                case CameraPermissionState.Granted:
                    BeginSession();
                    break;
                case CameraPermissionState.Unknown:
                    RequestPermission();
                    break;
                default:
                    Recompute();
                    break;
            }
        }

        /// <summary>Asks again after the player chooses "Try again" on the permission screen.</summary>
        public void Retry()
        {
            if (_permission.State == CameraPermissionState.DeniedPermanently)
            {
                _permission.OpenAppSettings();
                return;
            }
            RequestPermission();
        }

        public void OpenSettings() => _permission.OpenAppSettings();

        /// <summary>Starts the session again after an install prompt was declined or a start failed.</summary>
        public void RetrySession()
        {
            if (_stopped) return;
            if (_begun) _session.End();
            _begun = false;
            if (_permission.State == CameraPermissionState.Granted) BeginSession();
            else Recompute();
        }

        /// <summary>Call when the app regains focus, for example after the settings screen closes.</summary>
        public void OnFocusReturned()
        {
            if (_stopped || _begun) return;
            _permission.Refresh();
            if (_permission.State == CameraPermissionState.Granted) BeginSession();
            else Recompute();
        }

        /// <summary>Stops the session. Safe to call more than once.</summary>
        public void Stop()
        {
            _stopped = true;
            if (_begun)
            {
                _session.End();
                _begun = false;
            }
        }

        public void ResetSession()
        {
            if (_begun) _session.ResetSession();
        }

        void RequestPermission()
        {
            if (_requesting) return;
            _requesting = true;
            _permission.Request(state =>
            {
                _requesting = false;
                if (_stopped) return;
                if (state == CameraPermissionState.Granted) BeginSession();
                else Recompute();
            });
            Recompute();
        }

        void BeginSession()
        {
            if (_begun) return;
            _begun = true;
            _session.Begin();
            Recompute();
        }

        void OnStatusChanged(SessionStatus status) => Recompute();

        void Recompute()
        {
            var next = ComputeScreen(_permission.State, _begun, _session.Status);
            if (next == Screen) return;
            Screen = next;
            ScreenChanged?.Invoke(next);
        }

        public static ShellScreen ComputeScreen(CameraPermissionState permission, bool sessionBegun, SessionStatus status)
        {
            switch (permission)
            {
                case CameraPermissionState.Denied: return ShellScreen.PermissionNeeded;
                case CameraPermissionState.DeniedPermanently: return ShellScreen.PermissionBlocked;
                case CameraPermissionState.Unknown: return ShellScreen.Starting;
            }

            if (!sessionBegun) return ShellScreen.Starting;
            switch (status)
            {
                case SessionStatus.Unsupported: return ShellScreen.Unsupported;
                case SessionStatus.NeedsInstall: return ShellScreen.NeedsInstall;
                case SessionStatus.Installing: return ShellScreen.Installing;
                case SessionStatus.Failed: return ShellScreen.Failed;
                case SessionStatus.NotStarted:
                case SessionStatus.CheckingSupport: return ShellScreen.Starting;
                default: return ShellScreen.None;
            }
        }
    }

    /// <summary>Short prompts shown while scanning (1 to 2 sentences, PROJECT_SPEC.md section 2.12).</summary>
    public static class CoachingText
    {
        /// <param name="modeOwnsPlacement">True when the mode places its own content (Free Builder), so the shell does not
        /// ask for a marker cube; the mode shows its own instructions.</param>
        public static string For(SessionStatus status, LimitedReason reason, int planeCount, int placedCount, bool modeOwnsPlacement = false)
        {
            switch (status)
            {
                case SessionStatus.Initializing:
                    return "Starting AR. Move your phone slowly.";
                case SessionStatus.Limited:
                    return ForLimited(reason);
                case SessionStatus.Tracking:
                    if (planeCount == 0) return $"Scan the {PlaySpace.Surface}. Move your phone slowly from side to side.";
                    if (modeOwnsPlacement) return "Surface found.";
                    if (placedCount == 0) return "Surface found. Tap it to place a cube.";
                    return "Walk around the cube. Tap to place more.";
                default:
                    return string.Empty;
            }
        }

        static string ForLimited(LimitedReason reason)
        {
            switch (reason)
            {
                case LimitedReason.InsufficientLight: return "Too dark. Move to a brighter spot.";
                case LimitedReason.ExcessiveMotion: return "Moving too fast. Slow down.";
                case LimitedReason.InsufficientFeatures: return "Point at a textured surface, like a wooden table.";
                case LimitedReason.Relocalizing: return "Tracking lost. Hold still and look around.";
                default: return "Tracking is limited. Move your phone slowly.";
            }
        }

        public static TrackingIndicator Indicator(SessionStatus status, int planeCount)
        {
            switch (status)
            {
                case SessionStatus.Tracking: return planeCount > 0 ? TrackingIndicator.Good : TrackingIndicator.Fair;
                case SessionStatus.Initializing: return TrackingIndicator.Fair;
                default: return TrackingIndicator.Bad;
            }
        }
    }
}

namespace RealityForge.Core
{
    public enum ScreenAction
    {
        None,
        RequestPermission,
        OpenSettings,
        RetrySession,
        BackToMenu,
    }

    /// <summary>Text and buttons for each blocking screen. Short, because the player is holding a phone.</summary>
    public readonly struct ScreenCopy
    {
        public readonly string Title;
        public readonly string Message;
        public readonly string PrimaryLabel;
        public readonly ScreenAction Primary;
        public readonly string SecondaryLabel;
        public readonly ScreenAction Secondary;

        public ScreenCopy(string title, string message, string primaryLabel, ScreenAction primary, string secondaryLabel, ScreenAction secondary)
        {
            Title = title;
            Message = message;
            PrimaryLabel = primaryLabel;
            Primary = primary;
            SecondaryLabel = secondaryLabel;
            Secondary = secondary;
        }

        public static ScreenCopy For(ShellScreen screen)
        {
            switch (screen)
            {
                case ShellScreen.PermissionNeeded:
                    return new ScreenCopy("Camera access needed", "RealityForge uses the camera to see where you play.",
                        "Allow camera", ScreenAction.RequestPermission, "Back to menu", ScreenAction.BackToMenu);
                case ShellScreen.PermissionBlocked:
                    return new ScreenCopy("Camera is turned off", "Turn the camera permission on in Settings, then come back.",
                        "Open settings", ScreenAction.OpenSettings, "Back to menu", ScreenAction.BackToMenu);
                case ShellScreen.Unsupported:
                    return new ScreenCopy("AR not supported", "This device cannot run AR. Try a phone that supports ARCore.",
                        string.Empty, ScreenAction.None, "Back to menu", ScreenAction.BackToMenu);
                case ShellScreen.NeedsInstall:
                    return new ScreenCopy("AR services needed", "Install Google Play Services for AR to continue.",
                        "Install", ScreenAction.RetrySession, "Back to menu", ScreenAction.BackToMenu);
                case ShellScreen.Installing:
                    return new ScreenCopy("Installing AR services", "Please wait.",
                        string.Empty, ScreenAction.None, string.Empty, ScreenAction.None);
                case ShellScreen.Failed:
                    return new ScreenCopy("AR could not start", "Something went wrong starting the camera.",
                        "Try again", ScreenAction.RetrySession, "Back to menu", ScreenAction.BackToMenu);
                case ShellScreen.Starting:
                    return new ScreenCopy("Starting camera", "One moment.",
                        string.Empty, ScreenAction.None, string.Empty, ScreenAction.None);
                default:
                    return default;
            }
        }
    }
}
