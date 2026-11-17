using System;
using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.WorldModel
{
    /// <summary>
    /// What games see of the real world (the Reality Gameplay API). Games depend on this interface only. It is
    /// implemented by the registry fed from perception, and by the scripted mock world used in tests.
    /// </summary>
    public interface IRealityWorld
    {
        IReadOnlyList<RealWorldObjectEntity> Objects { get; }
        IReadOnlyList<SurfaceEntity> Surfaces { get; }
        SceneGraph Relations { get; }

        /// <summary>Copies matching entities into the list. Allocates nothing.</summary>
        void GetObjects(List<RealWorldObjectEntity> results, in ObjectQuery query);

        bool TryGetObject(int stableId, out RealWorldObjectEntity entity);
        bool TryGetSurface(int surfaceId, out SurfaceEntity surface);

        /// <summary>Looks up one relation, for example whether the cup is On the table.</summary>
        bool TryGetRelation(int subjectId, RelationType relation, int objectId, out RelationEdge edge);

        /// <summary>The largest horizontal surface, taken to be the desk. Null when none is known.</summary>
        SurfaceEntity GetPrimarySurface();

        event Action<RealWorldObjectEntity> ObjectAdded;
        event Action<RealWorldObjectEntity> ObjectUpdated;
        event Action<RealWorldObjectEntity> ObjectOccluded;
        event Action<RealWorldObjectEntity> ObjectLost;
        event Action<RealWorldObjectEntity> ObjectReacquired;
        event Action<RealWorldObjectEntity> ObjectRemoved;
        event Action<MoveEvent> ObjectMoveStarted;
        event Action<MoveEvent> ObjectPoseUpdated;
        event Action<MoveEvent> ObjectMoveEnded;
        event Action<NavigationDirtyEvent> NavigationDirty;
    }

    /// <summary>
    /// The persistent world model (S3-T01, T03). Turns observations into entities with stable IDs, smooths their
    /// pose with hysteresis, decides when an object is moving, clamps implausible jumps, blends poses back in after
    /// an occlusion, and remembers lost objects so a new track nearby gets the old ID back. It knows nothing about
    /// cameras, ML or games, and takes time as a parameter so tests are deterministic.
    /// </summary>
    public sealed class ObjectRegistry : IRealityWorld
    {
        readonly WorldSettings _s;
        readonly List<RealWorldObjectEntity> _entities = new List<RealWorldObjectEntity>(64);
        readonly List<SurfaceEntity> _surfaces = new List<SurfaceEntity>(8);
        readonly Dictionary<int, RealWorldObjectEntity> _byTrack = new Dictionary<int, RealWorldObjectEntity>(64);
        readonly Dictionary<int, RealWorldObjectEntity> _byStable = new Dictionary<int, RealWorldObjectEntity>(64);
        readonly Stack<RealWorldObjectEntity> _pool = new Stack<RealWorldObjectEntity>(32);
        readonly List<RealWorldObjectEntity> _removeScratch = new List<RealWorldObjectEntity>(8);
        readonly SceneGraph _relations = new SceneGraph();
        ClassMap _classes;
        int _nextStable = 1;

        /// <summary>
        /// Class ids from here up are blocks the player brought in without ML: marker cards (1000 + card index) and
        /// marked objects (2000). They are not in the detector's class map, but they are solid boxes on the desk, so
        /// navigation must route around them and they give cover (S7-T05: found by the simulated desk playthrough).
        /// </summary>
        public const int PlayerBlockClassIdMin = MarkerWorldFeeder.ClassIdBase;

        static readonly string[] PlayerBlockRoles = { "obstacle", "cover" };

        public event Action<RealWorldObjectEntity> ObjectAdded;
        public event Action<RealWorldObjectEntity> ObjectUpdated;
        public event Action<RealWorldObjectEntity> ObjectOccluded;
        public event Action<RealWorldObjectEntity> ObjectLost;
        public event Action<RealWorldObjectEntity> ObjectReacquired;
        public event Action<RealWorldObjectEntity> ObjectRemoved;
        public event Action<MoveEvent> ObjectMoveStarted;
        public event Action<MoveEvent> ObjectPoseUpdated;
        public event Action<MoveEvent> ObjectMoveEnded;
        public event Action<NavigationDirtyEvent> NavigationDirty;

        public ObjectRegistry(WorldSettings settings = null, ClassMap classes = null)
        {
            _s = settings ?? new WorldSettings();
            _classes = classes;
        }

        public IReadOnlyList<RealWorldObjectEntity> Objects => _entities;
        public IReadOnlyList<SurfaceEntity> Surfaces => _surfaces;
        public SceneGraph Relations => _relations;
        public WorldSettings Settings => _s;

        /// <summary>Track-ID changes recovered onto an existing stable entity. Not a ground-truth ID-switch count.</summary>
        public long Reassociations { get; private set; }

        /// <summary>Total of active entities that are not merely candidates or lost.</summary>
        public int ActiveCount
        {
            get
            {
                var n = 0;
                for (var i = 0; i < _entities.Count; i++)
                    if (_entities[i].IsActive) n++;
                return n;
            }
        }

        public int SubscriberCount =>
            Count(ObjectAdded) + Count(ObjectUpdated) + Count(ObjectOccluded) + Count(ObjectLost) + Count(ObjectReacquired) + Count(ObjectRemoved)
            + Count(ObjectMoveStarted) + Count(ObjectPoseUpdated) + Count(ObjectMoveEnded) + Count(NavigationDirty);

        static int Count(Delegate d) => d?.GetInvocationList().Length ?? 0;

        public void SetClassMap(ClassMap classes) => _classes = classes;

        // ---- Feeding the world ----

        /// <summary>Applies one 3D observation of a tracked object. Creates the entity on first sight.</summary>
        public RealWorldObjectEntity Apply(in ObjectObservation3D obs, double now)
        {
            // Duplicate frames must not provide confirmation or rewind an entity's observation clock.
            if (_byTrack.TryGetValue(obs.TrackId, out var latest) && now <= latest.LastSeen) return latest;

            if (_byTrack.TryGetValue(obs.TrackId, out var previous) && previous.ClassId != obs.ClassId)
            {
                // The tracker reused an ID for another object, for example after a reset. The old entity is gone.
                MarkLost(obs.TrackId, now);
            }

            if (!_byTrack.TryGetValue(obs.TrackId, out var e))
            {
                e = TryReassociate(obs, now);
                if (e == null)
                {
                    e = Create(obs, now);
                    _byTrack[obs.TrackId] = e;
                    return e;
                }

                // An active entity taken over from an old track: unlink the old track, so its decaying belief no longer
                // reaches the entity.
                if (_byTrack.TryGetValue(e.TrackId, out var previousOwner) && ReferenceEquals(previousOwner, e)) _byTrack.Remove(e.TrackId);
                _byTrack[obs.TrackId] = e;
                if (e.TrackId != obs.TrackId) Reassociations++;
                e.TrackId = obs.TrackId;
                Revive(e, obs, now);
                return e;
            }

            var wasOccluded = e.State == ObjectState.Occluded || e.State == ObjectState.Dormant;
            var wasLost = e.State == ObjectState.Lost;
            if (wasLost)
            {
                Revive(e, obs, now);
                return e;
            }

            if (wasOccluded)
            {
                e.State = ObjectState.TrackedStatic;
                e.LastUpdate = now;
                e.BlendFrom = e.Position;
                e.BlendRemaining = _s.ReacquireBlendSeconds;
                e.FastUpdates = 0;
                e.AnchorPosition = e.Position;
                ObjectReacquired?.Invoke(e);
                MarkNavDirty(e, now, true);
            }

            UpdatePose(e, obs, now);
            return e;
        }

        /// <summary>The tracker stopped seeing an object for a short while. Its pose freezes.</summary>
        public void MarkOccluded(int trackId, double now)
        {
            if (!_byTrack.TryGetValue(trackId, out var e) || !e.IsActive || e.State == ObjectState.Occluded) return;
            if (e.State == ObjectState.TrackedMoving) ObjectMoveEnded?.Invoke(new MoveEvent(e, now));
            e.State = ObjectState.Occluded;
            e.Velocity = Vector3.zero;
            ObjectOccluded?.Invoke(e);
        }

        /// <summary>The grace period is over. The proxy goes away but the entity is remembered.</summary>
        public void MarkLost(int trackId, double now)
        {
            if (!_byTrack.TryGetValue(trackId, out var e) || e.State == ObjectState.Lost) return;
            if (e.State == ObjectState.Candidate)
            {
                _byTrack.Remove(trackId);
                DropCandidate(e);
                return;
            }

            _byTrack.Remove(trackId);
            LoseEntity(e, now);
        }

        void LoseEntity(RealWorldObjectEntity e, double now)
        {
            if (e.State == ObjectState.Lost) return;
            if (e.State == ObjectState.TrackedMoving) ObjectMoveEnded?.Invoke(new MoveEvent(e, now));
            var wasActive = e.IsActive;
            e.State = ObjectState.Lost;
            e.LostAt = now;
            e.Velocity = Vector3.zero;
            if (wasActive) MarkNavDirty(e, now, true);
            ObjectLost?.Invoke(e);
        }

        /// <summary>
        /// WorldSpace (ARCHITECTURE.md section 8): an entity unseen for DormantAfterSeconds keeps its proxy as Dormant;
        /// only the long timeout loses it on time alone. Evidence of absence arrives as a Lost track event instead.
        /// </summary>
        void TickWorldSpace(RealWorldObjectEntity e, double now)
        {
            if (!e.IsActive) return;
            var unseen = now - e.LastSeen;
            if (unseen > _s.LongUnseenSeconds)
            {
                if (_byTrack.TryGetValue(e.TrackId, out var tracked) && ReferenceEquals(tracked, e)) _byTrack.Remove(e.TrackId);
                LoseEntity(e, now);
            }
            else if (unseen > _s.DormantAfterSeconds && e.State != ObjectState.Dormant)
            {
                if (e.State == ObjectState.TrackedMoving) ObjectMoveEnded?.Invoke(new MoveEvent(e, now));
                e.State = ObjectState.Dormant;
                e.Velocity = Vector3.zero;
            }
        }

        /// <summary>
        /// The tracker's belief that the object behind a track exists. In WorldSpace the entity's confidence is this
        /// probability, so existing consumers read existence through the old field (ARCHITECTURE.md section 6).
        /// </summary>
        public void SetExistence(int trackId, float logOdds)
        {
            if (!_byTrack.TryGetValue(trackId, out var e)) return;
            e.ExistenceLogOdds = logOdds;
            if (_s.Model == TrackingModel.WorldSpace) e.Confidence = e.Existence;
        }

        /// <summary>Existence and uncertainty from an observation. WorldSpace derives confidence from existence.</summary>
        void ApplyBelief(RealWorldObjectEntity e, in ObjectObservation3D obs)
        {
            e.ExistenceLogOdds = obs.ExistenceLogOdds;
            e.PositionSigma = obs.PositionSigma;
            e.SizeSigma = obs.SizeSigma;
            if (_s.Model == TrackingModel.WorldSpace) e.Confidence = e.Existence;
        }

        /// <summary>Call every frame. Ends movement that stopped being reported and forgets lost entities after the memory window.</summary>
        public void Tick(double now)
        {
            for (var i = 0; i < _entities.Count; i++)
            {
                var e = _entities[i];
                if (e.State == ObjectState.TrackedMoving && now - e.LastUpdate > _s.MoveStopSeconds)
                    EndMove(e, now);
                if (_s.Model == TrackingModel.WorldSpace)
                {
                    TickWorldSpace(e, now);
                }
                else if (e.IsActive && _s.StaleSeconds > 0f && now - e.LastSeen > _s.StaleSeconds)
                {
                    if (_byTrack.TryGetValue(e.TrackId, out var tracked) && ReferenceEquals(tracked, e)) _byTrack.Remove(e.TrackId);
                    LoseEntity(e, now);
                }

                if (e.State == ObjectState.Lost && now - e.LostAt > _s.LostMemorySeconds) _removeScratch.Add(e);
                else if (e.State == ObjectState.Candidate && now - e.LastUpdate > _s.CandidateTimeoutSeconds) _removeScratch.Add(e);
            }

            for (var i = 0; i < _removeScratch.Count; i++)
            {
                var gone = _removeScratch[i];
                if (gone.State == ObjectState.Candidate)
                {
                    _byTrack.Remove(gone.TrackId);
                    DropCandidate(gone);
                }
                else
                {
                    Remove(gone);
                }
            }

            _removeScratch.Clear();
        }

        /// <summary>
        /// Forgets everything. Every entity games could see is reported through ObjectRemoved first, so bindings,
        /// proxies and obstacles keyed by its ID are released before that ID can be reused.
        /// </summary>
        public void Clear()
        {
            for (var i = _entities.Count - 1; i >= 0; i--)
            {
                var e = _entities[i];
                if (e.State != ObjectState.Candidate) ObjectRemoved?.Invoke(e);
            }

            for (var i = _entities.Count - 1; i >= 0; i--) Release(_entities[i]);
            _entities.Clear();
            _byTrack.Clear();
            _byStable.Clear();
            _surfaces.Clear();
            _relations.Clear();
            _nextStable = 1;
            Reassociations = 0;
        }

        // ---- Surfaces ----

        public SurfaceEntity SetSurface(int surfaceId, SurfaceType type, Vector3 center, Quaternion rotation, Vector2 size, float quality = 1f)
        {
            SurfaceEntity s = null;
            for (var i = 0; i < _surfaces.Count; i++)
                if (_surfaces[i].SurfaceId == surfaceId) s = _surfaces[i];
            if (s == null)
            {
                s = new SurfaceEntity { SurfaceId = surfaceId };
                _surfaces.Add(s);
            }

            s.Type = type;
            s.Center = center;
            s.Rotation = rotation;
            s.Size = size;
            s.TrackingQuality = quality;
            return s;
        }

        public bool RemoveSurface(int surfaceId)
        {
            for (var i = 0; i < _surfaces.Count; i++)
            {
                if (_surfaces[i].SurfaceId != surfaceId) continue;
                _surfaces.RemoveAt(i);
                return true;
            }

            return false;
        }

        public bool TryGetSurface(int surfaceId, out SurfaceEntity surface)
        {
            for (var i = 0; i < _surfaces.Count; i++)
            {
                if (_surfaces[i].SurfaceId != surfaceId) continue;
                surface = _surfaces[i];
                return true;
            }

            surface = null;
            return false;
        }

        public SurfaceEntity GetPrimarySurface()
        {
            SurfaceEntity best = null;
            for (var i = 0; i < _surfaces.Count; i++)
            {
                var s = _surfaces[i];
                if (s.Type != SurfaceType.HorizontalUp) continue;
                if (best == null || s.Area > best.Area) best = s;
            }

            return best;
        }

        // ---- Queries ----

        public bool TryGetObject(int stableId, out RealWorldObjectEntity entity) => _byStable.TryGetValue(stableId, out entity);

        public bool TryGetRelation(int subjectId, RelationType relation, int objectId, out RelationEdge edge) =>
            _relations.TryGet(subjectId, relation, objectId, out edge);

        public void GetObjects(List<RealWorldObjectEntity> results, in ObjectQuery q)
        {
            results.Clear();
            var mask = q.States == StateMask.None ? StateMask.Active : q.States;
            var radiusSq = q.NearRadius * q.NearRadius;
            for (var i = 0; i < _entities.Count; i++)
            {
                var e = _entities[i];
                if ((mask & MaskOf(e.State)) == 0) continue;
                if (q.Label != null && e.Label != q.Label) continue;
                if (q.Tag != null && !e.Tags.Contains(q.Tag)) continue;
                if (e.Confidence < q.MinConfidence) continue;
                if (q.FilterSurface && e.SurfaceId != q.SurfaceId) continue;
                if (q.HasNear && (e.Position - q.NearPoint).sqrMagnitude > radiusSq) continue;
                results.Add(e);
            }
        }

        static StateMask MaskOf(ObjectState state)
        {
            switch (state)
            {
                case ObjectState.TrackedStatic: return StateMask.Static;
                case ObjectState.TrackedMoving: return StateMask.Moving;
                case ObjectState.Occluded: return StateMask.Occluded;
                case ObjectState.Lost: return StateMask.Lost;
                case ObjectState.Dormant: return StateMask.Dormant;
                default: return StateMask.Candidate;
            }
        }

        // ---- Internals ----

        RealWorldObjectEntity Create(in ObjectObservation3D obs, double now)
        {
            var e = _pool.Count > 0 ? _pool.Pop() : new RealWorldObjectEntity();
            e.StableId = _nextStable++;
            e.TrackId = obs.TrackId;
            e.ClassId = obs.ClassId;
            e.Label = obs.Label;
            e.State = ObjectState.Candidate;
            e.Position = obs.Position;
            e.Rotation = obs.Orientation;
            e.Extents = obs.Extents;
            e.Velocity = Vector3.zero;
            e.Confidence = obs.Confidence3D;
            ApplyBelief(e, obs);
            e.Stability = 0f;
            e.ProxyType = ProxyType.Box;
            e.SurfaceId = -1;
            e.DepthQuality = obs.DepthQuality;
            e.FirstSeen = e.LastSeen = e.LastUpdate = now;
            e.CaptureTimestamp = -1;
            e.StaticPoseResidual = 0f;
            e.LostAt = 0;
            e.Observations = 1;
            e.ClampedJumps = 0;
            e.AnchorPosition = e.LastNavPosition = obs.Position;
            e.FastUpdates = 0;
            e.SlowSince = now;
            e.BlendRemaining = 0f;
            e.Tags.Clear();
            ApplyRoles(e);

            _entities.Add(e);
            _byStable[e.StableId] = e;
            if (_s.CandidateObservations <= 1) Promote(e, now);
            return e;
        }

        /// <summary>A candidate that was observed often enough becomes a real entity. This is the moment games hear about it.</summary>
        void Promote(RealWorldObjectEntity e, double now)
        {
            e.State = ObjectState.TrackedStatic;
            e.AnchorPosition = e.LastNavPosition = e.Position;
            e.SlowSince = now;
            AssignSurface(e);
            ObjectAdded?.Invoke(e);
            MarkNavDirty(e, now, true);
        }

        /// <summary>Candidates were never visible to games, so they leave without events.</summary>
        void DropCandidate(RealWorldObjectEntity e)
        {
            _entities.Remove(e);
            _byStable.Remove(e.StableId);
            Release(e);
        }

        void ApplyRoles(RealWorldObjectEntity e)
        {
            if (e.ClassId >= PlayerBlockClassIdMin)
            {
                foreach (var role in PlayerBlockRoles) e.Tags.Add(role);
                return;
            }

            if (_classes == null || !_classes.TryGet(e.ClassId, out var entry) || entry.roles == null) return;
            foreach (var role in entry.roles) e.Tags.Add(role);
        }

        RealWorldObjectEntity TryReassociate(in ObjectObservation3D obs, double now)
        {
            RealWorldObjectEntity best = null;
            var bestDist = _s.ReassociateDistance;
            for (var i = 0; i < _entities.Count; i++)
            {
                var c = _entities[i];
                if (c.ClassId != obs.ClassId) continue;
                if (c.State == ObjectState.Lost)
                {
                    if (now - c.LostAt > _s.LostMemorySeconds) continue;
                }
                else if (_s.Model != TrackingModel.WorldSpace || (c.State != ObjectState.Occluded && c.State != ObjectState.Dormant)
                         || now - c.LastSeen < _s.ReacquireUnseenSeconds)
                {
                    // WorldSpace also hands an unobserved Occluded or Dormant entity to a new track nearby: after a
                    // look-away or a hand move the tracker may start a new track for the same object (section 8).
                    continue;
                }

                var d = Vector3.Distance(c.Position, obs.Position);
                if (d > bestDist) continue;
                bestDist = d;
                best = c;
            }

            return best;
        }

        void Revive(RealWorldObjectEntity e, in ObjectObservation3D obs, double now)
        {
            e.State = ObjectState.TrackedStatic;
            e.BlendFrom = e.Position;
            e.BlendRemaining = _s.ReacquireBlendSeconds;
            e.FastUpdates = 0;
            e.AnchorPosition = e.Position;
            e.LastSeen = e.LastUpdate = now;
            e.Label = obs.Label;
            ObjectReacquired?.Invoke(e);
            MarkNavDirty(e, now, true);
            UpdatePose(e, obs, now);
        }

        void UpdatePose(RealWorldObjectEntity e, in ObjectObservation3D obs, double now)
        {
            if (e.State == ObjectState.Candidate)
            {
                e.Position = obs.Position;
                e.Rotation = obs.Orientation;
                e.Extents = obs.Extents;
                e.Confidence = Mathf.Lerp(e.Confidence, obs.Confidence3D, _s.ConfidenceSmoothing);
                ApplyBelief(e, obs);
                e.DepthQuality = obs.DepthQuality;
                e.LastSeen = e.LastUpdate = now;
                e.Observations++;
                if (e.Observations >= _s.CandidateObservations) Promote(e, now);
                return;
            }

            var dt = (float)Math.Max(1e-3, now - e.LastUpdate);
            var blending = e.BlendRemaining > 0f;
            var old = e.Position;
            var target = obs.Position;
            var delta = target - e.Position;
            e.StaticPoseResidual = e.State == ObjectState.TrackedStatic && !blending ? delta.magnitude : 0f;
            var maxJump = Mathf.Max(0.001f, _s.MaxJumpPerUpdate);
            var maxStep = Mathf.Min(maxJump, Mathf.Max(Mathf.Min(_s.MinJumpPerUpdate, maxJump), _s.MaxSpeed * dt));

            // Keep implausible jumps from teleporting the entity. A reacquire is blended instead, below.
            if (e.BlendRemaining <= 0f)
            {
                if (delta.magnitude > maxStep)
                {
                    target = e.Position + delta.normalized * maxStep;
                    e.ClampedJumps++;
                    delta = target - e.Position;
                }
            }

            // A static object ignores tiny changes, so its collider does not jitter.
            var hold = e.State == ObjectState.TrackedStatic && e.BlendRemaining <= 0f && delta.magnitude < _s.StaticHysteresis;

            if (e.BlendRemaining > 0f)
            {
                e.BlendRemaining = Mathf.Max(0f, e.BlendRemaining - dt);
                var t = 1f - e.BlendRemaining / Mathf.Max(0.001f, _s.ReacquireBlendSeconds);
                var eased = t * t * (3f - 2f * t);
                e.Position = Vector3.MoveTowards(old, Vector3.Lerp(e.BlendFrom, obs.Position, eased), maxStep);
            }
            else if (!hold)
            {
                var alpha = 1f - Mathf.Exp(-dt / Mathf.Max(0.001f, _s.SmoothingSeconds));
                e.Position = Vector3.Lerp(e.Position, target, alpha);
            }

            var newVelocity = blending ? Vector3.zero : (e.Position - old) / dt;
            e.Velocity = Vector3.Lerp(e.Velocity, newVelocity, 0.5f);

            // Holding still applies to position noise. A real turn in place must still reach the collider.
            if (!hold || Quaternion.Angle(e.Rotation, obs.Orientation) > _s.RotationHysteresisDegrees)
                e.Rotation = Quaternion.Slerp(e.Rotation, obs.Orientation, 0.25f);
            if (ExtentsChanged(e.Extents, obs.Extents)) e.Extents = Vector3.Lerp(e.Extents, obs.Extents, 0.35f);
            e.Confidence = Mathf.Lerp(e.Confidence, obs.Confidence3D, _s.ConfidenceSmoothing);
            ApplyBelief(e, obs);
            e.DepthQuality = obs.DepthQuality;
            e.LastSeen = e.LastUpdate = now;
            e.Observations++;
            e.Stability = Mathf.Min(1f, e.Observations / 10f);
            AssignSurface(e);

            if (blending)
            {
                e.AnchorPosition = e.Position;
                e.FastUpdates = 0;
            }
            else
            {
                UpdateMovement(e, now);
            }

            ObjectUpdated?.Invoke(e);
            if (e.State == ObjectState.TrackedMoving) ObjectPoseUpdated?.Invoke(new MoveEvent(e, now));
            MarkNavDirty(e, now, false);
        }

        bool ExtentsChanged(Vector3 current, Vector3 next)
        {
            var h = _s.ExtentHysteresis;
            return RelativeDiff(current.x, next.x) > h || RelativeDiff(current.y, next.y) > h || RelativeDiff(current.z, next.z) > h;
        }

        static float RelativeDiff(float a, float b) => Mathf.Abs(a - b) / Mathf.Max(0.001f, Mathf.Max(Mathf.Abs(a), Mathf.Abs(b)));

        void UpdateMovement(RealWorldObjectEntity e, double now)
        {
            var speed = e.Velocity.magnitude;
            if (e.State == ObjectState.TrackedStatic)
            {
                var displaced = Vector3.Distance(e.Position, e.AnchorPosition) > _s.MoveStartDisplacement;
                e.FastUpdates = speed > _s.MoveStartSpeed ? e.FastUpdates + 1 : 0;
                if (e.FastUpdates >= _s.MoveStartUpdates || displaced)
                {
                    e.State = ObjectState.TrackedMoving;
                    e.SlowSince = now;
                    ObjectMoveStarted?.Invoke(new MoveEvent(e, now));
                }
            }
            else if (e.State == ObjectState.TrackedMoving)
            {
                if (speed > _s.MoveStopSpeed) e.SlowSince = now;
                else if (now - e.SlowSince >= _s.MoveStopSeconds) EndMove(e, now);
            }
        }

        void EndMove(RealWorldObjectEntity e, double now)
        {
            e.State = ObjectState.TrackedStatic;
            e.FastUpdates = 0;
            e.AnchorPosition = e.Position;
            e.Velocity = Vector3.zero;
            ObjectMoveEnded?.Invoke(new MoveEvent(e, now));
            MarkNavDirty(e, now, true);
        }

        void AssignSurface(RealWorldObjectEntity e)
        {
            e.SurfaceId = -1;
            var bestDistance = float.MaxValue;
            for (var i = 0; i < _surfaces.Count; i++)
            {
                var s = _surfaces[i];
                if (s.Type != SurfaceType.HorizontalUp) continue;
                // Height of the object's base above the plane, and whether it lies inside the surface footprint.
                var local = Quaternion.Inverse(s.Rotation) * (e.Position - s.Center);
                var baseHeight = local.y - e.Extents.y * 0.5f;
                if (Mathf.Abs(local.x) > s.Size.x * 0.5f + 0.05f || Mathf.Abs(local.z) > s.Size.y * 0.5f + 0.05f) continue;
                var gap = Mathf.Abs(baseHeight);
                if (gap < 0.06f && gap < bestDistance)
                {
                    bestDistance = gap;
                    e.SurfaceId = s.SurfaceId;
                }
            }
        }

        void MarkNavDirty(RealWorldObjectEntity e, double now, bool force)
        {
            if (!force
                && Vector3.Distance(e.Position, e.LastNavPosition) < _s.NavDirtyDistance
                && Quaternion.Angle(e.Rotation, e.LastNavRotation) < _s.NavDirtyDegrees
                && !ExtentsChanged(e.LastNavExtents, e.Extents)) return;
            var region = new Bounds(e.LastNavPosition, e.Extents);
            region.Encapsulate(new Bounds(e.Position, e.Extents));
            e.LastNavPosition = e.Position;
            e.LastNavRotation = e.Rotation;
            e.LastNavExtents = e.Extents;
            NavigationDirty?.Invoke(new NavigationDirtyEvent(region, e.StableId, now));
        }

        void Remove(RealWorldObjectEntity e)
        {
            _relations.RemoveEntity(e.StableId);
            _entities.Remove(e);
            _byStable.Remove(e.StableId);
            ObjectRemoved?.Invoke(e);
            Release(e);
        }

        void Release(RealWorldObjectEntity e)
        {
            e.Label = null;
            e.Tags.Clear();
            _pool.Push(e);
        }
    }
}
