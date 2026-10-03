using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Navigation
{
    /// <summary>
    /// Draws the navigation field: an outline around every obstacle footprint and the last path handed out. Visible
    /// while AI Vision is on, or always when the flag is set. Pooled line renderers, created once.
    /// </summary>
    [DefaultExecutionOrder(95)]
    public sealed class NavigationDebugView : MonoBehaviour
    {
        const int MaxOutlines = 16;
        const float Lift = 0.004f;

        [SerializeField] NavigationField _field;
        [SerializeField] Material _material;
        [SerializeField] bool _alwaysVisible;

        readonly LineRenderer[] _outlines = new LineRenderer[MaxOutlines];
        readonly List<Footprint> _footprints = new List<Footprint>(MaxOutlines);
        LineRenderer _path;
        SettingsService _settings;
        int _drawnVersion = -1;

        public bool AlwaysVisible
        {
            get => _alwaysVisible;
            set => _alwaysVisible = value;
        }

        public int VisibleOutlines { get; private set; }

        void Awake()
        {
            if (_field == null) _field = GetComponent<NavigationField>();
            _path = CreateLine("NavPath", new Color(0.3f, 0.8f, 1f, 1f), 0.008f);
            for (var i = 0; i < MaxOutlines; i++) _outlines[i] = CreateLine("NavObstacle" + i, new Color(1f, 0.3f, 0.3f, 0.9f), 0.004f);
        }

        void OnEnable() => Services.Current.TryGet(out _settings);

        void OnDisable() => HideAll();

        void LateUpdate()
        {
            var visible = _field != null && _field.IsReady && (_alwaysVisible || (_settings != null && _settings.Current.aiVisionMode != AiVisionMode.Off));
            if (!visible)
            {
                HideAll();
                return;
            }

            if (_field.Version != _drawnVersion)
            {
                _drawnVersion = _field.Version;
                DrawObstacles();
            }

            var path = _field.LastPath;
            _path.positionCount = path.Count;
            for (var i = 0; i < path.Count; i++) _path.SetPosition(i, path[i] + Up() * Lift);
            _path.enabled = path.Count >= 2;
        }

        void DrawObstacles()
        {
            _field.GetFootprints(_footprints);
            VisibleOutlines = Mathf.Min(_footprints.Count, MaxOutlines);
            for (var i = 0; i < MaxOutlines; i++)
            {
                var line = _outlines[i];
                if (i >= VisibleOutlines)
                {
                    line.enabled = false;
                    continue;
                }

                var f = _footprints[i];
                var cos = Mathf.Cos(f.Angle);
                var sin = Mathf.Sin(f.Angle);
                var u = new Vector2(cos, sin) * f.HalfSize.x;
                var v = new Vector2(-sin, cos) * f.HalfSize.y;
                line.positionCount = 5;
                line.SetPosition(0, Corner(f.Center + u + v));
                line.SetPosition(1, Corner(f.Center - u + v));
                line.SetPosition(2, Corner(f.Center - u - v));
                line.SetPosition(3, Corner(f.Center + u - v));
                line.SetPosition(4, Corner(f.Center + u + v));
                line.enabled = true;
            }
        }

        Vector3 Corner(Vector2 local) => _field.ToWorld(local) + Up() * Lift;

        Vector3 Up() => _field.SurfaceNormal;

        void HideAll()
        {
            if (_path != null) _path.enabled = false;
            for (var i = 0; i < MaxOutlines; i++)
                if (_outlines[i] != null) _outlines[i].enabled = false;
            _drawnVersion = -1;
            VisibleOutlines = 0;
        }

        LineRenderer CreateLine(string name, Color color, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.widthMultiplier = width;
            line.startColor = color;
            line.endColor = color;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            if (_material != null) line.sharedMaterial = _material;
            line.enabled = false;
            return line;
        }
    }
}
