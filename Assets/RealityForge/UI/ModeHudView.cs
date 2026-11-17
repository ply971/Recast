using RealityForge.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace RealityForge.UI
{
    /// <summary>
    /// In-mode overlay shared by every mode shell: pause button while playing, pause menu while paused,
    /// results screen when the mode finishes. Later sprints put real gameplay behind the same overlay.
    /// </summary>
    public sealed class ModeHudView : FlowView
    {
        [SerializeField] GameMode _mode;
        [SerializeField] int _comingInSprint;
        [SerializeField] Text _title;
        [SerializeField] Text _subtitle;

        [SerializeField] GameObject _hud;
        [SerializeField] Button _pause;

        /// <summary>Developer shortcut to the results panel. Not generated since S7-T04; optional.</summary>
        [SerializeField] Button _finishDebug;

        [SerializeField] GameObject _pausePanel;
        [SerializeField] Button _resume;
        [SerializeField] Button _restart;
        [SerializeField] Button _returnToMenu;

        [SerializeField] GameObject _resultsPanel;
        [SerializeField] Button _resultsRestart;
        [SerializeField] Button _resultsReturn;

        /// <summary>Filled from <see cref="ModeResults"/> when the mode ends (S7-T02). Optional.</summary>
        [SerializeField] Text _resultsHeadline;

        [SerializeField] Text _resultsDetails;

        UnityAction _onPause, _onFinish, _onResume, _onRestart, _onReturn;

        protected override void Bind()
        {
            _onPause = () => Flow.Pause();
            _onFinish = () => Flow.ShowResults();
            _onResume = () => Flow.Resume();
            _onRestart = () => Flow.RestartMode();
            _onReturn = () => Flow.RequestReturnToMenu();

            _pause.onClick.AddListener(_onPause);
            if (_finishDebug != null) _finishDebug.onClick.AddListener(_onFinish);
            _resume.onClick.AddListener(_onResume);
            _restart.onClick.AddListener(_onRestart);
            _returnToMenu.onClick.AddListener(_onReturn);
            _resultsRestart.onClick.AddListener(_onRestart);
            _resultsReturn.onClick.AddListener(_onReturn);

            // A new mode scene starts with empty results, so the panel never shows the previous mode's outcome.
            if (Services.Current.TryGet(out ModeResults results)) results.Clear();
            if (_title != null) _title.text = DisplayName(_mode);
            if (_subtitle != null) _subtitle.text = _comingInSprint > 0 ? $"Coming in Sprint {_comingInSprint}" : string.Empty;
        }

        protected override void Unbind()
        {
            _pause.onClick.RemoveListener(_onPause);
            if (_finishDebug != null) _finishDebug.onClick.RemoveListener(_onFinish);
            _resume.onClick.RemoveListener(_onResume);
            _restart.onClick.RemoveListener(_onRestart);
            _returnToMenu.onClick.RemoveListener(_onReturn);
            _resultsRestart.onClick.RemoveListener(_onRestart);
            _resultsReturn.onClick.RemoveListener(_onReturn);
        }

        protected override void Refresh()
        {
            var state = Flow.State;
            var free = Flow.Modal == Modal.None;
            _hud.SetActive(state == AppState.ModePlaying);
            _pausePanel.SetActive(state == AppState.Paused);
            _resultsPanel.SetActive(state == AppState.Results);
            if (state == AppState.Results && Services.Current.TryGet(out ModeResults results))
            {
                if (_resultsHeadline != null) _resultsHeadline.text = results.Headline;
                if (_resultsDetails != null) _resultsDetails.text = results.Details;
            }

            _resume.interactable = free;
            _restart.interactable = free;
            _returnToMenu.interactable = free;
            _resultsRestart.interactable = free;
            _resultsReturn.interactable = free;
        }

        protected override void OnUnavailable()
        {
            _hud.SetActive(true);
            _pausePanel.SetActive(false);
            _resultsPanel.SetActive(false);
        }

        public static string DisplayName(GameMode mode)
        {
            switch (mode)
            {
                case GameMode.FreeBuilder: return "Free Builder";
                case GameMode.TinyWorld: return "Tiny World";
                case GameMode.RealityDefense: return "Reality Defense";
                case GameMode.RealityPuzzle: return "Reality Puzzle";
                default: return "RealityForge AR";
            }
        }
    }
}
