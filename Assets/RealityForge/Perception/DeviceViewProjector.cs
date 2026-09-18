using System;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Perception
{
    /// <summary>
    /// View projector driven by the camera display and projection matrices, the way a phone reports them.
    /// The display matrix maps screen viewport coordinates to camera image coordinates, so its inverse turns an
    /// image point into a screen point whatever the screen rotation or mirroring. The camera pose comes from a
    /// PoseHistory so a detection uses the pose at capture time. The AR adapter only supplies the matrices.
    /// </summary>
    public sealed class DeviceViewProjector : IViewProjector
    {
        readonly PoseHistory _poses;
        Matrix4x4 _displayInverse = Matrix4x4.identity;
        Matrix4x4 _inverseProjection = Matrix4x4.identity;
        bool _valid;

        public DeviceViewProjector(PoseHistory poses)
        {
            _poses = poses ?? throw new ArgumentNullException(nameof(poses));
        }

        /// <summary>Display: viewport to image UV. Projection: the camera's projection matrix, aligned with the picture.</summary>
        public void SetMatrices(Matrix4x4 display, Matrix4x4 projection)
        {
            if (Mathf.Abs(display.determinant) < 1e-9f || Mathf.Abs(projection.determinant) < 1e-12f)
            {
                _valid = false;
                return;
            }

            _displayInverse = display.inverse;
            _inverseProjection = projection.inverse;
            _valid = true;
        }

        public bool TryImageUvToViewport(Vector2 imageUv, out Vector2 viewport)
        {
            viewport = default;
            if (!_valid) return false;
            var p = _displayInverse.MultiplyPoint3x4(new Vector3(imageUv.x, imageUv.y, 0f));
            viewport = new Vector2(p.x, p.y);
            return true;
        }

        public bool TryImageUvToRay(Vector2 imageUv, double timestamp, out Ray ray, out float forwardDot)
        {
            ray = default;
            forwardDot = 0f;
            if (!TryImageUvToViewport(imageUv, out var viewport)) return false;
            if (!_poses.TryGet(timestamp, out var position, out var rotation)) return false;

            // A point on the far plane in view space, where the camera looks down -Z.
            var view = _inverseProjection.MultiplyPoint(new Vector3(viewport.x * 2f - 1f, viewport.y * 2f - 1f, 1f));
            var local = new Vector3(view.x, view.y, -view.z);
            var length = local.magnitude;
            if (length < 1e-6f || local.z <= 0f) return false;

            ray = new Ray(position, rotation * (local / length));
            forwardDot = local.z / length;
            return true;
        }
    }
}
