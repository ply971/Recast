using System.Collections.Generic;

namespace RealityForge.SimLab
{
    /// <summary>How well the app perceived one object of the virtual room during a run.</summary>
    public sealed class ObjectScore
    {
        public ObjectScore(string id, string cocoClass, bool supported)
        {
            Id = id;
            CocoClass = cocoClass;
            Supported = supported;
        }

        public string Id { get; }
        public string CocoClass { get; }

        /// <summary>False for a class the app does not track, such as an apple: it must never appear.</summary>
        public bool Supported { get; }

        /// <summary>Run time of the first matching entity, or negative when never matched.</summary>
        public double FirstMatched = -1;

        /// <summary>Samples with the object inside the phone's view.</summary>
        public int InView;

        /// <summary>Samples, while in view, with an active entity of the right class near the true position.</summary>
        public int Matched;

        /// <summary>Distance from the matched entity to the true centre, per matched sample, in meters.</summary>
        public readonly List<float> Errors = new List<float>(1024);

        /// <summary>Distance from the entity's physics proxy to the true centre, per matched sample with a proxy.</summary>
        public readonly List<float> ProxyErrors = new List<float>(1024);

        /// <summary>
        /// When no entity matched, the distance to the nearest active entity of the same class, if any. Large values
        /// mean the app sees the object but places it far from where it is.
        /// </summary>
        public readonly List<float> MissDistances = new List<float>(256);

        /// <summary>Every stable ID matched to this object. More than one means the app lost its identity.</summary>
        public readonly List<int> StableIds = new List<int>(4);

        /// <summary>Stable ID of the latest match, or -1.</summary>
        public int CurrentStableId = -1;

        /// <summary>Error of the latest match in meters, or negative when the latest sample had no match.</summary>
        public float CurrentError = -1f;

        public float Recall => InView > 0 ? Matched / (float)InView : 0f;
        public int IdSwitches => StableIds.Count > 1 ? StableIds.Count - 1 : 0;
    }
}
