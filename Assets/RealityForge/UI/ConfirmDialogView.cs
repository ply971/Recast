using RealityForge.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace RealityForge.UI
{
    /// <summary>Yes/No dialog for the ExitConfirm or ReturnConfirm modal. Shown only while that modal is active.</summary>
    public sealed class ConfirmDialogView : FlowView
    {
        [SerializeField] Modal _modal = Modal.ExitConfirm;
        [SerializeField] GameObject _panel;
        [SerializeField] Button _yes;
        [SerializeField] Button _no;

        UnityAction _onYes, _onNo;

        protected override void Bind()
        {
            _onYes = () =>
            {
                if (_modal == Modal.ExitConfirm) Flow.ConfirmExit();
                else if (_modal == Modal.ReturnConfirm) Flow.ConfirmReturnToMenu();
            };
            _onNo = () => Flow.CloseModal();
            _yes.onClick.AddListener(_onYes);
            _no.onClick.AddListener(_onNo);
        }

        protected override void Unbind()
        {
            _yes.onClick.RemoveListener(_onYes);
            _no.onClick.RemoveListener(_onNo);
        }

        protected override void Refresh() => _panel.SetActive(Flow.Modal == _modal);

        protected override void OnUnavailable() => _panel.SetActive(false);
    }
}
