using RealityForge.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace RealityForge.UI
{
    public sealed class MainMenuView : FlowView
    {
        [SerializeField] Button _freeBuilder;
        [SerializeField] Button _tinyWorld;
        [SerializeField] Button _defense;
        [SerializeField] Button _puzzle;
        [SerializeField] Button _settings;
        [SerializeField] Button _exit;
        [SerializeField] Text _errorText;
        [SerializeField] Text _buildText;

        UnityAction _onFreeBuilder, _onTinyWorld, _onDefense, _onPuzzle, _onSettings, _onExit;

        protected override void Bind()
        {
            _onFreeBuilder = () => Flow.SelectMode(GameMode.FreeBuilder);
            _onTinyWorld = () => Flow.SelectMode(GameMode.TinyWorld);
            _onDefense = () => Flow.SelectMode(GameMode.RealityDefense);
            _onPuzzle = () => Flow.SelectMode(GameMode.RealityPuzzle);
            _onSettings = () => Flow.OpenSettings();
            _onExit = () => Flow.RequestExit();

            _freeBuilder.onClick.AddListener(_onFreeBuilder);
            _tinyWorld.onClick.AddListener(_onTinyWorld);
            _defense.onClick.AddListener(_onDefense);
            _puzzle.onClick.AddListener(_onPuzzle);
            _settings.onClick.AddListener(_onSettings);
            _exit.onClick.AddListener(_onExit);

            if (_buildText != null) _buildText.text = BuildMetadata.Current.ToString();
        }

        protected override void Unbind()
        {
            _freeBuilder.onClick.RemoveListener(_onFreeBuilder);
            _tinyWorld.onClick.RemoveListener(_onTinyWorld);
            _defense.onClick.RemoveListener(_onDefense);
            _puzzle.onClick.RemoveListener(_onPuzzle);
            _settings.onClick.RemoveListener(_onSettings);
            _exit.onClick.RemoveListener(_onExit);
        }

        protected override void Refresh()
        {
            var interactive = Flow.State == AppState.MainMenu && Flow.Modal == Modal.None;
            SetInteractable(interactive);
            if (_errorText != null)
            {
                var error = Flow.LastError;
                _errorText.text = error ?? string.Empty;
                _errorText.gameObject.SetActive(!string.IsNullOrEmpty(error));
            }
        }

        protected override void OnUnavailable() => SetInteractable(false);

        void SetInteractable(bool value)
        {
            _freeBuilder.interactable = value;
            _tinyWorld.interactable = value;
            _defense.interactable = value;
            _puzzle.interactable = value;
            _settings.interactable = value;
            _exit.interactable = value;
        }
    }
}
