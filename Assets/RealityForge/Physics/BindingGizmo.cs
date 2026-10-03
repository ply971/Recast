using UnityEngine;

namespace RealityForge.PhysicsProxies
{
    public enum BindingGizmoState
    {
        Hidden,
        Bound,
        Selected,
        Unreliable,
    }

    /// <summary>
    /// Visual only: a line from bound content down to its real object, in a colour for the binding state. The Builder
    /// shows it for the selected prop (S4-T01). Built in code from one line renderer, so it needs no assets.
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public sealed class BindingGizmo : MonoBehaviour
    {
        static readonly Color BoundColor = new Color(0.2f, 0.9f, 0.5f, 0.9f);
        static readonly Color SelectedColor = new Color(1f, 0.85f, 0.2f, 1f);
        static readonly Color UnreliableColor = new Color(1f, 0.45f, 0.1f, 0.9f);

        LineRenderer _line;

        public BindingGizmoState State { get; private set; } = BindingGizmoState.Hidden;

        void Awake()
        {
            _line = GetComponent<LineRenderer>();
            _line.positionCount = 2;
            _line.useWorldSpace = true;
            _line.widthMultiplier = 0.004f;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _line.enabled = false;
        }

        /// <summary>Draws the gizmo between the content and the object it rides on.</summary>
        public void Show(Vector3 content, Vector3 anchor, BindingGizmoState state)
        {
            if (_line == null) Awake();
            State = state;
            if (state == BindingGizmoState.Hidden)
            {
                _line.enabled = false;
                return;
            }

            var color = state == BindingGizmoState.Selected ? SelectedColor : state == BindingGizmoState.Unreliable ? UnreliableColor : BoundColor;
            _line.startColor = color;
            _line.endColor = color;
            _line.widthMultiplier = state == BindingGizmoState.Selected ? 0.007f : 0.004f;
            _line.SetPosition(0, content);
            _line.SetPosition(1, anchor);
            _line.enabled = true;
        }

        public void Hide() => Show(Vector3.zero, Vector3.zero, BindingGizmoState.Hidden);

        public static BindingGizmoState StateFor(Binding binding, bool selected)
        {
            if (binding == null || !binding.IsActive) return BindingGizmoState.Hidden;
            if (!binding.IsReliable) return BindingGizmoState.Unreliable;
            return selected ? BindingGizmoState.Selected : BindingGizmoState.Bound;
        }
    }
}
