using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace RealityForge.AR
{
    /// <summary>
    /// Printed marker cards through AR Foundation image tracking (S7-T01): ARCore Augmented Images on Android, ARKit
    /// image tracking on iOS. Reports every card the session knows about with its latest pose.
    /// </summary>
    public sealed class ArFoundationImageMarkers : MonoBehaviour, IImageMarkerProvider
    {
        [SerializeField] ARTrackedImageManager _images;

        readonly HashSet<string> _logged = new HashSet<string>();

        public void GetMarkers(List<MarkerSighting> results)
        {
            results.Clear();
            if (_images == null || !_images.enabled || _images.subsystem == null) return;
            foreach (var image in _images.trackables)
            {
                var name = image.referenceImage.name;
                if (string.IsNullOrEmpty(name)) continue;
                var tracking = image.trackingState == TrackingState.Tracking;
                if (tracking && _logged.Add(name)) Log.Info(LogCategory.AR, "marker card found: " + name + " size=" + image.size.ToString("F3"));
                var t = image.transform;
                results.Add(new MarkerSighting
                {
                    Name = name,
                    Position = t.position,
                    Rotation = t.rotation,
                    // image.size is in real meters; the XR Origin's scale (Ground mode, S7-T06) turns it into game units.
                    Size = image.size * t.lossyScale.x,
                    IsTracking = tracking,
                });
            }
        }
    }
}
