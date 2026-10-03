using UnityEditor;
using UnityEngine;

namespace RealityForge.SimLab.Editor
{
    /// <summary>
    /// Plays the app inside the virtual test room. Points XR Simulation at the generated room for one Play session and
    /// restores the previous environment afterwards, because the preferences asset is committed.
    /// </summary>
    [InitializeOnLoad]
    public static class SimLabPlay
    {
        const string PreferencesPath = "Assets/XR/UserSimulationSettings/Resources/XRSimulationPreferences.asset";
        const string ActiveKey = "RealityForge.SimLab.Active";
        const string PreviousKey = "RealityForge.SimLab.PreviousEnvironment";

        static SimLabPlay()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("RealityForge/Play With AR Simulation (Test Room)")]
        static void PlayInTestRoom()
        {
            if (EditorApplication.isPlaying) return;
            if (!UseTestRoom()) return;
            EditorApplication.ExecuteMenuItem("RealityForge/Play With AR Simulation");
        }

        /// <summary>Makes XR Simulation load the test room. Generates it first when needed. False when models are missing.</summary>
        public static bool UseTestRoom()
        {
            if (!TestRoomGenerator.ModelsInstalled)
            {
                Debug.LogError("[SimLab] Models are missing. Run: python Tools/sim_assets.py");
                return false;
            }

            // Remember the user's environment before generating anything.
            var prefs = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(PreferencesPath));
            var env = prefs.FindProperty("m_EnvironmentPrefab");
            if (!SessionState.GetBool(ActiveKey, false))
                SessionState.SetString(PreviousKey, env.objectReferenceValue != null ? AssetDatabase.GetAssetPath(env.objectReferenceValue) : "");

            var room = AssetDatabase.LoadAssetAtPath<GameObject>(TestRoomGenerator.RoomPrefabPath);
            if (room == null) room = TestRoomGenerator.Generate();
            prefs.Update();
            env.objectReferenceValue = room;
            prefs.ApplyModifiedPropertiesWithoutUndo();
            SessionState.SetBool(ActiveKey, true);
            return true;
        }

        /// <summary>Puts back the environment that was selected before the test room.</summary>
        public static void RestoreEnvironment()
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;
            var previous = SessionState.GetString(PreviousKey, "");
            var prefs = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(PreferencesPath));
            prefs.FindProperty("m_EnvironmentPrefab").objectReferenceValue =
                previous.Length > 0 ? AssetDatabase.LoadAssetAtPath<GameObject>(previous) : null;
            prefs.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            SessionState.SetBool(ActiveKey, false);
        }

        [MenuItem("RealityForge/SimLab/Scan Desk (Play mode)")]
        static void ScanDesk()
        {
            var room = SimLabRoom.Active;
            if (room == null)
            {
                Debug.LogError("[SimLab] Start RealityForge > Play With AR Simulation (Test Room) first.");
                return;
            }

            room.StartCoroutine(SimLabActions.ScanDesk(TestRoomGenerator.PhoneStart));
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            // The editor stops ticking Play mode when its window loses focus unless the player runs in background.
            // Scripted scenarios must not stall while someone uses another window. This does not touch Player Settings.
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ActiveKey, false)) Application.runInBackground = true;
            if (change == PlayModeStateChange.EnteredEditMode) RestoreEnvironment();
        }
    }
}
