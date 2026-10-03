using UnityEngine;
using UnityEngine.UI;

namespace RealityForge.Debugging
{
    /// <summary>
    /// A faint detection fill with a hollow border. Unlike a UI Outline effect on a filled Image, the opaque
    /// border geometry never covers the interior. Reuses the canvas mesh buffers when a pooled box moves.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class DetectionBoxGraphic : MaskableGraphic
    {
        [SerializeField, Min(0f)] float _outlineWidth = 2f;

        /// <summary>Border width in canvas units; high contrast increases it without rebuilding the widget pool.</summary>
        public float OutlineWidth
        {
            get => _outlineWidth;
            set
            {
                var width = Mathf.Max(0f, value);
                if (_outlineWidth == width) return;
                _outlineWidth = width;
                SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r = GetPixelAdjustedRect();
            if (r.width <= 0f || r.height <= 0f) return;
            var fill = color;
            fill.a *= 0.08f;
            Quad(mesh, r.xMin, r.yMin, r.xMax, r.yMax, fill);

            var edge = Mathf.Min(_outlineWidth, Mathf.Min(r.width, r.height) * 0.5f);
            if (edge <= 0f) return;
            Quad(mesh, r.xMin, r.yMin, r.xMin + edge, r.yMax, color);
            Quad(mesh, r.xMax - edge, r.yMin, r.xMax, r.yMax, color);
            Quad(mesh, r.xMin + edge, r.yMin, r.xMax - edge, r.yMin + edge, color);
            Quad(mesh, r.xMin + edge, r.yMax - edge, r.xMax - edge, r.yMax, color);
        }

        static void Quad(VertexHelper mesh, float left, float bottom, float right, float top, Color32 tint)
        {
            var first = mesh.currentVertCount;
            mesh.AddVert(new Vector3(left, bottom), tint, Vector2.zero);
            mesh.AddVert(new Vector3(left, top), tint, Vector2.up);
            mesh.AddVert(new Vector3(right, top), tint, Vector2.one);
            mesh.AddVert(new Vector3(right, bottom), tint, Vector2.right);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first + 2, first + 3, first);
        }
    }
}
