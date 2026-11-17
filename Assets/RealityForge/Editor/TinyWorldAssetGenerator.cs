using System.IO;
using RealityForge.Gameplay.TinyWorld;
using UnityEditor;
using UnityEngine;

namespace RealityForge.Editor
{
    /// <summary>
    /// Builds Tiny World's assets (S4-T03): the robot and goal flag prefabs from Unity primitives, their materials and
    /// the TinyWorldConfig with the robot's tuning. No third-party assets. Generate Scenes runs it.
    /// </summary>
    public static class TinyWorldAssetGenerator
    {
        public const string Root = "Assets/RealityForge/Gameplay/TinyWorld";
        public const string ConfigPath = Root + "/Data/TinyWorldConfig.asset";
        const string PrefabDir = Root + "/Prefabs";
        const string MaterialDir = Root + "/Materials";
        const string Lit = "Universal Render Pipeline/Lit";

        [MenuItem("RealityForge/Setup/Build Tiny World Assets")]
        public static TinyWorldConfig BuildAll()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
            var robot = BuildRobot();
            var goal = BuildGoal();

            var config = AssetDatabase.LoadAssetAtPath<TinyWorldConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<TinyWorldConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            config.RobotPrefab = robot;
            config.GoalPrefab = goal;
            config.Robot ??= new RobotTuning();
            config.Level ??= new TinyWorldRules();
            config.PickupMaterial = Mat("Energy", new Color(1f, 0.85f, 0.15f), emissive: true);
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            Debug.Log("[RealityForge] Tiny World assets built.");
            return config;
        }

        static GameObject BuildRobot()
        {
            var root = new GameObject("TinyRobot", typeof(TinyRobot));
            var model = new GameObject("Model").transform;
            model.SetParent(root.transform, false);

            Part(model, PrimitiveType.Cube, new Vector3(-0.012f, 0.005f, 0.002f), new Vector3(0.014f, 0.01f, 0.022f), Mat("Dark", new Color(0.18f, 0.2f, 0.24f)));
            Part(model, PrimitiveType.Cube, new Vector3(0.012f, 0.005f, 0.002f), new Vector3(0.014f, 0.01f, 0.022f), Mat("Dark", default));
            Part(model, PrimitiveType.Sphere, new Vector3(0f, 0.036f, 0f), new Vector3(0.05f, 0.048f, 0.042f), Mat("Body", new Color(0.35f, 0.6f, 0.95f)));
            Part(model, PrimitiveType.Sphere, new Vector3(0f, 0.072f, 0f), Vector3.one * 0.036f, Mat("White", new Color(0.93f, 0.93f, 0.95f)));
            Part(model, PrimitiveType.Sphere, new Vector3(-0.008f, 0.075f, 0.016f), Vector3.one * 0.008f, Mat("Eye", new Color(0.2f, 0.9f, 1f), emissive: true));
            Part(model, PrimitiveType.Sphere, new Vector3(0.008f, 0.075f, 0.016f), Vector3.one * 0.008f, Mat("Eye", default));
            Part(model, PrimitiveType.Cylinder, new Vector3(0f, 0.094f, 0f), new Vector3(0.003f, 0.006f, 0.003f), Mat("Dark", default));
            Part(model, PrimitiveType.Sphere, new Vector3(0f, 0.102f, 0f), Vector3.one * 0.008f, Mat("Red", new Color(0.95f, 0.25f, 0.2f), emissive: true));

            // State beacon above the head; coloured at runtime, hidden while all is well.
            var beacon = Part(root.transform, PrimitiveType.Sphere, new Vector3(0f, 0.125f, 0f), Vector3.one * 0.014f,
                ArAssetBuilder.LoadOrCreateMaterial($"{MaterialDir}/TinyWorld_Beacon.mat", "Universal Render Pipeline/Unlit", Color.white, transparent: false));
            beacon.name = "Beacon";
            beacon.GetComponent<Renderer>().enabled = false;

            var routeGo = new GameObject("Route", typeof(LineRenderer));
            routeGo.transform.SetParent(root.transform, false);
            var route = routeGo.GetComponent<LineRenderer>();
            route.useWorldSpace = true;
            route.widthMultiplier = 0.008f;
            route.positionCount = 0;
            route.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            route.receiveShadows = false;
            route.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(ArAssetBuilder.DebugLineMaterialPath);
            route.enabled = false;

            var robot = root.GetComponent<TinyRobot>();
            var so = new SerializedObject(robot);
            so.FindProperty("_model").objectReferenceValue = model;
            so.FindProperty("_beacon").objectReferenceValue = beacon.GetComponent<Renderer>();
            so.FindProperty("_route").objectReferenceValue = route;
            so.ApplyModifiedPropertiesWithoutUndo();
            return ArAssetBuilder.Save(root, $"{PrefabDir}/TinyRobot.prefab");
        }

        static GameObject BuildGoal()
        {
            var root = new GameObject("GoalFlag");
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.002f, 0f), new Vector3(0.045f, 0.002f, 0.045f), Mat("White", default));
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(0.004f, 0.05f, 0.004f), Mat("Dark", default));
            Part(root.transform, PrimitiveType.Cube, new Vector3(0.018f, 0.086f, 0f), new Vector3(0.035f, 0.024f, 0.003f), Mat("Flag", new Color(1f, 0.55f, 0.1f), emissive: true));
            return ArAssetBuilder.Save(root, $"{PrefabDir}/GoalFlag.prefab");
        }

        /// <summary>A primitive part with no collider: the robot and the flag never take part in physics.</summary>
        static GameObject Part(Transform parent, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
        {
            var part = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return part;
        }

        /// <summary>Loads or creates a lit material. A default colour means "already created, just load it".</summary>
        static Material Mat(string name, Color color, bool emissive = false)
        {
            var path = $"{MaterialDir}/TinyWorld_{name}.mat";
            if (color == default)
            {
                var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (existing != null) return existing;
                color = Color.gray;
            }

            var material = ArAssetBuilder.LoadOrCreateMaterial(path, Lit, color, transparent: false);
            if (emissive)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * 1.5f);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                EditorUtility.SetDirty(material);
            }

            return material;
        }
    }
}
