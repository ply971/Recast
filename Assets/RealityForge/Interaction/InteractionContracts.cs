using System;
using UnityEngine;

namespace RealityForge.Interaction
{
    public enum GestureKind
    {
        /// <summary>A short tap, or a hand select.</summary>
        Select,
        DragStart,
        Drag,
        DragEnd,

        /// <summary>Two fingers moved apart or together. Scale is the ratio since the previous Pinch event.</summary>
        Pinch,

        /// <summary>Two fingers turned. RotationDegrees is the change since the previous Rotate event, counter-clockwise positive.</summary>
        Rotate,

        /// <summary>A hand pinch was held long enough to count.</summary>
        Grab,
        Release,

        /// <summary>Where a tracked hand points, every frame while it is tracked.</summary>
        Point,

        /// <summary>A gesture in progress ended without completing, for example hand tracking was lost mid-grab. Not a release.</summary>
        Cancel,
    }

    public enum InputSource
    {
        Touch,
        Mouse,
        Hand,
        Simulated,
    }

    /// <summary>One gesture, the same whatever produced it. Positions are screen pixels, origin bottom left.</summary>
    public struct InteractionEvent
    {
        public GestureKind Kind;
        public InputSource Source;
        public Vector2 Position;
        public Vector2 Delta;
        public float Scale;
        public float RotationDegrees;
        public double Time;

        public override string ToString() => Kind + " " + Source + " " + Position;
    }

    /// <summary>
    /// Game-facing input (ARCHITECTURE.md section 11). Games listen to gestures and never ask where they came from.
    /// Touch always works. Hand gestures are added on top when enabled and reliable.
    /// </summary>
    public interface IInteractionInput
    {
        event Action<InteractionEvent> Gesture;

        InputSource LastSource { get; }

        /// <summary>True while a hand is tracked with enough confidence to produce gestures.</summary>
        bool HandActive { get; }
    }

    public struct HandPose
    {
        public bool Tracked;

        /// <summary>0 to 1.</summary>
        public float Confidence;

        /// <summary>Where the index finger points, in screen pixels.</summary>
        public Vector2 ScreenPoint;

        /// <summary>0 is an open hand, 1 is thumb and index touching.</summary>
        public float PinchStrength;

        public double Timestamp;
    }

    /// <summary>A source of hand poses. Implementations live behind this interface; no hand SDK is referenced elsewhere.</summary>
    public interface IHandPoseProvider
    {
        bool IsSupported { get; }

        /// <summary>Latest pose. False when there is none this frame.</summary>
        bool TryGetPose(out HandPose pose);
    }

    /// <summary>One pressed pointer this frame.</summary>
    public struct PointerSample
    {
        public int Id;
        public Vector2 Position;

        /// <summary>True when the press began over UI. Such gestures belong to the UI, not the game.</summary>
        public bool StartedOverUi;
    }

    /// <summary>Where pointer samples come from: the Input System on a device, or a script in tests.</summary>
    public interface IPointerSource
    {
        InputSource Source { get; }

        /// <summary>Fills the buffer with the pressed pointers, at most its length. Returns how many.</summary>
        int Read(PointerSample[] buffer);
    }

    /// <summary>A scriptable hand for tests and for the editor. There is no real hand provider yet (Docs/PROJECT_DECISIONS.md).</summary>
    public sealed class MockHandPoseProvider : IHandPoseProvider
    {
        public bool IsSupported { get; set; } = true;
        public HandPose Pose;
        public bool HasPose = true;

        public bool TryGetPose(out HandPose pose)
        {
            pose = Pose;
            return HasPose && IsSupported;
        }
    }

    /// <summary>A scriptable pointer source for tests: set the pressed pointers, then let a frame pass.</summary>
    public sealed class SimulatedPointerSource : IPointerSource
    {
        readonly PointerSample[] _pressed = new PointerSample[4];
        int _count;

        public InputSource Source => InputSource.Simulated;

        public void Release() => _count = 0;

        public void Press(int id, Vector2 position, bool overUi = false)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_pressed[i].Id != id) continue;
                _pressed[i].Position = position;
                return;
            }

            if (_count >= _pressed.Length) return;
            _pressed[_count++] = new PointerSample { Id = id, Position = position, StartedOverUi = overUi };
        }

        public void Lift(int id)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_pressed[i].Id != id) continue;
                _pressed[i] = _pressed[--_count];
                return;
            }
        }

        public int Read(PointerSample[] buffer)
        {
            var n = Mathf.Min(_count, buffer.Length);
            for (var i = 0; i < n; i++) buffer[i] = _pressed[i];
            return n;
        }
    }
}
