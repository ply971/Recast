using System.Collections.Generic;
using System.IO;
using RealityForge.Gameplay.Defense;
using UnityEditor;
using UnityEngine;

namespace RealityForge.Editor
{
    /// <summary>
    /// Builds Reality Defense's content (S7-T03): three enemy kinds, five waves, three tower kinds, the economy and
    /// the prefabs for the Core, portals, enemies, towers, bolts and hit flashes, all from Unity primitives. No
    /// third-party assets. Generate Scenes runs it. Every number lives here, so a balance change is a regenerate.
    /// </summary>
    public static class DefenseAssetGenerator
    {
        public const string Root = "Assets/RealityForge/Gameplay/Defense";
        public const string ConfigPath = Root + "/Data/DefenseConfig.asset";
        public const string CorePrefabPath = PrefabDir + "/DefenseCore.prefab";
        public const string PortalPrefabPath = PrefabDir + "/DefensePortal.prefab";
        public const string BoltPrefabPath = PrefabDir + "/DefenseBolt.prefab";
        public const string BurstPrefabPath = PrefabDir + "/DefenseBurst.prefab";
        const string DataDir = Root + "/Data";
        const string PrefabDir = Root + "/Prefabs";
        const string MaterialDir = Root + "/Materials";
        const string Lit = "Universal Render Pipeline/Lit";
        const string Unlit = "Universal Render Pipeline/Unlit";

        [MenuItem("RealityForge/Setup/Build Defense Content")]
        public static DefenseConfig BuildAll()
        {
            Directory.CreateDirectory(DataDir);

            // Balance (S7-T07 quality tour, scripted players on the simulated desk): idle loses early, zapping alone or
            // towers alone should be a close fight, towers and zaps together should win. Before this tuning towers
            // alone won all five waves without a scratch and with coins to spare.
            var scout = Enemy("scout", "Scout", 30f, 0.1f, 8f, 0.015f, 10, 3, new Color(0.45f, 0.95f, 0.4f));
            var grunt = Enemy("grunt", "Grunt", 80f, 0.06f, 12f, 0.02f, 15, 5, new Color(0.95f, 0.6f, 0.2f));
            var brute = Enemy("brute", "Brute", 260f, 0.04f, 25f, 0.03f, 40, 12, new Color(0.85f, 0.2f, 0.25f));

            var waves = new List<WaveDefinition>
            {
                new WaveDefinition("Scouts", new SpawnGroup(scout, 6, 1f, 1.2f)),
                new WaveDefinition("Grunts arrive", new SpawnGroup(scout, 6, 0f, 1f), new SpawnGroup(grunt, 3, 4f, 2f)),
                new WaveDefinition("March", new SpawnGroup(grunt, 8, 0f, 1.5f), new SpawnGroup(scout, 4, 6f, 0.8f)),
                new WaveDefinition("The first brutes", new SpawnGroup(grunt, 10, 0f, 1.1f), new SpawnGroup(brute, 2, 2f, 4f), new SpawnGroup(scout, 8, 8f, 0.6f)),
                new WaveDefinition("Siege", new SpawnGroup(brute, 5, 0f, 3.5f), new SpawnGroup(grunt, 14, 2f, 0.9f), new SpawnGroup(scout, 12, 5f, 0.45f)),
            };

            var towers = new List<TowerKind>
            {
                new TowerKind("blaster", "Blaster", 30, 0.18f, 0.6f, 12f, 0f, 0f, 1.2f, false, new Color(0.25f, 0.85f, 1f),
                    Tower("Blaster", new Color(0.25f, 0.85f, 1f), PrimitiveType.Sphere)),
                new TowerKind("sniper", "Sniper", 50, 0.35f, 1.6f, 45f, 0f, 0f, 2.5f, false, new Color(0.7f, 0.45f, 1f),
                    Tower("Sniper", new Color(0.7f, 0.45f, 1f), PrimitiveType.Capsule)),
                new TowerKind("mortar", "Mortar", 70, 0.25f, 2.2f, 15f, 25f, 0.06f, 0.8f, true, new Color(1f, 0.6f, 0.15f),
                    Tower("Mortar", new Color(1f, 0.6f, 0.15f), PrimitiveType.Cube)),
            };

            var config = AssetDatabase.LoadAssetAtPath<DefenseConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<DefenseConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            config.SetContent(new[] { scout, grunt, brute }, waves);
            config.SetTowers(towers);
            config.SetCore(100f, 0.06f, 8f);
            config.SetLayout(0.25f, 0.1f);
            // A zap every 0.8 s is what an attentive player can tap; at 0.25 s zapping alone won every wave and
            // towers did not matter (S7-T07 quality tour).
            config.SetZap(30f, 10f, 0.06f, 0.8f, 1.6f, 0.12f);
            config.SetScoring(50, 5);
            config.SetLimits(32, 48, 4);
            config.SetNavigation(1f, 12f);
            config.SetEconomy(60, 15, 6, 0.05f);
            config.SetBreach(6f);
            EditorUtility.SetDirty(config);

            var errors = new List<string>();
            if (!config.Validate(errors)) throw new System.InvalidOperationException("Defense content is invalid: " + string.Join(" ", errors));

            BuildCore();
            BuildPortal();
            BuildBolt();
            BuildBurst();
            AssetDatabase.SaveAssets();
            Debug.Log("[RealityForge] Defense content built.");
            return config;
        }

