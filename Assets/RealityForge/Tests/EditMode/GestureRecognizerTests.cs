using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Interaction;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>S3-T05: touch and hand gesture recognition thresholds. Pure C#, driven frame by frame.</summary>
    public class GestureRecognizerTests
    {
        const double Frame = 1.0 / 60.0;

        GestureSettings _s;
        TouchGestureRecognizer _touch;
        HandGestureFilter _hand;
        readonly PointerSample[] _p = new PointerSample[2];
        readonly List<InteractionEvent> _out = new List<InteractionEvent>();
        double _t;

        [SetUp]
        public void SetUp()
        {
            _s = new GestureSettings();
            _touch = new TouchGestureRecognizer(_s);
            _hand = new HandGestureFilter(_s);
            _out.Clear();
            _t = 0;
        }

        void Touch(params Vector2[] fingers) => TouchUi(false, fingers);

        void TouchUi(bool overUi, params Vector2[] fingers)
        {
            _t += Frame;
            for (var i = 0; i < fingers.Length; i++) _p[i] = new PointerSample { Id = i, Position = fingers[i], StartedOverUi = overUi };
            _touch.Feed(_p, fingers.Length, _t, InputSource.Touch, _out);
        }

        void Up()
        {
            _t += Frame;
            _touch.Feed(_p, 0, _t, InputSource.Touch, _out);
        }

        void Wait(double seconds) => _t += seconds;

        List<GestureKind> Kinds()
        {
            var list = new List<GestureKind>();
            foreach (var e in _out) list.Add(e.Kind);
            return list;
        }

        // ---- Tap ----

        [Test]
        public void AQuickStillPressIsASelectAtTheDownPosition()
        {
            Touch(new Vector2(100, 200));
            Touch(new Vector2(102, 201));
            Up();

            CollectionAssert.AreEqual(new[] { GestureKind.Select }, Kinds());
            Assert.AreEqual(new Vector2(100, 200), _out[0].Position);
            Assert.AreEqual(InputSource.Touch, _out[0].Source);
        }

        [Test]
        public void ALongPressIsNotASelect()
        {
            Touch(new Vector2(100, 200));
            Wait(0.5);
            Touch(new Vector2(100, 200));
            Up();
            Assert.AreEqual(0, _out.Count);
        }

        [Test]
        public void APressThatStartedOverUiIsIgnoredEntirely()
        {
            TouchUi(true, new Vector2(100, 200));
            TouchUi(true, new Vector2(300, 200));
            Up();
            Assert.AreEqual(0, _out.Count);
        }

        // ---- Drag ----

        [Test]
        public void ASecondFingerOwnedByUiEndsTheDragWithoutPinchingOrRotating()
        {
            Touch(new Vector2(100, 100));
            Touch(new Vector2(140, 100));
            _out.Clear();
            _p[1] = new PointerSample { Id = 1, Position = new Vector2(200, 100), StartedOverUi = true };
            _touch.Feed(_p, 2, _t + Frame, InputSource.Touch, _out);
            _p[1].Position = new Vector2(300, 300);
            _touch.Feed(_p, 2, _t + 2 * Frame, InputSource.Touch, _out);
            _touch.Feed(_p, 0, _t + 3 * Frame, InputSource.Touch, _out);
            CollectionAssert.AreEqual(new[] { GestureKind.DragEnd }, Kinds());
        }

        [Test]
        public void MovingPastTheThresholdStartsADragAndLiftingEndsIt()
        {
            Touch(new Vector2(100, 100));
            Touch(new Vector2(110, 100));
            Assert.AreEqual(0, _out.Count, "Below the threshold, still a possible tap.");
            Touch(new Vector2(130, 100));
            Touch(new Vector2(160, 100));
            Up();

            CollectionAssert.AreEqual(new[] { GestureKind.DragStart, GestureKind.Drag, GestureKind.Drag, GestureKind.DragEnd }, Kinds());
            Assert.AreEqual(new Vector2(100, 100), _out[0].Position, "DragStart reports where the finger went down.");
            Assert.AreEqual(new Vector2(20, 0), _out[1].Delta);
            Assert.AreEqual(new Vector2(30, 0), _out[2].Delta);
        }

        [Test]
        public void TheDragThresholdScalesWithScreenDensity()
        {
            _touch.PixelScale = 3f;
            Touch(new Vector2(100, 100));
            Touch(new Vector2(140, 100));
            Assert.AreEqual(0, _out.Count, "40 px is small on a dense screen.");
            Touch(new Vector2(160, 100));
            Assert.AreEqual(GestureKind.DragStart, _out[0].Kind);
        }

        [Test]
        public void AStillFingerDuringADragSendsNoEmptyDragEvents()
        {
            Touch(new Vector2(100, 100));
            Touch(new Vector2(150, 100));
            var count = _out.Count;
            Touch(new Vector2(150, 100));
            Touch(new Vector2(150, 100));
            Assert.AreEqual(count, _out.Count);
        }

        // ---- Pinch and rotate ----

        [Test]
        public void SpreadingTwoFingersPinchesOutWithAScaleAboveOne()
        {
            Touch(new Vector2(400, 300), new Vector2(500, 300));
            Touch(new Vector2(380, 300), new Vector2(520, 300));
            Up();

            Assert.AreEqual(1, _out.Count);
            Assert.AreEqual(GestureKind.Pinch, _out[0].Kind);
            Assert.AreEqual(1.4f, _out[0].Scale, 1e-4f);
            Assert.AreEqual(new Vector2(450, 300), _out[0].Position);
        }

        [Test]
        public void TinyDistanceChangesAreSwallowedByTheDeadband()
        {
            Touch(new Vector2(400, 300), new Vector2(500, 300));
            Touch(new Vector2(400, 300), new Vector2(501, 300));
            Assert.AreEqual(0, _out.Count);
        }

        [Test]
        public void PinchScalesMultiplyToTheTotalChange()
        {
            Touch(new Vector2(400, 300), new Vector2(500, 300));
            for (var i = 1; i <= 10; i++) Touch(new Vector2(400, 300), new Vector2(500 + i * 10, 300));

            var total = 1f;
            foreach (var e in _out) total *= e.Scale;
            Assert.AreEqual(2f, total, 1e-3f);
        }

        [Test]
        public void TurningTwoFingersRotatesCounterClockwisePositive()
        {
            Touch(new Vector2(400, 300), new Vector2(500, 300));
            Touch(new Vector2(400, 300), new Vector2(400 + 100 * Mathf.Cos(0.2f), 300 + 100 * Mathf.Sin(0.2f)));

            var rotate = _out.Find(e => e.Kind == GestureKind.Rotate);
            Assert.AreEqual(0.2f * Mathf.Rad2Deg, rotate.RotationDegrees, 1e-3f);
        }

        [Test]
        public void RotationAcrossTheHalfTurnDoesNotJump()
        {
            Touch(new Vector2(400, 300), new Vector2(300, 301));
            Touch(new Vector2(400, 300), new Vector2(300, 299));
            var rotate = _out.Find(e => e.Kind == GestureKind.Rotate);
            Assert.Less(Mathf.Abs(rotate.RotationDegrees), 5f);
        }

        [Test]
        public void ASecondFingerEndsADragAndNoTapFollows()
        {
            Touch(new Vector2(100, 100));
            Touch(new Vector2(150, 100));
            Touch(new Vector2(150, 100), new Vector2(300, 100));
            Touch(new Vector2(150, 100));
            Touch(new Vector2(200, 100));
            Up();

            CollectionAssert.AreEqual(new[] { GestureKind.DragStart, GestureKind.Drag, GestureKind.DragEnd }, Kinds());
        }

        [Test]
        public void LiftingOneFingerAfterAPinchStartsNoStrayDrag()
        {
            Touch(new Vector2(400, 300), new Vector2(500, 300));
            Touch(new Vector2(350, 300), new Vector2(550, 300));
            _out.Clear();
            Touch(new Vector2(350, 300));
            Touch(new Vector2(250, 300));
            Up();
            Assert.AreEqual(0, _out.Count);
        }

        // ---- Hand ----

        static HandPose Pose(float confidence, float pinch = 0f) => new HandPose
        {
            Tracked = true,
            Confidence = confidence,
            PinchStrength = pinch,
            ScreenPoint = new Vector2(500, 400),
        };

        void Hand(HandPose pose, double dt = Frame)
        {
            _t += dt;
            _hand.Feed(true, pose, _t, _out);
        }

        [Test]
        public void AHandNeedsEnoughConfidenceToStartAndKeepsGoingThroughSmallDips()
        {
            Hand(Pose(0.6f));
            Assert.IsFalse(_hand.Active, "Below the enter threshold.");
            Hand(Pose(0.75f));
            Assert.IsTrue(_hand.Active);
            Hand(Pose(0.55f));
            Assert.IsTrue(_hand.Active, "Above the exit threshold keeps it active.");
            Hand(Pose(0.4f));
            Assert.IsFalse(_hand.Active);
        }

        [Test]
        public void AnActiveHandPointsEveryFrame()
        {
            for (var i = 0; i < 5; i++) Hand(Pose(0.9f));
            Assert.AreEqual(5, Kinds().FindAll(k => k == GestureKind.Point).Count);
            Assert.AreEqual(InputSource.Hand, _out[0].Source);
        }

        [Test]
        public void APinchMustBeHeldForTheDebounceTimeToGrab()
        {
            Hand(Pose(0.9f, 0.9f));
            Assert.IsFalse(Kinds().Contains(GestureKind.Grab));
            Hand(Pose(0.9f, 0.9f), 0.05);
            Assert.IsFalse(Kinds().Contains(GestureKind.Grab));
            Hand(Pose(0.9f, 0.9f), 0.05);
            Assert.IsTrue(Kinds().Contains(GestureKind.Grab));
            Assert.IsTrue(_hand.Grabbing);
        }

        [Test]
        public void AOneFramePinchFlickerNeverGrabs()
        {
            for (var i = 0; i < 20; i++) Hand(Pose(0.9f, i % 2 == 0 ? 0.9f : 0.1f), 0.05);
            Assert.IsFalse(Kinds().Contains(GestureKind.Grab));
        }

        [Test]
        public void ReleaseNeedsTheOpenHandToLastTooAndHysteresisHoldsTheGrab()
        {
            Hand(Pose(0.9f, 0.9f));
            Hand(Pose(0.9f, 0.9f), 0.1);
            _out.Clear();

            Hand(Pose(0.9f, 0.6f), 0.2);
            Assert.IsTrue(_hand.Grabbing, "0.6 is between the on and off thresholds.");
            Hand(Pose(0.9f, 0.2f), 0.05);
            Assert.IsTrue(_hand.Grabbing, "Not open long enough yet.");
            Hand(Pose(0.9f, 0.2f), 0.05);
            Hand(Pose(0.9f, 0.2f), 0.05);
            Assert.IsFalse(_hand.Grabbing);
            Assert.AreEqual(1, Kinds().FindAll(k => k == GestureKind.Release).Count);
        }

        [Test]
        public void LosingTheHandMidGrabCancelsAndNeverReleases()
        {
            Hand(Pose(0.9f, 0.9f));
            Hand(Pose(0.9f, 0.9f), 0.1);
            _out.Clear();

            _t += Frame;
            _hand.Feed(false, default, _t, _out);

            CollectionAssert.AreEqual(new[] { GestureKind.Cancel }, Kinds());
            Assert.IsFalse(_hand.Grabbing);
            Assert.IsFalse(_hand.Active);
        }

        [Test]
        public void ReturningAfterADropoutDoesNotGrabWithoutAFreshHold()
        {
            Hand(Pose(0.9f, 0.9f));
            Hand(Pose(0.9f, 0.9f), 0.1);
            _t += Frame;
            _hand.Feed(false, default, _t, _out);
            _out.Clear();

            Hand(Pose(0.9f, 0.9f));
            Assert.IsFalse(Kinds().Contains(GestureKind.Grab), "A reacquired pinch waits for the debounce again.");
        }

        [Test]
        public void ResetOnlySendsCancelWhenSomethingWasHeld()
        {
            Hand(Pose(0.9f));
            _out.Clear();
            _hand.Reset(_t, _out);
            Assert.AreEqual(0, _out.Count);
        }

        [Test]
        public void HandStateNamesEachSituation()
        {
            Assert.AreEqual(HandState.Off, _hand.State(false, true));
            Assert.AreEqual(HandState.Unavailable, _hand.State(true, false));
            Assert.AreEqual(HandState.Searching, _hand.State(true, true));
            Hand(Pose(0.9f));
            Assert.AreEqual(HandState.Tracking, _hand.State(true, true));
            Hand(Pose(0.9f, 0.9f));
            Hand(Pose(0.9f, 0.9f), 0.1);
            Assert.AreEqual(HandState.Grabbing, _hand.State(true, true));
        }
    }
}
