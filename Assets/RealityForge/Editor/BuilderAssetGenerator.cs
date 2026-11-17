using System.Collections.Generic;
using System.IO;
using RealityForge.Gameplay.Builder;
using RealityForge.PhysicsProxies;
using UnityEditor;
using UnityEngine;

namespace RealityForge.Editor
{
    /// <summary>
    /// Builds the Free Builder palette (S4-T01): one prefab per prop from Unity primitives, their materials, and the
    /// PropCatalog asset that lists them. No third-party assets. Every prop stands on its pivot at the centre of its
    /// base and faces +Z. Run from RealityForge > Setup > Build Builder Props; Generate Scenes runs it too.
    /// </summary>
    public static class BuilderAssetGenerator
    {
        public const string Root = "Assets/RealityForge/Gameplay/Builder";
        public const string CatalogPath = Root + "/Data/PropCatalog.asset";
        public const string SelectionMaterialPath = Root + "/Materials/Builder_Selection.mat";
        const string PrefabDir = Root + "/Prefabs";
        const string MaterialDir = Root + "/Materials";
        const string BouncyPath = Root + "/Materials/Builder_Bouncy.physicMaterial";
        const string Lit = "Universal Render Pipeline/Lit";

        static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();
        static readonly Dictionary<GameObject, Vector3> Sizes = new Dictionary<GameObject, Vector3>();

        [MenuItem("RealityForge/Setup/Build Builder Props")]
        public static PropCatalog BuildAll()
        {
            Materials.Clear();
            Sizes.Clear();
            Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath));
            ArAssetBuilder.LoadOrCreateMaterial(SelectionMaterialPath, "Universal Render Pipeline/Unlit", new Color(1f, 0.85f, 0.2f, 0.45f), transparent: true);

            var props = new List<PropDefinition>
            {
                Static("robot", "Robot", PropKind.Robot, BuildRobot()),
                Static("tower", "Tower", PropKind.Tower, BuildTower()),
                Static("ramp", "Ramp", PropKind.Ramp, BuildRamp()),
                Static("portal", "Portal", PropKind.Portal, BuildPortal()),
                Static("target", "Target", PropKind.Target, BuildTarget()),
                Dynamic("ball", "Ball", PropKind.Ball, BuildBall(), 0.6f, 2f),
                Dynamic("crate", "Crate", PropKind.Crate, BuildCrate(), 0.6f, 2f),
                Static("light", "Light", PropKind.Light, BuildLight()),
                Static("block", "Block", PropKind.Decoration, BuildBlock()),
                Static("pillar", "Pillar", PropKind.Decoration, BuildPillar()),
            };

            var catalog = AssetDatabase.LoadAssetAtPath<PropCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<PropCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            catalog.SetProps(props);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();

