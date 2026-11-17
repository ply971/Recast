using System.IO;
using RealityForge.AR;
using RealityForge.Perception;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace RealityForge.Editor
{
    /// <summary>
    /// Builds the AR rig, plane visual and marker prefabs from code (S1-T04). Mirrors the "XR Origin (Mobile AR)"
    /// setup shipped with AR Foundation. Idempotent: running it again rebuilds the same assets.
    /// </summary>
    public static class ArAssetBuilder
    {
        public const string RigPrefabPath = "Assets/RealityForge/AR/Prefabs/ArRig.prefab";
        public const string PlanePrefabPath = "Assets/RealityForge/AR/Prefabs/ArPlane.prefab";
        public const string MarkerPrefabPath = "Assets/RealityForge/Shell/Prefabs/PlacedMarker.prefab";

        /// <summary>Unlit, transparent and tinted by vertex colour, so line renderers can pick their own colours.</summary>
        public const string DebugLineMaterialPath = "Assets/RealityForge/Debugging/Materials/DebugLine.mat";
        const string PlaneMaterialPath = "Assets/RealityForge/AR/Materials/ArPlane.mat";
        const string MarkerMaterialPath = "Assets/RealityForge/Shell/Materials/PlacedMarker.mat";

        [MenuItem("RealityForge/Setup/Build AR Prefabs")]
        public static void BuildAll()
        {
            var plane = BuildPlanePrefab();
            BuildRigPrefab(plane);
            BuildMarkerPrefab();
            LoadOrCreateMaterial(DebugLineMaterialPath, "Universal Render Pipeline/Particles/Unlit", Color.white, transparent: true);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[RealityForge] AR prefabs built.");
        }

        static GameObject BuildPlanePrefab()
        {
            var material = LoadOrCreateMaterial(PlaneMaterialPath, "Universal Render Pipeline/Unlit", new Color(0.09f, 0.75f, 0.75f, 0.28f), transparent: true);

            var go = new GameObject("ArPlane", typeof(MeshFilter), typeof(MeshRenderer), typeof(ARPlane), typeof(ARPlaneMeshVisualizer));
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return Save(go, PlanePrefabPath);
        }

        static void BuildRigPrefab(GameObject planePrefab)
        {
            var root = new GameObject("ArRig", typeof(ArRigController), typeof(ArFoundationSession), typeof(ArFoundationPlanes), typeof(ArFoundationCamera),
                typeof(ArFoundationFrameSource), typeof(ArFoundationDepth), typeof(ArFoundationViewProjector), typeof(PerceptionDriver),
                typeof(ArFoundationImageMarkers));

            // AR Session stays disabled until the shell has camera permission and starts it.
            var sessionGo = new GameObject("AR Session", typeof(ARSession), typeof(ARInputManager));
            sessionGo.transform.SetParent(root.transform, false);
            var session = sessionGo.GetComponent<ARSession>();
            session.enabled = false;

            var originGo = new GameObject("XR Origin", typeof(XROrigin), typeof(ARPlaneManager), typeof(ARRaycastManager), typeof(ARTrackedImageManager));
            originGo.transform.SetParent(root.transform, false);
            var offset = new GameObject("Camera Offset");
            offset.transform.SetParent(originGo.transform, false);

            var cameraGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener), typeof(ARCameraManager), typeof(ARCameraBackground), typeof(AROcclusionManager), typeof(TrackedPoseDriver));
            cameraGo.transform.SetParent(offset.transform, false);
            cameraGo.tag = "MainCamera";
            var camera = cameraGo.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 20f;

            var driver = cameraGo.GetComponent<TrackedPoseDriver>();
            var position = new InputAction("Position", binding: "<XRHMD>/centerEyePosition", expectedControlType: "Vector3");
            position.AddBinding("<HandheldARInputDevice>/devicePosition");
            var rotation = new InputAction("Rotation", binding: "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion");
            rotation.AddBinding("<HandheldARInputDevice>/deviceRotation");
            driver.positionInput = new InputActionProperty(position);
            driver.rotationInput = new InputActionProperty(rotation);

            var origin = originGo.GetComponent<XROrigin>();
            origin.CameraFloorOffsetObject = offset;
            origin.Camera = camera;
            // Handheld AR: session space is the real world. The default 1.1176 m "standing height" offset raised the
            // camera above planes and anchors whenever the session reported Device tracking mode (seen in the SimLab
            // room: camera 1.12 m above the trackables), which put every fused object far behind the desk.
            origin.CameraYOffset = 0f;

            var planes = originGo.GetComponent<ARPlaneManager>();
            planes.planePrefab = planePrefab;
            planes.requestedDetectionMode = PlaneDetectionMode.Horizontal;

            Set(root.GetComponent<ArRigController>(), "_session", root.GetComponent<ArFoundationSession>());
            Set(root.GetComponent<ArRigController>(), "_planes", root.GetComponent<ArFoundationPlanes>());
            Set(root.GetComponent<ArRigController>(), "_camera", root.GetComponent<ArFoundationCamera>());
            Set(root.GetComponent<ArFoundationSession>(), "_session", session);
            Set(root.GetComponent<ArFoundationPlanes>(), "_planes", planes);
            Set(root.GetComponent<ArFoundationPlanes>(), "_raycasts", originGo.GetComponent<ARRaycastManager>());
            Set(root.GetComponent<ArFoundationCamera>(), "_camera", camera);

            // Environment depth is requested where the device has it. Occlusion rendering stays off: it costs GPU time
            // and Sprint 2 only needs the depth image for 3D placement.
            var occlusion = cameraGo.GetComponent<AROcclusionManager>();
            occlusion.requestedEnvironmentDepthMode = EnvironmentDepthMode.Fastest;
            occlusion.requestedOcclusionPreferenceMode = OcclusionPreferenceMode.NoOcclusion;

            var cameraManager = cameraGo.GetComponent<ARCameraManager>();
            Set(root.GetComponent<ArFoundationFrameSource>(), "_camera", cameraManager);
            Set(root.GetComponent<ArFoundationDepth>(), "_occlusion", occlusion);
            Set(root.GetComponent<ArFoundationViewProjector>(), "_cameraManager", cameraManager);
            Set(root.GetComponent<ArFoundationViewProjector>(), "_camera", camera);
            Set(root.GetComponent<ArRigController>(), "_frames", root.GetComponent<ArFoundationFrameSource>());
            Set(root.GetComponent<ArRigController>(), "_depth", root.GetComponent<ArFoundationDepth>());
            Set(root.GetComponent<ArRigController>(), "_projector", root.GetComponent<ArFoundationViewProjector>());

            // Printed marker cards (S7-T01). The cards move with the objects they sit on, so moving-image tracking is on.
            var images = originGo.GetComponent<ARTrackedImageManager>();
            images.referenceLibrary = MarkerCardLibrary.Build();
            images.requestedMaxNumberOfMovingImages = MarkerCardLibrary.Cards.Length;
            Set(root.GetComponent<ArFoundationImageMarkers>(), "_images", images);
            Set(root.GetComponent<ArRigController>(), "_markers", root.GetComponent<ArFoundationImageMarkers>());

            Save(root, RigPrefabPath);
        }

        static void BuildMarkerPrefab()
        {
            var material = LoadOrCreateMaterial(MarkerMaterialPath, "Universal Render Pipeline/Lit", new Color(1f, 0.55f, 0.15f, 1f), transparent: false);

            // Pivot at the base so the marker sits on the plane. The cube is 10 cm and raised by half its height.
            var root = new GameObject("PlacedMarker");
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Cube";
            cube.transform.SetParent(root.transform, false);
            cube.transform.localScale = Vector3.one * 0.1f;
            cube.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            Object.DestroyImmediate(cube.GetComponent<BoxCollider>());
            cube.GetComponent<MeshRenderer>().sharedMaterial = material;
            Save(root, MarkerPrefabPath);
        }

        internal static Material LoadOrCreateMaterial(string path, string shaderName, Color color, bool transparent)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new System.InvalidOperationException("Shader not found: " + shaderName + ". Is URP installed?");

            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.SetColor("_BaseColor", color);
            if (transparent)
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.SetOverrideTag("RenderType", "Transparent");
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }

            EditorUtility.SetDirty(material);
            return material;
        }

        internal static GameObject Save(GameObject go, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) throw new System.InvalidOperationException($"{target.GetType().Name} has no serialized field '{field}'.");
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
