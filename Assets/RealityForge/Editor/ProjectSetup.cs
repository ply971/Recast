using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.XR.ARCore;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Management;

namespace RealityForge.Editor
{
    /// <summary>
    /// Deterministic project configuration. Player settings, the URP pipeline, the ARCore loader and the ARCore
    /// requirement are all applied from code, so the project can be rebuilt without manual editor work
    /// (CODING_STANDARDS.md section 1). Run from the editor menu or in batch mode:
    /// Unity -batchmode -quit -projectPath . -executeMethod RealityForge.Editor.ProjectSetup.ApplyAndroidSettingsBatch
    /// </summary>
    public static class ProjectSetup
    {
        public const string CompanyName = "RealityForge";
        public const string ProductName = "RealityForge AR";
        public const string AndroidPackageId = "com.realityforge.ar";

        const string SettingsDir = "Assets/RealityForge/Settings";
        const string RendererPath = SettingsDir + "/RealityForgeRenderer.asset";
        const string PipelinePath = SettingsDir + "/RealityForgePipeline.asset";
        const string XrSettingsPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";
        const string ArCoreLoaderType = "UnityEngine.XR.ARCore.ARCoreLoader";

        // ARCore requires API 24 or higher. 26 (Android 8.0) keeps a safe margin.
        // The reference phone is a Galaxy A73 5G, which ships with Android 12 or newer.
        const AndroidSdkVersions MinAndroidSdk = AndroidSdkVersions.AndroidApiLevel26;

        [MenuItem("RealityForge/Setup/Apply Android Settings")]
        public static void ApplyAndroidSettings()
        {
            ApplyPlayerSettings();
            ApplyPhysicsLayers();
            ApplyUrp();
            ApplyXrLoader();
            ApplyEditorSimulation();
            ApplyArCoreSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("[RealityForge] Android project settings applied.");
        }

        /// <summary>Batch entry point. Exits with a non-zero code on failure so CI can fail the job.</summary>
        public static void ApplyAndroidSettingsBatch()
        {
            try
            {
                ApplyAndroidSettings();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[RealityForge] Setup failed: " + e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Names the layers that real-object proxies and virtual content use, so the physics matrix is readable.</summary>
        static void ApplyPhysicsLayers()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) throw new InvalidOperationException("ProjectSettings/TagManager.asset could not be loaded.");

            var tagManager = new SerializedObject(assets[0]);
            var layers = tagManager.FindProperty("layers");
            SetLayer(layers, RealityForge.PhysicsProxies.PhysicsLayers.RealProxy, RealityForge.PhysicsProxies.PhysicsLayers.RealProxyName);
            SetLayer(layers, RealityForge.PhysicsProxies.PhysicsLayers.Virtual, RealityForge.PhysicsProxies.PhysicsLayers.VirtualName);
            tagManager.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetLayer(SerializedProperty layers, int index, string name)
        {
            var slot = layers.GetArrayElementAtIndex(index);
            if (!string.IsNullOrEmpty(slot.stringValue) && slot.stringValue != name)
                throw new InvalidOperationException("Layer " + index + " is already named " + slot.stringValue + ".");
            slot.stringValue = name;
        }

        static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = ProductName;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AndroidPackageId);

            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = MinAndroidSdk;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;

