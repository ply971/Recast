using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Core
{
    [Serializable]
    public sealed class ClassEntry
    {
        public int id;
        public string label;

        /// <summary>Game roles this class can play, for example obstacle, cover, platform-anchor.</summary>
        public string[] roles = Array.Empty<string>();
    }

    /// <summary>
    /// Supported object classes. The JSON comes from MLTools/classes.yaml through the generator, so the
    /// Python tools and Unity share one source of truth (S2-T02).
    /// </summary>
    [Serializable]
    public sealed class ClassMap
    {
        public int version = 1;
        public ClassEntry[] classes = Array.Empty<ClassEntry>();

        Dictionary<int, ClassEntry> _byId;

        public int Count => classes?.Length ?? 0;

        public const string ResourceName = "ClassMap";

        /// <summary>Loads the label map generated from MLTools/classes.yaml. Returns an empty map when it is missing.</summary>
        public static ClassMap LoadFromResources()
        {
            var asset = Resources.Load<TextAsset>(ResourceName);
            return asset != null ? Parse(asset.text) : new ClassMap();
        }

        public static ClassMap Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new ClassMap();
            try
            {
                var map = JsonUtility.FromJson<ClassMap>(json) ?? new ClassMap();
                if (map.classes == null) map.classes = Array.Empty<ClassEntry>();
                return map;
            }
            catch (ArgumentException)
            {
                return new ClassMap();
            }
        }

        public bool TryGet(int id, out ClassEntry entry)
        {
            if (_byId == null)
            {
                _byId = new Dictionary<int, ClassEntry>(classes.Length);
                foreach (var c in classes)
                    if (c != null) _byId[c.id] = c;
            }

            return _byId.TryGetValue(id, out entry);
        }

        public string LabelFor(int id) => TryGet(id, out var e) ? e.label : "class " + id;

        public bool HasRole(int id, string role)
        {
            if (!TryGet(id, out var e) || e.roles == null) return false;
            foreach (var r in e.roles)
                if (r == role) return true;
            return false;
        }
    }
}
