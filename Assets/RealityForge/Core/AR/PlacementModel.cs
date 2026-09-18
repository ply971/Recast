using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Core
{
    /// <summary>Poses of markers the player placed. Pure data with a cap, so it is easy to test.</summary>
    public sealed class PlacementModel
    {
        readonly List<Pose> _items = new List<Pose>();

        public int MaxItems { get; }

        public PlacementModel(int maxItems = 10)
        {
            MaxItems = Mathf.Max(1, maxItems);
        }

        public IReadOnlyList<Pose> Items => _items;

        public int Count => _items.Count;

        /// <summary>Adds a pose. Returns false when the cap is reached.</summary>
        public bool Add(Pose pose)
        {
            if (_items.Count >= MaxItems) return false;
            _items.Add(pose);
            return true;
        }

        public bool RemoveLast()
        {
            if (_items.Count == 0) return false;
            _items.RemoveAt(_items.Count - 1);
            return true;
        }

        public void Clear() => _items.Clear();
    }

    /// <summary>
    /// Turns raw press/release samples into a tap: a short press that barely moves.
    /// Drags and long presses are ignored so they never place anything by accident.
    /// </summary>
    public sealed class TapDetector
    {
        readonly float _maxSeconds;
        readonly float _maxMovePixels;
        bool _down;
        float _downTime;
        Vector2 _downPos;
        bool _cancelled;

        public TapDetector(float maxSeconds = 0.35f, float maxMovePixels = 40f)
        {
            _maxSeconds = maxSeconds;
            _maxMovePixels = maxMovePixels;
        }

        /// <summary>Feed one sample per frame. Returns true on the frame the finger lifts and the gesture was a tap.</summary>
        public bool Feed(bool pressed, Vector2 position, float time, out Vector2 tapPosition)
        {
            tapPosition = position;
            if (pressed)
            {
                if (!_down)
                {
                    _down = true;
                    _cancelled = false;
                    _downTime = time;
                    _downPos = position;
                }
                else if ((position - _downPos).sqrMagnitude > _maxMovePixels * _maxMovePixels || time - _downTime > _maxSeconds)
                {
                    _cancelled = true;
                }
                return false;
            }

            if (!_down) return false;
            _down = false;
            var ok = !_cancelled && time - _downTime <= _maxSeconds;
            tapPosition = _downPos;
            return ok;
        }

        /// <summary>Drops the gesture in progress, for example when the finger started on a button.</summary>
        public void Cancel() => _cancelled = true;
    }
}
