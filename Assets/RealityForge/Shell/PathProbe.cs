using System.Collections.Generic;
using RealityForge.Core;
using RealityForge.Navigation;
using UnityEngine;

namespace RealityForge.Shell
{
    /// <summary>
    /// Test tool for device test D06. The first two placed markers are the start and the goal. The route between them
    /// is drawn on the desk and recomputed whenever an obstacle moves: blue when there is a path, a red straight line
    /// when the route is blocked. Not a game feature.
    /// </summary>
    public sealed class PathProbe : MonoBehaviour
    {
        const float Lift = 0.006f;
        const float MarkerMoveEpsilon = 0.005f;

        [SerializeField] TapPlaceController _markers;
        [SerializeField] Material _material;

        readonly List<Vector3> _path = new List<Vector3>(64);
        INavigationField _field;
        LineRenderer _line;
        Vector3 _start;
        Vector3 _goal;
        int _version = -1;
        bool _hasEnds;

        public PathResult LastResult { get; private set; } = PathResult.NoSurface;
        public IReadOnlyList<Vector3> Path => _path;

        void Awake()
        {
            var go = new GameObject("PathProbeLine");
            go.transform.SetParent(transform, false);
            _line = go.AddComponent<LineRenderer>();
            _line.useWorldSpace = true;
            _line.widthMultiplier = 0.01f;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;
            if (_material != null) _line.sharedMaterial = _material;
            _line.enabled = false;
        }

        void Update()
        {
            if (!Services.Current.TryGet(out SettingsService settings) || settings.Current.aiVisionMode == AiVisionMode.Off)
            {
                _line.enabled = false;
                _hasEnds = false;
                return;
            }

            Services.Current.TryGet(out _field);
            if (_field == null || _markers == null || !_markers.TryGetMarker(0, out var start) || !_markers.TryGetMarker(1, out var goal))
            {
                _line.enabled = false;
                _hasEnds = false;
                return;
            }

            var endsMoved = !_hasEnds || Vector3.Distance(start, _start) > MarkerMoveEpsilon || Vector3.Distance(goal, _goal) > MarkerMoveEpsilon;
            if (!endsMoved && _field.Version == _version) return;

            _hasEnds = true;
            _start = start;
            _goal = goal;
            _version = _field.Version;
            Recompute();
        }

        void Recompute()
        {
            var result = _field.RequestPath(_start, _goal, _path);
            if (result != LastResult) Log.Info(LogCategory.Game, "path probe " + result + " (" + _path.Count + " points)");
            LastResult = result;

            if (result == PathResult.Found)
            {
                SetColor(new Color(0.2f, 0.7f, 1f, 1f));
                _line.positionCount = _path.Count;
                for (var i = 0; i < _path.Count; i++) _line.SetPosition(i, _path[i] + Vector3.up * Lift);
            }
            else
            {
                SetColor(new Color(1f, 0.2f, 0.2f, 1f));
                _line.positionCount = 2;
                _line.SetPosition(0, _start + Vector3.up * Lift);
                _line.SetPosition(1, _goal + Vector3.up * Lift);
            }

            _line.enabled = true;
        }

        void SetColor(Color c)
        {
            _line.startColor = c;
            _line.endColor = c;
        }

        void OnDisable()
        {
            if (_line != null) _line.enabled = false;
            _hasEnds = false;
        }
    }
}
