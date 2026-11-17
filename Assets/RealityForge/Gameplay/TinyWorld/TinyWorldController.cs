using System;
using RealityForge.Core;
using RealityForge.Interaction;
using RealityForge.Navigation;
using UnityEngine;

namespace RealityForge.Gameplay.TinyWorld
{
    /// <summary>
    /// Tiny World (S4-T03): the player taps the desk to put the robot down, then taps where the goal flag goes, and
    /// the robot walks there around real objects. Tapping again moves the flag. It tells the player what is going on
    /// in one line: walking, blocked, no desk, tracking lost, arrived. Uses only IInteractionInput, IPlaneProvider and
    /// INavigationField. A mission (S4-T04) turns tap placement off and drives the same public methods.
    /// </summary>
    [DefaultExecutionOrder(110)]
    public sealed class TinyWorldController : MonoBehaviour
    {
        [SerializeField] TinyWorldConfig _config;

        IInteractionInput _input;
        TinyRobot _robot;
        Transform _goal;
        RobotState _shownState = (RobotState)(-1);
        PathResult _shownResult = (PathResult)(-1);
        string _hint = string.Empty;
        bool _detouring;
        Vector3 _detourTarget;

        /// <summary>Raised after anything the hint line shows has changed.</summary>
        public event Action Changed;

        /// <summary>The robot reached the flag (not a detour point).</summary>
        public event Action RobotArrived;

        /// <summary>The robot reached the point it was sent to with <see cref="SendRobotTo"/>.</summary>
        public event Action<Vector3> DetourReached;

        /// <summary>The robot's state changed, for example to Blocked.</summary>
        public event Action<RobotState> RobotStateChanged;

        public TinyWorldConfig Config => _config;
        public TinyRobot Robot => _robot;
        public bool HasRobot => _robot != null;
        public bool HasGoal => _goal != null;
        public Vector3 GoalPosition => _goal != null ? _goal.position : Vector3.zero;
        public Vector3 RobotPosition => _robot != null ? _robot.Navigator.Position : Vector3.zero;
        public string Hint => _hint;

        /// <summary>True while the robot walks to a detour point before going on to the flag.</summary>
        public bool IsDetouring => _detouring;

        public Vector3 DetourTarget => _detourTarget;

        /// <summary>When false, taps on the desk are ignored (a mission handles taps itself).</summary>
        public bool PlacementEnabled { get; set; } = true;

        /// <summary>For tests: sets what the scene would otherwise serialize. Call before enabling.</summary>
        public void Configure(TinyWorldConfig config) => _config = config;

        void OnEnable()
        {
            SetHint(DefaultHint());
            ConnectInput();
        }

        void OnDisable()
        {
            if (_input != null) _input.Gesture -= OnGesture;
            _input = null;
            ResetWorld();
        }

        // After the robot's Update, so the hint and the events describe this frame's state.
        void LateUpdate()
        {
            ConnectInput();
            if (_robot == null) return;
            var state = _robot.State;
            var detourEnded = false;
            if (state == RobotState.Arrived && _detouring)
            {
                // A detour point is not the end of the trip: report it and walk on to the flag.
                _detouring = false;
                if (_goal != null) _robot.Navigator.SetGoal(_goal.position);
                Log.Info(LogCategory.Game, $"tiny world robot reached detour point {_detourTarget.ToString("F2")}");
                DetourReached?.Invoke(_detourTarget);
                state = _robot.State;
                detourEnded = true;
            }

            var result = _robot.Navigator.LastResult;
            if (state == _shownState && (state != RobotState.Blocked || result == _shownResult)) return;
            var previous = _shownState;
            _shownState = state;
            _shownResult = result;
            Log.Info(LogCategory.Game, $"tiny world robot {state} ({result})");
            if (state == RobotState.Arrived && previous != RobotState.Arrived && !detourEnded) RobotArrived?.Invoke();
            RobotStateChanged?.Invoke(state);
            SetHint(DefaultHint());
        }

        // ---- Placement ----

        /// <summary>Puts the robot on the desk at the point, or moves it there. False when the point is not free desk.</summary>
        public bool PlaceRobot(Vector3 position)
        {
            if (!IsFree(position))
            {
                SetHint($"Put the robot on free {PlaySpace.Surface} space, not on an object.");
                return false;
            }

            if (_robot == null) _robot = CreateRobot(position);
            else _robot.Navigator.Warp(position);
            if (_detouring) _robot.Navigator.SetGoal(_detourTarget);
            else if (_goal != null) _robot.Navigator.SetGoal(_goal.position);
            Log.Info(LogCategory.Game, $"tiny world robot placed at {position.ToString("F2")}");
            Sounds.Play(SoundId.Place);
            SetHint(DefaultHint());
            return true;
        }

        /// <summary>Puts the goal flag at the point, or moves it, and sends the robot there.</summary>
        public bool PlaceGoal(Vector3 position)
        {
            if (!IsFree(position))
            {
                SetHint($"Put the flag on free {PlaySpace.Surface} space, not on an object.");
                return false;
            }

            if (_goal == null) _goal = CreateGoal(position);
            else _goal.position = position;
            if (_robot != null && !_detouring) _robot.Navigator.SetGoal(position);
            Log.Info(LogCategory.Game, $"tiny world goal placed at {position.ToString("F2")}");
            Sounds.Play(SoundId.Place);
            SetHint(DefaultHint());
            return true;
        }

