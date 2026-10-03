using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Simulation;

namespace RealityForge.SimLab
{
    /// <summary>
    /// Root of the virtual test room. XR Simulation instantiates the room in its own scene and renders it as the camera
    /// image, so the app sees it through the same AR and perception code as on a phone. This component finds the room's
    /// objects, moves the simulated phone, and converts room coordinates into the app's world coordinates.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SimLabRoom : MonoBehaviour
    {
        /// <summary>Where the simulated phone starts: standing in front of the desk, looking down at it.</summary>
        public static readonly Pose PhoneStart = new Pose(new Vector3(0f, 1.30f, -0.70f), Quaternion.Euler(42f, 0f, 0f));

        readonly List<SimLabObject> _objects = new List<SimLabObject>(16);

        /// <summary>The room XR Simulation is currently showing, or null.</summary>
        public static SimLabRoom Active { get; private set; }

        public IReadOnlyList<SimLabObject> Objects => _objects;

        /// <summary>The app's AR camera. Defaults to Camera.main; tests may set it explicitly.</summary>
        public Camera AppCamera { get; set; }

        void OnEnable()
        {
            Active = this;
            GetComponentsInChildren(true, _objects);
        }

        void OnDisable()
        {
            if (Active == this) Active = null;
        }

        public SimLabObject Find(string id)
        {
            for (var i = 0; i < _objects.Count; i++)
                if (_objects[i].Id == id) return _objects[i];
            return null;
        }

        /// <summary>
        /// Places the simulated phone. XR Simulation reads this transform on its next input update and reports it as the
        /// device pose, exactly as if the user had walked there.
        /// </summary>
        public static bool TrySetPhonePose(Vector3 position, Quaternion rotation)
        {
            var phone = FindPhone();
            if (phone == null) return false;
            phone.SetPositionAndRotation(position, rotation);
            return true;
        }

        public static bool TryGetPhonePose(out Pose pose)
        {
            var phone = FindPhone();
            pose = phone != null ? new Pose(phone.position, phone.rotation) : default;
            return phone != null;
        }

        /// <summary>
        /// Maps a point in room coordinates into the app's world. The app camera and the simulated phone are the same
        /// device seen from two coordinate systems, so the transform between them is exact for the current frame.
        /// </summary>
        public bool TryRoomToApp(Vector3 roomPoint, out Vector3 appPoint)
        {
            appPoint = default;
            var phone = FindPhone();
            var cam = AppCamera != null ? AppCamera : Camera.main;
            if (phone == null || cam == null) return false;
            appPoint = cam.transform.localToWorldMatrix.MultiplyPoint3x4(phone.worldToLocalMatrix.MultiplyPoint3x4(roomPoint));
            return true;
        }

        static Transform FindPhone()
        {
            var provider = FindAnyObjectByType<SimulationCameraPoseProvider>();
            return provider != null ? provider.transform : null;
        }
    }
}
