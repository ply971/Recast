using System;

namespace RealityForge.Core
{
    public enum Modal
    {
        None,
        Settings,
        ExitConfirm,
        ReturnConfirm,
    }

    public enum BackResult
    {
        Ignored,
        ClosedModal,
        Paused,
        ReturnConfirmShown,
        ExitConfirmShown,
    }

    /// <summary>
    /// App-level flow: state machine + modal stack + mode loading + Android back behavior.
    /// Pure C#. Views and drivers observe the events and call the methods.
    /// Back order (S1-T03): close modal, then pause, then menu confirmation.
    /// </summary>
    public sealed class AppFlow : IDisposable
    {
        readonly AppStateMachine _machine = new AppStateMachine();
        readonly IModeLoader _loader;

        public AppState State => _machine.State;
        public GameMode Mode => _machine.Mode;
        public Modal Modal { get; private set; } = Modal.None;
        public string LastError { get; private set; }

        public event Action<AppState, AppState> StateChanged
        {
            add => _machine.StateChanged += value;
            remove => _machine.StateChanged -= value;
        }

        public event Action<Modal> ModalChanged;
        public event Action ExitRequested;

        public AppFlow(IModeLoader loader)
        {
            _loader = loader ?? throw new ArgumentNullException(nameof(loader));
            _loader.Loaded += OnLoaded;
            _loader.Failed += OnFailed;
        }

        public void Dispose()
        {
            _loader.Loaded -= OnLoaded;
            _loader.Failed -= OnFailed;
        }

        /// <summary>Total number of external subscribers. Used by leak tests to detect duplicated listeners.</summary>
        public int SubscriberCount =>
            _machine.SubscriberCount + (ModalChanged?.GetInvocationList().Length ?? 0) + (ExitRequested?.GetInvocationList().Length ?? 0);

        /// <summary>Shows the main menu at startup.</summary>
        public void Start() => _loader.LoadMenu();

        // ---- Mode selection and lifecycle ----

        public bool SelectMode(GameMode mode)
        {
            if (Modal != Modal.None) return false;
            if (!_machine.BeginLoad(mode)) return false;
            LastError = null;
            _loader.LoadMode(mode);
            return true;
        }

        public bool Pause() => Modal == Modal.None && _machine.Pause();

        public bool Resume()
        {
            if (Modal != Modal.None) return false;
            return _machine.Resume();
        }

        public bool ShowResults() => Modal == Modal.None && _machine.Finish();

        public bool RestartMode()
        {
            if (Modal != Modal.None && Modal != Modal.ReturnConfirm) return false;
            var mode = _machine.Mode;
            if (!_machine.Restart()) return false;
            SetModal(Modal.None);
            LastError = null;
            _loader.LoadMode(mode);
            return true;
        }

        // ---- Modals ----

        public bool OpenSettings() => State == AppState.MainMenu && Modal == Modal.None && SetModal(Modal.Settings);

        public bool RequestExit() => State == AppState.MainMenu && Modal == Modal.None && SetModal(Modal.ExitConfirm);

        public bool RequestReturnToMenu()
        {
            var allowed = State == AppState.Paused || State == AppState.Results;
            return allowed && Modal == Modal.None && SetModal(Modal.ReturnConfirm);
        }

        public bool CloseModal() => Modal != Modal.None && SetModal(Modal.None);

        public bool ConfirmReturnToMenu()
        {
            if (Modal != Modal.ReturnConfirm) return false;
            if (!_machine.ReturnToMenu()) return false;
            SetModal(Modal.None);
            _loader.LoadMenu();
            return true;
        }

        public bool ConfirmExit()
        {
            if (Modal != Modal.ExitConfirm) return false;
            SetModal(Modal.None);
            ExitRequested?.Invoke();
            return true;
        }

        // ---- Android back ----

        public BackResult HandleBack()
        {
            if (Modal != Modal.None)
            {
                SetModal(Modal.None);
                return BackResult.ClosedModal;
            }

            switch (State)
            {
                case AppState.MainMenu:
                    return RequestExit() ? BackResult.ExitConfirmShown : BackResult.Ignored;
                case AppState.ModePlaying:
                    return _machine.Pause() ? BackResult.Paused : BackResult.Ignored;
                case AppState.Paused:
                case AppState.Results:
                    return RequestReturnToMenu() ? BackResult.ReturnConfirmShown : BackResult.Ignored;
                default:
                    return BackResult.Ignored;
            }
        }

        // ---- Loader callbacks (may be stale, so they are validated against the current state) ----

        void OnLoaded(GameMode mode)
        {
            if (State != AppState.ModeLoading || mode != _machine.Mode) return;
            _machine.LoadCompleted();
        }

        void OnFailed(GameMode mode, string error)
        {
            if (State != AppState.ModeLoading || mode != _machine.Mode) return;
            LastError = string.IsNullOrEmpty(error) ? "Could not load mode." : error;
            SetModal(Modal.None);
            _machine.LoadFailed();
            _loader.LoadMenu();
        }

        bool SetModal(Modal modal)
        {
            if (Modal == modal) return false;
            Modal = modal;
            ModalChanged?.Invoke(modal);
            return true;
        }
    }
}
