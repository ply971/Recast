using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace RealityForge.Editor
{
    /// <summary>
    /// Deterministic project configuration. The scene and player settings are generated here so the
    /// project can be rebuilt without manual editor work (CODING_STANDARDS.md section 1).
    /// Run from the editor menu or in batch mode:
    /// Unity -batchmode -quit -projectPath . -executeMethod RealityForge.Editor.ProjectSetup.ApplyAndroidSettings
    /// </summary>
    public static class ProjectSetup
    {
        public const string CompanyName = "RealityForge";
        public const string ProductName = "RealityForge AR";
        public const string AndroidPackageId = "com.realityforge.ar";

        // ARCore requires API 24 or higher. 26 (Android 8.0) keeps a safe margin.
        // The reference phone is a Galaxy A73 5G, which ships with Android 12 or newer.
        const AndroidSdkVersions MinAndroidSdk = AndroidSdkVersions.AndroidApiLevel26;

        [MenuItem("RealityForge/Setup/Apply Android Settings")]
        public static void ApplyAndroidSettings()
        {
            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = ProductName;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AndroidPackageId);

            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = MinAndroidSdk;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;

            // Landscape only for game modes. One orientation reduces QA (PROJECT_SPEC.md section 2.3).
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;

            AssetDatabase.SaveAssets();
            Debug.Log("[RealityForge] Android player settings applied.");
        }

        /// <summary>Batch entry point. Exits with a non-zero code on failure so CI can fail the job.</summary>
        public static void ApplyAndroidSettingsBatch()
        {
            try
            {
                ApplyAndroidSettings();
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogError("[RealityForge] Setup failed: " + e);
                EditorApplication.Exit(1);
            }
        }
    }
}
