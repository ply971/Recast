using UnityEngine;

namespace RealityForge.SimLab
{
    /// <summary>
    /// One object in the virtual test room, with its ground truth: the detector class it should produce and its size.
    /// The transform origin is the bottom centre of the object, so moving it moves the object as a hand would.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SimLabObject : MonoBehaviour
    {
        [SerializeField] string _id;
        [SerializeField] string _cocoClass;
        [SerializeField] Vector3 _size;

        /// <summary>Unique name inside the room, for example "cup" or "book_flat".</summary>
        public string Id => _id;

        /// <summary>COCO label the detector should report. Empty for props such as the desk or an occluder.</summary>
        public string CocoClass => _cocoClass;

        /// <summary>Axis-aligned size in meters at rest: width, height, depth.</summary>
        public Vector3 Size => _size;

        public bool IsDetectable => !string.IsNullOrEmpty(_cocoClass);

        /// <summary>Centre of the object in the room's coordinates.</summary>
        public Vector3 Center => transform.position + transform.up * (_size.y * 0.5f);

        public void Configure(string id, string cocoClass, Vector3 size)
        {
            _id = id;
            _cocoClass = cocoClass;
            _size = size;
        }
    }
}
