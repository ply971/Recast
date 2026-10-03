using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Gameplay.Builder;
using RealityForge.PhysicsProxies;
using UnityEditor;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>S4-T01: the generated palette follows the rules, and the rules catch broken palettes.</summary>
    public class PropCatalogTests
    {
        /// <summary>Where BuilderAssetGenerator writes the palette.</summary>
        const string CatalogPath = "Assets/RealityForge/Gameplay/Builder/Data/PropCatalog.asset";

        readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _created)
                if (o != null) Object.DestroyImmediate(o);
            _created.Clear();
        }

        static PropCatalog Generated()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PropCatalog>(CatalogPath);
            Assert.That(catalog, Is.Not.Null, "Generate it with RealityForge > Setup > Generate Scenes.");
            return catalog;
        }

        [Test]
        public void TheGeneratedPaletteIsValid()
        {
            var errors = new List<string>();
            Assert.That(Generated().Validate(errors), Is.True, string.Join("\n", errors));
        }

        [Test]
        public void ThePaletteOffersEveryRequiredKindAndBallAndCrateAreDynamic()
        {
            var catalog = Generated();
            Assert.That(catalog.Props.Count, Is.InRange(PropCatalog.MinProps, PropCatalog.MaxProps));
            foreach (var kind in PropCatalog.RequiredKinds)
                Assert.That(catalog.Props, Has.Some.Matches<PropDefinition>(p => p.Kind == kind), kind.ToString());
            foreach (var p in catalog.Props)
            {
                var shouldFall = p.Kind == PropKind.Ball || p.Kind == PropKind.Crate;
                Assert.That(p.Dynamic, Is.EqualTo(shouldFall), p.Id);
                Assert.That(p.Bindable, Is.EqualTo(!shouldFall), p.Id);
            }
        }

        [Test]
        public void PropsAreTabletopSizedAndStandOnTheirPivot()
        {
            foreach (var p in Generated().Props)
            {
                Assert.That(p.Size.x, Is.InRange(0.02f, 0.25f), p.Id);
                Assert.That(p.Size.y, Is.InRange(0.02f, 0.25f), p.Id);
                Assert.That(p.Size.z, Is.InRange(0.01f, 0.25f), p.Id);

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(p.Prefab);
                _created.Add(instance);
                var bounds = new Bounds();
                var first = true;
                foreach (var r in instance.GetComponentsInChildren<Renderer>())
                {
                    if (first) bounds = r.bounds;
                    else bounds.Encapsulate(r.bounds);
                    first = false;
                }

                Assert.That(bounds.min.y, Is.EqualTo(0f).Within(0.003f), p.Id + " stands on its pivot");
            }
        }

        [Test]
        public void ValidationReportsATooSmallPaletteMissingKindsAndDuplicateIds()
        {
            var catalog = ScriptableObject.CreateInstance<PropCatalog>();
            _created.Add(catalog);
            var prefab = new GameObject("Prop", typeof(Rigidbody));
            prefab.GetComponent<Rigidbody>().isKinematic = true;
            var collider = new GameObject("Part", typeof(BoxCollider));
            collider.layer = PhysicsLayers.Virtual;
            collider.transform.SetParent(prefab.transform);
            _created.Add(prefab);

            catalog.SetProps(new[]
            {
                new PropDefinition { Id = "tower", DisplayName = "Tower", Kind = PropKind.Tower, Prefab = prefab },
                new PropDefinition { Id = "tower", DisplayName = "Tower 2", Kind = PropKind.Tower, Prefab = prefab },
            });

            var errors = new List<string>();
            Assert.That(catalog.Validate(errors), Is.False);
            Assert.That(errors, Has.Some.Contains("needs 8 to 12"));
            Assert.That(errors, Has.Some.Contains("'tower' is used twice"));
            Assert.That(errors, Has.Some.Contains("No Robot"));
            Assert.That(errors, Has.Some.Contains("No Ball"));
        }

        [Test]
        public void ValidationReportsPrefabsThatCannotBeHitOrHaveTheWrongBody()
        {
            var catalog = ScriptableObject.CreateInstance<PropCatalog>();
            _created.Add(catalog);
            var bare = new GameObject("Bare");
            _created.Add(bare);
            var wrongLayer = new GameObject("WrongLayer", typeof(Rigidbody), typeof(BoxCollider));
            _created.Add(wrongLayer);

            catalog.SetProps(new[]
            {
                new PropDefinition { Id = "bare", DisplayName = "Bare", Kind = PropKind.Decoration, Prefab = bare },
                new PropDefinition { Id = "ball", DisplayName = "Ball", Kind = PropKind.Ball, Prefab = wrongLayer, Dynamic = false },
                new PropDefinition { Id = "none", DisplayName = "None", Kind = PropKind.Decoration },
            });

            var errors = new List<string>();
            catalog.Validate(errors);
            Assert.That(errors, Has.Some.Contains("bare has no collider"));
            Assert.That(errors, Has.Some.Contains("bare has no Rigidbody"));
            Assert.That(errors, Has.Some.Contains("not on the Virtual layer"));
            Assert.That(errors, Has.Some.Contains("ball is static but its body is not kinematic"));
            Assert.That(errors, Has.Some.Contains("none has no prefab"));
        }
    }
}