            var errors = new List<string>();
            if (!catalog.Validate(errors)) throw new System.InvalidOperationException("Builder palette is invalid: " + string.Join(" ", errors));
            Debug.Log($"[RealityForge] Builder palette built: {props.Count} props.");
            return catalog;
        }

        // ---- Definitions ----

        static PropDefinition Static(string id, string name, PropKind kind, GameObject prefab) =>
            new PropDefinition { Id = id, DisplayName = name, Kind = kind, Prefab = prefab, Dynamic = false, Size = SizeOf(prefab) };

        static PropDefinition Dynamic(string id, string name, PropKind kind, GameObject prefab, float min, float max) =>
            new PropDefinition { Id = id, DisplayName = name, Kind = kind, Prefab = prefab, Dynamic = true, Size = SizeOf(prefab), MinScale = min, MaxScale = max };

        static Vector3 SizeOf(GameObject prefab) => Sizes.TryGetValue(prefab, out var size) ? size : Vector3.one * 0.05f;

        /// <summary>Size of the scene object, measured before it becomes a prefab asset (assets have no live bounds).</summary>
        static Vector3 Measure(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return Vector3.one * 0.05f;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            return bounds.size;
        }

        // ---- Props ----

        static GameObject BuildRobot()
        {
            var root = NewRoot("Robot", dynamic: false);
            Part(root, PrimitiveType.Cube, new Vector3(-0.014f, 0.015f, 0f), new Vector3(0.016f, 0.03f, 0.018f), "Dark");
            Part(root, PrimitiveType.Cube, new Vector3(0.014f, 0.015f, 0f), new Vector3(0.016f, 0.03f, 0.018f), "Dark");
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.055f, 0f), new Vector3(0.056f, 0.05f, 0.04f), "Steel");
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.097f, 0f), new Vector3(0.042f, 0.034f, 0.036f), "Steel");
            Part(root, PrimitiveType.Sphere, new Vector3(-0.01f, 0.1f, 0.018f), Vector3.one * 0.009f, "Cyan", collider: false);
            Part(root, PrimitiveType.Sphere, new Vector3(0.01f, 0.1f, 0.018f), Vector3.one * 0.009f, "Cyan", collider: false);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.122f, 0f), new Vector3(0.004f, 0.008f, 0.004f), "Dark", collider: false);
            Part(root, PrimitiveType.Sphere, new Vector3(0f, 0.132f, 0f), Vector3.one * 0.01f, "Red", collider: false);
            return Save(root);
        }

        static GameObject BuildTower()
        {
            var root = NewRoot("Tower", dynamic: false);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.01f, 0f), new Vector3(0.07f, 0.01f, 0.07f), "Dark");
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.08f, 0f), new Vector3(0.045f, 0.06f, 0.045f), "Stone");
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.15f, 0f), new Vector3(0.06f, 0.02f, 0.06f), "Stone");
            for (var x = -1; x <= 1; x += 2)
            for (var z = -1; z <= 1; z += 2)
                Part(root, PrimitiveType.Cube, new Vector3(x * 0.023f, 0.167f, z * 0.023f), Vector3.one * 0.014f, "Dark", collider: false);
            return Save(root);
        }

        static GameObject BuildRamp()
        {
            // A slab tilted 15 degrees: the +Z end touches the desk, the -Z end rests on a block.
            const float angle = 15f;
            const float length = 0.18f;
            const float thickness = 0.008f;
            var rad = angle * Mathf.Deg2Rad;
            var centreY = length * 0.5f * Mathf.Sin(rad) + thickness * 0.5f * Mathf.Cos(rad);
            var highTop = centreY + length * 0.5f * Mathf.Sin(rad);

            var root = NewRoot("Ramp", dynamic: false);
            Part(root, PrimitiveType.Cube, new Vector3(0f, centreY, 0f), new Vector3(0.08f, thickness, length), "Green", euler: new Vector3(angle, 0f, 0f));
            Part(root, PrimitiveType.Cube, new Vector3(0f, highTop * 0.5f - 0.002f, -length * 0.5f * Mathf.Cos(rad) + 0.012f), new Vector3(0.08f, highTop - 0.004f, 0.02f), "Dark");
            return Save(root);
        }

        static GameObject BuildPortal()
        {
            var root = NewRoot("Portal", dynamic: false);
            Part(root, PrimitiveType.Cylinder, new Vector3(-0.055f, 0.065f, 0f), new Vector3(0.018f, 0.065f, 0.018f), "Dark");
            Part(root, PrimitiveType.Cylinder, new Vector3(0.055f, 0.065f, 0f), new Vector3(0.018f, 0.065f, 0.018f), "Dark");
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.14f, 0f), new Vector3(0.13f, 0.02f, 0.022f), "Dark");

            // The glowing disc has no collider, so balls roll through the portal.
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.072f, 0f), new Vector3(0.09f, 0.002f, 0.12f), "Purple", collider: false, euler: new Vector3(90f, 0f, 0f));
            return Save(root);
        }

        static GameObject BuildTarget()
        {
            var root = NewRoot("Target", dynamic: false);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.004f, 0f), new Vector3(0.05f, 0.008f, 0.03f), "Dark");
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.035f, 0f), new Vector3(0.012f, 0.06f, 0.012f), "Dark");
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.11f, 0f), new Vector3(0.1f, 0.004f, 0.1f), "White", euler: new Vector3(90f, 0f, 0f));
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.11f, 0.0006f), new Vector3(0.07f, 0.004f, 0.07f), "Red", collider: false, euler: new Vector3(90f, 0f, 0f));
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.11f, 0.0012f), new Vector3(0.045f, 0.004f, 0.045f), "White", collider: false, euler: new Vector3(90f, 0f, 0f));
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.11f, 0.0018f), new Vector3(0.02f, 0.004f, 0.02f), "Red", collider: false, euler: new Vector3(90f, 0f, 0f));
            return Save(root);
        }

        static GameObject BuildBall()
        {
            var root = NewRoot("Ball", dynamic: true, mass: 0.05f);
            var ball = Part(root, PrimitiveType.Sphere, new Vector3(0f, 0.025f, 0f), Vector3.one * 0.05f, "Orange");
            ball.GetComponent<Collider>().sharedMaterial = Bouncy();
            return Save(root);
        }

        static GameObject BuildCrate()
        {
            var root = NewRoot("Crate", dynamic: true, mass: 0.25f);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.03f, 0f), Vector3.one * 0.06f, "Wood");
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.03f, 0f), new Vector3(0.062f, 0.012f, 0.062f), "WoodDark", collider: false);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.03f, 0f), new Vector3(0.012f, 0.062f, 0.062f), "WoodDark", collider: false);
            return Save(root);
        }

        static GameObject BuildLight()
        {
            var root = NewRoot("Light", dynamic: false);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.006f, 0f), new Vector3(0.04f, 0.006f, 0.04f), "Dark");
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.037f, 0f), new Vector3(0.008f, 0.025f, 0.008f), "Dark");
            Part(root, PrimitiveType.Sphere, new Vector3(0f, 0.075f, 0f), Vector3.one * 0.035f, "Warm");

            var glow = new GameObject("Glow", typeof(Light));
            glow.layer = PhysicsLayers.Virtual;
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = new Vector3(0f, 0.075f, 0f);
            var light = glow.GetComponent<Light>();
            light.type = LightType.Point;
            // URP point lights fall off with the square of distance, so 1.2 burned out everything within a few
            // centimeters (S7-T07 quality tour). This lights neighbouring props without washing them out.
            light.range = 0.25f;
            light.intensity = 0.01f;
            light.color = new Color(1f, 0.8f, 0.5f);
            light.shadows = LightShadows.None;
            return Save(root);
        }

        static GameObject BuildBlock()
        {
            var root = NewRoot("Block", dynamic: false);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.025f, 0f), Vector3.one * 0.05f, "Blue");
            return Save(root);
        }

        static GameObject BuildPillar()
        {
            var root = NewRoot("Pillar", dynamic: false);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(0.035f, 0.05f, 0.035f), "White");
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.104f, 0f), new Vector3(0.045f, 0.008f, 0.045f), "White");
            return Save(root);
        }

        // ---- Helpers ----

        /// <summary>The prop root: every prop has a body, kinematic for static props so bound props move cleanly.</summary>
        static GameObject NewRoot(string name, bool dynamic, float mass = 0.2f)
        {
            var root = new GameObject(name, typeof(Rigidbody));
            root.layer = PhysicsLayers.Virtual;
            var body = root.GetComponent<Rigidbody>();
            body.isKinematic = !dynamic;
            body.mass = mass;
            body.interpolation = dynamic ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            body.collisionDetectionMode = dynamic ? CollisionDetectionMode.ContinuousDynamic : CollisionDetectionMode.Discrete;
            return root;
        }

        /// <summary>
        /// One primitive part. Cylinders get a box collider, because a capsule on a flat or wide cylinder becomes a
        /// sphere. Decorative parts have no collider.
        /// </summary>
        static GameObject Part(GameObject root, PrimitiveType type, Vector3 position, Vector3 scale, string material, bool collider = true, Vector3 euler = default)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = type + "_" + material;
            part.layer = PhysicsLayers.Virtual;
            part.transform.SetParent(root.transform, false);
            part.transform.localPosition = position;
            part.transform.localRotation = Quaternion.Euler(euler);
            part.transform.localScale = scale;

            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = MaterialFor(material);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var existing = part.GetComponent<Collider>();
            if (!collider || type == PrimitiveType.Cylinder) Object.DestroyImmediate(existing);
            if (collider && type == PrimitiveType.Cylinder) part.AddComponent<BoxCollider>().size = new Vector3(1f, 2f, 1f);
            return part;
        }

        static GameObject Save(GameObject root)
        {
            var size = Measure(root);
            var prefab = ArAssetBuilder.Save(root, $"{PrefabDir}/{root.name}.prefab");
            Sizes[prefab] = size;
            return prefab;
        }

        static Material MaterialFor(string name)
        {
            if (Materials.TryGetValue(name, out var cached)) return cached;
            Color color;
            var emissive = false;
            switch (name)
            {
                case "Steel": color = new Color(0.62f, 0.66f, 0.72f); break;
                case "Dark": color = new Color(0.18f, 0.2f, 0.24f); break;
                case "Cyan": color = new Color(0.2f, 0.9f, 1f); emissive = true; break;
                case "Red": color = new Color(0.85f, 0.18f, 0.18f); break;
                case "Stone": color = new Color(0.72f, 0.68f, 0.6f); break;
                case "Green": color = new Color(0.3f, 0.75f, 0.4f); break;
                case "Purple": color = new Color(0.6f, 0.3f, 1f); emissive = true; break;
                case "White": color = new Color(0.92f, 0.92f, 0.92f); break;
                case "Orange": color = new Color(1f, 0.5f, 0.1f); break;
                case "Wood": color = new Color(0.62f, 0.42f, 0.22f); break;
                case "WoodDark": color = new Color(0.4f, 0.26f, 0.12f); break;
                case "Warm": color = new Color(1f, 0.85f, 0.5f); emissive = true; break;
                case "Blue": color = new Color(0.2f, 0.45f, 0.9f); break;
                default: color = Color.magenta; break;
            }

            var material = ArAssetBuilder.LoadOrCreateMaterial($"{MaterialDir}/Builder_{name}.mat", Lit, color, transparent: false);
            if (emissive)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * 1.5f);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                EditorUtility.SetDirty(material);
            }

            Materials[name] = material;
            return material;
        }

        static PhysicsMaterial Bouncy()
        {
            var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(BouncyPath);
            if (material == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(BouncyPath));
                material = new PhysicsMaterial("Builder_Bouncy");
                AssetDatabase.CreateAsset(material, BouncyPath);
            }

            material.bounciness = 0.45f;
            material.dynamicFriction = 0.5f;
            material.staticFriction = 0.5f;
            material.bounceCombine = PhysicsMaterialCombine.Maximum;
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
