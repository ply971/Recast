using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>A small bar above an enemy or the Core. The fill shrinks from the right. Touches its transforms only on change.</summary>
    public sealed class DefenseHealthBar : MonoBehaviour
    {
        [SerializeField] Transform _fill;
        [SerializeField] float _width = 0.05f;

        float _shown = -1f;

        /// <summary>For the generator and tests.</summary>
        public void Configure(Transform fill, float width)
        {
            _fill = fill;
            _width = width;
            _shown = -1f;
        }

        public float Shown => _shown;

        public void Set(float fraction)
        {
            fraction = Mathf.Clamp01(fraction);
            if (_fill == null || Mathf.Abs(fraction - _shown) < 0.005f) return;
            _shown = fraction;
            var scale = _fill.localScale;
            scale.x = Mathf.Max(0.0001f, _width * fraction);
            _fill.localScale = scale;
            var position = _fill.localPosition;
            position.x = -_width * (1f - fraction) * 0.5f;
            _fill.localPosition = position;
        }
    }
}
