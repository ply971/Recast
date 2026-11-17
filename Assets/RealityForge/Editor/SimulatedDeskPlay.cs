using RealityForge.AR;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace RealityForge.Editor
{
    /// <summary>
    /// RealityForge > Play With Simulated Desk (S7-T05): plays the whole app in the editor on a virtual desk with
    /// virtual marker cards and the mouse, no phone needed. Normal Play and the tests are unchanged unless they ask.
    /// </summary>
    [InitializeOnLoad]
    static class SimulatedDeskPlay
    {
        const string Key = "RealityForge.PlayWithSimulatedDesk";
        const string EntryScene = "Assets/RealityForge/Scenes/Bootstrap.unity";

        static SimulatedDeskPlay()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("RealityForge/Play With Simulated Desk")]
        static void Play()
        {
            if (EditorApplication.isPlaying) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(EntryScene, OpenSceneMode.Single);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                // Entering play mode reloads the domain, so the request is carried over in SessionState.
                SimulatedDesk.Requested = SessionState.GetBool(Key, false);
            }
            else if (change == PlayModeStateChange.ExitingPlayMode && SessionState.GetBool(Key, false))
            {
                SessionState.SetBool(Key, false);
                SimulatedDesk.Requested = false;
            }
        }
    }
}
