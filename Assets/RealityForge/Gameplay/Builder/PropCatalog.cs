using System;
using System.Collections.Generic;
using RealityForge.PhysicsProxies;
using UnityEngine;

namespace RealityForge.Gameplay.Builder
{
    /// <summary>What a prop is for. The palette must offer every kind in <see cref="PropCatalog.RequiredKinds"/>.</summary>
    public enum PropKind
    {
        Robot,
        Tower,
        Ramp,
        Portal,
        Target,
        Ball,
        Crate,
        Light,
        Decoration,
    }

    /// <summary>One entry of the Builder palette. Prefabs stand on their pivot, which is the centre of their base.</summary>
    [Serializable]
    public sealed class PropDefinition
    {
        public string Id;
        public string DisplayName;
        public PropKind Kind;
        public GameObject Prefab;

        /// <summary>Falls and bounces (ball, crate). Dynamic props are dropped, never bound.</summary>
        public bool Dynamic;

        /// <summary>Width, height and depth of the prefab at scale 1, in meters. Written by the generator.</summary>
        public Vector3 Size = new Vector3(0.05f, 0.05f, 0.05f);

        public float MinScale = 0.5f;
        public float MaxScale = 2.5f;

        public bool Bindable => !Dynamic;
    }

    /// <summary>
    /// The Free Builder palette (S4-T01, PROJECT_SPEC.md section 2.7). Built by the editor generator
    /// (RealityForge > Setup > Generate Scenes), never edited by hand.
    /// </summary>
    [CreateAssetMenu(menuName = "RealityForge/Builder Prop Catalog", fileName = "PropCatalog")]
    public sealed class PropCatalog : ScriptableObject
    {
        public const int MinProps = 8;
        public const int MaxProps = 12;

        public static readonly PropKind[] RequiredKinds =
        {
            PropKind.Robot, PropKind.Tower, PropKind.Ramp, PropKind.Portal, PropKind.Target, PropKind.Ball, PropKind.Crate, PropKind.Light,
        };

        [SerializeField] List<PropDefinition> _props = new List<PropDefinition>();

        public IReadOnlyList<PropDefinition> Props => _props;

        public PropDefinition Find(string id)
        {
            foreach (var p in _props)
                if (p != null && p.Id == id) return p;
            return null;
        }

        /// <summary>Replaces the entries. Used by the generator and by tests.</summary>
        public void SetProps(IEnumerable<PropDefinition> props)
        {
            _props.Clear();
            _props.AddRange(props);
        }

        /// <summary>Checks the palette rules. Returns true when there is nothing to report.</summary>
        public bool Validate(List<string> errors)
        {
            errors.Clear();
            if (_props.Count < MinProps || _props.Count > MaxProps)
                errors.Add($"The palette has {_props.Count} props; it needs {MinProps} to {MaxProps}.");

            var ids = new HashSet<string>();
            var kinds = new HashSet<PropKind>();
            foreach (var p in _props)
            {
                if (p == null)
                {
                    errors.Add("An entry is empty.");
                    continue;
                }

                var name = string.IsNullOrEmpty(p.Id) ? "(no id)" : p.Id;
                if (string.IsNullOrEmpty(p.Id)) errors.Add("An entry has no id.");
                else if (!ids.Add(p.Id)) errors.Add($"The id '{p.Id}' is used twice.");
                if (string.IsNullOrEmpty(p.DisplayName)) errors.Add($"{name} has no display name.");
                if (p.Size.x <= 0f || p.Size.y <= 0f || p.Size.z <= 0f) errors.Add($"{name} has no size.");
                if (p.MinScale <= 0f || p.MinScale > 1f || p.MaxScale < 1f) errors.Add($"{name} must allow scale 1 between a positive minimum and the maximum.");
                kinds.Add(p.Kind);
                ValidatePrefab(p, name, errors);
            }

            foreach (var k in RequiredKinds)
                if (!kinds.Contains(k)) errors.Add($"No {k} in the palette.");
            return errors.Count == 0;
        }

        static void ValidatePrefab(PropDefinition p, string name, List<string> errors)
        {
            if (p.Prefab == null)
            {
                errors.Add($"{name} has no prefab.");
                return;
            }

            var colliders = p.Prefab.GetComponentsInChildren<Collider>(true);
            if (colliders.Length == 0) errors.Add($"{name} has no collider, so it cannot be selected or hit.");
            foreach (var c in colliders)
                if (c.gameObject.layer != PhysicsLayers.Virtual) errors.Add($"{name}: collider on '{c.name}' is not on the Virtual layer.");

            var body = p.Prefab.GetComponent<Rigidbody>();
            if (body == null) errors.Add($"{name} has no Rigidbody on its root.");
            else if (body.isKinematic == p.Dynamic) errors.Add(p.Dynamic ? $"{name} is dynamic but its body is kinematic." : $"{name} is static but its body is not kinematic.");
        }
    }
}
