using System;
using UnityEngine;

namespace RealityForge.Core
{
    /// <summary>
    /// Build facts shown on the debug screen and written into exported logs (S1-T02).
    /// The build script writes BuildMetadata.json into a gitignored Resources folder before every build.
    /// Editor and test runs that have no such file report a "dev-local" placeholder.
    /// </summary>
    [Serializable]
    public sealed class BuildMetadata
    {
        public const string ResourceName = "BuildMetadata";

        public string gitCommit = "unknown";
        public string version = "0.0.0";
        public string buildDate = "unknown";
        public bool dirty;

        public static readonly BuildMetadata DevLocal = new BuildMetadata { gitCommit = "dev-local", version = "0.0.0", buildDate = "n/a" };

        /// <summary>Short hash for on-screen display, for example "a1b2c3d" or "a1b2c3d+dirty".</summary>
        public string ShortHash
        {
            get
            {
                var h = string.IsNullOrEmpty(gitCommit) ? "unknown" : gitCommit;
                if (h.Length > 7 && IsHex(h)) h = h.Substring(0, 7);
                return dirty ? h + "+dirty" : h;
            }
        }

        public override string ToString() => $"{version} ({ShortHash}) built {buildDate}";

        /// <summary>Parses JSON produced by the build script. Never throws. Returns DevLocal on bad input.</summary>
        public static BuildMetadata Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return DevLocal;
            try
            {
                var parsed = JsonUtility.FromJson<BuildMetadata>(json);
                return parsed ?? DevLocal;
            }
            catch (ArgumentException)
            {
                return DevLocal;
            }
        }

        static bool IsHex(string s)
        {
            foreach (var c in s)
            {
                var ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            return true;
        }

        static BuildMetadata _cached;

        /// <summary>Loads the metadata once from Resources. Safe to call from any code on the main thread.</summary>
        public static BuildMetadata Current
        {
            get
            {
                if (_cached != null) return _cached;
                var asset = Resources.Load<TextAsset>(ResourceName);
                _cached = asset != null ? Parse(asset.text) : DevLocal;
                return _cached;
            }
        }
    }
}
