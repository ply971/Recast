using System;
using System.Collections.Generic;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.PhysicsProxies
{
    [Serializable]
    public sealed class ProxySettings
    {
        /// <summary>How often proxy poses are recomputed and pushed to physics. 10 to 20 is enough for a hand-held object.</summary>
        [Range(5f, 30f)] public float UpdateHz = 15f;

        /// <summary>At most this many proxies are alive at once. The rest are culled by score.</summary>
        [Min(1)] public int MaxActiveProxies = 16;

        /// <summary>Objects farther from the camera than this get no proxy. Zero turns the check off.</summary>
        public float MaxDistance = 8f;

        /// <summary>Entities below this confidence get no proxy.</summary>
        [Range(0f, 1f)] public float MinConfidence = 0.2f;

        /// <summary>Below this confidence a proxy is flagged as reduced, and AI Vision shows it that way.</summary>
        [Range(0f, 1f)] public float ReducedConfidence = 0.5f;

        /// <summary>Added to each side of the measured extents, so a ball does not visibly clip into the object.</summary>
        public float MarginMeters = 0.01f;

        public float MarginRatio = 0.04f;

        /// <summary>Thinnest allowed proxy. Very thin colliders let fast balls tunnel through.</summary>
        public float MinExtent = 0.03f;

        /// <summary>A static proxy ignores position changes smaller than this, so its collider does not jitter.</summary>
        public float PositionHysteresis = 0.006f;

        /// <summary>A proxy is resized only when an extent differs by more than this share.</summary>
        [Range(0f, 0.5f)] public float ScaleHysteresis = 0.10f;

        public float SmoothingSeconds = 0.06f;

        /// <summary>An object taller than this many times its widest horizontal size becomes a capsule, like a bottle.</summary>
        public float CapsuleAspect = 2f;

        /// <summary>How many surfaces (desk, floor) get a collider, so virtual things do not fall through the real desk.</summary>
        [Min(0)] public int MaxSurfaceProxies = 4;

        /// <summary>Thickness of a surface collider. It sits below the surface, so its top face is the surface.</summary>
        public float SurfaceThickness = 0.06f;

        /// <summary>Draw a translucent box for every proxy. Off by default, AI Vision turns it on.</summary>
        public bool ShowDebug;

        /// <summary>Legacy or WorldSpace proxy policy (S3-T09). Set from the app setting each frame.</summary>
        public RealityForge.Core.TrackingModel Model = RealityForge.Core.TrackingModel.Legacy;

        /// <summary>WorldSpace: a proxy is created once existence reaches this probability.</summary>
        [Range(0f, 1f)] public float CreateExistence = 0.7f;

        /// <summary>WorldSpace: an existing proxy is removed only when existence falls to this probability.</summary>
        [Range(0f, 1f)] public float DestroyExistence = 0.3f;

        /// <summary>WorldSpace: a proxy lives at least this long, so a short dip cannot make it flicker.</summary>
        public float MinLifetimeSeconds = 1f;

        /// <summary>
        /// WorldSpace: above this position standard deviation in meters the proxy is kept but shown as uncertain (the
        /// reduced flag), instead of being removed.
        /// </summary>
        public float UncertainSigma = 0.08f;
    }

    /// <summary>What a game or the debug UI can ask about a proxy.</summary>
    public readonly struct ProxyInfo
    {
        public readonly int StableId;
        public readonly ProxyType Type;
        public readonly Vector3 Position;
        public readonly Vector3 Size;
        public readonly float Confidence;
        public readonly bool Reduced;

        public ProxyInfo(int stableId, ProxyType type, Vector3 position, Vector3 size, float confidence, bool reduced)
        {
            StableId = stableId;
            Type = type;
            Position = position;
            Size = size;
            Confidence = confidence;
            Reduced = reduced;
        }
    }

    public interface IProxyProvider
    {
        int ActiveCount { get; }
        bool TryGet(int stableId, out ProxyInfo info);

        /// <summary>Copies every live proxy into the list. Allocates nothing.</summary>
        void GetAll(List<ProxyInfo> results);
    }

    /// <summary>Pure geometry rules for proxies. No Unity objects, so EditMode tests can run them.</summary>
    public static class ProxyShape
    {
        /// <summary>Extents with the margin added and a minimum thickness, in meters.</summary>
        public static Vector3 Size(Vector3 extents, ProxySettings s)
        {
            return new Vector3(Grow(extents.x, s), Grow(extents.y, s), Grow(extents.z, s));
        }

        static float Grow(float extent, ProxySettings s)
        {
            var e = Mathf.Abs(extent);
            return Mathf.Max(s.MinExtent, e * (1f + s.MarginRatio) + 2f * s.MarginMeters);
        }

        /// <summary>
        /// An entity that asked for Convex or Capsule keeps it. A plain Box entity becomes a capsule when it is tall
        /// and narrow, which fits bottles and cans better than a box.
        /// </summary>
        public static ProxyType ChooseType(ProxyType requested, Vector3 extents, ProxySettings s)
        {
            if (requested != ProxyType.Box) return requested;
            var horizontal = Mathf.Max(extents.x, extents.z);
            if (horizontal > 0.001f && extents.y / horizontal >= s.CapsuleAspect) return ProxyType.Capsule;
            return ProxyType.Box;
        }

        /// <summary>Capsule radius and height for a proxy size, with the capsule standing along Y.</summary>
        public static void Capsule(Vector3 size, out float radius, out float height)
        {
            height = size.y;
            radius = Mathf.Min(Mathf.Max(size.x, size.z) * 0.5f, height * 0.5f);
        }

        public static bool IsReduced(RealWorldObjectEntity e, ProxySettings s) =>
            s.Model == RealityForge.Core.TrackingModel.WorldSpace
                ? e.PositionSigma > s.UncertainSigma
                : e.Confidence < s.ReducedConfidence || e.DepthQuality == RealityForge.Core.DepthQuality.None;

        /// <summary>
        /// WorldSpace collider hysteresis (S3-T09): a new proxy needs CreateExistence; an existing one stays until
        /// existence falls to DestroyExistence, and never before MinLifetimeSeconds.
        /// </summary>
        public static bool WantsProxy(float existence, bool hasProxy, double proxyAgeSeconds, ProxySettings s)
        {
            if (!hasProxy) return existence >= s.CreateExistence;
            return existence > s.DestroyExistence || proxyAgeSeconds < s.MinLifetimeSeconds;
        }
    }

    /// <summary>
    /// The smoothed pose of one proxy. A static object holds still inside the hysteresis band, a moving one follows
    /// its target with exponential smoothing. Step reports whether anything changed enough to push to physics.
    /// </summary>
    public sealed class ProxyState
    {
        const float RotationEpsilonDegrees = 0.5f;

        public Vector3 Position;
        public Quaternion Rotation = Quaternion.identity;
        public Vector3 Size;
        public bool Initialized;

        public void Reset() => Initialized = false;

        /// <summary>Returns true when the position or rotation changed. sizeChanged tells that Size changed too.</summary>
        public bool Step(float dt, Vector3 targetPosition, Quaternion targetRotation, Vector3 targetSize, bool moving, ProxySettings s, out bool sizeChanged)
        {
            sizeChanged = false;
            if (!Initialized)
            {
                Position = targetPosition;
                Rotation = targetRotation;
                Size = targetSize;
                Initialized = true;
                sizeChanged = true;
                return true;
            }

            if (ExtentsDiffer(Size, targetSize, s.ScaleHysteresis))
            {
                Size = targetSize;
                sizeChanged = true;
            }

            var delta = targetPosition - Position;
            var hold = !moving && delta.magnitude < s.PositionHysteresis;
            var holdRotation = Quaternion.Angle(Rotation, targetRotation) < RotationEpsilonDegrees;
            if (hold && holdRotation) return sizeChanged;

            var alpha = 1f - Mathf.Exp(-Mathf.Max(0f, dt) / Mathf.Max(0.001f, s.SmoothingSeconds));
            var newPosition = hold ? Position : Vector3.Lerp(Position, targetPosition, alpha);
            var newRotation = holdRotation ? Rotation : Quaternion.Slerp(Rotation, targetRotation, alpha);
            var moved = (newPosition - Position).sqrMagnitude > 1e-10f || !holdRotation;
            Position = newPosition;
            Rotation = newRotation;
            return moved || sizeChanged;
        }

        static bool ExtentsDiffer(Vector3 a, Vector3 b, float hysteresis)
        {
            return Differ(a.x, b.x, hysteresis) || Differ(a.y, b.y, hysteresis) || Differ(a.z, b.z, hysteresis);
        }

        static bool Differ(float a, float b, float hysteresis) => Mathf.Abs(a - b) / Mathf.Max(0.001f, Mathf.Max(a, b)) > hysteresis;
    }

    /// <summary>
    /// Chooses which entities get a proxy. Anything inactive, unsure or too far is skipped. When more remain than the
    /// budget allows, the highest scores win: confident, settled, moving and near objects first. Ties break by ID, so
    /// the choice is deterministic. Reuses its scratch list, so it allocates nothing in steady state.
    /// </summary>
    public sealed class ProxySelector
    {
        struct Scored
        {
            public RealWorldObjectEntity Entity;
            public float Score;
        }

        readonly List<Scored> _scratch = new List<Scored>(64);

        public void Select(IReadOnlyList<RealWorldObjectEntity> candidates, Vector3 viewer, bool hasViewer, ProxySettings s, List<RealWorldObjectEntity> result) =>
            Select(candidates, viewer, hasViewer, s, result, s.MinConfidence);

        /// <summary>Same, with an explicit confidence floor. WorldSpace gates on existence before and passes zero.</summary>
        public void Select(IReadOnlyList<RealWorldObjectEntity> candidates, Vector3 viewer, bool hasViewer, ProxySettings s, List<RealWorldObjectEntity> result,
            float minConfidence)
        {
            result.Clear();
            _scratch.Clear();
            for (var i = 0; i < candidates.Count; i++)
            {
                var e = candidates[i];
                if (!e.IsActive || e.Confidence < minConfidence) continue;
                var distance = hasViewer ? Vector3.Distance(viewer, e.Position) : 0f;
                if (hasViewer && s.MaxDistance > 0f && distance > s.MaxDistance) continue;
                _scratch.Add(new Scored { Entity = e, Score = Score(e, distance) });
            }

            // Plain selection of the best few. List.Sort with a comparison allocates on Mono, and this runs every proxy tick.
            var take = Mathf.Min(_scratch.Count, s.MaxActiveProxies);
            for (var i = 0; i < take; i++)
            {
                var best = i;
                for (var j = i + 1; j < _scratch.Count; j++)
                    if (Better(_scratch[j], _scratch[best])) best = j;
                if (best != i)
                {
                    var swap = _scratch[i];
                    _scratch[i] = _scratch[best];
                    _scratch[best] = swap;
                }

                result.Add(_scratch[i].Entity);
            }
        }

        static bool Better(in Scored a, in Scored b)
        {
            if (a.Score != b.Score) return a.Score > b.Score;
            return a.Entity.StableId < b.Entity.StableId;
        }

        static float Score(RealWorldObjectEntity e, float distance)
        {
            var score = e.Confidence + 0.5f * e.Stability - 0.05f * distance;
            if (e.IsMoving) score += 1f;
            if (e.State == ObjectState.Occluded) score -= 0.3f;
            return score;
        }
    }
}
