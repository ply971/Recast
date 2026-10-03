using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RealityForge.SimLab.Editor
{
    /// <summary>
    /// Generates the virtual test room prefab (S3-T08) from the models that Tools/sim_assets.py installs. The prefab is
    /// generated output, never edited by hand, and gitignored because it references gitignored models.
    /// </summary>
    public static class TestRoomGenerator
    {
        public const string ModelRoot = "Assets/RealityForge/SimLab/ThirdParty";
        public const string OutputFolder = "Assets/RealityForge/SimLab/Generated";
        public const string RoomPrefabPath = OutputFolder + "/SimLabRoom.prefab";

        const string SimulationEnvironmentType = "UnityEngine.XR.Simulation.SimulationEnvironment, Unity.XR.Simulation";

        /// <summary>Height of the desk top, measured from the Poly Haven model.</summary>
        public const float DeskTop = 0.830f;

        /// <summary>Where the simulated phone starts: standing in front of the desk, looking down at it.</summary>
        public static readonly Pose PhoneStart = new Pose(new Vector3(0f, 1.30f, -0.70f), Quaternion.Euler(42f, 0f, 0f));

        public static bool ModelsInstalled => File.Exists(Model("coffee_cup_1", "3D_coffee_cup_1.fbx"));

        [MenuItem("RealityForge/SimLab/Generate Test Room")]
        public static void GenerateMenu()
        {
            Generate();
            EditorUtility.DisplayDialog("SimLab", "Generated " + RoomPrefabPath, "OK");
        }

        /// <summary>Batch entry: Unity.exe -executeMethod RealityForge.SimLab.Editor.TestRoomGenerator.GenerateBatch</summary>
        public static void GenerateBatch()
        {
            Generate();
            EditorApplication.Exit(0);
        }

        public static GameObject Generate()
        {
            if (!ModelsInstalled)
                throw new InvalidOperationException("SimLab models are missing. Run: python Tools/sim_assets.py");

            Directory.CreateDirectory(OutputFolder);
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject("SimLabRoom");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
                root.AddComponent<SimLabRoom>();
                BuildRoomShell(root.transform);
                BuildLights(root.transform);
                BuildFurniture(root.transform);
                ConfigureEnvironment(root);

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, RoomPrefabPath);
                AssetDatabase.SaveAssets();
                return prefab;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        // ---- Room ----

        static void BuildRoomShell(Transform root)
        {
            var floor = MakeMaterial("Floor", new Color(0.55f, 0.47f, 0.40f), 0.25f);
            var wall = MakeMaterial("Wall", new Color(0.86f, 0.85f, 0.82f), 0.1f);
            Box(root, "Floor", new Vector3(0f, -0.01f, 0f), new Vector3(6f, 0.02f, 6f), floor);
            Box(root, "WallBack", new Vector3(0f, 1.3f, 1.2f), new Vector3(6f, 2.6f, 0.05f), wall);
            Box(root, "WallFront", new Vector3(0f, 1.3f, -3f), new Vector3(6f, 2.6f, 0.05f), wall);
            Box(root, "WallLeft", new Vector3(-3f, 1.3f, 0f), new Vector3(0.05f, 2.6f, 6f), wall);
            Box(root, "WallRight", new Vector3(3f, 1.3f, 0f), new Vector3(0.05f, 2.6f, 6f), wall);
        }

        static void BuildLights(Transform root)
        {
            var key = new GameObject("KeyLight").AddComponent<Light>();
            key.transform.SetParent(root, false);
            key.type = LightType.Directional;
            key.intensity = 1.1f;
            key.color = new Color(1f, 0.96f, 0.9f);
            key.shadows = LightShadows.Soft;
            key.transform.rotation = Quaternion.Euler(55f, -35f, 0f);

            var fill = new GameObject("FillLight").AddComponent<Light>();
            fill.transform.SetParent(root, false);
            fill.type = LightType.Directional;
            fill.intensity = 0.35f;
            fill.color = new Color(0.85f, 0.9f, 1f);
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(30f, 150f, 0f);
        }

        // ---- Furniture and objects ----

        static void BuildFurniture(Transform root)
        {
            // Main desk in front of the phone, a side table to the right.
            Place(root, "desk", null, Load("WoodenTable_03", "WoodenTable_03_1k.fbx"), new Vector3(0f, 0f, 0f), 0f);
            Place(root, "side_table", null, Load("WoodenTable_03", "WoodenTable_03_1k.fbx"), new Vector3(1.55f, 0f, 0.1f), 0f);

            // Main desk. The laptop is turned so its keyboard faces the phone.
            var top = DeskTop;
            Place(root, "laptop", "laptop", Load("classic_laptop", "classic_laptop_1k.fbx"), new Vector3(-0.36f, top, 0.0f), 180f);
            var cup = Place(root, "cup", "cup", Load("coffee_cup_1", "3D_coffee_cup_1.fbx"), new Vector3(0.06f, top, -0.08f), 30f);
            ApplyCupMaterial(cup);
            Place(root, "bottle", "bottle", Load("multi_cleaner_bottle", "multi_cleaner_bottle_1k.fbx"), new Vector3(0.28f, top, 0.10f), -20f);
            PlaceFlatBook(root, new Vector3(0.46f, top, -0.10f));
            Place(root, "clock", "clock", Load("alarm_clock_01", "alarm_clock_01_1k.fbx"), new Vector3(0.58f, top, 0.16f), -15f);

            // Side table.
            Place(root, "bowl", "bowl", Load("wooden_bowl_01", "wooden_bowl_01_1k.fbx"), new Vector3(1.40f, top, 0.05f), 0f);
            Place(root, "apple", "apple", Load("food_apple_01", "food_apple_01_1k.fbx"), new Vector3(1.70f, top, -0.10f), 0f);
            Place(root, "bananas", "banana", Child(Load("bananas", "bananas_1k.fbx"), "bananas_bunch"), new Vector3(1.88f, top, 0.12f), 20f);
            PlaceBookRow(root, new Vector3(1.62f, top, 0.26f));

            // On the floor beside the desk.
            Place(root, "vase", "vase", Load("ceramic_vase_01", "ceramic_vase_01_1k.fbx"), new Vector3(0.95f, 0f, 0.15f), 0f);

            // A cardboard sheet the scenarios slide in front of an object to occlude it. Parked out of view.
            var board = new GameObject("occluder");
            board.transform.SetParent(root, false);
            board.transform.localPosition = new Vector3(-2.6f, 0f, 0.8f);
            Box(board.transform, "Sheet", new Vector3(0f, 0.2f, 0f), new Vector3(0.4f, 0.4f, 0.006f), MakeMaterial("Cardboard", new Color(0.62f, 0.48f, 0.32f), 0.05f));
            board.AddComponent<SimLabObject>().Configure("occluder", null, new Vector3(0.4f, 0.4f, 0.006f));
        }

        /// <summary>
        /// Adds a model under a holder whose origin is the model's bottom centre, so scenarios move the holder like a hand
        /// moves the object. Returns the holder.
        /// </summary>
        static GameObject Place(Transform root, string id, string coco, GameObject source, Vector3 position, float yaw)
        {
            var holder = new GameObject(id);
            holder.transform.SetParent(root, false);

            var model = Object.Instantiate(source, holder.transform, false);
            model.name = source.name;
            var bounds = WorldBounds(model);
            model.transform.position -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);

            holder.transform.localPosition = position;
            holder.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            holder.AddComponent<SimLabObject>().Configure(id, coco, bounds.size);
            return holder;
        }

        static void PlaceFlatBook(Transform root, Vector3 position)
        {
            // One book from the set, lying on its back cover as books do on a desk.
            var source = Child(Load("book_encyclopedia_set_01", "book_encyclopedia_set_01_1k.fbx"), "book_encyclopedia_set_01_book13");
            var temp = Object.Instantiate(source, root, false);
            temp.name = source.name;
            temp.transform.rotation = Quaternion.Euler(0f, 0f, 90f) * temp.transform.rotation;
            Place(root, "book_flat", "book", temp, position, 10f);
            Object.DestroyImmediate(temp);
        }

        static void PlaceBookRow(Transform root, Vector3 position)
        {
            var set = Load("book_encyclopedia_set_01", "book_encyclopedia_set_01_1k.fbx");
            var temp = Object.Instantiate(set, root, false);
            temp.name = "book_row";
            // Keep books 14 to 20 standing in a row and drop the rest.
            for (var i = temp.transform.childCount - 1; i >= 0; i--)
            {
                var child = temp.transform.GetChild(i);
                var n = int.Parse(child.name.Substring(child.name.Length - 2));
                if (n < 14) Object.DestroyImmediate(child.gameObject);
            }

            Place(root, "book_row", "book", temp, position, 0f);
            Object.DestroyImmediate(temp);
        }

        static void ApplyCupMaterial(GameObject cup)
        {
            const string folder = ModelRoot + "/coffee_cup_1/textures/";
            var normalPath = folder + "Coffeecup_1_normal-1K.png";
            if (AssetImporter.GetAtPath(normalPath) is TextureImporter importer && importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }

            var mat = MakeMaterial("Cup", Color.white, 0.75f);
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(folder + "Coffeecup_1_basecolor-1K.png"));
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_OcclusionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(folder + "Coffeecup_1_AO-1K.png"));
            EditorUtility.SetDirty(mat);
            foreach (var r in cup.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;
        }

        // ---- XR Simulation metadata ----

        static void ConfigureEnvironment(GameObject root)
        {
            var type = Type.GetType(SimulationEnvironmentType);
            if (type == null) throw new InvalidOperationException("XR Simulation is not available: " + SimulationEnvironmentType);
            var env = root.AddComponent(type);
            var so = new SerializedObject(env);
            SetPose(so, "m_CameraStartingPose", PhoneStart);
            SetPose(so, "m_DefaultViewPose", PhoneStart);
            so.FindProperty("m_CameraMovementBounds").boundsValue = new Bounds(new Vector3(0f, 1.3f, -0.9f), new Vector3(5.8f, 2.5f, 4.1f));
            so.FindProperty("m_DefaultViewPivot").vector3Value = new Vector3(0f, DeskTop, 0f);
            so.FindProperty("m_DefaultViewSize").floatValue = 2f;
            // Only SimLabPlay selects this room, for one session. Hidden from XR Simulation's environment picker so its
            // tooling does not select it on its own and change the committed preferences.
            so.FindProperty("m_ExcludeFromSelectionUI").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetPose(SerializedObject so, string name, Pose pose)
        {
            var p = so.FindProperty(name);
            p.FindPropertyRelative("position").vector3Value = pose.position;
            p.FindPropertyRelative("rotation").quaternionValue = pose.rotation;
        }

        // ---- Helpers ----

        static string Model(string id, string file) => ModelRoot + "/" + id + "/" + file;

        static GameObject Load(string id, string file)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(Model(id, file));
            if (go == null) throw new InvalidOperationException("Missing model " + Model(id, file));
            return go;
        }

        static GameObject Child(GameObject model, string name)
        {
            var t = model.transform.Find(name);
            if (t == null) throw new InvalidOperationException(model.name + " has no part " + name);
            return t.gameObject;
        }

        static Bounds WorldBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            var b = renderers[0].bounds;
            for (var i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        static void Box(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
            Object.DestroyImmediate(box.GetComponent<Collider>());
            var r = box.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.On;
        }

        static Material MakeMaterial(string name, Color color, float smoothness)
        {
            var path = OutputFolder + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
