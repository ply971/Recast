using RealityForge.Core;
using RealityForge.Navigation;
using UnityEngine;

namespace RealityForge.Gameplay.TinyWorld
{
    /// <summary>
    /// The Tiny World robot in the scene (S4-T03). Runs a RobotNavigator every frame, keeps the robot on the desk,
    /// freezes it while AR tracking is lost or the game is paused, and shows its state: a coloured beacon above its
    /// head (red blocked, yellow no desk, orange paused) and its route on the desk. Procedural idle, walk, jump and
    /// goal animations. Nothing here detects or tracks anything; it only asks the navigation field.
    /// </summary>
    [DefaultExecutionOrder(120)]
    public sealed class TinyRobot : MonoBehaviour
    {
        static readonly Color RouteColor = new Color(0.2f, 0.75f, 1f, 0.9f);
        static readonly Color BlockedColor = new Color(1f, 0.25f, 0.2f, 0.9f);
        static readonly Color NoDeskColor = new Color(1f, 0.85f, 0.2f, 1f);
        static readonly Color PausedColor = new Color(1f, 0.55f, 0.1f, 1f);
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        const float RouteLift = 0.004f;
        const float JumpSeconds = 0.5f;
        const float JumpHeight = 0.05f;

        /// <summary>How fast the robot follows a change of the desk height, in meters per second. Slow, so no pop.</summary>
        const float SettleSpeed = 0.1f;

        [SerializeField] Transform _model;
        [SerializeField] Renderer _beacon;
        [SerializeField] LineRenderer _route;

        RobotNavigator _navigator;
        MaterialPropertyBlock _block;
        System.Action _onPushOut;
        float _jumpStart = -10f;
        float _animTime;
        float _settleY;
        bool _hasSettle;

        public RobotNavigator Navigator => _navigator;
        public RobotState State => _navigator?.State ?? RobotState.Idle;

        /// <summary>True while a jump animation plays.</summary>
        public bool Jumping => Time.time - _jumpStart < JumpSeconds;

        /// <summary>The animation showing now.</summary>
        public RobotAnimation Animation => RobotAnimationRules.Select(State, Jumping);

        /// <summary>Sets up the robot at a position. Called by the mode controller after it creates the robot.</summary>
        public void Begin(RobotTuning tuning, Vector3 position, Transform model = null, Renderer beacon = null, LineRenderer route = null)
        {
            if (model != null) _model = model;
            if (beacon != null) _beacon = beacon;
            if (route != null) _route = route;
            Release();
            _navigator = new RobotNavigator(tuning, position);
            _onPushOut ??= PlayJump;
            _navigator.PushOutStarted += _onPushOut;
            transform.localScale = Vector3.one * Mathf.Max(0.1f, tuning?.Scale ?? 1f);
            transform.SetPositionAndRotation(position, Quaternion.identity);
            _hasSettle = false;
            Apply();
        }

        /// <summary>A hop, for stepping off an obstacle and for jump pads. Visual only; the route is unchanged.</summary>
        public void PlayJump() => _jumpStart = Time.time;

        void Update()
        {
            if (_navigator == null) return;
            _navigator.SetField(Get<INavigationField>());
            _navigator.Tick(Time.timeAsDouble, Time.deltaTime, CanMove());
            Settle();
            Apply();
        }

        // The navigator listens to the field's change event; stop that when the robot goes away.
        void OnDisable() => _navigator?.SetField(null);

        void OnDestroy() => Release();

        void Release()
        {
            if (_navigator == null) return;
            _navigator.SetField(null);
            if (_onPushOut != null) _navigator.PushOutStarted -= _onPushOut;
        }

        /// <summary>Tracking is good and the game is running. Without an AR session (tests) the robot may move.</summary>
        static bool CanMove()
        {
            var flow = Get<AppFlow>();
            if (flow != null && flow.State != AppState.ModePlaying) return false;
            var session = Get<ISessionProvider>();
            return session == null || session.Status == SessionStatus.Tracking;
        }

