using System;
using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Gameplay.TinyWorld;
using RealityForge.Navigation;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>S4-T03: the robot's movement state machine against a scripted navigation field.</summary>
    public class RobotNavigatorTests
    {
        /// <summary>Answers with a fixed result; Found gives a straight line. Walkable everywhere unless told otherwise.</summary>
        sealed class FakeField : INavigationField
        {
            public bool IsReady { get; set; } = true;
            public int Version { get; set; } = 1;
            public PathResult Result = PathResult.Found;

            /// <summary>When set, decides the result from the start point instead of <see cref="Result"/>.</summary>
            public Func<Vector3, PathResult> ResultFor;
            public Func<Vector3, bool> Walkable = _ => true;
            public float PathHeight;

            /// <summary>Ends the path this far short of the goal, as the grid does when the goal is under an object.</summary>
            public float GoalSnap;
            public int Requests;
            Action<NavigationChange> _changed;

            public event Action<NavigationChange> ObstaclesChanged
            {
                add => _changed += value;
                remove => _changed -= value;
            }

            public int Subscribers => _changed?.GetInvocationList().Length ?? 0;

            /// <summary>What NavigationField does after obstacles moved: bump the version and tell listeners.</summary>
            public void Change(bool bumpVersion = true)
            {
                if (bumpVersion) Version++;
                _changed?.Invoke(new NavigationChange(Version, false));
            }

            public bool HasPath(Vector3 start, Vector3 goal) => Result == PathResult.Found;

            public PathResult RequestPath(Vector3 start, Vector3 goal, List<Vector3> path)
            {
                Requests++;
                path.Clear();
                var result = ResultFor != null ? ResultFor(start) : Result;
                if (result != PathResult.Found) return result;
                path.Add(new Vector3(start.x, PathHeight, start.z));
                path.Add(new Vector3(goal.x - GoalSnap, PathHeight, goal.z));
                return result;
            }

            public bool IsWalkable(Vector3 point) => Walkable(point);
        }

        static readonly Vector3 Start = new Vector3(-0.3f, 0f, 0f);
        static readonly Vector3 Goal = new Vector3(0.3f, 0f, 0f);
        const float Dt = 0.05f;

        FakeField _field;
        RobotNavigator _robot;
        double _t;

        [SetUp]
        public void SetUp()
        {
            _field = new FakeField();
            _robot = new RobotNavigator(new RobotTuning { Speed = 0.2f }, Start);
            _robot.SetField(_field);
            _t = 0;
        }

        void Tick(int frames = 1, bool canMove = true)
        {
            for (var i = 0; i < frames; i++)
            {
                _t += Dt;
                _robot.Tick(_t, Dt, canMove);
            }
        }

        [Test]
        public void WithoutAGoalTheRobotIsIdle()
        {
            Tick(10);
            Assert.That(_robot.State, Is.EqualTo(RobotState.Idle));
            Assert.That(_robot.Position, Is.EqualTo(Start));
            Assert.That(_field.Requests, Is.EqualTo(0));
        }

        [Test]
        public void ItWalksToTheGoalAtItsSpeedCelebratesAndThenRests()
        {
            _robot.SetGoal(Goal);
            Tick();
            Assert.That(_robot.State, Is.EqualTo(RobotState.Walking));
            Assert.That(Vector3.Distance(_robot.Position, Start), Is.EqualTo(0.2f * Dt).Within(1e-4f), "one step at walking speed");

            Tick(70);
            Assert.That(_robot.State, Is.EqualTo(RobotState.Arrived));
            Assert.That(Vector3.Distance(_robot.Position, Goal), Is.LessThan(1e-4f));
            Assert.That(_robot.HasGoal, Is.False);
            Assert.That(_robot.Yaw, Is.EqualTo(90f).Within(1f), "it turned toward +X on the way");

            Tick(Mathf.CeilToInt(_robot.Tuning.ArriveSeconds / Dt) + 1);
            Assert.That(_robot.State, Is.EqualTo(RobotState.Idle));
        }

        [Test]
        public void WithoutADeskItWaitsAndStartsOnceTheDeskIsKnown()
        {
            _field.IsReady = false;
            _robot.SetGoal(Goal);
            Tick(10);
            Assert.That(_robot.State, Is.EqualTo(RobotState.NoSurface));
            Assert.That(_robot.Position, Is.EqualTo(Start));

            _field.IsReady = true;
            _field.Change();
            Tick();
            Assert.That(_robot.State, Is.EqualTo(RobotState.Walking));
        }

        [Test]
        public void ADeskLostMidWalkStopsTheRobotWhereItIs()
        {
            _robot.SetGoal(Goal);
            Tick(5);
            var stoppedAt = _robot.Position;
            _field.IsReady = false;
            Tick(20);
            Assert.That(_robot.State, Is.EqualTo(RobotState.NoSurface));
            Assert.That(_robot.Position, Is.EqualTo(stoppedAt), "no wandering and no falling without a desk");
            Assert.That(_robot.Path, Is.Empty);
        }

        [Test]
        public void ABlockedRobotWaitsWithoutAskingAgainUntilTheFieldChanges()
        {
            _field.Result = PathResult.NoPath;
            _robot.SetGoal(Goal);
            Tick();
            Assert.That(_robot.State, Is.EqualTo(RobotState.Blocked));
            var requests = _field.Requests;

            Tick(40);
            Assert.That(_field.Requests, Is.EqualTo(requests), "no polling while nothing changed");
            Assert.That(_robot.Position, Is.EqualTo(Start));

            _field.Result = PathResult.Found;
            _field.Change();
            Tick(6);
            Assert.That(_robot.State, Is.EqualTo(RobotState.Walking), "the route opened");
            Assert.That(_robot.Position.x, Is.GreaterThan(Start.x));
        }

        [Test]
        public void TheObstacleChangedEventAloneWakesABlockedRobot()
        {
            _field.Result = PathResult.NoPath;
            _robot.SetGoal(Goal);
            Tick();
            Assert.That(_robot.State, Is.EqualTo(RobotState.Blocked));

            // Same version: only the event says something changed.
            _field.Result = PathResult.Found;
            _field.Change(bumpVersion: false);
            Tick(6);
            Assert.That(_robot.FieldChanges, Is.EqualTo(1));
            Assert.That(_robot.State, Is.EqualTo(RobotState.Walking));
        }

        [Test]
        public void ACoveredGoalCountsAsBlocked()
        {
            _field.Result = PathResult.GoalBlocked;
            _robot.SetGoal(Goal);
            Tick(3);
            Assert.That(_robot.State, Is.EqualTo(RobotState.Blocked));
            Assert.That(_robot.LastResult, Is.EqualTo(PathResult.GoalBlocked));
        }

        [Test]
        public void AGoalUnderAnObjectIsApproachedThenWaitedForWithoutReplanningEveryFrame()
        {
            _field.GoalSnap = 0.1f;
            _robot.SetGoal(Goal);
            Tick(60);
            Assert.That(_robot.State, Is.EqualTo(RobotState.Blocked));
            Assert.That(_robot.LastResult, Is.EqualTo(PathResult.GoalBlocked));
            Assert.That(_robot.Position.x, Is.EqualTo(Goal.x - 0.1f).Within(1e-4f), "as close as it can get");
            var requests = _field.Requests;
            Tick(40);
            Assert.That(_field.Requests, Is.EqualTo(requests), "no re-planning while nothing changed");

            // The object is lifted off the flag.
            _field.GoalSnap = 0f;
            _field.Change();
            Tick(20);
            Assert.That(_robot.State, Is.EqualTo(RobotState.Arrived));
        }

        [Test]
        public void ReplanningIsRateLimitedWhileObstaclesKeepMoving()
        {
            _robot.SetGoal(new Vector3(5f, 0f, 0f));
            for (var i = 0; i < 40; i++)
            {
                _field.Change();
                Tick();
            }

            var seconds = 40 * Dt;
            Assert.That(_robot.PlanCount, Is.LessThanOrEqualTo(Mathf.CeilToInt(seconds / _robot.Tuning.MinRepathInterval) + 1));
            Assert.That(_robot.PlanCount, Is.GreaterThan(1), "it still follows the changes");
        }

        [Test]
        public void LostTrackingFreezesTheRobotAndItReplansWhenTrackingReturns()
        {
            _robot.SetGoal(Goal);
            Tick(5);
            var frozenAt = _robot.Position;
            var plans = _robot.PlanCount;

            Tick(20, canMove: false);
            Assert.That(_robot.State, Is.EqualTo(RobotState.Paused));
            Assert.That(_robot.Position, Is.EqualTo(frozenAt));

            Tick(6);
            Assert.That(_robot.State, Is.EqualTo(RobotState.Walking));
            Assert.That(_robot.PlanCount, Is.GreaterThan(plans), "things may have moved while it was frozen");
            Assert.That(_robot.Position.x, Is.GreaterThan(frozenAt.x));
        }

        [Test]
        public void ChangesDuringAPauseApplyOnResume()
        {
            Tick(3, canMove: false);
            Assert.That(_robot.State, Is.EqualTo(RobotState.Paused));

            // A goal set while frozen does not move the robot until tracking is back.
            _robot.SetGoal(Goal);
            Tick(5, canMove: false);
            Assert.That(_robot.Position, Is.EqualTo(Start));
            Tick(2);
            Assert.That(_robot.State, Is.EqualTo(RobotState.Walking));

            // A goal cleared while frozen leaves it idle on resume.
            Tick(2, canMove: false);
            _robot.ClearGoal();
            Tick(2);
            Assert.That(_robot.State, Is.EqualTo(RobotState.Idle));
        }

        [Test]
        public void AnObstacleUnderTheRobotPushesItOutStepByStepInsteadOfTeleporting()
        {
            // Everything within 6 cm of the start is now inside an obstacle; outside it the way is clear.
            _field.Walkable = p => Vector3.Distance(p, Start) > 0.06f;
            _field.ResultFor = p => _field.Walkable(p) ? PathResult.Found : PathResult.StartBlocked;
            var pushes = 0;
            _robot.PushOutStarted += () => pushes++;
            _robot.SetGoal(Goal);

            var previous = _robot.Position;
            for (var i = 0; i < 10; i++)
            {
                Tick();
                Assert.That(Vector3.Distance(_robot.Position, previous), Is.LessThanOrEqualTo(0.2f * Dt + 1e-4f), "no jump");
                previous = _robot.Position;
            }

            Assert.That(Vector3.Distance(_robot.Position, Start), Is.GreaterThan(0.06f), "it stepped out to free space");
            Assert.That(pushes, Is.EqualTo(1), "one hop animation per push-out");
        }

        [Test]
        public void WithNoFreeSpaceNearbyItWaitsBlocked()
        {
            _field.Result = PathResult.StartBlocked;
            _field.Walkable = _ => false;
            _robot.SetGoal(Goal);
            Tick(5);
            Assert.That(_robot.State, Is.EqualTo(RobotState.Blocked));
            Assert.That(_robot.Position, Is.EqualTo(Start));
        }

        [Test]
        public void ABusySearchIsRetriedNextFrameWithoutCountingAsAPlan()
        {
            _field.Result = PathResult.Budget;
            _robot.SetGoal(Goal);
            Tick(3);
            Assert.That(_robot.PlanCount, Is.EqualTo(0));
            Assert.That(_field.Requests, Is.EqualTo(3));
            _field.Result = PathResult.Found;
            Tick();
            Assert.That(_robot.State, Is.EqualTo(RobotState.Walking));
        }

        [Test]
        public void WalkingIsHorizontalSoTheRobotKeepsItsDeskHeight()
        {
            // The field's surface sits 2 cm below the robot (AR refined the desk); the robot must not sink to it.
            _field.PathHeight = -0.02f;
            _robot.SetGoal(Goal);
            Tick(80);
            Assert.That(_robot.State, Is.EqualTo(RobotState.Arrived).Or.EqualTo(RobotState.Idle));
            Assert.That(_robot.Position.y, Is.EqualTo(0f));
        }

        [Test]
        public void SettlingFollowsTheDeskHeightOnly()
        {
            _robot.SettleOnto(0.02f);
            Assert.That(_robot.Position, Is.EqualTo(new Vector3(Start.x, 0.02f, Start.z)));
        }

        [Test]
        public void ItListensToTheFieldOnlyWhileAttached()
        {
            Assert.That(_field.Subscribers, Is.EqualTo(1));
            _robot.SetField(_field);
            Assert.That(_field.Subscribers, Is.EqualTo(1), "setting the same field again does not subscribe twice");

            var other = new FakeField();
            _robot.SetField(other);
            Assert.That(_field.Subscribers, Is.EqualTo(0));
            Assert.That(other.Subscribers, Is.EqualTo(1));

            _robot.SetField(null);
            Assert.That(other.Subscribers, Is.EqualTo(0));
        }

        [Test]
        public void ANewGoalWhileBlockedPlansAgainAtOnce()
        {
            _field.Result = PathResult.NoPath;
            _robot.SetGoal(Goal);
            Tick();
            Assert.That(_robot.State, Is.EqualTo(RobotState.Blocked));
            _field.Result = PathResult.Found;
            _robot.SetGoal(new Vector3(-0.3f, 0f, 0.3f));
            Tick();
            Assert.That(_robot.State, Is.EqualTo(RobotState.Walking));
        }

        [TestCase(RobotState.Idle, false, RobotAnimation.Idle)]
        [TestCase(RobotState.Walking, false, RobotAnimation.Walk)]
        [TestCase(RobotState.Walking, true, RobotAnimation.Jump)]
        [TestCase(RobotState.Arrived, false, RobotAnimation.Goal)]
        [TestCase(RobotState.Blocked, false, RobotAnimation.Idle)]
        [TestCase(RobotState.NoSurface, false, RobotAnimation.Idle)]
        [TestCase(RobotState.Paused, false, RobotAnimation.Frozen)]
        [TestCase(RobotState.Paused, true, RobotAnimation.Frozen)]
        public void EachStateHasItsAnimation(RobotState state, bool jumping, RobotAnimation expected)
        {
            Assert.That(RobotAnimationRules.Select(state, jumping), Is.EqualTo(expected));
        }
    }
}
