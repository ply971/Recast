using RealityForge.Core;
using UnityEngine;

namespace RealityForge.UI
{
    /// <summary>
    /// Base for views that observe the app flow. Subscribes in OnEnable and unsubscribes in OnDisable,
    /// so repeated scene loads never leave duplicate listeners. Views degrade to inert when the app
    /// services are missing, for example when a scene is opened on its own in the editor.
    /// </summary>
    public abstract class FlowView : MonoBehaviour
    {
        protected AppFlow Flow { get; private set; }
        protected SettingsService Settings { get; private set; }

        void OnEnable()
        {
            if (!Services.Current.TryGet<AppFlow>(out var flow))
            {
                Debug.LogWarning($"[RealityForge] {GetType().Name}: app services not found. Start from the Bootstrap scene.");
                OnUnavailable();
                return;
            }

            Flow = flow;
            Services.Current.TryGet<SettingsService>(out var settings);
            Settings = settings;
            Flow.StateChanged += HandleStateChanged;
            Flow.ModalChanged += HandleModalChanged;
            Bind();
            Refresh();
        }

        void OnDisable()
        {
            if (Flow == null) return;
            Flow.StateChanged -= HandleStateChanged;
            Flow.ModalChanged -= HandleModalChanged;
            Unbind();
            Flow = null;
            Settings = null;
        }

        void HandleStateChanged(AppState from, AppState to) => Refresh();

        void HandleModalChanged(Modal modal) => Refresh();

        /// <summary>Hook up control listeners here. Called once per enable, after Flow is set.</summary>
        protected virtual void Bind() { }

        /// <summary>Remove control listeners added in Bind.</summary>
        protected virtual void Unbind() { }

        /// <summary>Update visuals from the current flow state.</summary>
        protected abstract void Refresh();

        protected virtual void OnUnavailable() { }
    }
}
