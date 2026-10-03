using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RealityForge.Shell
{
    /// <summary>
    /// Places a simple marker cube where the player taps a detected surface. Touch first, mouse in the editor.
    /// Undo removes the last marker and Clear removes all of them.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class TapPlaceController : MonoBehaviour
    {
        [SerializeField] GameObject _markerPrefab;
        [SerializeField] Button _undo;
        [SerializeField] Button _clear;
        [SerializeField, Min(1)] int _maxMarkers = 10;

        readonly List<GameObject> _markers = new List<GameObject>();
        readonly TapDetector _tap = new TapDetector();
        PlacementModel _model;
        IPlaneProvider _planes;
        AppFlow _flow;
        bool _wasPressed;
        bool _startedOverUi;

        public int Count => _model?.Count ?? 0;

        /// <summary>Where the placed marker with this index stands. False when there is no such marker.</summary>
        public bool TryGetMarker(int index, out Vector3 position)
        {
            position = default;
            if (index < 0 || index >= _markers.Count || _markers[index] == null) return false;
            position = _markers[index].transform.position;
            return true;
        }

        void OnEnable()
        {
            _model = new PlacementModel(_maxMarkers);
            Services.Current.TryGet(out _flow);
            Services.Current.TryGet(out _planes);
            if (_undo != null) _undo.onClick.AddListener(Undo);
            if (_clear != null) _clear.onClick.AddListener(Clear);
        }

        void OnDisable()
        {
            if (_undo != null) _undo.onClick.RemoveListener(Undo);
            if (_clear != null) _clear.onClick.RemoveListener(Clear);
            Clear();
        }

        void Update()
        {
            if (_flow != null && _flow.State != AppState.ModePlaying) return;
            if (_planes == null) return;

            var pressed = ReadPointer(out var position, out var pointerId);
            if (pressed && !_wasPressed) _startedOverUi = IsOverUi(pointerId);
            _wasPressed = pressed;

            if (_tap.Feed(pressed, position, Time.unscaledTime, out var tapPosition) && !_startedOverUi)
                Place(tapPosition);
        }

        void Place(Vector2 screenPoint)
        {
            if (!_planes.TryRaycast(screenPoint, out var hit)) return;
            if (!_model.Add(hit.Pose)) return;

            var marker = _markerPrefab != null
                ? Instantiate(_markerPrefab, hit.Pose.position, hit.Pose.rotation, transform)
                : GameObject.CreatePrimitive(PrimitiveType.Cube);
            if (_markerPrefab == null)
            {
                marker.transform.SetPositionAndRotation(hit.Pose.position + hit.Pose.Up() * 0.05f, hit.Pose.rotation);
                marker.transform.localScale = Vector3.one * 0.1f;
                marker.transform.SetParent(transform, true);
            }

            _markers.Add(marker);
        }

        public void Undo()
        {
            if (!_model.RemoveLast()) return;
            var last = _markers.Count - 1;
            if (_markers[last] != null) Destroy(_markers[last]);
            _markers.RemoveAt(last);
        }

        public void Clear()
        {
            _model?.Clear();
            foreach (var m in _markers)
                if (m != null) Destroy(m);
            _markers.Clear();
        }

        static bool ReadPointer(out Vector2 position, out int pointerId)
        {
            var touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.isPressed)
            {
                position = touch.primaryTouch.position.ReadValue();
                pointerId = touch.primaryTouch.touchId.ReadValue();
                return true;
            }

            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.isPressed)
            {
                position = mouse.position.ReadValue();
                pointerId = -1;
                return true;
            }

            position = default;
            pointerId = -1;
            return false;
        }

        static bool IsOverUi(int pointerId)
        {
            var es = EventSystem.current;
            return es != null && es.IsPointerOverGameObject(pointerId);
        }
    }

    static class PoseExtensions
    {
        public static Vector3 Up(this Pose pose) => pose.rotation * Vector3.up;
    }
}
