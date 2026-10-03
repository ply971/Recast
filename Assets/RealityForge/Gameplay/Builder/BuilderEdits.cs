using System.Collections.Generic;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.Gameplay.Builder
{
    public enum NudgeDirection
    {
        Left,
        Right,
        Away,
        Toward,
    }

    /// <summary>The Builder's edit rules as plain math, so EditMode tests can check them without a scene.</summary>
    public static class BuilderEdits
    {
        /// <summary>One press of a scale button multiplies or divides by this.</summary>
        public const float ScaleStep = 1.15f;

        /// <summary>One press of a rotate button turns by this many degrees.</summary>
        public const float RotateStep = 15f;

        /// <summary>One press of a nudge button moves by this many meters.</summary>
        public const float NudgeStep = 0.01f;

        /// <summary>Gap between a duplicate and its original, in meters.</summary>
        public const float DuplicateGap = 0.02f;

        /// <summary>How far a prop may stand from a real object's footprint and still be bound to it, in meters.</summary>
        public const float BindReach = 0.12f;

        /// <summary>Applies a pinch ratio to a scale and keeps it within the prop's limits. Bad ratios change nothing.</summary>
        public static float ApplyPinch(float scale, float ratio, float min, float max)
        {
            if (float.IsNaN(ratio) || float.IsInfinity(ratio) || ratio <= 0f) return Mathf.Clamp(scale, min, max);
            return Mathf.Clamp(scale * ratio, min, max);
        }

        /// <summary>One press of the bigger (+1) or smaller (-1) button.</summary>
        public static float StepScale(float scale, int direction, float min, float max)
        {
            var factor = direction > 0 ? ScaleStep : direction < 0 ? 1f / ScaleStep : 1f;
            return Mathf.Clamp(scale * factor, min, max);
        }

        /// <summary>Keeps a heading in [0, 360).</summary>
        public static float WrapYaw(float yaw)
        {
            yaw %= 360f;
            return yaw < 0f ? yaw + 360f : yaw;
        }

        /// <summary>
        /// A two-finger twist on screen turns the prop the same way as seen from above. Screen twists are
        /// counter-clockwise positive; Unity headings are clockwise positive seen from above.
        /// </summary>
        public static float ApplyTwist(float yaw, float screenDegrees) => WrapYaw(yaw - screenDegrees);

        /// <summary>A horizontal unit direction relative to where the camera looks, for the nudge buttons.</summary>
        public static Vector3 NudgeVector(Vector3 cameraForward, Vector3 cameraRight, NudgeDirection direction)
        {
            var right = Flat(cameraRight);
            if (right == Vector3.zero) right = Vector3.right;

            // Forward along the desk follows from right, so it works even when the camera looks straight down.
            var away = Vector3.Cross(right, Vector3.up);
            if (Vector3.Dot(away, Flat(cameraForward)) < 0f) away = -away;
            switch (direction)
            {
                case NudgeDirection.Left: return -right;
                case NudgeDirection.Right: return right;
                case NudgeDirection.Away: return away;
                default: return -away;
            }
        }

        /// <summary>Where a duplicate goes: beside the original, to the camera's right, not overlapping it.</summary>
        public static Vector3 DuplicateOffset(Vector3 cameraRight, Vector3 size, float scale)
        {
            var right = Flat(cameraRight);
            if (right == Vector3.zero) right = Vector3.right;
            var width = Mathf.Max(size.x, size.z) * scale;
            return right * (width + DuplicateGap);
        }

        /// <summary>
        /// The real object a prop at this place would ride on: the tracked object whose footprint is nearest the prop,
        /// within <paramref name="reach"/>. Objects that are not tracked right now are skipped, because binding needs a
        /// reliable pose. Returns the entity's stable ID, or -1.
        /// </summary>
        public static int PickBindTarget(IReadOnlyList<RealWorldObjectEntity> objects, Vector3 propPosition, float reach = BindReach)
        {
            var best = -1;
            var bestDistance = float.MaxValue;
            if (objects == null) return best;
            for (var i = 0; i < objects.Count; i++)
            {
                var e = objects[i];
                if (e == null || (e.State != ObjectState.TrackedStatic && e.State != ObjectState.TrackedMoving)) continue;

                // A prop on a shelf far above or below the object is not on it.
                var half = e.Extents * 0.5f;
                if (Mathf.Abs(propPosition.y - e.Position.y) > half.y + 0.5f) continue;

                var d = FootprintDistance(e.Position, e.Rotation, half, propPosition);
                if (d > reach || d >= bestDistance) continue;
                best = e.StableId;
                bestDistance = d;
            }

            return best;
        }

        /// <summary>Horizontal distance from a point to an object's footprint rectangle; 0 when the point is over it.</summary>
        public static float FootprintDistance(Vector3 center, Quaternion rotation, Vector3 halfExtents, Vector3 point)
        {
            var local = Quaternion.Inverse(rotation) * (point - center);
            var dx = Mathf.Max(Mathf.Abs(local.x) - halfExtents.x, 0f);
            var dz = Mathf.Max(Mathf.Abs(local.z) - halfExtents.z, 0f);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>Index of the screen point nearest the tap within the radius, or -1. Points behind the camera are skipped.</summary>
        public static int NearestOnScreen(IReadOnlyList<Vector3> screenPoints, Vector2 tap, float radiusPixels)
        {
            var best = -1;
            var bestSq = radiusPixels * radiusPixels;
            for (var i = 0; i < screenPoints.Count; i++)
            {
                var p = screenPoints[i];
                if (p.z <= 0f) continue;
                var sq = ((Vector2)p - tap).sqrMagnitude;
                if (sq > bestSq) continue;
                best = i;
                bestSq = sq;
            }

            return best;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude < 1e-6f ? Vector3.zero : v.normalized;
        }
    }
}
