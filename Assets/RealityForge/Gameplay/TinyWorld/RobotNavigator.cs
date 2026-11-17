using System;
using System.Collections.Generic;
using RealityForge.Navigation;
using UnityEngine;

namespace RealityForge.Gameplay.TinyWorld
{
    /// <summary>
    /// The Tiny World robot's movement as plain C#: plans with INavigationField, walks the path, re-plans when the
    /// field reports a change (rate limited), waits when blocked, steps out of obstacles that appear under it instead of
    /// jumping, and freezes when tracking is lost. It moves only along planned points on the walkable surface and
    /// only horizontally, so it never leaves the desk on its own and never falls. Driven by TinyRobot, or directly by
    /// tests. Call <see cref="SetField"/> with null on teardown so it stops listening to the field.
    /// </summary>
    public sealed class RobotNavigator
    {
        /// <summary>Extra slack on the arrive radius: a goal next to an obstacle is snapped to the nearest free cell.</summary>
        const float GoalSnapSlack = 0.03f;

        readonly RobotTuning _tuning;
        readonly List<Vector3> _path = new List<Vector3>(64);
        readonly Action<NavigationChange> _onFieldChanged;
        INavigationField _field;
        Vector3 _goal;
        int _next;
        int _plannedVersion = -1;
        double _lastPlan = double.NegativeInfinity;
        double _arrivedAt;
        bool _replanWanted = true;
        bool _fieldChanged;
        RobotState _beforePause = RobotState.Idle;

        public RobotNavigator(RobotTuning tuning, Vector3 position)
        {
            _tuning = tuning ?? new RobotTuning();
            _onFieldChanged = OnFieldChanged;
            Position = position;
        }

        public RobotTuning Tuning => _tuning;
        public RobotState State { get; private set; } = RobotState.Idle;
        public Vector3 Position { get; private set; }

        /// <summary>Heading in degrees around the vertical axis, Unity convention.</summary>
        public float Yaw { get; private set; }

        public bool HasGoal { get; private set; }
        public Vector3 Goal => _goal;
        public PathResult LastResult { get; private set; } = PathResult.NoSurface;

        /// <summary>How many paths were planned since the goal was set. Tests bound it.</summary>
        public int PlanCount { get; private set; }

        /// <summary>How many obstacle-changed events the field sent while this navigator listened.</summary>
        public int FieldChanges { get; private set; }

        /// <summary>True while stepping out of an obstacle that appeared under the robot.</summary>
        public bool PushingOut { get; private set; }

        /// <summary>The field it plans with, or null.</summary>
        public INavigationField Field => _field;

        /// <summary>Raised when the robot starts stepping out of an obstacle that appeared under it.</summary>
        public event Action PushOutStarted;

        /// <summary>The current route, start first. Empty when there is none.</summary>
        public IReadOnlyList<Vector3> Path => _path;

        /// <summary>Speed of the last tick, in meters per second. The animation uses it.</summary>
        public float CurrentSpeed { get; private set; }

        /// <summary>The field it plans with. Subscribes to its obstacle-changed event; null unsubscribes.</summary>
        public void SetField(INavigationField field)
        {
            if (ReferenceEquals(field, _field)) return;
            if (_field != null) _field.ObstaclesChanged -= _onFieldChanged;
            _field = field;
            if (_field != null) _field.ObstaclesChanged += _onFieldChanged;
            _replanWanted = true;
            _fieldChanged = true;
        }

        public void SetGoal(Vector3 goal)
        {
            _goal = goal;
            HasGoal = true;
            PlanCount = 0;
            _replanWanted = true;
            _fieldChanged = true;
            _lastPlan = double.NegativeInfinity;
            if (State == RobotState.Arrived || State == RobotState.Idle || State == RobotState.Blocked) State = RobotState.Walking;
            if (State == RobotState.Paused && (_beforePause == RobotState.Arrived || _beforePause == RobotState.Idle)) _beforePause = RobotState.Walking;
        }

        public void ClearGoal()
        {
            HasGoal = false;
            _path.Clear();
            PushingOut = false;
            if (State != RobotState.Paused) State = RobotState.Idle;
            else _beforePause = RobotState.Idle;
        }

        /// <summary>Puts the robot somewhere new, for example where the player placed it. Clears the route.</summary>
        public void Warp(Vector3 position)
        {
            Position = position;
            _path.Clear();
            PushingOut = false;
            _replanWanted = true;
            _fieldChanged = true;
            _lastPlan = double.NegativeInfinity;
        }

        /// <summary>Follows the desk height as AR refines it, without touching the route.</summary>
        public void SettleOnto(float height)
        {
            var p = Position;
            p.y = height;
            Position = p;
        }

