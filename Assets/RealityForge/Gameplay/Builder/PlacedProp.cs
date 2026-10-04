using RealityForge.PhysicsProxies;
using UnityEngine;

namespace RealityForge.Gameplay.Builder
{
    /// <summary>
    /// One prop the player placed. The transform is the truth for pose; the fields here are what a later save needs
    /// (S4-T02): which palette entry, the uniform scale and the real object it rides on. Only BuilderController
    /// changes them.
    /// </summary>
    public sealed class PlacedProp : MonoBehaviour
    {
        public PropDefinition Definition { get; internal set; }

        /// <summary>Unique within one Builder session. Never reused.</summary>
        public int InstanceId { get; internal set; }

        /// <summary>Uniform scale relative to the prefab.</summary>
        public float Scale { get; internal set; } = 1f;

        /// <summary>Stable ID of the real object this prop rides on, or -1.</summary>
        public int BoundEntityId { get; internal set; } = -1;

        public bool IsBound => BoundEntityId >= 0;

        /// <summary>
        /// Set when a loaded save said this prop rode on a real object (this label) that is not here now, so it was
        /// loaded unbound. Cleared when the prop is bound again.
        /// </summary>
        public string MissingBindingLabel { get; internal set; }

        /// <summary>The saved binding that could not be restored, kept so saving again does not lose it.</summary>
        internal SavedBinding PendingBinding;

        internal Rigidbody Body;
        internal Collider[] Colliders;
        internal BindingGizmo Gizmo;
        internal Vector3 BaseScale = Vector3.one;
        internal bool Dragging;

        public string DisplayName => Definition != null ? Definition.DisplayName : name;

        /// <summary>Heading around the vertical axis, in degrees.</summary>
        public float Yaw => transform.eulerAngles.y;

        internal void ApplyScale(float scale)
        {
            Scale = scale;
            transform.localScale = BaseScale * scale;
        }

        internal bool Owns(Collider c)
        {
            if (Colliders == null) return false;
            foreach (var own in Colliders)
                if (own == c) return true;
            return false;
        }
    }
}
