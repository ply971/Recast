using System.Collections.Generic;
using RealityForge.Core;
using RealityForge.PhysicsProxies;
using UnityEngine;
using UnityEngine.UI;

namespace RealityForge.Shell
{
    /// <summary>
    /// Test tool for the real-world physics (device test D04). The button drops a small bouncy virtual ball where the
    /// camera is pointing. It lands on the desk and on the invisible proxies of real objects, so you can see whether
    /// the virtual ball reacts to a book, a cup or a bottle. Not a game feature.
    /// </summary>
    public sealed class BallDropper : MonoBehaviour
    {
        [SerializeField] Button _drop;
        [SerializeField] Button _clear;
        [SerializeField] Material _material;
        [SerializeField, Min(1)] int _maxBalls = 6;
        [SerializeField] float _radius = 0.03f;
        [SerializeField] float _dropHeight = 0.35f;
        [SerializeField] float _lifetimeSeconds = 40f;

        struct Ball
        {
            public GameObject Object;
            public float Born;
        }

        readonly Queue<Ball> _balls = new Queue<Ball>();
        IPlaneProvider _planes;
        ICameraProvider _camera;
        PhysicsMaterial _bouncy;

        public int Count => _balls.Count;

        void OnEnable()
        {
            Services.Current.TryGet(out _planes);
            Services.Current.TryGet(out _camera);
            if (_drop != null) _drop.onClick.AddListener(OnDropClicked);
            if (_clear != null) _clear.onClick.AddListener(Clear);
        }

        void OnDisable()
        {
            if (_drop != null) _drop.onClick.RemoveListener(OnDropClicked);
            if (_clear != null) _clear.onClick.RemoveListener(Clear);
            Clear();
        }

        void Update()
        {
            while (_balls.Count > 0)
            {
                var oldest = _balls.Peek();
                var gone = oldest.Object == null || Time.time - oldest.Born > _lifetimeSeconds || oldest.Object.transform.position.y < -20f;
                if (!gone) break;
                _balls.Dequeue();
                if (oldest.Object != null) Destroy(oldest.Object);
            }
        }

        void OnDropClicked() => Drop();

        /// <summary>Drops one ball above the point the camera looks at, or in front of the camera when no surface is known.</summary>
        public GameObject Drop()
        {
            var origin = ResolveSpawn();
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "TestBall";
            ball.layer = PhysicsLayers.Virtual;
            ball.transform.SetParent(transform, true);
            ball.transform.position = origin;
            ball.transform.localScale = Vector3.one * (_radius * 2f);
            if (_material != null) ball.GetComponent<Renderer>().sharedMaterial = _material;

            var collider = ball.GetComponent<SphereCollider>();
            collider.sharedMaterial = Bouncy();
            var body = ball.AddComponent<Rigidbody>();
            body.mass = 0.05f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            _balls.Enqueue(new Ball { Object = ball, Born = Time.time });
            while (_balls.Count > _maxBalls)
            {
                var old = _balls.Dequeue();
                if (old.Object != null) Destroy(old.Object);
            }

            return ball;
        }

        public void Clear()
        {
            while (_balls.Count > 0)
            {
                var ball = _balls.Dequeue();
                if (ball.Object != null) Destroy(ball.Object);
            }
        }

        Vector3 ResolveSpawn()
        {
            if (_planes != null && _planes.TryRaycast(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), out var hit))
                return hit.Pose.position + Vector3.up * _dropHeight;

            var view = _camera != null && _camera.HasCamera ? _camera.CameraTransform : (Camera.main != null ? Camera.main.transform : null);
            return view != null ? view.position + view.forward * 0.6f : Vector3.up * _dropHeight;
        }

        PhysicsMaterial Bouncy()
        {
            if (_bouncy != null) return _bouncy;
            _bouncy = new PhysicsMaterial("TestBall")
            {
                bounciness = 0.45f,
                dynamicFriction = 0.5f,
                staticFriction = 0.5f,
                bounceCombine = PhysicsMaterialCombine.Maximum,
            };
            return _bouncy;
        }
    }
}
