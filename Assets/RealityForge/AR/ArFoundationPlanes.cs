using System;
using System.Collections.Generic;
using RealityForge.Core;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace RealityForge.AR
{
    /// <summary>IPlaneProvider on top of ARPlaneManager and ARRaycastManager. Only upward-facing horizontal planes count.</summary>
    public sealed class ArFoundationPlanes : MonoBehaviour, IPlaneProvider, ISupportSurfaceRaycaster
    {
        [SerializeField] ARPlaneManager _planes;
        [SerializeField] ARRaycastManager _raycasts;

        XROrigin _origin;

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

        public bool TryRaycastSupport(Ray ray, out float distance, out Vector3 normal)
        {
            // A plane's polygon is the surface seen so far; its bounds also cover an edge that the scan has not
            // reached yet, which matters for an object standing near the edge of the desk.
            if (TryRaycastSupport(ray, TrackableType.PlaneWithinPolygon, out distance, out normal)) return true;
            return TryRaycastSupport(ray, TrackableType.PlaneWithinBounds, out distance, out normal);
        }

        bool TryRaycastSupport(Ray ray, TrackableType types, out float distance, out Vector3 normal)
        {
            distance = 0f;
            normal = Vector3.up;
            if (_planes == null || _raycasts == null || !_raycasts.enabled) return false;
            if (!_raycasts.Raycast(ray, Hits, types)) return false;

            // Hits are sorted nearest first.
            for (var i = 0; i < Hits.Count; i++)
            {
                var plane = _planes.GetPlane(Hits[i].trackableId);
                if (plane == null || plane.alignment != PlaneAlignment.HorizontalUp || plane.subsumedBy != null) continue;
                distance = Hits[i].distance;
                normal = plane.transform.up;
                return true;
            }

            return false;
        }

        public bool TryGetSupportPlane(out Plane plane)
        {
            plane = default;
            if (_planes == null || !_planes.enabled) return false;

            // The desk, not simply the largest plane: see DeskPlaneRule. Without a camera every plane counts as below it.
            if (_origin == null) _origin = _planes.GetComponent<XROrigin>();
            var cameraHeight = _origin != null && _origin.Camera != null ? _origin.Camera.transform.position.y : float.MaxValue;

            ARPlane best = null;
            var bestArea = 0f;
            var bestHeight = 0f;
            foreach (var p in _planes.trackables)
            {
                if (p.alignment != PlaneAlignment.HorizontalUp || p.subsumedBy != null) continue;
                var area = p.size.x * p.size.y;
                var height = p.transform.position.y;
                if (DeskPlaneRule.IsBetter(height, area, best != null, bestHeight, bestArea, cameraHeight))
                {
                    bestArea = area;
                    bestHeight = height;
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
