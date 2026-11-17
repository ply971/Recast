using System.Collections.Generic;
using RealityForge.Core;
using RealityForge.Interaction;
using RealityForge.WorldModel;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace RealityForge.Shell
{
    /// <summary>
    /// "Mark object" (S7-T02): the player taps where a real object touches the desk, and a block stands there in the world
    /// model (ManualObjects), so robots and enemies go around it. While marking, taps belong to this tool (MarkingState),
    /// blocks are drawn, and the selected one can be moved by tapping elsewhere, resized or deleted. Touch only.
    /// </summary>
    public sealed class MarkObjectTool : MonoBehaviour
    {
        const float SizeStep = 0.03f;
        const float SelectSlack = 0.03f;

        [SerializeField] Button _toggle;
        [SerializeField] Text _toggleLabel;
        [SerializeField] GameObject _panel;
        [SerializeField] Text _status;
        [SerializeField] Button _wider;
        [SerializeField] Button _narrower;
        [SerializeField] Button _taller;
        [SerializeField] Button _shorter;
        [SerializeField] Button _delete;
        [SerializeField] Material _material;

        static readonly Color BlockColor = new Color(1f, 0.6f, 0.1f, 0.35f);
        static readonly Color SelectedColor = new Color(0.2f, 0.9f, 1f, 0.5f);
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        readonly List<Renderer> _cubes = new List<Renderer>(8);
        MaterialPropertyBlock _props;
        IInteractionInput _input;
        MarkingState _state;
        ManualObjects _manual;
        int _selected = -1;
        UnityAction _onToggle, _onWider, _onNarrower, _onTaller, _onShorter, _onDelete;

        public bool Active => _state != null && _state.Active;
        public int Selected => _selected;

        void OnEnable()
        {
            _props = new MaterialPropertyBlock();
            _onToggle = Toggle;
            _onWider = () => Grow(SizeStep, 0f);
            _onNarrower = () => Grow(-SizeStep, 0f);
            _onTaller = () => Grow(0f, SizeStep);
            _onShorter = () => Grow(0f, -SizeStep);
            _onDelete = DeleteSelected;
            Listen(_toggle, _onToggle, true);
            Listen(_wider, _onWider, true);
            Listen(_narrower, _onNarrower, true);
            Listen(_taller, _onTaller, true);
            Listen(_shorter, _onShorter, true);
            Listen(_delete, _onDelete, true);
            Services.Current.TryGet(out _state);
            SetActive(false);
        }

        void OnDisable()
        {
            Listen(_toggle, _onToggle, false);
            Listen(_wider, _onWider, false);
            Listen(_narrower, _onNarrower, false);
            Listen(_taller, _onTaller, false);
            Listen(_shorter, _onShorter, false);
            Listen(_delete, _onDelete, false);
            if (_input != null) _input.Gesture -= OnGesture;
            _input = null;
            _state?.Set(false);
            _state = null;
            if (_manual != null) _manual.Changed -= Refresh;
            _manual = null;
            for (var i = 0; i < _cubes.Count; i++)
                if (_cubes[i] != null) Destroy(_cubes[i].gameObject);
            _cubes.Clear();
        }

        void Update()
        {
            var input = Services.Current.TryGet(out IInteractionInput i) ? i : null;
            if (!ReferenceEquals(input, _input))
            {
                if (_input != null) _input.Gesture -= OnGesture;
                _input = input;
                if (_input != null) _input.Gesture += OnGesture;
            }

            var manual = Services.Current.TryGet(out ManualObjects m) ? m : null;
            if (!ReferenceEquals(manual, _manual))
            {
                if (_manual != null) _manual.Changed -= Refresh;
                _manual = manual;
                if (_manual != null) _manual.Changed += Refresh;
                _selected = -1;
                Refresh();
            }

            if (_state == null) Services.Current.TryGet(out _state);
        }

        // ---- Public actions (buttons and tests) ----

        public void Toggle() => SetActive(!Active);

        public void SetActive(bool active)
        {
            _state?.Set(active);
            if (!active) _selected = -1;
            Refresh();
        }

        /// <summary>A tap on the desk at the point: select the block there, move the selected one, or add a new block.</summary>
        public void TapDesk(Vector3 point, Vector3 viewForward)
        {
            if (_manual == null) return;
            var hit = BlockAt(point);
            if (hit >= 0)
            {
                _selected = hit;
            }
            else if (_selected >= 0 && _manual.TryGet(_selected, out var b))
            {
                _manual.Move(_selected, BaseFor(point, viewForward, b.Size));
            }
            else
            {
                _selected = _manual.Add(BaseFor(point, viewForward, ManualObjects.DefaultSize), ManualObjects.DefaultSize, YawFor(viewForward));
                Sounds.Play(SoundId.Place);
                Log.Info(LogCategory.Game, "marked object " + _selected + " at " + point.ToString("F2"));
            }

            Refresh();
        }

        public void Grow(float width, float height)
        {
            if (_manual == null || !_manual.TryGet(_selected, out var b)) return;
            _manual.Resize(_selected, new Vector3(b.Size.x + width, b.Size.y + height, b.Size.z + width));
        }

        public void DeleteSelected()
        {
            if (_manual == null || _selected < 0) return;
            _manual.Remove(_selected);
            _selected = -1;
            Refresh();
        }

        // ---- Internals ----

        void OnGesture(InteractionEvent e)
        {
            if (!Active || e.Kind != GestureKind.Select) return;
            if (Services.Current.TryGet(out AppFlow flow) && flow.State != AppState.ModePlaying) return;
            if (!Services.Current.TryGet(out IPlaneProvider planes) || !planes.TryRaycast(e.Position, out var hit))
            {
                SetStatus($"No {PlaySpace.Surface} there yet. Scan the {PlaySpace.Surface}, then tap where the object touches it.");
                return;
            }

            var forward = Services.Current.TryGet(out ICameraProvider camera) && camera.HasCamera ? camera.CameraTransform.forward : Vector3.forward;
            TapDesk(hit.Pose.position, forward);
        }

        /// <summary>The tap is where the object touches the desk on the near side; the block reaches away from the camera.</summary>
        static Vector3 BaseFor(Vector3 tap, Vector3 viewForward, Vector3 size)
        {
            var flat = new Vector3(viewForward.x, 0f, viewForward.z);
            if (flat.sqrMagnitude < 1e-4f) return tap;
            return tap + flat.normalized * (size.z * 0.5f);
        }

        static float YawFor(Vector3 viewForward)
        {
            var flat = new Vector3(viewForward.x, 0f, viewForward.z);
            return flat.sqrMagnitude < 1e-4f ? 0f : Quaternion.LookRotation(flat).eulerAngles.y;
        }

        int BlockAt(Vector3 point)
        {
            var blocks = _manual.Blocks;
            for (var i = blocks.Count - 1; i >= 0; i--)
            {
                var b = blocks[i];
                var local = Quaternion.Euler(0f, -b.YawDegrees, 0f) * (point - b.Base);
                if (Mathf.Abs(local.x) <= b.Size.x * 0.5f + SelectSlack && Mathf.Abs(local.z) <= b.Size.z * 0.5f + SelectSlack) return b.Id;
            }

            return -1;
        }

        void Refresh()
        {
            var active = Active;
            if (_manual != null && _selected >= 0 && !_manual.TryGet(_selected, out _)) _selected = -1;
            if (_toggleLabel != null) _toggleLabel.text = active ? "Done marking" : "Mark object";
            if (_panel != null) _panel.SetActive(active);
            var hasSelection = _selected >= 0;
            SetInteractable(_wider, hasSelection);
            SetInteractable(_narrower, hasSelection);
            SetInteractable(_taller, hasSelection);
            SetInteractable(_shorter, hasSelection);
            SetInteractable(_delete, hasSelection);
            if (active)
            {
                SetStatus(hasSelection
                    ? $"Size it to the object. Tap the {PlaySpace.Surface} to move it, or tap another block."
                    : $"Tap the {PlaySpace.Surface} where a real object stands, on the side nearest you.");
            }

            DrawBlocks(active);
        }

        void DrawBlocks(bool visible)
        {
            var count = visible && _manual != null ? _manual.Blocks.Count : 0;
            while (_cubes.Count < count) _cubes.Add(CreateCube());
            for (var i = 0; i < _cubes.Count; i++)
            {
                var r = _cubes[i];
                var show = i < count;
                r.gameObject.SetActive(show);
                if (!show) continue;
                var b = _manual.Blocks[i];
                var t = r.transform;
                t.SetPositionAndRotation(b.Base + Vector3.up * (b.Size.y * 0.5f), Quaternion.Euler(0f, b.YawDegrees, 0f));
                t.localScale = b.Size;
                var color = b.Id == _selected ? SelectedColor : BlockColor;
                _props.SetColor(BaseColorId, color);
                _props.SetColor(ColorId, color);
                r.SetPropertyBlock(_props);
            }
        }

        Renderer CreateCube()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "MarkedBlock";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            var r = go.GetComponent<Renderer>();
            if (_material != null) r.sharedMaterial = _material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        void SetStatus(string text)
        {
            if (_status != null) _status.text = text;
        }

        static void SetInteractable(Button b, bool on)
        {
            if (b != null) b.interactable = on;
        }

        static void Listen(Button b, UnityAction a, bool add)
        {
            if (b == null || a == null) return;
            if (add) b.onClick.AddListener(a);
            else b.onClick.RemoveListener(a);
        }
    }
}
