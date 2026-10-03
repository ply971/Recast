using System;
using System.Collections.Generic;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.PhysicsProxies
{
    public enum BindingOffsetMode
    {
        /// <summary>The content keeps its distance from the object but not its heading. Good for markers and labels.</summary>
        PositionOnly,

        /// <summary>The content turns with the object, like a tower standing on a book.</summary>
        PositionAndRotation,
    }

    /// <summary>What happens to bound content when its real object is lost for longer than the occlusion grace period.</summary>
    public enum LossPolicy
    {
        /// <summary>Stay where it was. It follows again if the object comes back.</summary>
        Freeze,

        /// <summary>Hide until the object comes back, then show again at the object.</summary>
        Hide,

        /// <summary>Drop the binding and leave the content where it is.</summary>
        Detach,
    }

    public enum BindingEndReason
    {
        Unbound,
        Detached,
        EntityForgotten,
        TargetDestroyed,
        Shutdown,
    }

    [Serializable]
    public struct BindingOptions
    {
        public BindingOffsetMode OffsetMode;
        public LossPolicy OnLoss;

        public static BindingOptions Default => new BindingOptions { OffsetMode = BindingOffsetMode.PositionAndRotation, OnLoss = LossPolicy.Freeze };
    }

    /// <summary>One piece of virtual content riding on one real object. Owned by the binding service.</summary>
    public sealed class Binding
    {
        public int EntityId { get; internal set; }
        public Transform Target { get; internal set; }
        public BindingOptions Options { get; internal set; }

        /// <summary>The content's pose in the object's frame, captured when it was bound.</summary>
        public Vector3 LocalPosition { get; internal set; }

        public Quaternion LocalRotation { get; internal set; } = Quaternion.identity;

        /// <summary>False while the real object is occluded or lost. The content is frozen or hidden then.</summary>
        public bool IsReliable { get; internal set; } = true;

        public bool IsHidden { get; internal set; }
        public bool IsActive { get; internal set; }

        internal int TargetKey;
        internal bool HiddenByUs;
    }

    /// <summary>The Reality Gameplay API for attaching virtual content to real objects (ARCHITECTURE.md section 9).</summary>
    public interface IBindingService
    {
        int Count { get; }

        /// <summary>
        /// Attaches the transform to the real object, keeping their current relative offset. Binding the same transform
        /// again replaces its old binding, so a transform is never bound twice. Returns null when the entity is unknown.
        /// </summary>
        Binding BindVirtualToReal(int entityId, Transform virtualTransform, BindingOptions options);

        bool Unbind(Transform virtualTransform);

        bool TryGet(Transform virtualTransform, out Binding binding);

        /// <summary>Copies the bindings of one entity into the list. Allocates nothing.</summary>
        void GetBindings(int entityId, List<Binding> results);

        /// <summary>The real object stopped being seen. The content is frozen until it recovers.</summary>
        event Action<Binding> AnchorUnreliable;

        event Action<Binding> AnchorRecovered;

        event Action<Binding, BindingEndReason> BindingEnded;
    }

    /// <summary>Pure offset math, so it can be tested without transforms.</summary>
    public static class BindingMath
    {
        public static void Capture(Vector3 anchorPosition, Quaternion anchorRotation, Vector3 targetPosition, Quaternion targetRotation, BindingOffsetMode mode,
            out Vector3 localPosition, out Quaternion localRotation)
        {
            if (mode == BindingOffsetMode.PositionOnly)
            {
                localPosition = targetPosition - anchorPosition;
                localRotation = targetRotation;
                return;
            }

            var inverse = Quaternion.Inverse(anchorRotation);
            localPosition = inverse * (targetPosition - anchorPosition);
            localRotation = inverse * targetRotation;
        }

        public static void Resolve(Vector3 anchorPosition, Quaternion anchorRotation, Vector3 localPosition, Quaternion localRotation, BindingOffsetMode mode,
            out Vector3 position, out Quaternion rotation)
        {
            if (mode == BindingOffsetMode.PositionOnly)
            {
                position = anchorPosition + localPosition;
                rotation = localRotation;
                return;
            }

            position = anchorPosition + anchorRotation * localPosition;
            rotation = anchorRotation * localRotation;
        }
    }

    /// <summary>
    /// Keeps bound content on its real objects. It subscribes to the world once, not per binding, so binding and
    /// unbinding never grows the world's subscriber list. Call Update every frame after the world has updated.
    /// </summary>
    public sealed class BindingService : IBindingService, IDisposable
    {
        readonly List<Binding> _bindings = new List<Binding>(32);
        readonly Dictionary<int, Binding> _byTarget = new Dictionary<int, Binding>(32);
        readonly List<Binding> _scratch = new List<Binding>(8);
        IRealityWorld _world;

        public event Action<Binding> AnchorUnreliable;
        public event Action<Binding> AnchorRecovered;
        public event Action<Binding, BindingEndReason> BindingEnded;

        public BindingService(IRealityWorld world)
        {
            _world = world;
            _world.ObjectOccluded += OnOccluded;
            _world.ObjectLost += OnLost;
            _world.ObjectReacquired += OnReacquired;
            _world.ObjectRemoved += OnRemoved;
        }

        public int Count => _bindings.Count;
        public IRealityWorld World => _world;

        public Binding BindVirtualToReal(int entityId, Transform virtualTransform, BindingOptions options)
        {
            if (_world == null || virtualTransform == null) return null;
            if (!_world.TryGetObject(entityId, out var entity) || entity.State == ObjectState.Candidate) return null;

            var key = virtualTransform.GetInstanceID();
            if (_byTarget.TryGetValue(key, out var existing)) End(existing, BindingEndReason.Unbound);

            BindingMath.Capture(entity.Position, entity.Rotation, virtualTransform.position, virtualTransform.rotation, options.OffsetMode, out var localPosition, out var localRotation);
            var binding = new Binding
            {
                EntityId = entityId,
                Target = virtualTransform,
                TargetKey = key,
                Options = options,
                LocalPosition = localPosition,
                LocalRotation = localRotation,
                IsReliable = entity.State == ObjectState.TrackedStatic || entity.State == ObjectState.TrackedMoving,
                IsActive = true,
            };
            _bindings.Add(binding);
            _byTarget[key] = binding;
            if (entity.State == ObjectState.Lost) ApplyLossPolicy(binding);
            return binding;
        }

        public bool Unbind(Transform virtualTransform)
        {
            if (virtualTransform == null || !_byTarget.TryGetValue(virtualTransform.GetInstanceID(), out var binding)) return false;
            End(binding, BindingEndReason.Unbound);
            return true;
        }

        public bool TryGet(Transform virtualTransform, out Binding binding)
        {
            binding = null;
            return virtualTransform != null && _byTarget.TryGetValue(virtualTransform.GetInstanceID(), out binding);
        }

        public void GetBindings(int entityId, List<Binding> results)
        {
            results.Clear();
            for (var i = 0; i < _bindings.Count; i++)
                if (_bindings[i].EntityId == entityId) results.Add(_bindings[i]);
        }

        /// <summary>Moves every reliably anchored piece of content to its object. Frozen content stays put.</summary>
        public void Update()
        {
            for (var i = _bindings.Count - 1; i >= 0; i--)
            {
                var b = _bindings[i];
                if (b.Target == null)
                {
                    End(b, BindingEndReason.TargetDestroyed);
                    continue;
                }

                if (!b.IsReliable || !_world.TryGetObject(b.EntityId, out var entity)) continue;
                BindingMath.Resolve(entity.Position, entity.Rotation, b.LocalPosition, b.LocalRotation, b.Options.OffsetMode, out var position, out var rotation);
                b.Target.SetPositionAndRotation(position, rotation);
            }
        }

        public void Dispose()
        {
            for (var i = _bindings.Count - 1; i >= 0; i--) End(_bindings[i], BindingEndReason.Shutdown);
            if (_world != null)
            {
                _world.ObjectOccluded -= OnOccluded;
                _world.ObjectLost -= OnLost;
                _world.ObjectReacquired -= OnReacquired;
                _world.ObjectRemoved -= OnRemoved;
            }

            _world = null;
        }

        void OnOccluded(RealWorldObjectEntity e)
        {
            Collect(e.StableId);
            for (var i = 0; i < _scratch.Count; i++) MarkUnreliable(_scratch[i]);
        }

        void OnLost(RealWorldObjectEntity e)
        {
            Collect(e.StableId);
            for (var i = 0; i < _scratch.Count; i++)
            {
                var b = _scratch[i];
                MarkUnreliable(b);
                ApplyLossPolicy(b);
            }
        }

        void ApplyLossPolicy(Binding binding)
        {
            switch (binding.Options.OnLoss)
            {
                case LossPolicy.Hide:
                    SetHidden(binding, true);
                    break;
                case LossPolicy.Detach:
                    End(binding, BindingEndReason.Detached);
                    break;
            }
        }

        void OnReacquired(RealWorldObjectEntity e)
        {
            Collect(e.StableId);
            for (var i = 0; i < _scratch.Count; i++)
            {
                var b = _scratch[i];
                SetHidden(b, false);
                if (b.IsReliable) continue;
                b.IsReliable = true;
                AnchorRecovered?.Invoke(b);
            }
        }

        void OnRemoved(RealWorldObjectEntity e)
        {
            Collect(e.StableId);
            for (var i = 0; i < _scratch.Count; i++) End(_scratch[i], BindingEndReason.EntityForgotten);
        }

        void MarkUnreliable(Binding b)
        {
            if (!b.IsReliable) return;
            b.IsReliable = false;
            AnchorUnreliable?.Invoke(b);
        }

        static void SetHidden(Binding b, bool hidden)
        {
            if (b.Target == null) return;
            if (hidden)
            {
                if (b.IsHidden) return;
                b.HiddenByUs = b.Target.gameObject.activeSelf;
                if (b.HiddenByUs) b.Target.gameObject.SetActive(false);
                b.IsHidden = true;
            }
            else
            {
                if (!b.IsHidden) return;
                if (b.HiddenByUs) b.Target.gameObject.SetActive(true);
                b.HiddenByUs = false;
                b.IsHidden = false;
            }
        }

        void Collect(int entityId)
        {
            _scratch.Clear();
            for (var i = 0; i < _bindings.Count; i++)
                if (_bindings[i].EntityId == entityId) _scratch.Add(_bindings[i]);
        }

        void End(Binding b, BindingEndReason reason)
        {
            if (!b.IsActive) return;

            // Content hidden because its object was lost stays hidden when the object is forgotten: showing it at a
            // pose from seconds ago would be wrong. The game hears BindingEnded and decides. Other endings restore it.
            if (reason != BindingEndReason.EntityForgotten) SetHidden(b, false);
            b.IsActive = false;
            _bindings.Remove(b);
            if (_byTarget.TryGetValue(b.TargetKey, out var current) && ReferenceEquals(current, b)) _byTarget.Remove(b.TargetKey);
            BindingEnded?.Invoke(b, reason);
        }
    }
}
