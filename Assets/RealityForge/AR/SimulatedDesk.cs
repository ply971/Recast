using System;
using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RealityForge.AR
{
    /// <summary>
    /// A desk without a phone (S7-T05): stands in for the AR session, the desk plane, the camera, the camera
    /// permission and the marker cards, so the real app runs in the editor with the mouse. Everything after the AR
    /// providers is the real code: world model, proxies, navigation, the modes and the UI. The AR rig switches to it
    /// when <see cref="Requested"/> is set (RealityForge > Play With Simulated Desk, or a test).
    /// <para>
    /// The desk is 1.2 m by 0.8 m, its top at y = 0, centred on the origin. Four virtual marker cards lie on top of
    /// virtual objects (grey boxes); a card's block is as tall as its box, exactly like a printed card on a real box.
    /// Controls: left click taps; right drag orbits the camera, the wheel zooms; 1 to 4 select a card, the arrow keys
    /// move it, Q and E turn it, H hides or shows it (a hidden card is a card the camera lost), PageUp and PageDown
    /// change its box height.
    /// </para>
    /// <para>Simulation is never device evidence: real tracking, lighting and printed cards still need the phone.</para>
    /// </summary>
    public sealed class SimulatedDesk : MonoBehaviour, ISessionProvider, IPlaneProvider, ICameraProvider, ICameraPermission, IImageMarkerProvider
    {
        public const float DeskWidth = 1.2f;
        public const float DeskDepth = 0.8f;
        public const float CardSize = 0.09f;
        const float MoveSpeed = 0.25f;
        const float TurnSpeed = 90f;

        /// <summary>The rig uses the simulated desk instead of AR Foundation. Set before a mode scene loads.</summary>
        public static bool Requested { get; set; }

        /// <summary>One virtual card on a virtual object.</summary>
        public sealed class Card
        {
            public string Name;

            /// <summary>Where the object stands on the desk (its foot, at desk height).</summary>
            public Vector3 Base;

            public float Yaw;

            /// <summary>Height of the object the card lies on. Zero: the card lies on the desk itself.</summary>
            public float ObjectHeight;

            /// <summary>The camera sees the card. A hidden card stays known to the game, like a real lost card.</summary>
            public bool Visible;

            internal Transform View;
            internal Transform Box;
        }

        readonly List<Card> _cards = new List<Card>
        {
            new Card { Name = "Card A", Base = new Vector3(0f, 0f, 0.02f), Yaw = 0f, ObjectHeight = 0.08f, Visible = true },
            new Card { Name = "Card B", Base = new Vector3(-0.3f, 0f, 0.22f), Yaw = 30f, ObjectHeight = 0.12f, Visible = true },
            new Card { Name = "Card C", Base = new Vector3(0.3f, 0f, -0.22f), Yaw = -20f, ObjectHeight = 0.05f, Visible = false },
            new Card { Name = "Card D", Base = new Vector3(0.35f, 0f, 0.25f), Yaw = 0f, ObjectHeight = 0.2f, Visible = false },
        };

        Camera _camera;
        Transform _visuals;
        float _orbitYaw;
        float _orbitPitch = 42f;
        float _orbitDistance = 0.85f;
        int _selected;

        public event Action<SessionStatus> StatusChanged;
        public event Action PlanesChanged;

        public IReadOnlyList<Card> Cards => _cards;

        /// <summary>For tests: the camera the taps are aimed with.</summary>
        public Camera View => _camera;

        // ---- Setup ----

        /// <summary>Uses this camera and builds the desk and card visuals. The rig calls it once.</summary>
        public void Begin(Camera camera)
        {
            _camera = camera;
            if (_camera != null)
            {
                // No AR device drives the camera here; the pose driver would fight the orbit.
                foreach (var b in _camera.GetComponents<Behaviour>())
                    if (b != null && b.GetType().Name == "TrackedPoseDriver") b.enabled = false;
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = new Color(0.16f, 0.18f, 0.22f);
                _camera.nearClipPlane = 0.02f;
            }

            BuildVisuals();
            PlaceCamera();
            Log.Info(LogCategory.AR, "simulated desk running: no AR device, virtual desk and marker cards");
            StatusChanged?.Invoke(SessionStatus.Tracking);
            PlanesChanged?.Invoke();
        }

        void OnDestroy()
        {
            if (_visuals != null) Destroy(_visuals.gameObject);
        }

        /// <summary>Moves, turns, raises or hides a card, as a hand would. For the controls and for tests.</summary>
        public void SetCard(int index, Vector3 basePoint, float yaw, float objectHeight, bool visible)
        {
            if (index < 0 || index >= _cards.Count) return;
            var c = _cards[index];
            c.Base = new Vector3(basePoint.x, 0f, basePoint.z);
            c.Yaw = yaw;
            c.ObjectHeight = Mathf.Clamp(objectHeight, 0f, 0.5f);
            c.Visible = visible;
            SyncCard(c);
        }

        // ---- ISessionProvider ----

        public SessionStatus Status => SessionStatus.Tracking;
        public LimitedReason Reason => LimitedReason.None;

        public void Begin()
        {
        }

        public void End()
        {
        }

        public void ResetSession() => PlaceCamera();

        // ---- IPlaneProvider ----

        public int PlaneCount => 1;

        public bool TryRaycast(Vector2 screenPoint, out PlaneHit hit)
        {
            hit = default;
            if (_camera == null) return false;
            var ray = _camera.ScreenPointToRay(screenPoint);
            if (!new Plane(Vector3.up, 0f).Raycast(ray, out var distance)) return false;
            var point = ray.GetPoint(distance);
            if (Mathf.Abs(point.x) > DeskWidth * 0.5f || Mathf.Abs(point.z) > DeskDepth * 0.5f) return false;
            hit = new PlaneHit { Pose = new Pose(point, Quaternion.identity), Distance = distance, PlaneId = "simulated-desk" };
            return true;
        }

        public bool TryGetSupportPlane(out Plane plane)
        {
            plane = new Plane(Vector3.up, 0f);
            return true;
        }

        // ---- ICameraProvider ----

        public bool HasCamera => _camera != null;
        public Transform CameraTransform => _camera != null ? _camera.transform : null;

        // ---- ICameraPermission ----

        public CameraPermissionState State => CameraPermissionState.Granted;

        public void Refresh()
        {
        }

        public void Request(Action<CameraPermissionState> done) => done?.Invoke(CameraPermissionState.Granted);

        public void OpenAppSettings()
        {
        }

        // ---- IImageMarkerProvider ----

        public void GetMarkers(List<MarkerSighting> results)
        {
            foreach (var c in _cards)
            {
                var forward = Quaternion.Euler(0f, c.Yaw, 0f) * Vector3.forward;
                results.Add(new MarkerSighting
                {
                    Name = c.Name,
                    Position = c.Base + Vector3.up * c.ObjectHeight,
                    Rotation = Quaternion.LookRotation(forward, Vector3.up),
                    Size = new Vector2(CardSize, CardSize),
                    IsTracking = c.Visible,
                });
            }
        }

        // ---- Controls ----

        void Update()
        {
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed)
                {
                    var delta = mouse.delta.ReadValue();
                    _orbitYaw += delta.x * 0.25f;
                    _orbitPitch = Mathf.Clamp(_orbitPitch - delta.y * 0.25f, 10f, 85f);
                    PlaceCamera();
                }

                var scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    _orbitDistance = Mathf.Clamp(_orbitDistance * (scroll > 0f ? 0.9f : 1.1f), 0.3f, 2f);
                    PlaceCamera();
                }
            }

            var keys = Keyboard.current;
            if (keys == null) return;
            if (keys.digit1Key.wasPressedThisFrame) _selected = 0;
            if (keys.digit2Key.wasPressedThisFrame) _selected = 1;
            if (keys.digit3Key.wasPressedThisFrame) _selected = 2;
            if (keys.digit4Key.wasPressedThisFrame) _selected = 3;

            var card = _cards[_selected];
            var move = Vector3.zero;
            if (keys.leftArrowKey.isPressed) move.x -= 1f;
            if (keys.rightArrowKey.isPressed) move.x += 1f;
            if (keys.upArrowKey.isPressed) move.z += 1f;
            if (keys.downArrowKey.isPressed) move.z -= 1f;
            var turn = (keys.eKey.isPressed ? 1f : 0f) - (keys.qKey.isPressed ? 1f : 0f);
            var raise = keys.pageUpKey.wasPressedThisFrame ? 0.02f : keys.pageDownKey.wasPressedThisFrame ? -0.02f : 0f;
            var toggle = keys.hKey.wasPressedThisFrame;
            if (move == Vector3.zero && turn == 0f && raise == 0f && !toggle) return;

            // Arrows move the card relative to the view, so "up" always pushes it away from the camera.
            var yaw = Quaternion.Euler(0f, _orbitYaw, 0f);
            var next = card.Base + yaw * move * (MoveSpeed * Time.unscaledDeltaTime);
            next.x = Mathf.Clamp(next.x, -DeskWidth * 0.5f, DeskWidth * 0.5f);
            next.z = Mathf.Clamp(next.z, -DeskDepth * 0.5f, DeskDepth * 0.5f);
            SetCard(_selected, next, card.Yaw + turn * TurnSpeed * Time.unscaledDeltaTime, card.ObjectHeight + raise, toggle ? !card.Visible : card.Visible);
        }

        void OnGUI()
        {
            var c = _cards[_selected];
            GUI.Label(new Rect(10f, Screen.height - 46f, 1400f, 40f),
                $"SIMULATED DESK (not a phone)  |  right drag: orbit, wheel: zoom  |  1-4: card ({c.Name}{(c.Visible ? string.Empty : ", hidden")}), arrows: move, Q/E: turn, H: hide/show, PgUp/PgDn: height");
        }

        void PlaceCamera()
        {
            if (_camera == null) return;
            var target = new Vector3(0f, 0f, 0.05f);
            var rotation = Quaternion.Euler(_orbitPitch, _orbitYaw, 0f);
            _camera.transform.SetPositionAndRotation(target - rotation * Vector3.forward * _orbitDistance, rotation);
        }

        // ---- Visuals ----

        void BuildVisuals()
        {
            _visuals = new GameObject("SimulatedDeskVisuals").transform;
            var desk = Primitive(PrimitiveType.Cube, _visuals, new Color(0.55f, 0.4f, 0.28f));
            desk.name = "Desk";
            desk.localPosition = new Vector3(0f, -0.01f, 0f);
            desk.localScale = new Vector3(DeskWidth, 0.02f, DeskDepth);

            foreach (var c in _cards)
            {
                c.Box = Primitive(PrimitiveType.Cube, _visuals, new Color(0.62f, 0.64f, 0.68f));
                c.Box.name = c.Name + " object";
                c.View = Primitive(PrimitiveType.Cube, _visuals, Color.white);
                c.View.name = c.Name;
                var letter = new GameObject("Letter", typeof(TextMesh)).GetComponent<TextMesh>();
                letter.transform.SetParent(c.View, false);
                letter.transform.localPosition = new Vector3(0f, 0.6f, 0f);
                letter.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                letter.transform.localScale = Vector3.one * 0.12f;
                letter.text = c.Name.Substring(c.Name.Length - 1);
                letter.anchor = TextAnchor.MiddleCenter;
                letter.fontSize = 64;
                letter.color = Color.black;
                SyncCard(c);
            }
        }

        static void SyncCard(Card c)
        {
            if (c.View == null) return;
            var rotation = Quaternion.Euler(0f, c.Yaw, 0f);
            c.View.SetPositionAndRotation(c.Base + Vector3.up * (c.ObjectHeight + 0.001f), rotation);
            c.View.localScale = new Vector3(CardSize, 0.002f, CardSize);
            c.Box.gameObject.SetActive(c.ObjectHeight > 0.001f);
            c.Box.SetPositionAndRotation(c.Base + Vector3.up * (c.ObjectHeight * 0.5f), rotation);
            c.Box.localScale = new Vector3(CardSize + 0.01f, Mathf.Max(0.001f, c.ObjectHeight), CardSize + 0.01f);

            // A hidden card is one the camera lost: drawn faintly so the tester still knows where it is.
            foreach (var r in c.View.GetComponentsInChildren<Renderer>()) r.enabled = c.Visible;
        }

        /// <summary>A primitive without a collider, so it never takes part in the game's physics: the game only knows
        /// what the marker cards tell it, as on the phone.</summary>
        static Transform Primitive(PrimitiveType type, Transform parent, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            var renderer = go.GetComponent<Renderer>();
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader != null) renderer.material = new Material(shader) { color = color };
            else renderer.material.color = color;
            return go.transform;
        }
    }
}
