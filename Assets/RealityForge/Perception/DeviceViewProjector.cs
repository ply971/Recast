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
        Matrix4x4 _projection = Matrix4x4.identity;
        Matrix4x4 _display = Matrix4x4.identity;
        bool _valid;

        /// <summary>
        /// Debug switches for mapping problems seen on a device. Flipping mirrors the image point before it is used,
        /// so a picture that appears upside down or reversed can be corrected while looking at it (device test D22).
        /// </summary>
        public bool FlipX { get; set; }

        public bool FlipY { get; set; }

        /// <summary>True when the display matrix was accepted as given, false when its transpose had to be used.</summary>
        public bool UsedTranspose { get; private set; }

        public DeviceViewProjector(PoseHistory poses)
        {
            _poses = poses ?? throw new ArgumentNullException(nameof(poses));
        }

        /// <summary>Display: viewport to image UV. Projection: the camera's projection matrix, aligned with the picture.</summary>
        public void SetMatrices(Matrix4x4 display, Matrix4x4 projection)
        {
            if (Mathf.Abs(projection.determinant) < 1e-12f)
            {
                _valid = false;
                return;
            }

            // A display transform maps the unit square (the screen) onto the unit square (the image). Shaders use it as a
            // row vector times a matrix, and C# code as a matrix times a column vector, so the two conventions are
            // transposes of each other. Take whichever one really maps the screen corners onto the image corners.
            Matrix4x4 chosen;
            if (MapsUnitSquareToItself(display)) chosen = display;
            else if (MapsUnitSquareToItself(display.transpose)) chosen = display.transpose;
            else
            {
                _valid = false;
                return;
            }

            UsedTranspose = !MapsUnitSquareToItself(display);
            _display = chosen;
            _displayInverse = chosen.inverse;
            _projection = projection;
            _inverseProjection = projection.inverse;
            _valid = true;
        }

        static bool MapsUnitSquareToItself(Matrix4x4 m)
        {
            if (Mathf.Abs(m.determinant) < 1e-9f) return false;
            var seen = 0;
            for (var i = 0; i < 4; i++)
            {
                var corner = new Vector3(i & 1, (i >> 1) & 1, 0f);
                var p = m.MultiplyPoint3x4(corner);
                var x = Mathf.Round(p.x);
                var y = Mathf.Round(p.y);
                if (Mathf.Abs(p.x - x) > 1e-3f || Mathf.Abs(p.y - y) > 1e-3f) return false;
                if (x < 0f || x > 1f || y < 0f || y > 1f) return false;
                seen |= 1 << ((int)x + 2 * (int)y);
            }

            return seen == 0b1111;
        }

        Vector2 Flipped(Vector2 uv) => new Vector2(FlipX ? 1f - uv.x : uv.x, FlipY ? 1f - uv.y : uv.y);

        public bool TryImageUvToViewport(Vector2 imageUv, out Vector2 viewport)
        {
            viewport = default;
            if (!_valid) return false;
            imageUv = Flipped(imageUv);
            var p = _displayInverse.MultiplyPoint3x4(new Vector3(imageUv.x, imageUv.y, 0f));
            viewport = new Vector2(p.x, p.y);
            return true;
        }

        public bool TryWorldToImageUv(Vector3 world, double timestamp, out Vector2 imageUv)
        {
            imageUv = default;
            if (!_valid || !_poses.TryGet(timestamp, out var position, out var rotation)) return false;

            var local = Quaternion.Inverse(rotation) * (world - position);
            if (local.z <= 1e-4f) return false;

            // View space looks down -Z, as in TryImageUvToRay.
            var clip = _projection * new Vector4(local.x, local.y, -local.z, 1f);
            if (Mathf.Abs(clip.w) < 1e-9f) return false;
            var viewport = new Vector2((clip.x / clip.w + 1f) * 0.5f, (clip.y / clip.w + 1f) * 0.5f);
            var p = _display.MultiplyPoint3x4(new Vector3(viewport.x, viewport.y, 0f));
            imageUv = Flipped(new Vector2(p.x, p.y));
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
