using System;
using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace RealityForge.AR
{
    /// <summary>IPlaneProvider on top of ARPlaneManager and ARRaycastManager. Only upward-facing horizontal planes count.</summary>
    public sealed class ArFoundationPlanes : MonoBehaviour, IPlaneProvider
    {
        [SerializeField] ARPlaneManager _planes;
        [SerializeField] ARRaycastManager _raycasts;

        // Reused to avoid per-tap allocations.
        static readonly List<ARRaycastHit> Hits = new List<ARRaycastHit>(16);

        public event Action PlanesChanged;

        public int PlaneCount => _planes != null && _planes.enabled ? CountHorizontal() : 0;

        void OnEnable()
        {
            if (_planes != null) _planes.trackablesChanged.AddListener(OnTrackablesChanged);
        }

        void OnDisable()
        {
            if (_planes != null) _planes.trackablesChanged.RemoveListener(OnTrackablesChanged);
        }

        void OnTrackablesChanged(ARTrackablesChangedEventArgs<ARPlane> args) => PlanesChanged?.Invoke();

        public bool TryRaycast(Vector2 screenPoint, out PlaneHit hit)
        {
            hit = default;
            if (_planes == null || _raycasts == null || !_raycasts.enabled) return false;
            if (!_raycasts.Raycast(screenPoint, Hits, TrackableType.PlaneWithinPolygon)) return false;

            for (var i = 0; i < Hits.Count; i++)
            {
                var candidate = Hits[i];
                var plane = _planes.GetPlane(candidate.trackableId);
                if (plane == null || plane.alignment != PlaneAlignment.HorizontalUp) continue;
                hit = new PlaneHit
                {
                    Pose = candidate.pose,
                    Distance = candidate.distance,
                    PlaneId = candidate.trackableId.ToString(),
                };
                return true;
            }

            return false;
        }

        public bool TryGetSupportPlane(out Plane plane)
        {
            plane = default;
            if (_planes == null || !_planes.enabled) return false;

            ARPlane best = null;
            var bestArea = 0f;
            foreach (var p in _planes.trackables)
            {
                if (p.alignment != PlaneAlignment.HorizontalUp || p.subsumedBy != null) continue;
                var area = p.size.x * p.size.y;
                if (area > bestArea)
                {
                    bestArea = area;
                    best = p;
                }
            }

            if (best == null) return false;
            plane = new Plane(best.transform.up, best.transform.position);
            return true;
        }

        int CountHorizontal()
        {
            var n = 0;
            foreach (var plane in _planes.trackables)
                if (plane.alignment == PlaneAlignment.HorizontalUp && plane.subsumedBy == null) n++;
            return n;
        }
    }
}
