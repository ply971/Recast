using System;

namespace RealityForge.Core
{
    public enum AppState
    {
        MainMenu,
        ModeLoading,
        ModePlaying,
        Paused,
        Results,
    }

    public enum GameMode
    {
        None,
        FreeBuilder,
        TinyWorld,
        RealityDefense,
        RealityPuzzle,
    }

    /// <summary>
    /// Pure transition table for the app (ARCHITECTURE.md section 13). No Unity types, no side effects.
    /// Every method returns false and changes nothing when the transition is illegal.
    /// </summary>
    public sealed class AppStateMachine
    {
        public AppState State { get; private set; } = AppState.MainMenu;

        /// <summary>The mode being loaded, played, paused or shown in results. None in the main menu.</summary>
        public GameMode Mode { get; private set; } = GameMode.None;

        public event Action<AppState, AppState> StateChanged;

        public int SubscriberCount => StateChanged?.GetInvocationList().Length ?? 0;

        /// <summary>MainMenu to ModeLoading.</summary>
        public bool BeginLoad(GameMode mode)
        {
            if (State != AppState.MainMenu || mode == GameMode.None) return false;
            Mode = mode;
            Set(AppState.ModeLoading);
            return true;
        }

        /// <summary>Paused or Results to ModeLoading, reloading the same mode.</summary>
        public bool Restart()
        {
            if (State != AppState.Paused && State != AppState.Results) return false;
            Set(AppState.ModeLoading);
            return true;
        }

        /// <summary>ModeLoading to ModePlaying.</summary>
        public bool LoadCompleted() => Move(AppState.ModeLoading, AppState.ModePlaying);

        /// <summary>ModeLoading to MainMenu after a failed load.</summary>
        public bool LoadFailed()
        {
            if (State != AppState.ModeLoading) return false;
            Mode = GameMode.None;
            Set(AppState.MainMenu);
            return true;
        }

        public bool Pause() => Move(AppState.ModePlaying, AppState.Paused);

        public bool Resume() => Move(AppState.Paused, AppState.ModePlaying);

        public bool Finish() => Move(AppState.ModePlaying, AppState.Results);

        /// <summary>Paused or Results to MainMenu.</summary>
        public bool ReturnToMenu()
        {
            if (State != AppState.Paused && State != AppState.Results) return false;
            Mode = GameMode.None;
            Set(AppState.MainMenu);
            return true;
        }

        bool Move(AppState from, AppState to)
        {
            if (State != from) return false;
            Set(to);
            return true;
        }

        void Set(AppState next)
        {
            var previous = State;
            State = next;
            StateChanged?.Invoke(previous, next);
        }
    }
}