            // ARCore's camera background failed on Vulkan on the reference phone (Galaxy A73, Adreno 642L): the log showed
            // "Vulkan render thread task handler is inactive" and "texture buffer handle is null" every frame, and the
            // screen stayed black. OpenGL ES 3 is the widely used path for ARCore, so it is the only API for Android.
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });

            // Landscape only for game modes. One orientation reduces QA (PROJECT_SPEC.md section 2.3).
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        }

        // ---- Universal Render Pipeline with the AR background feature ----

        static void ApplyUrp()
        {
            Directory.CreateDirectory(SettingsDir);

            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, RendererPath);
            }

            EnsureArBackgroundFeature(renderer);

            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }

            GraphicsSettings.defaultRenderPipeline = pipeline;
            var original = QualitySettings.GetQualityLevel();
            for (var i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
            }

            QualitySettings.SetQualityLevel(original, false);
            EditorUtility.SetDirty(pipeline);
        }

        static void EnsureArBackgroundFeature(UniversalRendererData renderer)
        {
            foreach (var f in renderer.rendererFeatures)
                if (f is ARBackgroundRendererFeature) return;

            var feature = ScriptableObject.CreateInstance<ARBackgroundRendererFeature>();
            feature.name = "AR Background Renderer Feature";
            AssetDatabase.AddObjectToAsset(feature, renderer);
            AssetDatabase.SaveAssets();

            var so = new SerializedObject(renderer);
            var features = so.FindProperty("m_RendererFeatures");
            features.arraySize++;
            features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;

            var map = so.FindProperty("m_RendererFeatureMap");
            map.arraySize++;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(renderer);
        }

        // ---- XR Plug-in Management: ARCore loader for Android ----

        static void ApplyXrLoader()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(XrSettingsPath));

            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perBuild);
            if (perBuild == null)
            {
                perBuild = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(XrSettingsPath);
                if (perBuild == null)
                {
                    perBuild = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                    AssetDatabase.CreateAsset(perBuild, XrSettingsPath);
                }

                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perBuild, true);
            }

            const BuildTargetGroup group = BuildTargetGroup.Android;
            if (!perBuild.HasSettingsForBuildTarget(group)) perBuild.CreateDefaultSettingsForBuildTarget(group);
            if (!perBuild.HasManagerSettingsForBuildTarget(group)) perBuild.CreateDefaultManagerSettingsForBuildTarget(group);

            var general = perBuild.SettingsForBuildTarget(group);
            general.InitManagerOnStart = true;
            var manager = perBuild.ManagerSettingsForBuildTarget(group);

            if (!XRPackageMetadataStore.IsLoaderAssigned(ArCoreLoaderType, group))
            {
                if (!XRPackageMetadataStore.AssignLoader(manager, ArCoreLoaderType, group))
                    throw new InvalidOperationException("Could not assign the ARCore loader for Android.");
            }

            EditorUtility.SetDirty(perBuild);
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(manager);
        }

        // ---- Editor only: AR Foundation's simulated room, so AR flows can be tried without a phone ----

        const string SimulationLoaderType = "UnityEngine.XR.Simulation.SimulationLoader";

        static void ApplyEditorSimulation()
        {
            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perBuild);
            if (perBuild == null) return;

            const BuildTargetGroup group = BuildTargetGroup.Standalone;
            if (!perBuild.HasSettingsForBuildTarget(group)) perBuild.CreateDefaultSettingsForBuildTarget(group);
            if (!perBuild.HasManagerSettingsForBuildTarget(group)) perBuild.CreateDefaultManagerSettingsForBuildTarget(group);

            // The loader never starts on its own, so normal Play and tests see no AR device. ArSimulationPlay starts it
            // for one session on request (menu: RealityForge > Play With AR Simulation).
            var general = perBuild.SettingsForBuildTarget(group);
            general.InitManagerOnStart = false;
            var manager = perBuild.ManagerSettingsForBuildTarget(group);
            if (!XRPackageMetadataStore.IsLoaderAssigned(SimulationLoaderType, group) && !XRPackageMetadataStore.AssignLoader(manager, SimulationLoaderType, group))
                throw new InvalidOperationException("Could not assign the XR Simulation loader for the editor.");

            EditorUtility.SetDirty(perBuild);
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(manager);
        }

        // ---- ARCore: optional, so unsupported phones can install and show our own screen ----

        static void ApplyArCoreSettings()
        {
            var settings = ARCoreSettings.GetOrCreateSettings();
            settings.requirement = ARCoreSettings.Requirement.Optional;
            settings.depth = ARCoreSettings.Requirement.Optional;
            EditorUtility.SetDirty(settings);
        }
    }
}
