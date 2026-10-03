using UnityEngine;

namespace RealityForge.Gameplay.Builder
{
    /// <summary>
    /// Demonstration aid: red, green and blue 10 cm lines for the world X, Y and Z axes, drawn at the centre of the
    /// desk when it is known. Visual only; nothing depends on it.
    /// </summary>
    public sealed class WorldAxes : MonoBehaviour
    {
        const float Length = 0.1f;

        readonly LineRenderer[] _lines = new LineRenderer[3];

        public static WorldAxes Create(Transform parent, Material material)
        {
            var go = new GameObject("WorldAxes");
            go.transform.SetParent(parent, false);
            var axes = go.AddComponent<WorldAxes>();
            axes.Build(material);
            return axes;
        }

        void Build(Material material)
        {
            var colors = new[] { new Color(0.95f, 0.25f, 0.25f), new Color(0.3f, 0.9f, 0.35f), new Color(0.3f, 0.55f, 1f) };
            var names = new[] { "X", "Y", "Z" };
            for (var i = 0; i < 3; i++)
            {
                var child = new GameObject(names[i]);
                child.transform.SetParent(transform, false);
                var line = child.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.widthMultiplier = 0.004f;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                if (material != null) line.sharedMaterial = material;
                line.startColor = line.endColor = colors[i];
                _lines[i] = line;
            }
        }

        /// <summary>Moves the axes to a new origin.</summary>
        public void SetOrigin(Vector3 origin)
        {
            for (var i = 0; i < 3; i++)
            {
                if (_lines[i] == null) continue;
                _lines[i].SetPosition(0, origin);
                _lines[i].SetPosition(1, origin + Directions[i] * Length);
            }
        }

        static readonly Vector3[] Directions = { Vector3.right, Vector3.up, Vector3.forward };
    }
}