        /// <summary>Keeps the robot standing on the desk as AR refines the desk's height, without jumps.</summary>
        void Settle()
        {
            if (_navigator.State == RobotState.Paused) return;
            var planes = Get<IPlaneProvider>();
            if (planes == null || !planes.TryGetSupportPlane(out var plane)) return;
            var p = _navigator.Position;
            var ray = new Ray(p + Vector3.up, Vector3.down);
            if (!plane.Raycast(ray, out var distance)) return;
            var target = ray.GetPoint(distance).y;
            if (!_hasSettle)
            {
                _settleY = p.y;
                _hasSettle = true;
            }

            _settleY = Mathf.MoveTowards(_settleY, target, SettleSpeed * Time.deltaTime);
            if (Mathf.Abs(_settleY - p.y) > 1e-4f) _navigator.SettleOnto(_settleY);
        }

        void Apply()
        {
            transform.SetPositionAndRotation(_navigator.Position, Quaternion.Euler(0f, _navigator.Yaw, 0f));
            Animate();
            ShowState();
            ShowRoute();
        }

        void Animate()
        {
            if (_model == null) return;
            var animation = Animation;
            if (animation != RobotAnimation.Frozen) _animTime += Time.deltaTime;
            var offset = Vector3.zero;
            var tilt = 0f;
            var spin = 0f;
            switch (animation)
            {
                case RobotAnimation.Jump:
                    var u = (Time.time - _jumpStart) / JumpSeconds;
                    offset.y = 4f * JumpHeight * u * (1f - u);
                    break;
                case RobotAnimation.Walk:
                    offset.y = Mathf.Abs(Mathf.Sin(_animTime * 14f)) * 0.006f;
                    tilt = Mathf.Sin(_animTime * 14f) * 6f;
                    break;
                case RobotAnimation.Goal:
                    offset.y = Mathf.Abs(Mathf.Sin(_animTime * 9f)) * 0.02f;
                    spin = _animTime * 360f;
                    break;
                case RobotAnimation.Frozen:
                    break;
                default:
                    offset.y = (Mathf.Sin(_animTime * 2.5f) + 1f) * 0.002f;
                    break;
            }

            _model.localPosition = offset;
            _model.localRotation = Quaternion.Euler(0f, spin, tilt);
        }

        void ShowState()
        {
            if (_beacon == null) return;
            Color color;
            switch (State)
            {
                case RobotState.Blocked: color = BlockedColor; break;
                case RobotState.NoSurface: color = NoDeskColor; break;
                case RobotState.Paused: color = PausedColor; break;
                default: color = Color.clear; break;
            }

            var visible = color.a > 0f;
            if (_beacon.enabled != visible) _beacon.enabled = visible;
            if (!visible) return;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(BaseColorId, color);
            _beacon.SetPropertyBlock(_block);
        }

        void ShowRoute()
        {
            if (_route == null) return;
            var path = _navigator.Path;
            if (State == RobotState.Blocked && _navigator.HasGoal)
            {
                // Blocked: a red line straight to the goal shows where it wants to go and that it cannot.
                SetRouteColor(BlockedColor);
                _route.positionCount = 2;
                _route.SetPosition(0, _navigator.Position + Vector3.up * RouteLift);
                _route.SetPosition(1, _navigator.Goal + Vector3.up * RouteLift);
                _route.enabled = true;
                return;
            }

            if (path.Count < 2 || !_navigator.HasGoal || State != RobotState.Walking)
            {
                _route.enabled = false;
                return;
            }

            SetRouteColor(RouteColor);
            _route.positionCount = path.Count;
            for (var i = 0; i < path.Count; i++) _route.SetPosition(i, path[i] + Vector3.up * RouteLift);
            _route.enabled = true;
        }

        void SetRouteColor(Color c)
        {
            _route.startColor = c;
            _route.endColor = c;
        }

        static T Get<T>() where T : class => Services.Current.TryGet<T>(out var service) ? service : null;
    }
}
