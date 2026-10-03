using System;
using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace RealityForge.Interaction
{
    /// <summary>
    /// Reads touches (or the mouse in the editor) through the Input System. Remembers, for each finger, whether it
    /// went down over UI, so the UI keeps its own gestures.
    /// </summary>
    public sealed class InputSystemPointerSource : IPointerSource
    {
        const int MaxTracked = 4;

        readonly int[] _ids = new int[MaxTracked];
        readonly bool[] _overUi = new bool[MaxTracked];
        int _tracked;

        public InputSource Source { get; private set; } = InputSource.Touch;

        public int Read(PointerSample[] buffer)
        {
            var count = 0;
            var touch = Touchscreen.current;
            if (touch != null)
            {
                var touches = touch.touches;
                for (var i = 0; i < touches.Count && count < buffer.Length; i++)
                {
                    var t = touches[i];
                    if (!t.press.isPressed) continue;
                    var id = t.touchId.ReadValue();
                    buffer[count++] = new PointerSample { Id = id, Position = t.position.ReadValue(), StartedOverUi = OverUi(id, t.position.ReadValue()) };
                }

                if (count > 0) Source = InputSource.Touch;
            }

            var mouse = Mouse.current;
            if (count == 0 && mouse != null && mouse.leftButton.isPressed)
            {
                buffer[count++] = new PointerSample { Id = -1, Position = mouse.position.ReadValue(), StartedOverUi = OverUi(-1, mouse.position.ReadValue()) };
                Source = InputSource.Mouse;
            }

            Forget(buffer, count);
            return count;
        }

        /// <summary>Answers "over UI" once, when the pointer goes down, and keeps the answer for the whole press.</summary>
        bool OverUi(int id, Vector2 position)
        {
            for (var i = 0; i < _tracked; i++)
                if (_ids[i] == id) return _overUi[i];

            var over = RaycastUi(position);
            if (_tracked < MaxTracked)
            {
                _ids[_tracked] = id;
                _overUi[_tracked] = over;
                _tracked++;
            }

            return over;
        }

        readonly List<RaycastResult> _hits = new List<RaycastResult>(8);
        PointerEventData _pointerData;
        EventSystem _pointerDataOwner;

        // Asks the UI raycasters directly. IsPointerOverGameObject depends on the UI module having processed this
        // pointer already, which is not true yet on the frame the finger goes down.
        bool RaycastUi(Vector2 position)
        {
            var es = EventSystem.current;
            if (es == null) return false;
            if (_pointerData == null || _pointerDataOwner != es)
            {
                _pointerData = new PointerEventData(es);
                _pointerDataOwner = es;
            }

            _pointerData.Reset();
            _pointerData.position = position;
            _hits.Clear();
            es.RaycastAll(_pointerData, _hits);
            return _hits.Count > 0;
        }

        void Forget(PointerSample[] pressed, int count)
        {
            for (var i = _tracked - 1; i >= 0; i--)
            {
                var still = false;
                for (var j = 0; j < count; j++)
                    if (pressed[j].Id == _ids[i]) still = true;
                if (still) continue;
                _tracked--;
                _ids[i] = _ids[_tracked];
                _overUi[i] = _overUi[_tracked];
            }
        }
    }

    /// <summary>
    /// The one input service (S3-T05). Touch is always processed. When the Hand tracking setting is on and a hand
    /// provider works, hand gestures are added on top; if the hand is lost or the setting is switched off, touch simply
    /// keeps working. Registered as IInteractionInput for games and IInteractionStatus for settings and diagnostics.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class InteractionInput : MonoBehaviour, IInteractionInput, IInteractionStatus
    {
        [SerializeField] GestureSettings _gestures = new GestureSettings();

        readonly PointerSample[] _pointers = new PointerSample[2];
        readonly List<InteractionEvent> _events = new List<InteractionEvent>(16);
        TouchGestureRecognizer _touch;
        HandGestureFilter _hand;
        IPointerSource _source;
        IHandPoseProvider _handProvider;
        SettingsService _settings;
        bool _registered;

        public event Action<InteractionEvent> Gesture;

        /// <summary>How many listeners the Gesture event has. Leak tests compare it before and after a mode.</summary>
        public int SubscriberCount => Gesture?.GetInvocationList().Length ?? 0;

        public InputSource LastSource { get; private set; } = InputSource.Touch;
        public bool HandActive => _hand != null && _hand.Active;
        public bool HandTrackingSupported => _handProvider != null && _handProvider.IsSupported;
        public GestureSettings Settings => _gestures;

        public HandState HandState => _hand?.State(HandEnabled, HandTrackingSupported) ?? HandState.Off;

        bool HandEnabled => _settings != null && _settings.Current.handTrackingEnabled;

        void Awake() => EnsureInitialized();

        // Unity can recompile during Play, which re-runs OnEnable without Awake and clears non-serialized fields.
        void EnsureInitialized()
        {
            _touch ??= new TouchGestureRecognizer(_gestures);
            _hand ??= new HandGestureFilter(_gestures);
            _source ??= new InputSystemPointerSource();
        }

        void OnEnable()
        {
            EnsureInitialized();
            var services = Services.Current;
            services.TryGet(out _settings);
            if (_handProvider == null) services.TryGet(out _handProvider);
            services.Unregister<IInteractionInput>();
            services.Unregister<IInteractionStatus>();
            services.Register<IInteractionInput>(this);
            services.Register<IInteractionStatus>(this);
            _registered = true;
            var dpi = Screen.dpi;
            _touch.PixelScale = dpi > 1f ? dpi / 160f : 1f;
        }

        void OnDisable()
        {
            _touch?.Reset();
            _events.Clear();
            _hand?.Reset(Time.unscaledTimeAsDouble, _events);
            Dispatch();
            if (!_registered) return;
            var services = Services.Current;
            if (services.TryGet<IInteractionInput>(out var input) && ReferenceEquals(input, this)) services.Unregister<IInteractionInput>();
            if (services.TryGet<IInteractionStatus>(out var status) && ReferenceEquals(status, this)) services.Unregister<IInteractionStatus>();
            _registered = false;
        }

        /// <summary>Replaces where touches come from. Tests pass a SimulatedPointerSource.</summary>
        public void SetPointerSource(IPointerSource source)
        {
            _source = source;
            _touch?.Reset();
        }

        public void SetHandProvider(IHandPoseProvider provider) => _handProvider = provider;

        void Update() => Tick(Time.unscaledTimeAsDouble);

        /// <summary>Processes one frame of input. Update calls it; tests may call it with their own clock.</summary>
        public void Tick(double time)
        {
            EnsureInitialized();
            _events.Clear();
            var count = _source != null ? _source.Read(_pointers) : 0;
            _touch.Feed(_pointers, count, time, _source?.Source ?? InputSource.Touch, _events);

            if (HandEnabled && HandTrackingSupported)
            {
                var has = _handProvider.TryGetPose(out var pose);
                _hand.Feed(has, pose, time, _events);
            }
            else if (_hand.Active || _hand.Grabbing)
            {
                _hand.Reset(time, _events);
            }

            Dispatch();
        }

        void Dispatch()
        {
            for (var i = 0; i < _events.Count; i++)
            {
                var e = _events[i];
                if (e.Kind != GestureKind.Point && e.Kind != GestureKind.Cancel) LastSource = e.Source;
                Gesture?.Invoke(e);
            }

            _events.Clear();
        }

        public string Describe()
        {
            switch (HandState)
            {
                case HandState.Off: return "input " + LastSource + ", hand off";
                case HandState.Unavailable: return "input " + LastSource + ", hand not available";
                case HandState.Searching: return "input " + LastSource + ", hand searching";
                case HandState.Grabbing: return "input " + LastSource + ", hand grab " + _hand.Confidence.ToString("0.00");
                default: return "input " + LastSource + ", hand " + _hand.Confidence.ToString("0.00");
            }
        }
    }
}
