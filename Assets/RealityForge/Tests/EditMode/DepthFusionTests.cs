using System;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    public class DepthFusionTests
    {
        const float Fov = 60f;
        const float Aspect = 4f / 3f;

        PoseHistory _poses;
        PinholeProjector _projector;

        [SetUp]
        public void SetUp()
        {
            _poses = new PoseHistory(16);
            _poses.Record(0.0, Vector3.zero, Quaternion.identity);
            _projector = new PinholeProjector(_poses, Fov, Aspect);
        }

        static TrackedObject2D Track(float cx, float cy, float w, float h, float confidence = 0.8f) => new TrackedObject2D
        {
            TrackId = 7,
            ClassId = 2,
            Label = "book",
            State = TrackState.Tracked,
            Box = new Rect(cx - w * 0.5f, cy - h * 0.5f, w, h),
            Confidence = confidence,
        };

        static float ViewHeightAt(float z) => 2f * Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad) * z;

        [Test]
        public void FlatDepthGivesPositionAndSizeFromTheGeometry()
        {
            var fusion = new DepthFusion(_projector, new FunctionDepth(_ => 1f));
            Assert.That(fusion.TryFuse(Track(0.5f, 0.5f, 0.2f, 0.3f), 0.0, null, out var o), Is.True);

            var expectedWidth = 0.2f * ViewHeightAt(1f) * Aspect;
            var expectedHeight = 0.3f * ViewHeightAt(1f);
            Assert.That(o.Extents.x, Is.EqualTo(expectedWidth).Within(0.002f));
            Assert.That(o.Extents.y, Is.EqualTo(expectedHeight).Within(0.002f));

            // The measured surface is at 1 m, and the center lies half the object depth behind it.
            Assert.That(o.Position.x, Is.EqualTo(0f).Within(0.001f));
            Assert.That(o.Position.y, Is.EqualTo(0f).Within(0.001f));
            Assert.That(o.Position.z, Is.EqualTo(1f + o.Extents.z * 0.5f).Within(0.002f));
            Assert.That(o.UsedDepth, Is.True);
            Assert.That(o.TrackId, Is.EqualTo(7));
            Assert.That(o.Label, Is.EqualTo("book"));
        }

        [Test]
        public void ObjectRightOfCenterIsToTheRightAndTopOfImageIsUp()
        {
            var fusion = new DepthFusion(_projector, new FunctionDepth(_ => 2f));

            fusion.TryFuse(Track(0.75f, 0.5f, 0.1f, 0.1f), 0.0, null, out var right);
            Assert.That(right.Position.x, Is.GreaterThan(0.3f));
            Assert.That(right.Position.y, Is.EqualTo(0f).Within(0.01f));

            // Image space is y down, so a small y is the top of the picture.
            fusion.TryFuse(Track(0.5f, 0.25f, 0.1f, 0.1f), 0.0, null, out var top);
            Assert.That(top.Position.y, Is.GreaterThan(0.3f));
            Assert.That(top.Position.x, Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void CameraRotationMovesTheObjectIntoTheRightWorldPlace()
        {
            _poses.Record(1.0, new Vector3(0, 0, 0), Quaternion.Euler(0, 90, 0)); // now looking along +X
            var fusion = new DepthFusion(_projector, new FunctionDepth(_ => 2f));
            fusion.TryFuse(Track(0.5f, 0.5f, 0.1f, 0.1f), 1.0, null, out var o);
            Assert.That(o.Position.x, Is.GreaterThan(2f));
            Assert.That(o.Position.z, Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void CameraPositionOffsetsTheResult()
        {
            _poses.Record(1.0, new Vector3(5, 1, 2), Quaternion.identity);
            var fusion = new DepthFusion(_projector, new FunctionDepth(_ => 1f));
            fusion.TryFuse(Track(0.5f, 0.5f, 0.1f, 0.1f), 1.0, null, out var o);
            Assert.That(o.Position.x, Is.EqualTo(5f).Within(0.01f));
            Assert.That(o.Position.y, Is.EqualTo(1f).Within(0.01f));
            Assert.That(o.Position.z, Is.GreaterThan(3f));
        }

        [Test]
        public void ThePoseAtTheFrameTimestampIsUsedNotTheLatest()
        {
            _poses.Record(1.0, new Vector3(1, 0, 0), Quaternion.identity); // the camera moved after the frame was captured
            var fusion = new DepthFusion(_projector, new FunctionDepth(_ => 1f));

            fusion.TryFuse(Track(0.5f, 0.5f, 0.1f, 0.1f), 0.0, null, out var atCapture);
            Assert.That(atCapture.Position.x, Is.EqualTo(0f).Within(0.001f));

            fusion.TryFuse(Track(0.5f, 0.5f, 0.1f, 0.1f), 0.5, null, out var midway);
            Assert.That(midway.Position.x, Is.EqualTo(0.5f).Within(0.001f), "interpolated between the two recorded poses");
        }

        [Test]
        public void BackgroundSamplesInsideTheBoxDoNotPullTheDepthAway()
        {
            // The near object fills 60 percent of the sampled area. The rest sees the wall behind it.
            var depth = new FunctionDepth(uv => uv.x <= 0.5f ? 1f : 3f);
            var fusion = new DepthFusion(_projector, depth);
            Assert.That(fusion.TryFuse(Track(0.5f, 0.5f, 0.2f, 0.2f), 0.0, null, out var o), Is.True);
            Assert.That(o.Position.z, Is.LessThan(1.3f), "position follows the object at 1 m, not the wall at 3 m");
            Assert.That(o.UsedDepth, Is.True);
        }

        [Test]
        public void InvalidSamplesAreIgnoredAndTooFewFallBackToThePlane()
        {
            var sparse = new FunctionDepth(uv => uv.x > 0.95f ? 1f : 0f); // almost everything is missing
            var fusion = new DepthFusion(_projector, sparse);

            Assert.That(fusion.TryFuse(Track(0.5f, 0.6f, 0.2f, 0.2f), 0.0, null, out _), Is.False, "no depth and no plane: cannot place");

            _poses.Record(1.0, new Vector3(0, 1, 0), Quaternion.Euler(45, 0, 0));
            var floor = new Plane(Vector3.up, Vector3.zero);
            Assert.That(fusion.TryFuse(Track(0.5f, 0.6f, 0.2f, 0.2f), 1.0, floor, out var o), Is.True);
            Assert.That(o.UsedDepth, Is.False);
            Assert.That(o.DepthQuality, Is.EqualTo(DepthQuality.None));
        }

        [Test]
        public void OutOfRangeAndNanDepthIsRejected()
        {
            var noisy = new FunctionDepth(uv => uv.y > 0.5f ? float.NaN : 50f);
            var fusion = new DepthFusion(_projector, noisy);
            Assert.That(fusion.TryFuse(Track(0.5f, 0.5f, 0.2f, 0.2f), 0.0, null, out _), Is.False);
        }

        [Test]
        public void NoDepthProviderUsesTheSupportingPlaneWithReducedConfidence()
        {
            _poses.Record(1.0, new Vector3(0, 1, 0), Quaternion.Euler(45, 0, 0));
            var fusion = new DepthFusion(_projector, null);
            var floor = new Plane(Vector3.up, Vector3.zero);

            Assert.That(fusion.TryFuse(Track(0.5f, 0.5f, 0.1f, 0.15f, 0.8f), 1.0, floor, out var o), Is.True);
            Assert.That(o.UsedDepth, Is.False);
            Assert.That(o.DepthQuality, Is.EqualTo(DepthQuality.None));
            Assert.That(o.Confidence3D, Is.EqualTo(0.8f * 0.35f).Within(0.001f));
            Assert.That(o.Position.y, Is.EqualTo(o.Extents.y * 0.5f).Within(0.002f), "the object rests on the plane");
            Assert.That(o.Position.z, Is.GreaterThan(0.5f));
        }

        /// <summary>A detected surface of limited extent, for example a desk top.</summary>
        sealed class SurfaceAt : ISupportSurfaceRaycaster
        {
            readonly Plane _plane;
            public bool Hit = true;
            public SurfaceAt(float height) => _plane = new Plane(Vector3.up, new Vector3(0f, height, 0f));

            public bool TryRaycastSupport(Ray ray, out float distance, out Vector3 normal)
            {
                normal = Vector3.up;
                return _plane.Raycast(ray, out distance) && Hit;
            }
        }

        [Test]
        public void NoDepthPlacesTheObjectOnTheSurfaceItsBottomRayReachesNotTheLargestPlane()
        {
            // Found in the virtual test room (S3-T08): the floor plane was larger than the desk, so every object on the
            // desk was placed on the floor, about 0.75 m too low and far behind the desk.
            _poses.Record(1.0, new Vector3(0, 1.5f, 0), Quaternion.Euler(45, 0, 0));
            var fusion = new DepthFusion(_projector, null) { Surfaces = new SurfaceAt(0.75f) };
            var floor = new Plane(Vector3.up, Vector3.zero);

            Assert.That(fusion.TryFuse(Track(0.5f, 0.5f, 0.1f, 0.15f), 1.0, floor, out var o), Is.True);
            Assert.That(o.Position.y - o.Extents.y * 0.5f, Is.EqualTo(0.75f).Within(0.002f), "rests on the desk");
            Assert.That(o.UsedDepth, Is.False);
        }

        [Test]
        public void NoDepthFallsBackToTheSupportPlaneWhenNoSurfaceIsHit()
        {
            _poses.Record(1.0, new Vector3(0, 1.5f, 0), Quaternion.Euler(45, 0, 0));
            var fusion = new DepthFusion(_projector, null) { Surfaces = new SurfaceAt(0.75f) { Hit = false } };
            var floor = new Plane(Vector3.up, Vector3.zero);

            Assert.That(fusion.TryFuse(Track(0.5f, 0.5f, 0.1f, 0.15f), 1.0, floor, out var o), Is.True);
            Assert.That(o.Position.y - o.Extents.y * 0.5f, Is.EqualTo(0f).Within(0.002f), "rests on the fallback plane");
        }

        [Test]
        public void UnavailableDepthDeviceFallsBackLikeNoDepth()
        {
            _poses.Record(1.0, new Vector3(0, 1, 0), Quaternion.Euler(45, 0, 0));
            var depth = new FunctionDepth(_ => 1f) { IsAvailable = false };
            var fusion = new DepthFusion(_projector, depth);
            Assert.That(fusion.TryFuse(Track(0.5f, 0.5f, 0.1f, 0.15f), 1.0, new Plane(Vector3.up, Vector3.zero), out var o), Is.True);
            Assert.That(o.UsedDepth, Is.False);
        }

        [Test]
        public void RayThatMissesThePlaneCannotBePlaced()
        {
            var fusion = new DepthFusion(_projector, null);
            var ceiling = new Plane(Vector3.down, new Vector3(0, 5, 0)); // camera at origin looks at +Z, never reaches it
            Assert.That(fusion.TryFuse(Track(0.5f, 0.5f, 0.1f, 0.1f), 0.0, ceiling, out _), Is.False);
        }

        [Test]
        public void ConfidenceDropsWithDepthQuality()
        {
            float Conf(DepthQuality provider, Func<Vector2, float> f)
            {
                var d = new FunctionDepth(f) { Quality = provider };
                var fusion = new DepthFusion(_projector, d);
                fusion.TryFuse(Track(0.5f, 0.5f, 0.2f, 0.2f, 1f), 0.0, null, out var o);
                return o.Confidence3D;
            }

            var good = Conf(DepthQuality.Good, _ => 1f);
            var low = Conf(DepthQuality.Low, _ => 1f);
            Assert.That(good, Is.EqualTo(1f).Within(0.001f));
            Assert.That(low, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(good, Is.GreaterThan(low));

            _poses.Record(1.0, new Vector3(0, 1, 0), Quaternion.Euler(45, 0, 0));
            var fusion2 = new DepthFusion(_projector, null);
            fusion2.TryFuse(Track(0.5f, 0.5f, 0.2f, 0.2f, 1f), 1.0, new Plane(Vector3.up, Vector3.zero), out var none);
            Assert.That(none.Confidence3D, Is.LessThan(low), "plane-only placement is trusted least");
        }

        [Test]
        public void DepthQualityIsReportedSoWeakDepthIsNeverSilentlyTrusted()
        {
            var noisy = new FunctionDepth(uv => 1f + 0.3f * Mathf.Sin(uv.x * 60f) * Mathf.Cos(uv.y * 50f)) { Quality = DepthQuality.Good };
            var fusion = new DepthFusion(_projector, noisy);
            fusion.TryFuse(Track(0.5f, 0.5f, 0.3f, 0.3f), 0.0, null, out var o);
            Assert.That(o.DepthQuality, Is.Not.EqualTo(DepthQuality.Good), "noisy depth must not be labelled Good");
        }

        [Test]
        public void ExtentsAreClamped()
        {
            var settings = new FusionSettings { MaxExtentMeters = 0.5f, MinExtentMeters = 0.05f };
            var big = new DepthFusion(_projector, new FunctionDepth(_ => 5f), settings);
            big.TryFuse(Track(0.5f, 0.5f, 0.9f, 0.9f), 0.0, null, out var o);
            Assert.That(o.Extents.x, Is.LessThanOrEqualTo(0.5f));
            Assert.That(o.Extents.y, Is.LessThanOrEqualTo(0.5f));
            Assert.That(o.Extents.z, Is.LessThanOrEqualTo(0.5f));

            var tiny = new DepthFusion(_projector, new FunctionDepth(_ => 0.3f), settings);
            tiny.TryFuse(Track(0.5f, 0.5f, 0.01f, 0.01f), 0.0, null, out var t);
            Assert.That(t.Extents.x, Is.GreaterThanOrEqualTo(0.05f));
        }

        [Test]
        public void OrientationAlignsWithTheSupportingPlane()
        {
            _poses.Record(1.0, new Vector3(0, 1, 0), Quaternion.Euler(45, 30, 0));
            var fusion = new DepthFusion(_projector, null);
            fusion.TryFuse(Track(0.5f, 0.5f, 0.1f, 0.1f), 1.0, new Plane(Vector3.up, Vector3.zero), out var o);
            Assert.That(Vector3.Dot(o.Orientation * Vector3.up, Vector3.up), Is.EqualTo(1f).Within(0.001f));
        }

        [Test]
        public void MissingPoseOrTrackCannotBeFused()
        {
            var empty = new PinholeProjector(new PoseHistory(4), Fov, Aspect);
            var fusion = new DepthFusion(empty, new FunctionDepth(_ => 1f));
            Assert.That(fusion.TryFuse(Track(0.5f, 0.5f, 0.1f, 0.1f), 0.0, null, out _), Is.False);
            Assert.That(new DepthFusion(_projector, new FunctionDepth(_ => 1f)).TryFuse(null, 0.0, null, out _), Is.False);
        }

        [Test]
        public void FusionAllocatesNothingAfterWarmUp()
        {
            var fusion = new DepthFusion(_projector, new FunctionDepth(_ => 1.5f));
            var track = Track(0.5f, 0.5f, 0.2f, 0.2f);
            for (var i = 0; i < 100; i++) fusion.TryFuse(track, 0.0, null, out _);

            AllocationAssert.None(() =>
            {
                for (var i = 0; i < 10000; i++) fusion.TryFuse(track, 0.0, null, out _);
            });
        }

        [Test]
        public void ConstructorRequiresAProjector()
        {
            Assert.Throws<ArgumentNullException>(() => new DepthFusion(null, null));
        }
    }

    public class PoseHistoryAndJitterTests
    {
        [Test]
        public void InterpolatesBetweenPosesAndClampsOutsideTheRange()
        {
            var h = new PoseHistory(8);
            h.Record(1.0, new Vector3(0, 0, 0), Quaternion.identity);
            h.Record(2.0, new Vector3(2, 0, 0), Quaternion.Euler(0, 90, 0));

            h.TryGet(1.5, out var p, out var r);
            Assert.That(p.x, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(Quaternion.Angle(r, Quaternion.Euler(0, 45, 0)), Is.LessThan(0.1f));

            h.TryGet(0.0, out var before, out _);
            h.TryGet(9.0, out var after, out _);
            Assert.That(before.x, Is.EqualTo(0f));
            Assert.That(after.x, Is.EqualTo(2f));
        }

        [Test]
        public void EmptyHistoryHasNoPose()
        {
            Assert.That(new PoseHistory(4).TryGet(1.0, out _, out _), Is.False);
        }

        [Test]
        public void OldestPosesAreOverwrittenWhenFull()
        {
            var h = new PoseHistory(3);
            for (var i = 0; i < 6; i++) h.Record(i, new Vector3(i, 0, 0), Quaternion.identity);
            Assert.That(h.Count, Is.EqualTo(3));
            h.TryGet(0.0, out var oldest, out _);
            Assert.That(oldest.x, Is.EqualTo(3f), "times before the window clamp to the oldest kept pose");
            h.TryGet(4.5, out var mid, out _);
            Assert.That(mid.x, Is.EqualTo(4.5f).Within(1e-4f));
        }

        [Test]
        public void StillObjectHasNoJitter()
        {
            var j = new JitterMeter(20);
            for (var i = 0; i < 20; i++) j.Push(new Vector3(1, 2, 3));
            Assert.That(j.Jitter, Is.EqualTo(0f).Within(1e-6f));
        }

        [Test]
        public void JitterIsTheRmsDeviationFromTheMean()
        {
            var j = new JitterMeter(20);
            for (var i = 0; i < 20; i++) j.Push(new Vector3(i % 2 == 0 ? 0.01f : -0.01f, 0, 0));
            Assert.That(j.Jitter, Is.EqualTo(0.01f).Within(1e-4f));
        }

        [Test]
        public void JitterWindowRollsAndCanBeCleared()
        {
            var j = new JitterMeter(4);
            j.Push(new Vector3(100, 0, 0));
            for (var i = 0; i < 4; i++) j.Push(Vector3.zero);
            Assert.That(j.Jitter, Is.EqualTo(0f).Within(1e-6f), "the old outlier fell out of the window");
            j.Clear();
            Assert.That(j.Count, Is.EqualTo(0));
            Assert.That(j.Jitter, Is.EqualTo(0f));
        }
    }
}
