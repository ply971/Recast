using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.WorldModel
{
    /// <summary>Lifecycle of a real object as games see it (ARCHITECTURE.md section 8).</summary>
    public enum ObjectState
    {
        /// <summary>Seen but not stable yet. Not exposed to games.</summary>
        Candidate,
        TrackedStatic,
        TrackedMoving,
        /// <summary>Not seen for a short while. The pose is frozen, the proxy stays.</summary>
        Occluded,
        /// <summary>Grace period exceeded. The proxy is off. The entity is remembered briefly so its ID can come back.</summary>
        Lost,

        /// <summary>
        /// WorldSpace only: unseen for a long while (10 s by default) but with no evidence that it is gone, for example
        /// because the player looked away. The proxy stays, marked stale, and the entity can be reacquired.
        /// </summary>
        Dormant,
    }

    public enum ProxyType
    {
        Box,
        Capsule,
        Convex,
    }

    public enum SurfaceType
    {
        HorizontalUp,
        HorizontalDown,
        Vertical,
    }

    /// <summary>A real object in world space, with a stable ID that survives detector cycles and short losses.</summary>
    public sealed class RealWorldObjectEntity
    {
        public int StableId;
        public int TrackId;
        public int ClassId;
        public string Label;
        public ObjectState State;

        /// <summary>Smoothed pose that gameplay and proxies use. Raw observations only nudge it.</summary>
        public Vector3 Position;

        public Quaternion Rotation = Quaternion.identity;

        /// <summary>Approximate size in meters: width, height, depth.</summary>
        public Vector3 Extents;

        public Vector3 Velocity;

        /// <summary>Confidence of the latest observation, smoothed.</summary>
        public float Confidence;

        /// <summary>How settled the entity is, from 0 to 1. Grows with consistent observations. Separate from confidence.</summary>
        public float Stability;

        public ProxyType ProxyType = ProxyType.Box;
        public int SurfaceId = -1;
        public RealityForge.Core.DepthQuality DepthQuality;
        public double FirstSeen;
        public double LastSeen;
        public double LastUpdate;
        /// <summary>Capture time of the latest detection feeding this entity; negative when unavailable.</summary>
        public double CaptureTimestamp = -1;

        /// <summary>Distance from the held static pose to the latest measurement, in meters.</summary>
        public float StaticPoseResidual;
        public double LostAt;
        public int Observations;
        public int ClampedJumps;

        /// <summary>Game roles and free tags, for example obstacle, cover, platform-anchor.</summary>
        public readonly HashSet<string> Tags = new HashSet<string>();

        // Working fields owned by the registry.
        internal Vector3 AnchorPosition;
        internal Vector3 LastNavPosition;
        internal Quaternion LastNavRotation = Quaternion.identity;
        internal Vector3 LastNavExtents;
        internal int FastUpdates;
        internal double SlowSince;
        internal float BlendRemaining;
        internal Vector3 BlendFrom;

        /// <summary>Belief that the object exists, as log-odds (ExistenceModel). Copied from its track.</summary>
        public float ExistenceLogOdds;

        public float Existence => RealityForge.Core.ExistenceModel.Probability(ExistenceLogOdds);

        /// <summary>Standard deviation of the position in meters, and the relative one of the extents.</summary>
        public float PositionSigma;
        public float SizeSigma;

        public bool IsActive => State == ObjectState.TrackedStatic || State == ObjectState.TrackedMoving || State == ObjectState.Occluded
                                || State == ObjectState.Dormant;

        public bool IsMoving => State == ObjectState.TrackedMoving;

        /// <summary>Bounds of the object in world space, ignoring rotation. Good enough for broad checks.</summary>
        public Bounds Bounds => new Bounds(Position, Extents);

        public bool HasTag(string tag) => Tags.Contains(tag);
    }

    public sealed class SurfaceEntity
    {
        public int SurfaceId;
        public SurfaceType Type;
        public Vector3 Center;
        public Quaternion Rotation = Quaternion.identity;

        /// <summary>Width and depth in meters, in the surface's own axes.</summary>
        public Vector2 Size;

        public float TrackingQuality = 1f;

        public Vector3 Normal => Rotation * Vector3.up;

        public float Area => Size.x * Size.y;

        public Plane ToPlane() => new Plane(Normal, Center);
    }

    [Flags]
    public enum StateMask
    {
        None = 0,
        Static = 1 << 0,
        Moving = 1 << 1,
        Occluded = 1 << 2,
        Lost = 1 << 3,
        Candidate = 1 << 4,
        Dormant = 1 << 5,

        /// <summary>What games normally want: anything with an active proxy.</summary>
        Active = Static | Moving | Occluded | Dormant,
        All = Static | Moving | Occluded | Lost | Candidate | Dormant,
    }

    /// <summary>Filter for GetObjects. Every field is optional. Results go into a caller-supplied list, so a query allocates nothing.</summary>
    public struct ObjectQuery
    {
        public string Label;
        public string Tag;
        public StateMask States;
        public float MinConfidence;
        public bool HasNear;
        public Vector3 NearPoint;
        public float NearRadius;
        public int SurfaceId;
        public bool FilterSurface;

        public static ObjectQuery Active => new ObjectQuery { States = StateMask.Active };

        public ObjectQuery WithLabel(string label)
        {
            Label = label;
            return this;
        }

        public ObjectQuery WithTag(string tag)
        {
            Tag = tag;
            return this;
        }

        public ObjectQuery Near(Vector3 point, float radius)
        {
            HasNear = true;
            NearPoint = point;
            NearRadius = radius;
            return this;
        }

        public ObjectQuery OnSurface(int surfaceId)
        {
            FilterSurface = true;
            SurfaceId = surfaceId;
            return this;
        }

        public ObjectQuery WithStates(StateMask states)
        {
            States = states;
            return this;
        }

        public ObjectQuery WithMinConfidence(float value)
        {
            MinConfidence = value;
            return this;
        }
    }

    [Serializable]
    public sealed class WorldSettings
    {
        /// <summary>Time constant of pose smoothing. Larger is smoother but lags more.</summary>
        public float SmoothingSeconds = 0.08f;

        /// <summary>A static object ignores position changes smaller than this, so its collider does not jitter.</summary>
        public float StaticHysteresis = 0.006f;

        /// <summary>A static object ignores orientation changes smaller than this, in degrees.</summary>
        public float RotationHysteresisDegrees = 5f;

        /// <summary>Extents change only when they differ by more than this share.</summary>
        public float ExtentHysteresis = 0.10f;

        public float MoveStartSpeed = 0.05f;
        public float MoveStartDisplacement = 0.03f;
        public int MoveStartUpdates = 2;
        public float MoveStopSpeed = 0.02f;
        public float MoveStopSeconds = 0.5f;

        /// <summary>Anything faster than this in one step is clamped. A phone tracking a hand-held object stays well below it.</summary>
        public float MaxSpeed = 4f;

        /// <summary>
        /// Smallest step the speed clamp allows. Smoothing trails the measurement, so at a high observation rate a
        /// pure speed clamp would leave an entity permanently behind a real movement.
        /// </summary>
        public float MinJumpPerUpdate = 0.05f;

        /// <summary>Absolute bound per observation, even after a long gap between observations.</summary>
        public float MaxJumpPerUpdate = 0.25f;

        public float ReacquireBlendSeconds = 0.25f;

        /// <summary>A lost entity is remembered this long, so a new track of the same class nearby gets its old ID back.</summary>
        public float LostMemorySeconds = 6f;

        public float ReassociateDistance = 0.25f;

        /// <summary>Navigation is marked dirty only after an object moved this far.</summary>
        public float NavDirtyDistance = 0.03f;

        public float ConfidenceSmoothing = 0.3f;

        /// <summary>
        /// An active object that has not been observed for this long is lost, whatever the tracker says. This catches a
        /// stopped or reset perception pipeline, so no invisible collider outlives the real object.
        /// </summary>
        public float StaleSeconds = 4f;

        /// <summary>Navigation is also marked dirty when an object turned this far since the last update.</summary>
        public float NavDirtyDegrees = 10f;

        /// <summary>A new entity stays a hidden candidate until it was observed this many times. Games never see candidates.</summary>
        public int CandidateObservations = 2;

        /// <summary>A candidate that is not observed for this long is dropped without any event.</summary>
        public float CandidateTimeoutSeconds = 1f;

        /// <summary>Legacy or WorldSpace existence (S3-T09). Set from the app setting each frame.</summary>
        public RealityForge.Core.TrackingModel Model = RealityForge.Core.TrackingModel.Legacy;

        /// <summary>WorldSpace: unseen this long, an active entity becomes Dormant. Its proxy stays (section 8).</summary>
        public float DormantAfterSeconds = 10f;

        /// <summary>WorldSpace: unseen this long, an entity is Lost whatever its existence (section 8).</summary>
        public float LongUnseenSeconds = 60f;

        /// <summary>
        /// WorldSpace: an Occluded or Dormant entity unobserved for at least this long can be taken over by a new track
        /// of its class within ReassociateDistance, keeping its stable ID.
        /// </summary>
        public float ReacquireUnseenSeconds = 0.5f;
    }

    public readonly struct MoveEvent
    {
        public readonly RealWorldObjectEntity Entity;
        public readonly double Time;

        public MoveEvent(RealWorldObjectEntity entity, double time)
        {
            Entity = entity;
            Time = time;
        }
    }

    /// <summary>The region of the world whose walkable space may have changed because an object moved.</summary>
    public readonly struct NavigationDirtyEvent
    {
        public readonly Bounds Region;
        public readonly int StableId;
        public readonly double Time;

        public NavigationDirtyEvent(Bounds region, int stableId, double time)
        {
            Region = region;
            StableId = stableId;
            Time = time;
        }
    }
}
