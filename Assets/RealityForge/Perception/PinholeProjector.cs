using System;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Perception
{
    /// <summary>
    /// Ideal pinhole camera. Image UV maps straight onto the viewport with no rotation or mirroring.
    /// Used in tests and in the editor demo, and as the reference the device projector is compared with.
    /// The camera pose comes from a PoseHistory, so a ray uses the pose at the frame timestamp.
    /// </summary>
    public sealed class PinholeProjector : IViewProjector
    {
        readonly PoseHistory _poses;
        readonly float _tanHalfV;
        readonly float _tanHalfH;

        public PinholeProjector(PoseHistory poses, float verticalFovDegrees = 60f, float aspect = 4f / 3f)
        {
            _poses = poses ?? throw new ArgumentNullException(nameof(poses));
            _tanHalfV = Mathf.Tan(verticalFovDegrees * 0.5f * Mathf.Deg2Rad);
            _tanHalfH = _tanHalfV * aspect;
        }

        public bool TryImageUvToRay(Vector2 imageUv, double timestamp, out Ray ray, out float forwardDot)
        {
            ray = default;
            forwardDot = 0f;
            if (!_poses.TryGet(timestamp, out var position, out var rotation)) return false;

            var x = (imageUv.x * 2f - 1f) * _tanHalfH;
            var y = (imageUv.y * 2f - 1f) * _tanHalfV;
            var local = new Vector3(x, y, 1f);
            var length = local.magnitude;
            var direction = rotation * (local / length);
            ray = new Ray(position, direction);
            forwardDot = 1f / length;
            return true;
        }

        public bool TryImageUvToViewport(Vector2 imageUv, out Vector2 viewport)
        {
            viewport = imageUv;
            return true;
        }

        public bool TryWorldToImageUv(Vector3 world, double timestamp, out Vector2 imageUv)
        {
            imageUv = default;
            if (!_poses.TryGet(timestamp, out var position, out var rotation)) return false;
            var local = Quaternion.Inverse(rotation) * (world - position);
            if (local.z <= 1e-4f) return false;
            imageUv = new Vector2((local.x / local.z / _tanHalfH + 1f) * 0.5f, (local.y / local.z / _tanHalfV + 1f) * 0.5f);
            return true;
        }
    }

    /// <summary>Depth image defined by a function of image UV. For tests and the editor demo.</summary>
    public sealed class FunctionDepth : IDepthProvider
    {
        readonly Func<Vector2, float> _depth;

        public bool IsAvailable { get; set; } = true;
        public DepthQuality Quality { get; set; } = DepthQuality.Good;

        public FunctionDepth(Func<Vector2, float> depth)
        {
            _depth = depth ?? throw new ArgumentNullException(nameof(depth));
        }

        public bool TrySampleMeters(Vector2 imageUv, out float meters)
        {
            meters = 0f;
            if (imageUv.x < 0f || imageUv.x > 1f || imageUv.y < 0f || imageUv.y > 1f) return false;
            meters = _depth(imageUv);
            return meters > 0f && !float.IsNaN(meters);
        }
    }
}
