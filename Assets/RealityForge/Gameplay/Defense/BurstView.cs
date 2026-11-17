using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// A short flat flash on the desk where a bolt lands, an enemy dies or the Core is hit. Pooled: it switches itself
    /// off when done. The colour goes through a property block, so one material serves every flash.
    /// </summary>
    public sealed class BurstView : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] Renderer _renderer;
        [SerializeField] float _duration = 0.3f;

        MaterialPropertyBlock _block;
        float _age;
        float _size;

        /// <summary>For the generator and tests.</summary>
        public void Configure(Renderer renderer, float duration)
        {
            _renderer = renderer;
            _duration = duration;
        }

        public bool Playing => gameObject.activeSelf;

        public void Play(Vector3 position, float size, Color color)
        {
            _age = 0f;
            _size = size;
            transform.position = position + Vector3.up * 0.002f;
            transform.localScale = new Vector3(size * 0.2f, 0.001f, size * 0.2f);
            if (_renderer != null)
            {
                _block ??= new MaterialPropertyBlock();
                _block.SetColor(BaseColor, color);
                _renderer.SetPropertyBlock(_block);
            }

            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        void Update()
        {
            _age += Time.deltaTime;
            var t = _duration > 0f ? _age / _duration : 1f;
            if (t >= 1f)
            {
                gameObject.SetActive(false);
                return;
            }

            var s = _size * Mathf.Lerp(0.2f, 1f, t);
            transform.localScale = new Vector3(s, 0.001f, s);
        }
    }
}
