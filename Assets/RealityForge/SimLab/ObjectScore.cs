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

        /// <summary>Run time the object was first inside the phone's view, or negative.</summary>
        public double FirstInView = -1;

        /// <summary>Run time of the first sample with a proxy on the object, or negative.</summary>
        public double FirstProxy = -1;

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

        /// <summary>Times the matched stable ID changed between consecutive matches.</summary>
        public int IdChanges;

        /// <summary>Stable ID of the latest match, or -1.</summary>
        public int CurrentStableId = -1;

        /// <summary>Error of the latest match in meters, or negative when the latest sample had no match.</summary>
        public float CurrentError = -1f;

        /// <summary>Seconds the object existed after the app first saw it, and how many of them it had a proxy.</summary>
        public double EligibleSeconds;
        public double ProxySeconds;

        /// <summary>Proxy appearing or disappearing while the object existed.</summary>
        public int ProxyTransitions;

        public bool HadProxy;

        /// <summary>Timeline of proxy changes and identity changes, for reading a failed run.</summary>
        public readonly List<string> Events = new List<string>(32);

        /// <summary>Lowest existence probability of the matched entity after the app first saw the object, or 1.</summary>
        public float MinExistence = 1f;

        /// <summary>Run time the object was removed from the room, or negative.</summary>
        public double RemovedAt = -1;

        /// <summary>Seconds from removal until no proxy of its class remained at its spot, or negative while one remains.</summary>
        public double RemovalLatency = -1;

        public float Recall => InView > 0 ? Matched / (float)InView : 0f;
        public int IdSwitches => IdChanges;

        /// <summary>Share of the eligible time with a proxy, or negative before the app has seen the object.</summary>
        public float ProxyAvailability => EligibleSeconds > 0 ? (float)(ProxySeconds / EligibleSeconds) : -1f;

        /// <summary>Proxy transitions per minute of eligible time.</summary>
        public float FlickerPerMinute => EligibleSeconds > 0 ? (float)(ProxyTransitions / (EligibleSeconds / 60.0)) : 0f;

        /// <summary>Seconds from first in view to the first proxy, or negative.</summary>
        public double TimeToFirstProxy => FirstProxy >= 0 && FirstInView >= 0 ? FirstProxy - FirstInView : -1;
    }
}
