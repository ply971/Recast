using RealityForge.Core;
using UnityEngine;

namespace RealityForge.UI
{
    /// <summary>Full-screen "Loading" cover shown while a mode scene loads. Lives in the Bootstrap scene.</summary>
    public sealed class LoadingView : FlowView
    {
        [SerializeField] GameObject _panel;

        protected override void Refresh() => _panel.SetActive(Flow.State == AppState.ModeLoading);

        protected override void OnUnavailable() => _panel.SetActive(false);
    }
}
