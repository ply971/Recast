using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>
    /// Enforces ARCHITECTURE.md section 3 and CODING_STANDARDS.md section 1a at test time.
    /// These are cheap text checks so they run on every PR.
    /// </summary>
    public class LayeringTests
    {
        static string BasePath => Path.Combine(Application.dataPath, "RealityForge");

        [Serializable]
        class AsmdefData
        {
            public string name;
            public string[] references;
        }

        static IEnumerable<(string folder, AsmdefData asmdef)> RuntimeAsmdefs()
        {
            foreach (var path in Directory.GetFiles(BasePath, "*.asmdef", SearchOption.AllDirectories))
            {
                var data = JsonUtility.FromJson<AsmdefData>(File.ReadAllText(path));
                var rel = Path.GetRelativePath(BasePath, Path.GetDirectoryName(path)).Replace('\\', '/');
                yield return (rel, data);
            }
        }

        [Test]
        public void GameplayAssembliesDoNotReferenceArOrPerception()
        {
            var forbidden = new[] { "RealityForge.AR", "RealityForge.Perception", "RealityForge.Bootstrap", "Unity.XR.ARFoundation", "Unity.XR.ARSubsystems", "Unity.XR.ARCore" };
            var offenders = new List<string>();
            foreach (var (folder, asmdef) in RuntimeAsmdefs())
            {
                if (!folder.StartsWith("Gameplay/")) continue;
                foreach (var r in asmdef.references ?? Array.Empty<string>())
                    if (forbidden.Contains(r)) offenders.Add($"{asmdef.name} -> {r}");
            }
            Assert.That(offenders, Is.Empty, "Game modes must consume the Reality API only (ARCHITECTURE.md section 3, rule 1).");
        }

        [Test]
        public void WorldModelDependsOnCoreOnly()
        {
            var wm = RuntimeAsmdefs().Single(a => a.folder == "WorldModel").asmdef;
            Assert.That(wm.references, Is.EquivalentTo(new[] { "RealityForge.Core" }),
                "World model must run without camera or ML (ARCHITECTURE.md section 3, rule 2).");
        }

        [Test]
        public void OnlyArAssemblyReferencesArFoundation()
        {
            var offenders = new List<string>();
            foreach (var (folder, asmdef) in RuntimeAsmdefs())
            {
                if (folder == "AR" || folder == "Editor" || folder.StartsWith("Tests")) continue;
                foreach (var r in asmdef.references ?? Array.Empty<string>())
                    if (r.StartsWith("Unity.XR.AR")) offenders.Add($"{asmdef.name} -> {r}");
            }
            Assert.That(offenders, Is.Empty, "Only AR/ may reference AR Foundation (ARCHITECTURE.md section 3, rule 4).");
        }

        [Test]
        public void OnlyPerceptionReferencesTheInferenceEngine()
        {
            var offenders = new List<string>();
            foreach (var (folder, asmdef) in RuntimeAsmdefs())
            {
                if (folder == "Perception" || folder == "Editor" || folder.StartsWith("Tests")) continue;
                foreach (var r in asmdef.references ?? Array.Empty<string>())
                    if (r.StartsWith("Unity.InferenceEngine")) offenders.Add($"{asmdef.name} -> {r}");
            }
            Assert.That(offenders, Is.Empty, "Only adapters in Perception/ may reference a concrete ML runtime (ARCHITECTURE.md section 3, rule 5).");
        }

        // ---- Platform neutrality: CODING_STANDARDS.md section 1a ----

        static readonly string[] PlatformSymbols =
        {
            "UNITY_ANDROID", "UNITY_IOS", "AndroidJavaObject", "AndroidJavaClass", "UnityEngine.Android",
        };

        static readonly string[] ArNamespaces =
        {
            "UnityEngine.XR.ARFoundation", "UnityEngine.XR.ARSubsystems", "UnityEngine.XR.ARCore", "UnityEngine.XR.ARKit",
        };

        static readonly string[] PlatformAllowed =
        {
            "AR/", "Perception/", "Interaction/", "Editor/", "Core/Platform/", "Bootstrap/", "Tests/",
        };

        static readonly string[] ArAllowed = { "AR/", "Editor/", "Tests/" };

        static IEnumerable<(string rel, string text)> Sources()
        {
            foreach (var path in Directory.GetFiles(BasePath, "*.cs", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(BasePath, path).Replace('\\', '/');
                yield return (rel, File.ReadAllText(path));
            }
        }

        [Test]
        public void PlatformSymbolsStayInsideAdapters()
        {
            var offenders = new List<string>();
            foreach (var (rel, text) in Sources())
            {
                if (PlatformAllowed.Any(rel.StartsWith)) continue;
                foreach (var s in PlatformSymbols)
                    if (text.Contains(s)) offenders.Add($"{rel}: {s}");
            }
            Assert.That(offenders, Is.Empty, "Platform APIs belong in adapters only (CODING_STANDARDS.md section 1a).");
        }

        [Test]
        public void ArNamespacesStayInsideArAssembly()
        {
            var offenders = new List<string>();
            foreach (var (rel, text) in Sources())
            {
                if (ArAllowed.Any(rel.StartsWith)) continue;
                foreach (var s in ArNamespaces)
                    if (text.Contains(s)) offenders.Add($"{rel}: {s}");
            }
            Assert.That(offenders, Is.Empty, "AR Foundation, ARCore and ARKit types must not leak outside AR/.");
        }
    }
}
