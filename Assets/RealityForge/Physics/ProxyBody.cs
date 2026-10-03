using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.PhysicsProxies
{
    /// <summary>
    /// One pooled invisible collider standing in for a real object. It has a kinematic rigidbody, so moving it pushes
    /// virtual bodies instead of teleporting through them. It holds a box, a capsule and a convex collider and turns on
    /// the one that fits. Created once and reused.
    /// </summary>
    public sealed class ProxyBody
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int LegacyColor = Shader.PropertyToID("_Color");

        readonly GameObject _root;
        readonly Rigidbody _body;
        readonly BoxCollider _box;
        readonly CapsuleCollider _capsule;
        readonly MeshCollider _convex;
        readonly Transform _convexHolder;
        readonly Transform _debug;
        readonly Renderer _debugRenderer;
        readonly MaterialPropertyBlock _block;

        public ProxyBody(Transform parent, int index, Material debugMaterial)
        {
            _root = new GameObject("Proxy" + index) { layer = PhysicsLayers.RealProxy };
            _root.transform.SetParent(parent, false);
            _body = _root.AddComponent<Rigidbody>();
            _body.isKinematic = true;
            _body.useGravity = false;
            _body.interpolation = RigidbodyInterpolation.None;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            _box = _root.AddComponent<BoxCollider>();
            _capsule = _root.AddComponent<CapsuleCollider>();
            _capsule.direction = 1;

            var holder = new GameObject("Convex") { layer = PhysicsLayers.RealProxy };
            holder.transform.SetParent(_root.transform, false);
            _convexHolder = holder.transform;
            _convex = holder.AddComponent<MeshCollider>();
            _convex.convex = true;
            _convex.sharedMesh = ConvexProxyMesh.Shared;

            if (debugMaterial != null)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = "Debug";
                Object.Destroy(cube.GetComponent<Collider>());
                cube.layer = 2;
                cube.transform.SetParent(_root.transform, false);
                _debug = cube.transform;
                _debugRenderer = cube.GetComponent<Renderer>();
                _debugRenderer.sharedMaterial = debugMaterial;
                _debugRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _debugRenderer.receiveShadows = false;
                _block = new MaterialPropertyBlock();
                _debug.gameObject.SetActive(false);
            }

            Release();
        }

        public int StableId { get; private set; } = -1;
        public ProxyType Type { get; private set; }
        public ProxyState State { get; } = new ProxyState();
        public bool Dirty { get; set; }
        public int SeenTick { get; set; }
        public bool Reduced { get; set; }
        public float Confidence { get; set; }
        internal double CaptureTimestamp = -1;
        internal double FusionTimestamp;
        internal double MeasuredCaptureTimestamp = -1;
        public bool InUse => StableId >= 0;

        /// <summary>When this body was acquired for its current entity, in realtime seconds.</summary>
        public double AcquiredAt { get; private set; }

        Vector3 _fromPosition;
        Quaternion _fromRotation = Quaternion.identity;
        float _moveStart;
        float _moveDuration = 0.001f;
        public Collider ActiveCollider { get; private set; }

        /// <summary>Puts the proxy at its first pose and turns it on. Placing a fresh proxy is not a teleport of a live collider.</summary>
        public void Acquire(int stableId, Vector3 position, Quaternion rotation)
        {
            StableId = stableId;
            AcquiredAt = Time.realtimeSinceStartupAsDouble;
            CaptureTimestamp = MeasuredCaptureTimestamp = -1;
            State.Reset();
            _root.transform.SetPositionAndRotation(position, rotation);
            _body.position = position;
            _body.rotation = rotation;
            _root.SetActive(true);
            Dirty = false;
        }

        public void Release()
        {
            StableId = -1;
            Dirty = false;
            Reduced = false;
            ActiveCollider = null;
            State.Reset();
            _root.SetActive(false);
        }

        /// <summary>Selects the collider for the type and sizes it. Call when the type or size changed.</summary>
        public void Configure(ProxyType type, Vector3 size)
        {
            Type = type;
            _box.enabled = type == ProxyType.Box;
            _capsule.enabled = type == ProxyType.Capsule;
            _convex.enabled = type == ProxyType.Convex;
            _convexHolder.gameObject.SetActive(type == ProxyType.Convex);

            switch (type)
            {
                case ProxyType.Capsule:
                    ProxyShape.Capsule(size, out var radius, out var height);
                    _capsule.radius = radius;
                    _capsule.height = height;
                    ActiveCollider = _capsule;
                    break;
                case ProxyType.Convex:
                    _convexHolder.localScale = size;
                    ActiveCollider = _convex;
                    break;
                default:
                    _box.size = size;
                    ActiveCollider = _box;
                    break;
            }

            if (_debug != null) _debug.localScale = size;
        }

        /// <summary>
        /// Starts moving toward the current State over one proxy update interval. Spreading the move across physics
        /// steps keeps the kinematic velocity close to the real object's speed, so touching bodies are not kicked.
        /// </summary>
        public void BeginMove(float fixedTime, float duration)
        {
            _fromPosition = _body.position;
            _fromRotation = _body.rotation;
            _moveStart = fixedTime;
            _moveDuration = Mathf.Max(0.001f, duration);
            Dirty = true;
        }

        /// <summary>Moves the kinematic body one physics step along the current move. Call from FixedUpdate.</summary>
        public void Push(float fixedTime, float fixedDeltaTime)
        {
            var t = Mathf.Clamp01((fixedTime - _moveStart + fixedDeltaTime) / _moveDuration);
            var s = State;
            _body.MovePosition(Vector3.Lerp(_fromPosition, s.Position, t));
            _body.MoveRotation(Quaternion.Slerp(_fromRotation, s.Rotation, t));
            if (t >= 1f) Dirty = false;
        }

        /// <summary>Places the collider at State at once, with no velocity. For corrections that are not real motion.</summary>
        public void Teleport()
        {
            var s = State;
            _root.transform.SetPositionAndRotation(s.Position, s.Rotation);
            _body.position = s.Position;
            _body.rotation = s.Rotation;
            Dirty = false;
        }

        public void SetDebug(bool show, bool reduced)
        {
            if (_debug == null) return;
            if (_debug.gameObject.activeSelf != show) _debug.gameObject.SetActive(show);
            if (!show) return;
            var color = reduced ? new Color(1f, 0.6f, 0.1f, 0.3f) : new Color(0.2f, 0.9f, 0.4f, 0.3f);
            _block.SetColor(BaseColor, color);
            _block.SetColor(LegacyColor, color);
            _debugRenderer.SetPropertyBlock(_block);
        }
    }

    /// <summary>A small eight-sided prism with a unit bounding box. Scaled to an entity's size it makes a cheap convex proxy.</summary>
    public static class ConvexProxyMesh
    {
        const int Sides = 8;
        static Mesh _shared;

        public static Mesh Shared
        {
            get
            {
                if (_shared == null) _shared = Build();
                return _shared;
            }
        }

        static Mesh Build()
        {
            var vertices = new Vector3[Sides * 2];
            for (var i = 0; i < Sides; i++)
            {
                var angle = i * Mathf.PI * 2f / Sides + Mathf.PI / Sides;
                var x = Mathf.Cos(angle) * 0.5f / Mathf.Cos(Mathf.PI / Sides);
                var z = Mathf.Sin(angle) * 0.5f / Mathf.Cos(Mathf.PI / Sides);
                vertices[i] = new Vector3(Mathf.Clamp(x, -0.5f, 0.5f), -0.5f, Mathf.Clamp(z, -0.5f, 0.5f));
                vertices[i + Sides] = new Vector3(vertices[i].x, 0.5f, vertices[i].z);
            }

            var triangles = new System.Collections.Generic.List<int>();
            for (var i = 1; i < Sides - 1; i++)
            {
                triangles.Add(0);
                triangles.Add(i + 1);
                triangles.Add(i);
                triangles.Add(Sides);
                triangles.Add(Sides + i);
                triangles.Add(Sides + i + 1);
            }

            for (var i = 0; i < Sides; i++)
            {
                var next = (i + 1) % Sides;
                triangles.Add(i);
                triangles.Add(next);
                triangles.Add(Sides + next);
                triangles.Add(i);
                triangles.Add(Sides + next);
                triangles.Add(Sides + i);
            }

            var mesh = new Mesh { name = "ConvexProxyPrism", hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = vertices;
            mesh.triangles = triangles.ToArray();
            mesh.RecalculateBounds();
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
