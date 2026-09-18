using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using RealityForge.Core;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace RealityForge.Editor
{
    /// <summary>
    /// Deterministic Android development build (S1-T02).
    /// Menu: RealityForge > Build > Development Android APK
    /// Batch: Unity -batchmode -quit -projectPath . -buildTarget Android -executeMethod RealityForge.Editor.BuildScript.BuildDevelopmentApkBatch
    /// Output: Builds/Android/RealityForge-dev-{shortHash}.apk
    /// </summary>
    public static class BuildScript
    {
        const string OutputDir = "Builds/Android";
        const string GeneratedResourcesDir = "Assets/RealityForge/Generated/Resources";

        [MenuItem("RealityForge/Build/Development Android APK")]
        public static void BuildDevelopmentApk()
        {
            var path = Build();
            EditorUtility.RevealInFinder(path);
        }

        /// <summary>Batch entry point. Exits 0 on success and a non-zero code on any failure.</summary>
        public static void BuildDevelopmentApkBatch()
        {
            try
            {
                var path = Build();
                Debug.Log("[RealityForge] APK written: " + path);
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[RealityForge] Build failed: " + e.Message);
                EditorApplication.Exit(1);
            }
        }

        static string Build()
        {
            ProjectSetup.ApplyAndroidSettings();

            var scenes = EnabledScenes();
            if (scenes.Length == 0)
                throw new InvalidOperationException("No enabled scenes in Build Settings. Run RealityForge > Setup > Generate Scenes first.");

            var meta = WriteBuildMetadata();

            Directory.CreateDirectory(OutputDir);
            var apk = Path.Combine(OutputDir, $"RealityForge-dev-{meta.ShortHash}.apk");

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = apk,
                target = BuildTarget.Android,
                options = BuildOptions.Development | BuildOptions.StrictMode,
            };

            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception($"BuildPlayer result: {report.summary.result}, errors: {report.summary.totalErrors}");
            return apk;
        }

        static string[] EnabledScenes() =>
            EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();

        static BuildMetadata WriteBuildMetadata()
        {
            var full = Git("rev-parse HEAD");
            var dirty = !string.IsNullOrEmpty(Git("status --porcelain"));
            var meta = new BuildMetadata
            {
                gitCommit = string.IsNullOrEmpty(full) ? "unknown" : full,
                version = PlayerSettings.bundleVersion,
                buildDate = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                dirty = dirty,
            };
            Directory.CreateDirectory(GeneratedResourcesDir);
            File.WriteAllText(Path.Combine(GeneratedResourcesDir, BuildMetadata.ResourceName + ".json"), JsonUtility.ToJson(meta, true));
            AssetDatabase.Refresh();
            return meta;
        }

        static string Git(string args)
        {
            try
            {
                var psi = new ProcessStartInfo("git", args)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                using var p = Process.Start(psi);
                var output = p.StandardOutput.ReadToEnd().Trim();
                p.WaitForExit(10000);
                return p.ExitCode == 0 ? output : string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }
    }
}