        static EnemyArchetype Enemy(string id, string name, float health, float speed, float coreDamage, float radius, int score, int bounty, Color color)
        {
            var path = $"{DataDir}/Enemy_{name}.asset";
            var enemy = AssetDatabase.LoadAssetAtPath<EnemyArchetype>(path);
            if (enemy == null)
            {
                enemy = ScriptableObject.CreateInstance<EnemyArchetype>();
                AssetDatabase.CreateAsset(enemy, path);
            }

            enemy.Setup(id, name, health, speed, coreDamage, radius, score, EnemyPrefab(name, radius, color));
            enemy.SetBounty(bounty);
            EditorUtility.SetDirty(enemy);
            return enemy;
        }

        static GameObject EnemyPrefab(string name, float radius, Color color)
        {
            var root = new GameObject("Enemy_" + name);
            var view = root.AddComponent<EnemyView>();
            Part(root.transform, PrimitiveType.Sphere, new Vector3(0f, radius, 0f), Vector3.one * radius * 2f, Mat(name, color));
            Part(root.transform, PrimitiveType.Sphere, new Vector3(0f, radius * 1.3f, radius * 0.8f), Vector3.one * radius * 0.5f, Mat("Eye", new Color(1f, 0.95f, 0.6f), emissive: true));
            var bar = HealthBar(root.transform, radius * 2f + 0.015f, Mathf.Max(0.03f, radius * 2.5f));
            var waiting = Part(root.transform, PrimitiveType.Cube, new Vector3(0f, radius * 2f + 0.03f, 0f), new Vector3(0.006f, 0.014f, 0.006f), Mat("Waiting", new Color(1f, 0.2f, 0.2f), emissive: true));
            waiting.name = "Waiting";
            view.Configure(bar, waiting);
            return ArAssetBuilder.Save(root, $"{PrefabDir}/Enemy_{name}.prefab");
        }

        static GameObject Tower(string name, Color color, PrimitiveType head)
        {
            var root = new GameObject("Tower_" + name);
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.004f, 0f), new Vector3(0.036f, 0.004f, 0.036f), Mat("Dark", new Color(0.18f, 0.2f, 0.24f)));
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.018f, 0f), new Vector3(0.014f, 0.012f, 0.014f), Mat("Metal", new Color(0.6f, 0.62f, 0.66f)));
            Part(root.transform, head, new Vector3(0f, DefenseGame.MuzzleHeight, 0f), Vector3.one * 0.022f, Mat("Tower" + name, color, emissive: true));
            return ArAssetBuilder.Save(root, $"{PrefabDir}/Tower_{name}.prefab");
        }

        static void BuildCore()
        {
            var root = new GameObject("DefenseCore");
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.006f, 0f), new Vector3(0.07f, 0.006f, 0.07f), Mat("Dark", default));
            Part(root.transform, PrimitiveType.Sphere, new Vector3(0f, 0.035f, 0f), Vector3.one * 0.045f, Mat("Core", new Color(0.3f, 0.9f, 1f), emissive: true));
            HealthBar(root.transform, 0.075f, 0.07f);
            ArAssetBuilder.Save(root, CorePrefabPath);
        }

        static void BuildPortal()
        {
            var root = new GameObject("DefensePortal");
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.002f, 0f), new Vector3(0.08f, 0.002f, 0.08f), Mat("Portal", new Color(0.75f, 0.25f, 1f), emissive: true));
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.003f, 0f), new Vector3(0.06f, 0.002f, 0.06f), Mat("Dark", default));
            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.01f, 0.03f), new Vector3(0.012f, 0.004f, 0.02f), Mat("Portal", default));
            ArAssetBuilder.Save(root, PortalPrefabPath);
        }

        static void BuildBolt()
        {
            var root = new GameObject("DefenseBolt");
            Part(root.transform, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.012f, Mat("Bolt", new Color(1f, 0.9f, 0.3f), emissive: true));
            ArAssetBuilder.Save(root, BoltPrefabPath);
        }

        /// <summary>A flat disc that grows and fades. The renderer is on the root, which BurstView scales.</summary>
        static void BuildBurst()
        {
            var root = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            root.name = "DefenseBurst";
            Object.DestroyImmediate(root.GetComponent<Collider>());
            var renderer = root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = ArAssetBuilder.LoadOrCreateMaterial($"{MaterialDir}/Defense_Burst.mat", Unlit, new Color(1f, 1f, 1f, 0.7f), transparent: true);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var burst = root.AddComponent<BurstView>();
            burst.Configure(renderer, 0.3f);
            ArAssetBuilder.Save(root, BurstPrefabPath);
        }

        /// <summary>A background bar and a fill bar, facing the camera at runtime.</summary>
        static DefenseHealthBar HealthBar(Transform parent, float height, float width)
        {
            var bar = new GameObject("HealthBar");
            bar.transform.SetParent(parent, false);
            bar.transform.localPosition = new Vector3(0f, height, 0f);
            Part(bar.transform, PrimitiveType.Quad, new Vector3(0f, 0f, 0.0005f), new Vector3(width, 0.006f, 1f), UnlitMat("BarBack", new Color(0.1f, 0.1f, 0.1f)));
            var fill = Part(bar.transform, PrimitiveType.Quad, Vector3.zero, new Vector3(width, 0.005f, 1f), UnlitMat("BarFill", new Color(0.3f, 1f, 0.4f)));
            fill.name = "Fill";
            var health = bar.AddComponent<DefenseHealthBar>();
            health.Configure(fill.transform, width);
            return health;
        }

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

        static Material UnlitMat(string name, Color color) => ArAssetBuilder.LoadOrCreateMaterial($"{MaterialDir}/Defense_{name}.mat", Unlit, color, transparent: false);

        /// <summary>Loads or creates a lit material. A default colour means "already created, just load it".</summary>
        static Material Mat(string name, Color color, bool emissive = false)
        {
            var path = $"{MaterialDir}/Defense_{name}.mat";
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
