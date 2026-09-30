using UnityEngine;

namespace RealityForge.Debugging
{
    /// <summary>
    /// Pool of translucent cubes that show where each tracked object's 3D proxy sits in the world.
    /// Created once, then only moved, resized and tinted. Debug visuals only: nothing else depends on them.
    /// </summary>
    public sealed class AiVisionGizmos : MonoBehaviour
    {
        public const int MaxGizmos = 32;

        [SerializeField] Material _material;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        readonly Transform[] _cubes = new Transform[MaxGizmos];
        readonly Renderer[] _renderers = new Renderer[MaxGizmos];
        readonly bool[] _shown = new bool[MaxGizmos];
        MaterialPropertyBlock _block;

        public int ActiveCount { get; private set; }

        void Awake()
        {
            _block = new MaterialPropertyBlock();
            for (var i = 0; i < MaxGizmos; i++)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = "ProxyGizmo" + i;
                Destroy(cube.GetComponent<Collider>());
                cube.transform.SetParent(transform, false);
                var r = cube.GetComponent<Renderer>();
                if (_material != null) r.sharedMaterial = _material;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                cube.SetActive(false);
                _cubes[i] = cube.transform;
                _renderers[i] = r;
            }
        }

        public void Show(int index, Vector3 position, Quaternion rotation, Vector3 size, Color color)
        {
            if (index < 0 || index >= MaxGizmos) return;
            var t = _cubes[index];
            t.SetPositionAndRotation(position, rotation);
            t.localScale = size;
            _block.SetColor(BaseColor, new Color(color.r, color.g, color.b, 0.35f));
            _renderers[index].SetPropertyBlock(_block);
            if (!_shown[index])
            {
                t.gameObject.SetActive(true);
                _shown[index] = true;
            }

            if (index + 1 > ActiveCount) ActiveCount = index + 1;
        }

        /// <summary>Hides every gizmo from the given index on. Call with the number shown this frame.</summary>
        public void HideFrom(int firstUnused)
        {
            for (var i = Mathf.Max(0, firstUnused); i < MaxGizmos; i++)
            {
                if (!_shown[i]) continue;
                _cubes[i].gameObject.SetActive(false);
                _shown[i] = false;
            }

            ActiveCount = Mathf.Min(ActiveCount, Mathf.Max(0, firstUnused));
        }
    }
}
