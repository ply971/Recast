using System;
using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    public class DeviceViewProjectorTests
    {
        const float Fov = 60f;
        const float Aspect = 4f / 3f;

        PoseHistory _poses;
        DeviceViewProjector _device;
        PinholeProjector _pinhole;

        [SetUp]
        public void SetUp()
        {
            _poses = new PoseHistory(8);
            _poses.Record(0.0, new Vector3(1, 2, 3), Quaternion.Euler(10, 20, 0));
            _device = new DeviceViewProjector(_poses);
            _pinhole = new PinholeProjector(_poses, Fov, Aspect);
        }

        static Matrix4x4 Projection() => Matrix4x4.Perspective(Fov, Aspect, 0.1f, 100f);

        /// <summary>Viewport to image UV. A rotated screen maps (u, v) to (1 - u, 1 - v).</summary>
        static Matrix4x4 Rotated180() => Matrix4x4.TRS(new Vector3(1, 1, 0), Quaternion.identity, new Vector3(-1, -1, 1));

        static Matrix4x4 MirroredY() => Matrix4x4.TRS(new Vector3(0, 1, 0), Quaternion.identity, new Vector3(1, -1, 1));

        [Test]
        public void IdentityDisplayGivesTheSameRaysAsAnIdealPinholeCamera()
        {
            _device.SetMatrices(Matrix4x4.identity, Projection());
            for (var u = 0.05f; u < 1f; u += 0.3f)
            {
                for (var v = 0.05f; v < 1f; v += 0.3f)
                {
                    var uv = new Vector2(u, v);
                    Assert.That(_device.TryImageUvToRay(uv, 0.0, out var a, out var da), Is.True);
                    Assert.That(_pinhole.TryImageUvToRay(uv, 0.0, out var b, out var db), Is.True);
                    Assert.That(Vector3.Distance(a.origin, b.origin), Is.LessThan(1e-4f));
                    Assert.That(Vector3.Angle(a.direction, b.direction), Is.LessThan(0.01f), $"uv {uv}");
                    Assert.That(da, Is.EqualTo(db).Within(1e-4f));
                }
            }
        }

        [Test]
        public void RotatedScreenMapsImagePointsToTheOppositeSide()
        {
            _device.SetMatrices(Rotated180(), Projection());
            Assert.That(_device.TryImageUvToViewport(new Vector2(0.75f, 0.5f), out var vp), Is.True);
            Assert.That(vp.x, Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(vp.y, Is.EqualTo(0.5f).Within(1e-5f));

            _device.TryImageUvToRay(new Vector2(0.75f, 0.5f), 0.0, out var rotated, out _);
            _pinhole.TryImageUvToRay(new Vector2(0.25f, 0.5f), 0.0, out var expected, out _);
            Assert.That(Vector3.Angle(rotated.direction, expected.direction), Is.LessThan(0.01f));
        }

        [Test]
        public void MirroredDisplayFlipsOnlyTheVerticalAxis()
        {
            _device.SetMatrices(MirroredY(), Projection());
            _device.TryImageUvToViewport(new Vector2(0.3f, 0.8f), out var vp);
            Assert.That(vp.x, Is.EqualTo(0.3f).Within(1e-5f));
            Assert.That(vp.y, Is.EqualTo(0.2f).Within(1e-5f));
        }

        [Test]
        public void InvalidMatricesAreRejectedRatherThanUsed()
        {
            Assert.That(_device.TryImageUvToViewport(Vector2.zero, out _), Is.False, "nothing set yet");
            Assert.That(_device.TryImageUvToRay(Vector2.zero, 0.0, out _, out _), Is.False);

            _device.SetMatrices(Matrix4x4.zero, Projection());
            Assert.That(_device.TryImageUvToViewport(Vector2.zero, out _), Is.False);

            _device.SetMatrices(Matrix4x4.identity, Matrix4x4.zero);
            Assert.That(_device.TryImageUvToViewport(Vector2.zero, out _), Is.False);
        }

        [Test]
        public void BadMatricesKeepTheLastGoodOnesOutOfUseUntilReplaced()
        {
            _device.SetMatrices(Matrix4x4.identity, Projection());
            Assert.That(_device.TryImageUvToViewport(new Vector2(0.5f, 0.5f), out _), Is.True);
            _device.SetMatrices(Matrix4x4.zero, Projection());
            Assert.That(_device.TryImageUvToViewport(new Vector2(0.5f, 0.5f), out _), Is.False);
            _device.SetMatrices(Matrix4x4.identity, Projection());
            Assert.That(_device.TryImageUvToViewport(new Vector2(0.5f, 0.5f), out _), Is.True);
        }

        [Test]
        public void FusionGivesTheSameAnswerWithEitherProjector()
        {
            _device.SetMatrices(Matrix4x4.identity, Projection());
            var track = new TrackedObject2D { TrackId = 1, ClassId = 0, Label = "cup", State = TrackState.Tracked, Box = new Rect(0.55f, 0.3f, 0.2f, 0.25f), Confidence = 0.9f };
            var depth = new FunctionDepth(_ => 1.7f);

            new DepthFusion(_device, depth).TryFuse(track, 0.0, null, out var a);
            new DepthFusion(_pinhole, depth).TryFuse(track, 0.0, null, out var b);
            Assert.That(Vector3.Distance(a.Position, b.Position), Is.LessThan(0.002f));
            Assert.That(Vector3.Distance(a.Extents, b.Extents), Is.LessThan(0.002f));
        }

        [Test]
        public void ConstructorRequiresPoseHistory()
        {
            Assert.Throws<ArgumentNullException>(() => new DeviceViewProjector(null));
        }

        /// <summary>Viewport to image UV for a screen rotated a quarter turn: (u, v) becomes (v, 1 - u).</summary>
        static Matrix4x4 Rotated90()
        {
            var m = Matrix4x4.identity;
            m.m00 = 0f; m.m01 = 1f; m.m03 = 0f;
            m.m10 = -1f; m.m11 = 0f; m.m13 = 1f;
            return m;
        }

        [Test]
        public void EitherMatrixConventionGivesTheSameMapping()
        {
            foreach (var display in new[] { Matrix4x4.identity, Rotated180(), MirroredY(), Rotated90() })
            {
                var asColumns = new DeviceViewProjector(_poses);
                var asRows = new DeviceViewProjector(_poses);
                asColumns.SetMatrices(display, Projection());
                asRows.SetMatrices(display.transpose, Projection());

                foreach (var uv in new[] { new Vector2(0.2f, 0.7f), new Vector2(0.9f, 0.1f), new Vector2(0.5f, 0.5f) })
                {
                    Assert.That(asColumns.TryImageUvToViewport(uv, out var a), Is.True);
                    Assert.That(asRows.TryImageUvToViewport(uv, out var b), Is.True, "transposed input must still be accepted");
                    Assert.That(Vector2.Distance(a, b), Is.LessThan(1e-4f), $"uv {uv}");
                }
            }
        }

        [Test]
        public void AQuarterTurnMapsImagePointsToTheRotatedScreen()
        {
            _device.SetMatrices(Rotated90(), Projection());
            // Viewport (u, v) -> image (v, 1 - u), so image (0.25, 0.9) came from viewport (0.1, 0.25).
            Assert.That(_device.TryImageUvToViewport(new Vector2(0.25f, 0.9f), out var vp), Is.True);
            Assert.That(vp.x, Is.EqualTo(0.1f).Within(1e-4f));
            Assert.That(vp.y, Is.EqualTo(0.25f).Within(1e-4f));
        }

        [Test]
        public void ADisplayMatrixThatIsNotAScreenToImageTransformIsRejected()
        {
            var scaled = Matrix4x4.Scale(new Vector3(2f, 2f, 1f));
            _device.SetMatrices(scaled, Projection());
            Assert.That(_device.TryImageUvToViewport(Vector2.zero, out _), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ACameraAspectCropPreservesViewportAndWorldRoundTrips(bool transposed)
        {
            // A 4:3 camera image cropped to a 20:9 display occupies the middle 60% vertically.
            var crop = Matrix4x4.TRS(new Vector3(0f, 0.2f, 0f), Quaternion.identity, new Vector3(1f, 0.6f, 1f));
            _device.SetMatrices(transposed ? crop.transpose : crop, Projection());
            var uv = new Vector2(0.25f, 0.35f);
            Assert.That(_device.TryImageUvToViewport(uv, out var viewport), Is.True);
            Assert.That(Vector2.Distance(viewport, new Vector2(0.25f, 0.25f)), Is.LessThan(1e-5f));
            Assert.That(_device.TryImageUvToRay(uv, 0.0, out var ray, out _), Is.True);
            Assert.That(_device.TryWorldToImageUv(ray.GetPoint(2f), 0.0, out var returned), Is.True);
            Assert.That(Vector2.Distance(returned, uv), Is.LessThan(1e-4f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CameraShaderRowVectorLayoutIncludesItsThirdRowTranslation(bool reversed)
        {
            // Matches ARCoreBackground.shader: mul(float4(u, v, 1, 0), display).xy.
            // The unused rows need not make this 4x4 invertible; the 2D affine transform is invertible.
            var display = Matrix4x4.zero;
            display.m00 = reversed ? -1f : 1f;
            display.m11 = reversed ? -0.6f : 0.6f;
            display.m20 = reversed ? 1f : 0f;
            display.m21 = reversed ? 0.8f : 0.2f;
            _device.SetCameraDisplayMatrix(display, Projection());
            var viewport = new Vector2(0.2f, 0.7f);
            var shaderUv = display.transpose * new Vector4(viewport.x, viewport.y, 1f, 0f);
            Assert.That(_device.TryImageUvToViewport(new Vector2(shaderUv.x, shaderUv.y), out var mapped), Is.True);
            Assert.That(Vector2.Distance(mapped, viewport), Is.LessThan(1e-5f));
        }

        [Test]
        public void TheDebugFlipsMirrorTheImagePointBeforeMapping()
        {
            _device.SetMatrices(Matrix4x4.identity, Projection());
            _device.FlipX = true;
            _device.TryImageUvToViewport(new Vector2(0.2f, 0.7f), out var flippedX);
            Assert.That(flippedX.x, Is.EqualTo(0.8f).Within(1e-5f));
            Assert.That(flippedX.y, Is.EqualTo(0.7f).Within(1e-5f));

            _device.FlipX = false;
            _device.FlipY = true;
            _device.TryImageUvToViewport(new Vector2(0.2f, 0.7f), out var flippedY);
            Assert.That(flippedY.x, Is.EqualTo(0.2f).Within(1e-5f));
            Assert.That(flippedY.y, Is.EqualTo(0.3f).Within(1e-5f));

            // Rays follow the same flip, so overlays and 3D placement never disagree.
            _device.FlipX = true;
            _device.FlipY = false;
            _device.TryImageUvToRay(new Vector2(0.75f, 0.5f), 0.0, out var mirrored, out _);
            _device.FlipX = false;
            _device.TryImageUvToRay(new Vector2(0.25f, 0.5f), 0.0, out var direct, out _);
            Assert.That(Vector3.Angle(mirrored.direction, direct.direction), Is.LessThan(0.01f));
        }

        [Test]
        public void SettingsCarryTheDebugFlipsAndTheyDefaultToOff()
        {
            var s = new AppSettings();
            Assert.That(s.debugFlipImageX, Is.False);
            Assert.That(s.debugFlipImageY, Is.False);
        }
    }

    public class TrackStyleTests
    {
        [Test]
        public void EveryStateHasADistinctMarkerAndWordSoColourIsNeverTheOnlyCue()
        {
            var seenMarkers = new HashSet<string>();
            var seenWords = new HashSet<string>();
            foreach (var (state, moving) in new[]
            {
                (TrackState.Candidate, false), (TrackState.Tracked, false), (TrackState.Tracked, true),
                (TrackState.Occluded, false), (TrackState.Lost, false),
            })
            {
                var s = TrackStyle.For(state, moving, false);
                Assert.That(s.Marker, Is.Not.Empty);
                Assert.That(s.StateWord, Is.Not.Empty);
                Assert.That(seenMarkers.Add(s.Marker), Is.True, $"marker for {state}/{moving} must be unique");
                Assert.That(seenWords.Add(s.StateWord), Is.True, $"word for {state}/{moving} must be unique");
            }
        }

        [Test]
        public void HighContrastWidensTheOutlineForEveryState()
        {
            foreach (TrackState state in Enum.GetValues(typeof(TrackState)))
                Assert.That(TrackStyle.For(state, false, true).OutlineWidth, Is.GreaterThan(TrackStyle.For(state, false, false).OutlineWidth), state.ToString());
        }

        [Test]
        public void MovingIsDecidedBySpeed()
        {
            Assert.That(TrackStyle.IsMoving(new TrackedObject2D { Velocity = new Vector2(0.01f, 0f) }), Is.False);
            Assert.That(TrackStyle.IsMoving(new TrackedObject2D { Velocity = new Vector2(0.2f, 0.1f) }), Is.True);
        }

        [Test]
        public void StateColoursAreDistinct()
        {
            var colors = new List<Color>
            {
                TrackStyle.For(TrackState.Candidate, false, false).Color,
                TrackStyle.For(TrackState.Tracked, false, false).Color,
                TrackStyle.For(TrackState.Tracked, true, false).Color,
                TrackStyle.For(TrackState.Occluded, false, false).Color,
                TrackStyle.For(TrackState.Lost, false, false).Color,
            };
            for (var i = 0; i < colors.Count; i++)
                for (var j = i + 1; j < colors.Count; j++)
                    Assert.That(colors[i], Is.Not.EqualTo(colors[j]), $"colours {i} and {j}");
        }
    }

    public class PresetAndStoreTests
    {
        [Test]
        public void PresetsChangeTheRealDetectorAndFusionRates()
        {
            Assert.That(PerformancePresets.DetectorHz(PerformancePreset.BatterySaver), Is.LessThan(PerformancePresets.DetectorHz(PerformancePreset.Balanced)));
            Assert.That(PerformancePresets.DetectorHz(PerformancePreset.Balanced), Is.LessThan(PerformancePresets.DetectorHz(PerformancePreset.Quality)));
            Assert.That(PerformancePresets.FusionHz(PerformancePreset.BatterySaver), Is.LessThan(PerformancePresets.FusionHz(PerformancePreset.Quality)));
        }

        [Test]
        public void ObservationStoreKeepsTheLatestPerTrackAndForgetsRemoved()
        {
            var store = new ObservationStore();
            store.Set(new ObjectObservation3D { TrackId = 4, Position = Vector3.one });
            store.Set(new ObjectObservation3D { TrackId = 4, Position = Vector3.up });
            Assert.That(store.Count, Is.EqualTo(1));
            Assert.That(store.TryGet(4, out var o), Is.True);
            Assert.That(o.Position, Is.EqualTo(Vector3.up));
            Assert.That(store.Remove(4), Is.True);
            Assert.That(store.TryGet(4, out _), Is.False);
        }

        [Test]
        public void ObservationStoreDoesNotAllocateInSteadyState()
        {
            var store = new ObservationStore();
            for (var i = 0; i < 20; i++) store.Set(new ObjectObservation3D { TrackId = i });
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var n = 0; n < 5000; n++)
                for (var i = 0; i < 20; i++)
                {
                    store.Set(new ObjectObservation3D { TrackId = i, Position = new Vector3(n, 0, 0) });
                    store.TryGet(i, out _);
                }

            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThanOrEqualTo(0L));
        }

        [Test]
        public void DemandCountsConsumersAndReleaseIsIdempotent()
        {
            var demand = new PerceptionDemand();
            Assert.That(demand.Any, Is.False);
            var a = demand.Acquire();
            var b = demand.Acquire();
            Assert.That(demand.Count, Is.EqualTo(2));
            a.Dispose();
            a.Dispose();
            Assert.That(demand.Count, Is.EqualTo(1));
            b.Dispose();
            Assert.That(demand.Any, Is.False);
        }

        [Test]
        public void FailedDetectorReportsWhyAndNeverAcceptsFrames()
        {
            var d = new FailedDetector("nope");
            Assert.That(d.State, Is.EqualTo(DetectorState.Failed));
            Assert.That(d.FailureMessage, Is.EqualTo("nope"));
            Assert.That(d.TrySubmit(default), Is.False);
            Assert.That(d.TryCollect(new List<ObjectObservation2D>(), out _), Is.False);
        }
    }
}
