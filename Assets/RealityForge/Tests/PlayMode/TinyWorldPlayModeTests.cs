using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Gameplay.TinyWorld;
using RealityForge.Interaction;
using RealityForge.Navigation;
using RealityForge.WorldModel;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>
    /// S4-T03: the Tiny World robot on the real navigation field, fed by the scripted mock world, in real frames.
    /// The desk is 1.2 m by 0.8 m centred on the origin. No camera feed and no ML.
    /// </summary>
    public class TinyWorldPlayModeTests
    {
        const string ConfigPath = "Assets/RealityForge/Gameplay/TinyWorld/Data/TinyWorldConfig.asset";
        const int BookClass = 73;
        static readonly Vector3 Start = new Vector3(-0.45f, 0f, 0f);
        static readonly Vector3 Goal = new Vector3(0.45f, 0f, 0f);
        static readonly Vector3 BookSize = new Vector3(0.15f, 0.04f, 0.22f);
        static readonly Vector3 WallSize = new Vector3(0.06f, 0.05f, 0.9f);

        sealed class FakeSession : ISessionProvider
        {
            public SessionStatus Status { get; set; } = SessionStatus.Tracking;
            public LimitedReason Reason => LimitedReason.None;
            public event Action<SessionStatus> StatusChanged { add { } remove { } }
            public void Begin() { }
            public void End() { }
            public void ResetSession() { }
        }

        sealed class FakeInput : IInteractionInput
        {
            public event Action<InteractionEvent> Gesture;
            public InputSource LastSource => InputSource.Simulated;
            public bool HandActive => false;
            public int Subscribers => Gesture?.GetInvocationList().Length ?? 0;

            public void Tap(Vector2 screen) => Gesture?.Invoke(new InteractionEvent { Kind = GestureKind.Select, Position = screen });
        }

        static ClassMap Classes() => ClassMap.Parse("{\"version\":1,\"classes\":[{\"id\":73,\"label\":\"book\",\"roles\":[\"obstacle\"]}]}");

        TinyWorldConfig _config;
        MockWorldProvider _mock;
        FakeSession _session;
        FakeInput _input;
        GameObject _navHost, _host;
        NavigationField _field;
        TinyWorldController _world;

        [SetUp]
        public void SetUp()
        {
            TinyWorldConfig asset = null;
#if UNITY_EDITOR
            asset = UnityEditor.AssetDatabase.LoadAssetAtPath<TinyWorldConfig>(ConfigPath);
#endif
            if (asset == null) Assert.Ignore("The Tiny World config is only loadable in the editor.");

            // A faster robot than on the phone, so walks fit in a test; everything else as shipped.
            _config = Object.Instantiate(asset);
            _config.Robot = new RobotTuning { Speed = 0.4f, MinRepathInterval = asset.Robot.MinRepathInterval, ArriveSeconds = 0.3f };

            Services.ResetForTests();
            _mock = new MockWorldProvider(new WorldSettings(), Classes());
            _mock.Surface(0, 1, Vector3.zero, new Vector2(1.2f, 0.8f));
            _session = new FakeSession();
            _input = new FakeInput();
            Services.Current.Register<IRealityWorld>(_mock.World);
            Services.Current.Register<ISessionProvider>(_session);
            Services.Current.Register<IInteractionInput>(_input);

            _navHost = new GameObject("Navigation");
            _field = _navHost.AddComponent<NavigationField>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_host != null) Object.Destroy(_host);
            if (_navHost != null) Object.Destroy(_navHost);
            if (_config != null) Object.Destroy(_config);
            Services.ResetForTests();
        }

        IEnumerator StartWorld()
        {
            _mock.Update(0.1);
            yield return null;
            yield return null;
            Assert.That(_field.IsReady, Is.True, "setup: the field knows the desk");

            _host = new GameObject("TinyWorld");
            _host.SetActive(false);
            _world = _host.AddComponent<TinyWorldController>();
            _world.Configure(_config);
            _host.SetActive(true);
            yield return null;
        }

        /// <summary>
        /// Runs frames, advancing the mock world with them, until the condition holds or the time runs out. The mock
        /// follows game time: batch mode runs thousands of frames a second, so a fixed minimum step per frame (it was
        /// 0.01 s) ran scripted objects out of their hold time while the robot had barely moved.
        /// </summary>
        IEnumerator RunUntil(Func<bool> done, float seconds, Action<TinyRobot> everyFrame = null)
        {
            var end = Time.time + seconds;
            while (!done() && Time.time < end)
            {
                _mock.Update(_mock.Now + Math.Max(Time.deltaTime, 1e-4));
                everyFrame?.Invoke(_world.Robot);
                yield return null;
            }
        }

        bool Arrived() => _world.Robot != null && (_world.Robot.State == RobotState.Arrived || _world.Robot.State == RobotState.Idle && !_world.Robot.Navigator.HasGoal);

        /// <summary>Fails if the robot is ever inside the object's footprint (without the walking margin).</summary>
        static Action<TinyRobot> NeverInside(Vector3 center, Vector3 size) => robot =>
        {
            var p = robot.transform.position;
            var inside = Mathf.Abs(p.x - center.x) < size.x * 0.5f && Mathf.Abs(p.z - center.z) < size.z * 0.5f;
            Assert.That(inside, Is.False, $"the robot walked through the object at {p}");
        };

        /// <summary>How many handlers the field's ObstaclesChanged event has, read from its backing field.</summary>
        int ObstacleListeners()
        {
            var field = typeof(NavigationField).GetField(nameof(NavigationField.ObstaclesChanged), BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "setup: ObstaclesChanged is a field-like event");
            return (field.GetValue(_field) as Delegate)?.GetInvocationList().Length ?? 0;
        }

        void HoldBook(double from, double to, Vector3 at, int track = 1, Vector3? size = null) =>
            _mock.Hold(from, to, track, "book", new Vector3(at.x, 0.02f, at.z), size ?? BookSize, BookClass);

        [UnityTest]
        public IEnumerator TheRobotWalksAroundABookToTheFlag()
        {
            HoldBook(0, 120, Vector3.zero);
            yield return StartWorld();
            yield return RunUntil(() => _field.ObstacleCount > 0, 2f);

            Assert.That(_world.PlaceRobot(Start), Is.True);
            Assert.That(_world.PlaceGoal(Goal), Is.True);
            Assert.That(_world.Hint, Does.Contain("on its way").Or.Contain("move the flag"));
            yield return RunUntil(Arrived, 8f, NeverInside(Vector3.zero, BookSize));

            Assert.That(Arrived(), Is.True, "reached the flag; state " + _world.Robot.State);
            Assert.That(Vector3.Distance(_world.Robot.transform.position, Goal), Is.LessThan(0.05f));
        }

        [UnityTest]
        public IEnumerator ABookPushedOntoThePathMidWalkIsWalkedAround()
        {
            // The book slides from the back of the desk into the route ahead of the robot while it walks.
            var landing = new Vector3(0.15f, 0.02f, 0f);
            _mock.Hold(0, 0.3, 1, "book", new Vector3(0.15f, 0.02f, 0.3f), BookSize, BookClass)
                .Slide(0.3, 0.6, 1, "book", new Vector3(0.15f, 0.02f, 0.3f), landing, BookSize, BookClass)
                .Hold(0.6, 120, 1, "book", landing, BookSize, BookClass);
            yield return StartWorld();
            _world.PlaceRobot(Start);
            _world.PlaceGoal(Goal);

            yield return RunUntil(Arrived, 8f, NeverInside(new Vector3(landing.x, 0f, landing.z), BookSize));

            Assert.That(Arrived(), Is.True, "state " + _world.Robot.State);
            Assert.That(_world.Robot.Navigator.PlanCount, Is.GreaterThan(1), "it re-planned when the book moved");
            Assert.That(_world.Robot.Navigator.PlanCount, Is.LessThan(40), "re-planning is bounded");
        }

        [UnityTest]
        public IEnumerator AFullBlockShowsBlockedAndTheRobotGoesOnWhenTheWayOpens()
        {
            _mock.Hold(0, 3.0, 1, "book", new Vector3(0f, 0.025f, 0f), WallSize, BookClass)
                .Slide(3.0, 3.6, 1, "book", new Vector3(0f, 0.025f, 0f), new Vector3(0f, 0.025f, 0.7f), WallSize, BookClass)
                .Hold(3.6, 120, 1, "book", new Vector3(0f, 0.025f, 0.7f), WallSize, BookClass);
            yield return StartWorld();
            yield return RunUntil(() => _field.ObstacleCount > 0, 2f);
            _world.PlaceRobot(Start);
            _world.PlaceGoal(Goal);

            yield return RunUntil(() => _world.Robot.State == RobotState.Blocked, 3f);
            Assert.That(_world.Robot.State, Is.EqualTo(RobotState.Blocked));
            yield return null; // the hint follows in LateUpdate, after coroutines resume
            Assert.That(_world.Hint, Does.Contain("blocked"));

            yield return RunUntil(Arrived, 12f);
            Assert.That(Arrived(), Is.True, "the wall moved away and the robot went on; state " + _world.Robot.State);
        }

        [UnityTest]
        public IEnumerator WhenTheDeskIsLostTheRobotStopsAndGoesOnWhenItIsBack()
        {
            yield return StartWorld();
            _world.PlaceRobot(Start);
            _world.PlaceGoal(Goal);
            yield return RunUntil(() => _world.Robot.transform.position.x > -0.35f, 3f);

            _mock.RemoveSurface(_mock.Now + 0.01, 1);
            yield return RunUntil(() => _world.Robot.State == RobotState.NoSurface, 2f);
            Assert.That(_world.Robot.State, Is.EqualTo(RobotState.NoSurface));
            var stoppedAt = _world.Robot.transform.position;
            yield return RunUntil(() => false, 0.5f);
            Assert.That(Vector3.Distance(_world.Robot.transform.position, stoppedAt), Is.LessThan(1e-4f), "it does not wander or fall");
            Assert.That(_world.Hint, Does.Contain("cannot see the desk"));

            _mock.Surface(_mock.Now + 0.01, 1, Vector3.zero, new Vector2(1.2f, 0.8f));
            yield return RunUntil(Arrived, 8f);
            Assert.That(Arrived(), Is.True);
        }

        [UnityTest]
        public IEnumerator AnObstacleThatIsLostOpensTheWay()
        {
            _mock.Hold(0, 2.0, 1, "book", new Vector3(0f, 0.025f, 0f), WallSize, BookClass).Lose(2.5, 1);
            yield return StartWorld();
            yield return RunUntil(() => _field.ObstacleCount > 0, 2f);
            _world.PlaceRobot(Start);
            _world.PlaceGoal(Goal);
            yield return RunUntil(() => _world.Robot.State == RobotState.Blocked, 2f);
            Assert.That(_world.Robot.State, Is.EqualTo(RobotState.Blocked));

            yield return RunUntil(Arrived, 10f);
            Assert.That(Arrived(), Is.True, "state " + _world.Robot.State);
        }

        [UnityTest]
        public IEnumerator ABookAppearingUnderTheRobotPushesItOutWithoutAJump()
        {
            yield return StartWorld();
            _world.PlaceRobot(new Vector3(-0.2f, 0f, 0.1f));
            _world.PlaceGoal(new Vector3(-0.2f, 0f, -0.3f));
            yield return RunUntil(Arrived, 4f);
            Assert.That(Arrived(), Is.True, "setup: standing still at the flag");

            // A book is put down where the robot stands.
            var at = _world.Robot.transform.position;
            var previous = at;
            var worstRatio = 0f;
            var hopped = false;
            Action<TinyRobot> watch = r =>
            {
                // Compared with how far walking can go in this frame: anything more would be a jump.
                var step = Vector3.Distance(r.transform.position, previous);
                worstRatio = Mathf.Max(worstRatio, step / (_config.Robot.Speed * Time.deltaTime + 1e-4f));
                previous = r.transform.position;
                hopped |= r.Animation == RobotAnimation.Jump;
            };

            // The book is in the field (two observations) before the robot is sent on: it is under the robot, not behind it.
            HoldBook(_mock.Now + 0.01, _mock.Now + 120, at, track: 2);
            yield return RunUntil(() => _field.ObstacleCount > 0, 2f, watch);
            Assert.That(_field.ObstacleCount, Is.GreaterThan(0), "setup: the book is in the field");
            _world.PlaceGoal(new Vector3(0.4f, 0f, 0.2f));
            yield return RunUntil(Arrived, 10f, watch);

            Assert.That(Arrived(), Is.True, "state " + _world.Robot.State);
            Assert.That(worstRatio, Is.LessThanOrEqualTo(1.01f), "never more than a frame's walk at a time");
            Assert.That(hopped, Is.True, "it hops off the book (a model animation; the robot itself stays on the desk)");
        }

        [UnityTest]
        public IEnumerator RepathingStaysBoundedWhileABookKeepsSlidingAcrossTheRoute()
        {
            // A book slides back and forth across the middle of the route for eight seconds.
            var a = new Vector3(0.1f, 0.02f, -0.3f);
            var b = new Vector3(0.1f, 0.02f, 0.3f);
            var t = 0.0;
            for (var i = 0; i < 8; i++, t += 1.0)
                _mock.Slide(t, t + 1.0, 1, "book", i % 2 == 0 ? a : b, i % 2 == 0 ? b : a, BookSize, BookClass);
            _mock.Hold(t, 120, 1, "book", a, BookSize, BookClass);

            // A slow robot, so it is still walking while the book moves.
            _config.Robot.Speed = 0.1f;
            yield return StartWorld();
            _world.PlaceRobot(Start);
            _world.PlaceGoal(Goal);
            var started = Time.timeAsDouble;
            yield return RunUntil(Arrived, 20f);

            Assert.That(Arrived(), Is.True, "state " + _world.Robot.State);
            var seconds = Time.timeAsDouble - started;
            var navigator = _world.Robot.Navigator;
            var bound = Mathf.CeilToInt((float)(seconds / _config.Robot.MinRepathInterval)) + 2;
            Assert.That(navigator.FieldChanges, Is.GreaterThan(2), "setup: the field kept changing");
            Assert.That(navigator.PlanCount, Is.LessThanOrEqualTo(bound), $"{navigator.PlanCount} plans in {seconds:F1} s for {navigator.FieldChanges} field changes");
        }

        [UnityTest]
        public IEnumerator ADetourIsWalkedFirstThenTheRobotGoesOnToTheFlag()
        {
            yield return StartWorld();
            _world.PlaceRobot(Start);
            _world.PlaceGoal(Goal);
            var detours = 0;
            var arrivals = 0;
            _world.DetourReached += _ => detours++;
            _world.RobotArrived += () => arrivals++;

            var side = new Vector3(-0.2f, 0f, 0.25f);
            Assert.That(_world.SendRobotTo(side), Is.True);
            yield return RunUntil(() => detours > 0, 6f);
            Assert.That(detours, Is.EqualTo(1));
            Assert.That(arrivals, Is.EqualTo(0), "a detour point is not the flag");
            Assert.That(RobotNavigator.HorizontalDistance(_world.RobotPosition, side), Is.LessThan(0.06f));
            Assert.That(_world.IsDetouring, Is.False);

            yield return RunUntil(() => arrivals > 0, 8f);
            Assert.That(arrivals, Is.EqualTo(1));
            Assert.That(RobotNavigator.HorizontalDistance(_world.RobotPosition, Goal), Is.LessThan(0.06f));
        }

        [UnityTest]
        public IEnumerator LostTrackingFreezesTheRobotAndItResumes()
        {
            yield return StartWorld();
            _world.PlaceRobot(Start);
            _world.PlaceGoal(Goal);
            yield return RunUntil(() => _world.Robot.transform.position.x > -0.35f, 3f);

            _session.Status = SessionStatus.Limited;
            yield return null;
            yield return null;
            var frozenAt = _world.Robot.transform.position;
            yield return RunUntil(() => false, 0.5f);
            Assert.That(_world.Robot.State, Is.EqualTo(RobotState.Paused));
            Assert.That(Vector3.Distance(_world.Robot.transform.position, frozenAt), Is.LessThan(1e-4f));
            Assert.That(_world.Hint, Does.Contain("Tracking lost"));

            _session.Status = SessionStatus.Tracking;
            yield return RunUntil(Arrived, 8f);
            Assert.That(Arrived(), Is.True);
        }

        [UnityTest]
        public IEnumerator ARobotOrFlagOnAnObjectIsRefused()
        {
            HoldBook(0, 120, Vector3.zero);
            yield return StartWorld();
            yield return RunUntil(() => _field.ObstacleCount > 0, 2f);

            Assert.That(_world.PlaceRobot(Vector3.zero), Is.False);
            Assert.That(_world.Hint, Does.Contain("free desk space"));
            Assert.That(_world.HasRobot, Is.False);
            Assert.That(_world.PlaceRobot(Start), Is.True);
            Assert.That(_world.PlaceGoal(new Vector3(0.02f, 0f, 0.02f)), Is.False);
            Assert.That(_world.HasGoal, Is.False);
        }

        [UnityTest]
        public IEnumerator ResetAndTeardownLeaveNothingBehind()
        {
            yield return StartWorld();
            Assert.That(_input.Subscribers, Is.EqualTo(1));
            _world.PlaceRobot(Start);
            _world.PlaceGoal(Goal);
            yield return null;

            _world.ResetWorld();
            yield return null;
            Assert.That(_world.HasRobot, Is.False);
            Assert.That(Object.FindObjectsByType<TinyRobot>(FindObjectsSortMode.None), Is.Empty);
            Assert.That(_world.Hint, Does.Contain("put the robot down"));

            _world.PlaceRobot(Start);
            _world.PlaceGoal(Goal);
            yield return null;
            Assert.That(ObstacleListeners(), Is.EqualTo(1), "the robot listens to the field's change event");
            _host.SetActive(false);
            yield return null;
            Assert.That(_input.Subscribers, Is.EqualTo(0));
            Assert.That(ObstacleListeners(), Is.EqualTo(0), "nothing listens to the field after teardown");
            Assert.That(Object.FindObjectsByType<TinyRobot>(FindObjectsInactive.Include, FindObjectsSortMode.None), Is.Empty);
            Assert.That(GameObject.Find("GoalFlag"), Is.Null);
        }

        // ---- S7-T02: the level ----

        TinyWorldMission AddMission(float resultsDelay = 0.1f)
        {
            _host.SetActive(false);
            var mission = _host.AddComponent<TinyWorldMission>();
            mission.SetController(_world);
            mission.ResultsDelay = resultsDelay;
            _host.SetActive(true);
            return mission;
        }

        [UnityTest]
        public IEnumerator TheLevelCollectsEveryCellAroundABookAndEndsWithThreeStars()
        {
            HoldBook(0, 120, Vector3.zero);
            var results = new ModeResults();
            Services.Current.Register(results);
            yield return StartWorld();
            yield return RunUntil(() => _field.ObstacleCount > 0, 2f);
            var mission = AddMission();
            yield return null;

            Assert.That(_world.PlaceRobot(Start), Is.True);
            Assert.That(_world.PlaceGoal(Goal), Is.True);
            yield return null;
            Assert.That(mission.Level.Phase, Is.EqualTo(TinyWorldPhase.Playing));
            Assert.That(mission.Level.PickupTotal, Is.EqualTo(3));
            Assert.That(_world.PlacementEnabled, Is.False, "taps no longer move the flag during the level");
            Assert.That(mission.Status, Does.StartWith("Energy 0/3"));

            yield return RunUntil(() => mission.Level.Phase == TinyWorldPhase.Finished, 25f, NeverInside(Vector3.zero, BookSize));
            Assert.That(mission.Level.Phase, Is.EqualTo(TinyWorldPhase.Finished), "robot state " + _world.Robot.State);
            Assert.That(mission.Level.Collected, Is.EqualTo(3));
            Assert.That(mission.Level.Stars, Is.EqualTo(3));
            Assert.That(Vector3.Distance(_world.RobotPosition, Goal), Is.LessThan(0.08f), "the level ends at the flag");

            yield return new WaitForSeconds(0.3f);
            Assert.That(results.Headline, Does.Contain("made it"));
            Assert.That(results.Details, Does.Contain("Energy  3/3"));
        }

        [UnityTest]
        public IEnumerator TapsAreIgnoredWhileMarkingObjects()
        {
            var marking = new MarkingState();
            Services.Current.Register(marking);
            yield return StartWorld();
            var before = _world.Hint;

            marking.Set(true);
            _input.Tap(new Vector2(100f, 100f));
            Assert.That(_world.Hint, Is.EqualTo(before), "a tap while marking is not a Tiny World tap");

            marking.Set(false);
            _input.Tap(new Vector2(100f, 100f));
            Assert.That(_world.Hint, Does.Contain("No desk"), "without marking, the tap reaches Tiny World (no plane provider in this test)");
        }

        [UnityTest]
        public IEnumerator ResetDuringTheLevelReturnsToSetup()
        {
            yield return StartWorld();
            var mission = AddMission();
            _world.PlaceRobot(Start);
            _world.PlaceGoal(Goal);
            yield return null;
            Assert.That(mission.Level.Phase, Is.EqualTo(TinyWorldPhase.Playing));
            Assert.That(GameObject.Find("EnergyCell0"), Is.Not.Null);

            mission.ResetLevel();
            _world.ResetWorld();
            yield return null;
            Assert.That(mission.Level.Phase, Is.EqualTo(TinyWorldPhase.Setup));
            Assert.That(_world.PlacementEnabled, Is.True);
            Assert.That(GameObject.Find("EnergyCell0"), Is.Null);
            Assert.That(mission.Status, Is.Empty);
        }
    }
}
