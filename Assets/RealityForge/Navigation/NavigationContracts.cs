using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Navigation
{
    public enum PathResult
    {
        Found,

        /// <summary>Every route between start and goal is blocked.</summary>
        NoPath,

        /// <summary>No walkable surface is known yet, for example before the desk was scanned.</summary>
        NoSurface,

        /// <summary>The start or goal is off the surface.</summary>
        OutsideField,

        /// <summary>The start is inside an obstacle with no free space nearby.</summary>
        StartBlocked,

        /// <summary>The goal is inside an obstacle with no free space nearby.</summary>
        GoalBlocked,

        /// <summary>The search hit its work limit before reaching the goal. Try again next frame.</summary>
        Budget,
    }

    /// <summary>Raised once per frame at most, after obstacles changed. Paths computed before Version are stale.</summary>
    public readonly struct NavigationChange
    {
        public readonly int Version;
        public readonly bool SurfaceChanged;

        public NavigationChange(int version, bool surfaceChanged)
        {
            Version = version;
            SurfaceChanged = surfaceChanged;
        }
    }

    /// <summary>
    /// Shared walkable space on the tabletop for Tiny World, Defense and Puzzle (ARCHITECTURE.md section 10).
    /// Real objects with an obstacle role block it. Positions are world space and are projected onto the surface.
    /// </summary>
    public interface INavigationField
    {
        bool IsReady { get; }

        /// <summary>Increases every time obstacles or the surface change.</summary>
        int Version { get; }

        bool HasPath(Vector3 start, Vector3 goal);

        /// <summary>Fills the caller's list with world-space waypoints, start first. Allocates nothing.</summary>
        PathResult RequestPath(Vector3 start, Vector3 goal, List<Vector3> path);

        /// <summary>True when the point is on the surface and not inside an obstacle.</summary>
        bool IsWalkable(Vector3 point);

        event Action<NavigationChange> ObstaclesChanged;
    }
}
