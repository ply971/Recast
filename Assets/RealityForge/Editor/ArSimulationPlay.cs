using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.XR.Management;

namespace RealityForge.Editor
{
    /// <summary>
    /// Runs AR Foundation's simulated room for one Play session, on request. Normal Play and every test keep the
    /// "no AR device" editor behaviour, because the Standalone XR loader does not start on its own.
    /// </summary>
    [InitializeOnLoad]
    static class ArSimulationPlay
    {
        const string Key = "RealityForge.PlayWithArSimulation";
        const string EntryScene = "Assets/RealityForge/Scenes/Bootstrap.unity";

        static ArSimulationPlay()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("RealityForge/Play With AR Simulation")]
        static void PlayWithSimulation()
        {
            if (EditorApplication.isPlaying) return;

            // Start from the entry scene like the phone does, so the app sets up its services before AR starts.
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(EntryScene, OpenSceneMode.Single);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (!SessionState.GetBool(Key, false)) return;
            var manager = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;

            if (change == PlayModeStateChange.EnteredPlayMode && manager != null && manager.activeLoader == null)
            {
                manager.InitializeLoaderSync();
                if (manager.activeLoader != null) manager.StartSubsystems();
            }
            else if (change == PlayModeStateChange.ExitingPlayMode)
            {
                if (manager != null && manager.activeLoader != null)
                {
                    manager.StopSubsystems();
                    manager.DeinitializeLoader();
                }

                SessionState.SetBool(Key, false);
            }
        }
    }
}