        /// <summary>
        /// Sends the robot to a point first, for example to pick something up, then on to the flag. Replaces an earlier
        /// detour. False without a robot.
        /// </summary>
        public bool SendRobotTo(Vector3 position)
        {
            if (_robot == null) return false;
            _detouring = true;
            _detourTarget = position;
            _robot.Navigator.SetGoal(position);
            Log.Info(LogCategory.Game, $"tiny world robot sent to {position.ToString("F2")}");
            SetHint(DefaultHint());
            return true;
        }

        /// <summary>Drops the detour; the robot heads for the flag again (or stops when there is none).</summary>
        public void CancelDetour()
        {
            if (!_detouring) return;
            _detouring = false;
            if (_robot == null) return;
            if (_goal != null) _robot.Navigator.SetGoal(_goal.position);
            else _robot.Navigator.ClearGoal();
        }

        /// <summary>Removes the robot and the flag. AR and the real objects stay.</summary>
        public void ResetWorld()
        {
            if (_robot != null) Destroy(_robot.gameObject);
            if (_goal != null) Destroy(_goal.gameObject);
            _robot = null;
            _goal = null;
            _detouring = false;
            _shownState = (RobotState)(-1);
            _shownResult = (PathResult)(-1);
            SetHint(DefaultHint());
        }

        /// <summary>A tap: the first places the robot, later ones place or move the flag.</summary>
        public bool TapAt(Vector2 screenPoint)
        {
            if (!PlacementEnabled) return false;
            if (!TryDeskPoint(screenPoint, out var point))
            {
                SetHint($"No {PlaySpace.Surface} there yet. Scan the {PlaySpace.Surface} slowly, then tap it.");
                return false;
            }

            return _robot == null ? PlaceRobot(point) : PlaceGoal(point);
        }

        /// <summary>Where a screen point meets the desk. False when no desk is known there yet.</summary>
        public bool TryDeskPoint(Vector2 screenPoint, out Vector3 point)
        {
            var planes = Get<IPlaneProvider>();
            if (planes != null && planes.TryRaycast(screenPoint, out var hit))
            {
                point = hit.Pose.position;
                return true;
            }

            point = default;
            return false;
        }

        /// <summary>True when the robot or the flag may stand at the point: free desk, or any point before the desk is known.</summary>
        public bool IsFree(Vector3 position)
        {
            var field = Get<INavigationField>();

            // Before the field knows the desk, any desk point is accepted; the robot waits for the desk.
            return field == null || !field.IsReady || field.IsWalkable(position);
        }

        // ---- Gestures ----

        void OnGesture(InteractionEvent e)
        {
            if (e.Kind != GestureKind.Select) return;

            // While the player marks real objects, taps belong to the Mark object tool (S7-T02).
            var marking = Get<MarkingState>();
            if (marking != null && marking.Active) return;
            var flow = Get<AppFlow>();
            if (flow != null && flow.State != AppState.ModePlaying) return;
            TapAt(e.Position);
        }

        void ConnectInput()
        {
            var input = Get<IInteractionInput>();
            if (ReferenceEquals(input, _input)) return;
            if (_input != null) _input.Gesture -= OnGesture;
            _input = input;
            if (_input != null) _input.Gesture += OnGesture;
        }

        // ---- Objects ----

        TinyRobot CreateRobot(Vector3 position)
        {
            GameObject go;
            if (_config != null && _config.RobotPrefab != null) go = Instantiate(_config.RobotPrefab, position, Quaternion.identity, transform);
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(transform, false);
            }

            go.name = "Robot";
            var robot = go.GetComponent<TinyRobot>();
            if (robot == null) robot = go.AddComponent<TinyRobot>();
            robot.Begin(_config != null ? _config.Robot : new RobotTuning(), position);
            return robot;
        }

        Transform CreateGoal(Vector3 position)
        {
            GameObject go;
            if (_config != null && _config.GoalPrefab != null) go = Instantiate(_config.GoalPrefab, position, Quaternion.identity, transform);
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(transform, false);
                go.transform.localScale = new Vector3(0.01f, 0.04f, 0.01f);
                go.transform.position = position;
            }

            go.name = "GoalFlag";
            return go.transform;
        }

        // ---- Hints ----

        void SetHint(string hint)
        {
            _hint = hint ?? string.Empty;
            Changed?.Invoke();
        }

        string DefaultHint()
        {
            if (_robot == null) return $"Tap the {PlaySpace.Surface} to put the robot down.";
            if (_goal == null && !_detouring) return $"Tap the {PlaySpace.Surface} where the robot should go.";
            switch (_robot.State)
            {
                case RobotState.Walking: return "The robot is on its way.";
                case RobotState.Blocked:
                    return _robot.Navigator.LastResult == PathResult.GoalBlocked
                        ? "Something stands where the robot wants to go. Move it, or pick another spot."
                        : "The way is blocked. Move a real object to open a path.";
                case RobotState.NoSurface: return $"The robot cannot see the {PlaySpace.Surface}. Scan the {PlaySpace.Surface} slowly.";
                case RobotState.Paused: return $"Tracking lost. Hold the phone still and look at the {PlaySpace.Surface}.";
                case RobotState.Arrived: return "The robot reached the flag! Tap to move the flag.";
                default: return $"Tap the {PlaySpace.Surface} to move the flag.";
            }
        }

        static T Get<T>() where T : class => Services.Current.TryGet<T>(out var service) ? service : null;
    }
}
