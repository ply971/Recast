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

        /// <summary>True when the supplied affine display matrix had to be transposed.</summary>
        public bool UsedTranspose { get; private set; }

        public DeviceViewProjector(PoseHistory poses)
        {
            _poses = poses ?? throw new ArgumentNullException(nameof(poses));
        }

        /// <summary>
        /// Accepts the camera shader layout: (u, v, 1, 0) multiplied as a row vector by the display matrix.
        /// Only six coefficients describe the 2D affine map; unused rows may make the raw 4x4 singular.
        /// </summary>
        public void SetCameraDisplayMatrix(Matrix4x4 display, Matrix4x4 projection)
        {
            var affine = Matrix4x4.identity;
            affine.m00 = display.m00;
            affine.m01 = display.m10;
            affine.m03 = display.m20;
            affine.m10 = display.m01;
            affine.m11 = display.m11;
            affine.m13 = display.m21;
            SetMatrices(affine, projection);
        }

        /// <summary>Display: viewport to image UV. Projection: the camera's projection matrix, aligned with the picture.</summary>
        public void SetMatrices(Matrix4x4 display, Matrix4x4 projection)
        {
            if (!IsFinite(projection) || Mathf.Abs(projection.determinant) < 1e-12f)
            {
                _valid = false;
                return;
            }

            // An affine display transform maps the viewport into the camera image, often cropping it to match
            // the screen's aspect ratio. Corners need not land on image corners. Native camera shader matrices
            // must first use SetCameraDisplayMatrix to move their 2D translation into this affine convention.
            Matrix4x4 chosen;
            if (MapsViewportIntoImage(display)) chosen = display;
            else if (MapsViewportIntoImage(display.transpose)) chosen = display.transpose;
            else
            {
                _valid = false;
                return;
            }

            UsedTranspose = !MapsViewportIntoImage(display);
            _display = chosen;
            _displayInverse = chosen.inverse;
            _projection = projection;
            _inverseProjection = projection.inverse;
            _valid = true;
        }

        static bool IsFinite(Matrix4x4 m)
        {
            for (var i = 0; i < 16; i++)
                if (float.IsNaN(m[i]) || float.IsInfinity(m[i])) return false;
            return true;
        }

        static bool MapsViewportIntoImage(Matrix4x4 m)
        {
            if (!IsFinite(m) || Mathf.Abs(m.determinant) < 1e-9f) return false;
            // Reject a transposed affine matrix's projective row instead of silently discarding its translation.
            if (Mathf.Abs(m.m30) > 1e-5f || Mathf.Abs(m.m31) > 1e-5f || Mathf.Abs(m.m32) > 1e-5f || Mathf.Abs(m.m33 - 1f) > 1e-5f) return false;
            if (Mathf.Abs(m.m00 * m.m11 - m.m01 * m.m10) < 1e-9f) return false;
            for (var i = 0; i < 4; i++)
            {
                var corner = new Vector3(i & 1, (i >> 1) & 1, 0f);
                var p = m.MultiplyPoint3x4(corner);
                if (p.x < -1e-3f || p.x > 1.001f || p.y < -1e-3f || p.y > 1.001f) return false;
            }

            return true;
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
