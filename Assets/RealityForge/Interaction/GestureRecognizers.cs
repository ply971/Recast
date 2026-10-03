using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Interaction
{
    [Serializable]
    public sealed class GestureSettings
    {
        public float TapMaxSeconds = 0.35f;

        /// <summary>A finger that moves further than this, in pixels at 160 dpi, starts a drag instead of a tap.</summary>
        public float DragStartPixels = 18f;

        /// <summary>Pinch events are sent only when the finger distance changed by more than this share.</summary>
        public float PinchDeadband = 0.015f;

        public float RotateDeadbandDegrees = 1.5f;

        /// <summary>A hand becomes active above this confidence and inactive below ExitConfidence. The gap stops flicker.</summary>
        [Range(0f, 1f)] public float EnterConfidence = 0.7f;

        [Range(0f, 1f)] public float ExitConfidence = 0.5f;
        [Range(0f, 1f)] public float PinchOn = 0.8f;
        [Range(0f, 1f)] public float PinchOff = 0.5f;

        /// <summary>A pinch must be held, and a release must last, this long before it counts.</summary>
        public float DebounceSeconds = 0.08f;
    }

    /// <summary>
    /// Turns pointer samples into tap, drag, pinch and rotate. One finger taps or drags. Two fingers pinch and rotate;
    /// after a two-finger gesture nothing more happens until every finger is up, so lifting one finger never starts a
    /// stray drag. A gesture that starts over UI is ignored completely. Pure C#.
    /// </summary>
    public sealed class TouchGestureRecognizer
    {
        enum Mode
        {
            None,
            Single,
            Two,
            Ignored,
        }

        readonly GestureSettings _s;
        Mode _mode;
        int _singleId;
        Vector2 _down;
        Vector2 _last;
        double _downTime;
        bool _dragging;
        float _lastDistance;
        float _lastAngle;

        public TouchGestureRecognizer(GestureSettings settings)
        {
            _s = settings ?? new GestureSettings();
        }

        /// <summary>Screen density relative to 160 dpi. Scales the drag threshold so it feels the same on every phone.</summary>
        public float PixelScale { get; set; } = 1f;

        public bool IsDragging => _dragging;

        public void Reset()
        {
            _mode = Mode.None;
            _dragging = false;
        }

        public void Feed(PointerSample[] pointers, int count, double time, InputSource source, List<InteractionEvent> output)
        {
            if (count <= 0)
            {
                if (_mode == Mode.Single)
                {
                    if (_dragging) Emit(output, GestureKind.DragEnd, source, _last, Vector2.zero, time);
                    else if (time - _downTime <= _s.TapMaxSeconds) Emit(output, GestureKind.Select, source, _down, Vector2.zero, time);
                }

                Reset();
                return;
            }

            if (count == 1)
            {
                var p = pointers[0];
                switch (_mode)
                {
                    case Mode.None:
                        if (p.StartedOverUi)
                        {
                            _mode = Mode.Ignored;
                            return;
                        }

                        _mode = Mode.Single;
                        _singleId = p.Id;
                        _down = _last = p.Position;
                        _downTime = time;
                        _dragging = false;
                        return;

                    case Mode.Single:
                        if (p.Id != _singleId)
                        {
                            if (_dragging) Emit(output, GestureKind.DragEnd, source, _last, Vector2.zero, time);
                            _mode = Mode.Ignored;
                            _dragging = false;
                            return;
                        }

                        if (!_dragging && (p.Position - _down).magnitude > _s.DragStartPixels * PixelScale)
                        {
                            _dragging = true;
                            Emit(output, GestureKind.DragStart, source, _down, Vector2.zero, time);
                        }

                        if (_dragging && p.Position != _last) Emit(output, GestureKind.Drag, source, p.Position, p.Position - _last, time);
                        _last = p.Position;
                        return;

                    case Mode.Two:
                        _mode = Mode.Ignored;
                        return;

                    default:
                        return;
                }
            }

            var a = pointers[0];
            var b = pointers[1];
            if (_mode == Mode.Ignored) return;
            if (a.StartedOverUi || b.StartedOverUi)
            {
                if (_dragging) Emit(output, GestureKind.DragEnd, source, _last, Vector2.zero, time);
                _dragging = false;
                _mode = Mode.Ignored;
                return;
            }

            var distance = Mathf.Max(1f, Vector2.Distance(a.Position, b.Position));
            var angle = Mathf.Atan2(b.Position.y - a.Position.y, b.Position.x - a.Position.x) * Mathf.Rad2Deg;
            var center = (a.Position + b.Position) * 0.5f;

            if (_mode != Mode.Two)
            {
                if (_dragging) Emit(output, GestureKind.DragEnd, source, _last, Vector2.zero, time);
                _dragging = false;
                _mode = Mode.Two;
                _lastDistance = distance;
                _lastAngle = angle;
                return;
            }

            var ratio = distance / _lastDistance;
            if (Mathf.Abs(ratio - 1f) > _s.PinchDeadband)
            {
                var e = Make(GestureKind.Pinch, source, center, Vector2.zero, time);
                e.Scale = ratio;
                output.Add(e);
                _lastDistance = distance;
            }

            var turn = Mathf.DeltaAngle(_lastAngle, angle);
            if (Mathf.Abs(turn) > _s.RotateDeadbandDegrees)
            {
                var e = Make(GestureKind.Rotate, source, center, Vector2.zero, time);
                e.RotationDegrees = turn;
                output.Add(e);
                _lastAngle = angle;
            }
        }

        static void Emit(List<InteractionEvent> output, GestureKind kind, InputSource source, Vector2 position, Vector2 delta, double time) =>
            output.Add(Make(kind, source, position, delta, time));

        internal static InteractionEvent Make(GestureKind kind, InputSource source, Vector2 position, Vector2 delta, double time) => new InteractionEvent
        {
            Kind = kind,
            Source = source,
            Position = position,
            Delta = delta,
            Scale = 1f,
            Time = time,
        };
    }

    public enum HandState
    {
        Off,
        Unavailable,
        Searching,
        Tracking,
        Grabbing,
    }

    /// <summary>
    /// Turns hand poses into Point, Grab and Release with confidence hysteresis and debounce. Losing the hand while
    /// grabbing sends Cancel, never Release, so a tracking dropout cannot throw or drop anything by accident. Pure C#.
    /// </summary>
    public sealed class HandGestureFilter
    {
        readonly GestureSettings _s;
        double _pinchSince = -1;
        double _releaseSince = -1;

        public HandGestureFilter(GestureSettings settings)
        {
            _s = settings ?? new GestureSettings();
        }

        public bool Active { get; private set; }
        public bool Grabbing { get; private set; }
        public float Confidence { get; private set; }

        public HandState State(bool enabled, bool supported)
        {
            if (!enabled) return HandState.Off;
            if (!supported) return HandState.Unavailable;
            if (!Active) return HandState.Searching;
            return Grabbing ? HandState.Grabbing : HandState.Tracking;
        }

        /// <summary>Stops hand gestures, for example when the setting is turned off. Cancels a grab in progress.</summary>
        public void Reset(double time, List<InteractionEvent> output)
        {
            if (Grabbing) output.Add(TouchGestureRecognizer.Make(GestureKind.Cancel, InputSource.Hand, Vector2.zero, Vector2.zero, time));
            Active = false;
            Grabbing = false;
            Confidence = 0f;
            _pinchSince = -1;
            _releaseSince = -1;
        }

        public void Feed(bool hasPose, in HandPose pose, double time, List<InteractionEvent> output)
        {
            Confidence = hasPose && pose.Tracked ? pose.Confidence : 0f;
            var threshold = Active ? _s.ExitConfidence : _s.EnterConfidence;
            if (!hasPose || !pose.Tracked || pose.Confidence < threshold)
            {
                if (Active) Reset(time, output);
                return;
            }

            Active = true;
            output.Add(TouchGestureRecognizer.Make(GestureKind.Point, InputSource.Hand, pose.ScreenPoint, Vector2.zero, time));

            if (!Grabbing)
            {
                if (pose.PinchStrength >= _s.PinchOn)
                {
                    if (_pinchSince < 0) _pinchSince = time;
                    if (time - _pinchSince >= _s.DebounceSeconds)
                    {
                        Grabbing = true;
                        _pinchSince = -1;
                        _releaseSince = -1;
                        output.Add(TouchGestureRecognizer.Make(GestureKind.Grab, InputSource.Hand, pose.ScreenPoint, Vector2.zero, time));
                    }
                }
                else
                {
                    _pinchSince = -1;
                }

                return;
            }

            if (pose.PinchStrength <= _s.PinchOff)
            {
                if (_releaseSince < 0) _releaseSince = time;
                if (time - _releaseSince >= _s.DebounceSeconds)
                {
                    Grabbing = false;
                    _releaseSince = -1;
                    output.Add(TouchGestureRecognizer.Make(GestureKind.Release, InputSource.Hand, pose.ScreenPoint, Vector2.zero, time));
                }
            }
            else
            {
                _releaseSince = -1;
            }
        }
    }
}
