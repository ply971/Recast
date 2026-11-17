using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;

namespace RealityForge.Editor
{
    /// <summary>
    /// Release build rules (S7-T06). The release APK must not be debuggable and must not ask for INTERNET: the game
    /// never goes online. Unity adds INTERNET on its own for some engine features and library manifests can add it
    /// too, so while a release build runs, a <c>tools:node="remove"</c> entry goes into the app (launcher) manifest,
    /// which wins over every library. After the build, <see cref="Problems"/> reads aapt's badging of the APK and the
    /// build fails if either rule is broken.
    /// </summary>
    public sealed class ReleaseApk : IPostGenerateGradleAndroidProject
    {
        public const string InternetPermission = "android.permission.INTERNET";
        const string AndroidNs = "http://schemas.android.com/apk/res/android";
        const string ToolsNs = "http://schemas.android.com/tools";

        /// <summary>True only while BuildScript runs a release build. Development builds keep INTERNET for the profiler.</summary>
        public static bool Active { get; set; }

        public int callbackOrder => 100;

        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            if (!Active) return;
            var launcher = Path.GetFullPath(Path.Combine(unityLibraryPath, "..", "launcher", "src", "main", "AndroidManifest.xml"));
            if (!File.Exists(launcher)) throw new BuildFailedException("Release build: app manifest not found at " + launcher);
            File.WriteAllText(launcher, RemovePermission(File.ReadAllText(launcher), InternetPermission));
        }

        /// <summary>Adds <c>&lt;uses-permission android:name="..." tools:node="remove"/&gt;</c> once to a manifest.</summary>
        public static string RemovePermission(string manifestXml, string permission)
        {
            var doc = new XmlDocument { PreserveWhitespace = true };
            doc.LoadXml(manifestXml);
            var manifest = doc.DocumentElement;
            if (manifest == null || manifest.Name != "manifest") throw new BuildFailedException("Release build: the app manifest has no <manifest> root.");
            if (!manifest.HasAttribute("xmlns:tools")) manifest.SetAttribute("xmlns:tools", ToolsNs);

            foreach (XmlElement e in manifest.GetElementsByTagName("uses-permission"))
                if (e.GetAttribute("name", AndroidNs) == permission && e.GetAttribute("node", ToolsNs) == "remove")
                    return manifestXml;

            var entry = doc.CreateElement("uses-permission");
            entry.SetAttribute("name", AndroidNs, permission);
            entry.SetAttribute("node", ToolsNs, "remove");
            manifest.PrependChild(entry);
            // UTF-8 without a BOM, so the declaration matches the bytes Gradle reads.
            var utf8 = new UTF8Encoding(false);
            using var stream = new MemoryStream();
            using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = utf8 })) doc.Save(writer);
            return utf8.GetString(stream.ToArray());
        }

        /// <summary>
        /// What is wrong with a release APK, from <c>aapt dump badging</c> output. Empty when the APK is fine.
        /// </summary>
        public static IReadOnlyList<string> Problems(string badging)
        {
            var problems = new List<string>();
            if (string.IsNullOrWhiteSpace(badging))
            {
                problems.Add("aapt printed nothing for the APK");
                return problems;
            }

            var lines = badging.Split('\n').Select(l => l.Trim()).ToArray();
            if (lines.Any(l => l.StartsWith("application-debuggable", StringComparison.Ordinal))) problems.Add("the APK is debuggable");
            if (lines.Any(l => l.StartsWith("uses-permission:", StringComparison.Ordinal) && l.Contains("'" + InternetPermission + "'")))
                problems.Add("the APK asks for " + InternetPermission);
            if (!lines.Any(l => l.StartsWith("package:", StringComparison.Ordinal))) problems.Add("aapt found no package line");
            return problems;
        }

        /// <summary>Runs aapt on the APK and throws if <see cref="Problems"/> finds anything.</summary>
        public static void Verify(string apk)
        {
            var aapt = FindAapt();
            if (aapt == null) throw new BuildFailedException("Release build: aapt not found in the Android SDK, so the APK could not be checked.");
            var badging = Run(aapt, $"dump badging \"{Path.GetFullPath(apk)}\"");
            var problems = Problems(badging);
            if (problems.Count > 0) throw new BuildFailedException("Release APK check failed: " + string.Join("; ", problems));
            UnityEngine.Debug.Log("[RealityForge] Release APK check passed: not debuggable, no INTERNET permission.");
        }

        static string FindAapt()
        {
            var roots = new List<string>();
            var custom = EditorPrefs.GetString("AndroidSdkRoot");
            if (!string.IsNullOrEmpty(custom)) roots.Add(custom);
            roots.Add(Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines", "AndroidPlayer", "SDK"));
            var exe = Environment.OSVersion.Platform == PlatformID.Win32NT ? "aapt.exe" : "aapt";
            foreach (var root in roots)
            {
                var tools = Path.Combine(root, "build-tools");
                if (!Directory.Exists(tools)) continue;
                var found = Directory.GetDirectories(tools)
                    .OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal)
                    .Select(d => Path.Combine(d, exe))
                    .FirstOrDefault(File.Exists);
                if (found != null) return found;
            }
            return null;
        }

        static string Run(string exe, string args)
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var p = Process.Start(psi);
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(60000);
            return output;
        }
    }
}
