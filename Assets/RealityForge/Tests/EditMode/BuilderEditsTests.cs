using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Gameplay.Builder;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>S4-T01: the Builder's edit rules, without a scene.</summary>
    public class BuilderEditsTests
    {
        [Test]
        public void PinchScalesWithinTheLimitsAndIgnoresBadRatios()
        {
            Assert.That(BuilderEdits.ApplyPinch(1f, 1.5f, 0.5f, 2.5f), Is.EqualTo(1.5f).Within(1e-5f));
            Assert.That(BuilderEdits.ApplyPinch(2f, 2f, 0.5f, 2.5f), Is.EqualTo(2.5f), "clamped at the maximum");
            Assert.That(BuilderEdits.ApplyPinch(0.6f, 0.5f, 0.5f, 2.5f), Is.EqualTo(0.5f), "clamped at the minimum");
            Assert.That(BuilderEdits.ApplyPinch(1.2f, float.NaN, 0.5f, 2.5f), Is.EqualTo(1.2f));
            Assert.That(BuilderEdits.ApplyPinch(1.2f, 0f, 0.5f, 2.5f), Is.EqualTo(1.2f));
            Assert.That(BuilderEdits.ApplyPinch(1.2f, float.PositiveInfinity, 0.5f, 2.5f), Is.EqualTo(1.2f));
        }

        [Test]
        public void ScaleButtonsStepUpAndDownSymmetrically()
        {
            var up = BuilderEdits.StepScale(1f, 1, 0.5f, 2.5f);
            Assert.That(up, Is.EqualTo(BuilderEdits.ScaleStep).Within(1e-5f));
            Assert.That(BuilderEdits.StepScale(up, -1, 0.5f, 2.5f), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(BuilderEdits.StepScale(2.4f, 1, 0.5f, 2.5f), Is.EqualTo(2.5f));
        }

        [Test]
        public void HeadingsWrapAndATwistTurnsTheWaySeenFromAbove()
        {
            Assert.That(BuilderEdits.WrapYaw(370f), Is.EqualTo(10f).Within(1e-4f));
            Assert.That(BuilderEdits.WrapYaw(-30f), Is.EqualTo(330f).Within(1e-4f));

            // Counter-clockwise on screen is counter-clockwise seen from above, which lowers a Unity heading.
            Assert.That(BuilderEdits.ApplyTwist(0f, 30f), Is.EqualTo(330f).Within(1e-4f));
            Assert.That(BuilderEdits.ApplyTwist(330f, -30f), Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void NudgesFollowTheCameraAlongTheDesk()
        {
            // Looking along +Z, slightly down.
            var forward = new Vector3(0f, -0.5f, 1f).normalized;
            Assert.That(BuilderEdits.NudgeVector(forward, Vector3.right, NudgeDirection.Right), Is.EqualTo(Vector3.right));
            Assert.That(BuilderEdits.NudgeVector(forward, Vector3.right, NudgeDirection.Left), Is.EqualTo(Vector3.left));
            AssertVector(BuilderEdits.NudgeVector(forward, Vector3.right, NudgeDirection.Away), Vector3.forward);
            AssertVector(BuilderEdits.NudgeVector(forward, Vector3.right, NudgeDirection.Toward), Vector3.back);

            // Turned round, looking along -Z.
            AssertVector(BuilderEdits.NudgeVector(Vector3.back, Vector3.left, NudgeDirection.Away), Vector3.back);

            // Straight down: forward on the desk follows from the camera's right.
            AssertVector(BuilderEdits.NudgeVector(Vector3.down, Vector3.right, NudgeDirection.Away), Vector3.forward);
        }

        [Test]
        public void ADuplicateGoesBesideTheOriginalWithoutOverlapping()
        {
            var size = new Vector3(0.07f, 0.17f, 0.05f);
            var offset = BuilderEdits.DuplicateOffset(new Vector3(1f, 0.2f, 0f), size, 1.5f);
            Assert.That(offset.y, Is.EqualTo(0f));
            Assert.That(offset.magnitude, Is.GreaterThanOrEqualTo(0.07f * 1.5f + BuilderEdits.DuplicateGap - 1e-5f));
            AssertVector(offset.normalized, Vector3.right);
        }

        static RealWorldObjectEntity Entity(int id, Vector3 position, Vector3 size, ObjectState state = ObjectState.TrackedStatic, float yaw = 0f) =>
            new RealWorldObjectEntity { StableId = id, Label = "book", Position = position, Extents = size, State = state, Rotation = Quaternion.Euler(0f, yaw, 0f) };

        [Test]
        public void APropOnARealObjectBindsToIt()
        {
            var book = Entity(1, new Vector3(0f, 0.02f, 0f), new Vector3(0.2f, 0.04f, 0.15f));
            var cup = Entity(2, new Vector3(0.4f, 0.05f, 0f), new Vector3(0.08f, 0.1f, 0.08f));
            var objects = new List<RealWorldObjectEntity> { cup, book };

            Assert.That(BuilderEdits.PickBindTarget(objects, new Vector3(0.05f, 0.04f, 0.02f)), Is.EqualTo(1), "on top of the book");
            Assert.That(BuilderEdits.PickBindTarget(objects, new Vector3(0.15f, 0f, 0f)), Is.EqualTo(1), "5 cm beside the book's edge");
            Assert.That(BuilderEdits.PickBindTarget(objects, new Vector3(0.38f, 0f, 0f)), Is.EqualTo(2), "beside the cup");
            Assert.That(BuilderEdits.PickBindTarget(objects, new Vector3(0f, 0f, 0.4f)), Is.EqualTo(-1), "too far from both");
        }

        [Test]
        public void OnlyTrackedObjectsCanBeBoundTo()
        {
            var at = new Vector3(0f, 0.02f, 0f);
            var size = new Vector3(0.2f, 0.04f, 0.15f);
            foreach (var state in new[] { ObjectState.Candidate, ObjectState.Occluded, ObjectState.Lost })
                Assert.That(BuilderEdits.PickBindTarget(new List<RealWorldObjectEntity> { Entity(1, at, size, state) }, at), Is.EqualTo(-1), state.ToString());
            Assert.That(BuilderEdits.PickBindTarget(new List<RealWorldObjectEntity> { Entity(1, at, size, ObjectState.TrackedMoving) }, at), Is.EqualTo(1));
            Assert.That(BuilderEdits.PickBindTarget(null, at), Is.EqualTo(-1));
        }

        [Test]
        public void TheFootprintTurnsWithTheObject()
        {
            // A long book turned 90 degrees: its long side now runs along Z.
            var half = new Vector3(0.15f, 0.02f, 0.05f);
            var point = new Vector3(0f, 0f, 0.12f);
            Assert.That(BuilderEdits.FootprintDistance(Vector3.zero, Quaternion.identity, half, point), Is.EqualTo(0.07f).Within(1e-4f));
            Assert.That(BuilderEdits.FootprintDistance(Vector3.zero, Quaternion.Euler(0f, 90f, 0f), half, point), Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void ATapPicksTheNearestPropOnScreenWithinAFingersWidth()
        {
            var points = new List<Vector3> { new Vector3(100f, 100f, 1f), new Vector3(140f, 100f, 1f), new Vector3(120f, 100f, -1f) };
            Assert.That(BuilderEdits.NearestOnScreen(points, new Vector2(130f, 100f), 48f), Is.EqualTo(1));
            Assert.That(BuilderEdits.NearestOnScreen(points, new Vector2(120f, 100f), 48f), Is.EqualTo(0).Or.EqualTo(1), "the point behind the camera never wins");
            Assert.That(BuilderEdits.NearestOnScreen(points, new Vector2(400f, 400f), 48f), Is.EqualTo(-1));
        }

        static void AssertVector(Vector3 actual, Vector3 expected)
        {
            Assert.That((actual - expected).magnitude, Is.LessThan(1e-4f), $"expected {expected}, got {actual}");
        }
    }
}
