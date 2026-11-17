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
    /// Deterministic Android builds.
    /// Development (S1-T02): menu RealityForge > Build > Development Android APK, batch method BuildDevelopmentApkBatch,
    /// output Builds/Android/RealityForge-dev-{shortHash}.apk.
    /// Release (S7-T06): menu RealityForge > Build > Release Android APK, batch method BuildReleaseApkBatch, output
    /// Builds/Android/RealityForge-{version}-{shortHash}.apk. Not debuggable, no INTERNET permission, both checked on
    /// the finished APK (<see cref="ReleaseApk"/>).
    /// Batch: Unity -batchmode -quit -projectPath . -buildTarget Android -executeMethod RealityForge.Editor.BuildScript.BuildReleaseApkBatch
    /// </summary>
    public static class BuildScript
    {
        const string OutputDir = "Builds/Android";
        const string GeneratedResourcesDir = "Assets/RealityForge/Generated/Resources";

        [MenuItem("RealityForge/Build/Development Android APK")]
        public static void BuildDevelopmentApk()
        {
            var path = Build(release: false);
            EditorUtility.RevealInFinder(path);
        }

        [MenuItem("RealityForge/Build/Release Android APK")]
        public static void BuildReleaseApk()
        {
            var path = Build(release: true);
            EditorUtility.RevealInFinder(path);
        }

        /// <summary>Batch entry point. Exits 0 on success and a non-zero code on any failure.</summary>
        public static void BuildDevelopmentApkBatch() => BuildBatch(release: false);

        /// <summary>Batch entry point for the release APK. Exits 0 on success and a non-zero code on any failure.</summary>
        public static void BuildReleaseApkBatch() => BuildBatch(release: true);

        static void BuildBatch(bool release)
        {
            try
            {
                var path = Build(release);
                Debug.Log("[RealityForge] APK written: " + path);
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[RealityForge] Build failed: " + e.Message);
                EditorApplication.Exit(1);
            }
        }

        static string Build(bool release)
        {
            // Dirty means uncommitted source at the start. Applying settings and package import steps can touch
            // ProjectSettings during the build (the Inference Engine adds a scripting define), which is not a source
            // change and must not mark a clean commit's APK "+dirty".
            var dirtyAtStart = !string.IsNullOrEmpty(Git("status --porcelain"));
            ProjectSetup.ApplyAndroidSettings();

            var scenes = EnabledScenes();
            if (scenes.Length == 0)
                throw new InvalidOperationException("No enabled scenes in Build Settings. Run RealityForge > Setup > Generate Scenes first.");

            var meta = WriteBuildMetadata(dirtyAtStart);

            Directory.CreateDirectory(OutputDir);
            var apk = Path.Combine(OutputDir, release ? $"RealityForge-{meta.version}-{meta.ShortHash}.apk" : $"RealityForge-dev-{meta.ShortHash}.apk");

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = apk,
                target = BuildTarget.Android,
                options = release ? BuildOptions.StrictMode : BuildOptions.Development | BuildOptions.StrictMode,
            };

            if (release)
            {
                EditorUserBuildSettings.development = false;
                EditorUserBuildSettings.buildAppBundle = false;
                PlayerSettings.Android.forceInternetPermission = false;
            }

            ReleaseApk.Active = release;
            try
            {
                var report = BuildPipeline.BuildPlayer(options);
                if (report.summary.result != BuildResult.Succeeded)
                    throw new Exception($"BuildPlayer result: {report.summary.result}, errors: {report.summary.totalErrors}");
            }
            finally
            {
                ReleaseApk.Active = false;
            }

            if (release) ReleaseApk.Verify(apk);
            return apk;
        }

        static string[] EnabledScenes() =>
            EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();

        static BuildMetadata WriteBuildMetadata(bool dirty)
        {
            var full = Git("rev-parse HEAD");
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