        /// <summary>One step. <paramref name="canMove"/> is false while tracking is lost or the game is paused.</summary>
        public void Tick(double time, float dt, bool canMove)
        {
            CurrentSpeed = 0f;
            if (!canMove)
            {
                if (State != RobotState.Paused) _beforePause = State;
                State = RobotState.Paused;
                return;
            }

            if (State == RobotState.Paused)
            {
                // Things may have moved while frozen, so plan again before walking on.
                State = _beforePause;
                _replanWanted = true;
                _fieldChanged = true;
                _lastPlan = double.NegativeInfinity;
            }

            if (State == RobotState.Arrived)
            {
                if (time - _arrivedAt >= _tuning.ArriveSeconds) State = RobotState.Idle;
                return;
            }

            if (!HasGoal)
            {
                State = RobotState.Idle;
                return;
            }

            if (_field == null || !_field.IsReady)
            {
                _path.Clear();
                State = RobotState.NoSurface;
                LastResult = PathResult.NoSurface;
                PushingOut = false;
                _replanWanted = true;
                _fieldChanged = true;
                return;
            }

            // The event is the main trigger; the version check catches a change made before this navigator subscribed.
            if (_field.Version != _plannedVersion) _fieldChanged = true;
            if (_fieldChanged) _replanWanted = true;
            if (_replanWanted && CanPlan(time)) Plan(time);

            if (State == RobotState.Walking) Walk(time, dt);
        }

        void OnFieldChanged(NavigationChange change)
        {
            FieldChanges++;
            _fieldChanged = true;
            _replanWanted = true;
        }

        bool CanPlan(double time)
        {
            // A blocked robot only retries when the field changed; anything else may plan at the limited rate.
            if (State == RobotState.Blocked && !_fieldChanged) return false;
            if (State == RobotState.NoSurface) return true;
            return time - _lastPlan >= _tuning.MinRepathInterval || _path.Count == 0 && State != RobotState.Blocked;
        }

        void Plan(double time)
        {
            var result = _field.RequestPath(Position, _goal, _path);
            LastResult = result;
            if (result == PathResult.Budget) return;

            _lastPlan = time;
            _plannedVersion = _field.Version;
            _replanWanted = false;
            _fieldChanged = false;
            PlanCount++;
            var wasPushing = PushingOut;
            PushingOut = false;

            switch (result)
            {
                case PathResult.Found:
                    _next = _path.Count > 1 ? 1 : 0;
                    State = RobotState.Walking;
                    break;
                case PathResult.NoSurface:
                    _path.Clear();
                    State = RobotState.NoSurface;
                    break;
                case PathResult.StartBlocked:
                case PathResult.OutsideField:
                    // An obstacle appeared under the robot, or the desk edge moved past it: walk to free space.
                    if (TryFindFreeSpace(out var free))
                    {
                        _path.Clear();
                        _path.Add(Position);
                        _path.Add(free);
                        _next = 1;
                        PushingOut = true;
                        State = RobotState.Walking;
                        _replanWanted = true;
                        if (!wasPushing) PushOutStarted?.Invoke();
                    }
                    else
                    {
                        _path.Clear();
                        State = RobotState.Blocked;
                    }

                    break;
                default:
                    _path.Clear();
                    State = RobotState.Blocked;
                    break;
            }
        }

        void Walk(double time, float dt)
        {
            if (_path.Count == 0) return;
            var step = _tuning.Speed * Mathf.Max(0f, dt);
            var moved = 0f;
            var position = Position;
            while (step > 1e-6f && _next < _path.Count)
            {
                // Horizontal only: the desk height belongs to SettleOnto, so the robot never sinks or floats.
                var target = _path[_next];
                target.y = position.y;
                var to = target - position;
                var distance = to.magnitude;
                if (distance <= step)
                {
                    position = target;
                    step -= distance;
                    moved += distance;
                    _next++;
                    continue;
                }

                position += to / distance * step;
                moved += step;
                TurnToward(to, dt);
                step = 0f;
            }

            Position = position;
            CurrentSpeed = dt > 0f ? moved / dt : 0f;
            if (_next < _path.Count) return;

            if (PushingOut)
            {
                PushingOut = false;
                _path.Clear();
                _replanWanted = true;
                _fieldChanged = true;
                _lastPlan = double.NegativeInfinity;
                return;
            }

            if (HorizontalDistance(Position, _goal) <= _tuning.ArriveRadius + GoalSnapSlack)
            {
                State = RobotState.Arrived;
                _arrivedAt = time;
                HasGoal = false;
                _path.Clear();
                return;
            }

            // The path ended short of the goal: the goal is covered by an object and was snapped to the nearest free
            // cell. The robot is as close as it can get, so it waits there like a blocked robot until the field changes.
            // Planning again at once would give the same path every frame.
            _path.Clear();
            LastResult = PathResult.GoalBlocked;
            State = RobotState.Blocked;
        }

        /// <summary>Distance on the desk plane, ignoring height.</summary>
        public static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            var dx = a.x - b.x;
            var dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        void TurnToward(Vector3 direction, float dt)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-8f) return;
            var target = Quaternion.LookRotation(direction).eulerAngles.y;
            Yaw = Mathf.MoveTowardsAngle(Yaw, target, _tuning.TurnSpeed * dt);
        }

        /// <summary>The nearest walkable point on rings around the robot, within the push-out radius.</summary>
        bool TryFindFreeSpace(out Vector3 free)
        {
            const int Directions = 16;
            const float Ring = 0.01f;
            for (var r = Ring; r <= _tuning.PushOutRadius + 1e-4f; r += Ring)
            {
                for (var i = 0; i < Directions; i++)
                {
                    var angle = i * Mathf.PI * 2f / Directions;
                    var candidate = Position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * r;
                    if (!_field.IsWalkable(candidate)) continue;
                    free = candidate;
                    return true;
                }
            }

            free = Position;
            return false;
        }
    }
}
