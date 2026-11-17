using System;
using System.Collections;
using NUnit.Framework;
using RealityForge.Bootstrap;
using RealityForge.Core;
using RealityForge.Gameplay.Builder;
using RealityForge.Interaction;
using RealityForge.PhysicsProxies;
using RealityForge.WorldModel;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>
    /// S4-T01: the generated Free Builder scene through the real app state machine. Props, a binding and the gesture
    /// subscription are created in the mode, and leaving the mode must remove every one of them, cycle after cycle.
    /// </summary>
    public class BuilderModeCycleTests
    {
        const float StepTimeout = 15f;
        const int Cycles = 3;

        AppFlow _flow;
        SettingsService _settings;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Services.ResetForTests();
            SceneManager.LoadScene("Bootstrap", LoadSceneMode.Single);
            yield return WaitFor(() => Services.Current.TryGet<AppFlow>(out _flow) && SceneLoaded(SceneModeLoader.MenuScene), "menu to appear");
            Services.Current.TryGet(out _settings);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var root in Object.FindObjectsByType<AppRoot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.Destroy(root.gameObject);
            yield return null;
            yield return null;
            yield return TestScenes.UnloadAll();
            Services.ResetForTests();
        }

        static bool SceneLoaded(string name)
        {
            var s = SceneManager.GetSceneByName(name);
            return s.IsValid() && s.isLoaded;
        }

        static IEnumerator WaitFor(Func<bool> condition, string what)
        {
            var end = Time.realtimeSinceStartup + StepTimeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out waiting for " + what);
                yield return null;
            }
        }

        /// <summary>Feeds the scene's real world model a book seen for 1.5 s, on its own clock, so it becomes tracked.</summary>
        static int AddTrackedBook()
        {
            Assert.That(Services.Current.TryGet<IRealityWorld>(out var world), Is.True, "the mode's world is registered");
            var registry = (ObjectRegistry)world;
            var end = Time.realtimeSinceStartupAsDouble;
            RealWorldObjectEntity book = null;
            for (var i = 0; i <= 15; i++)
            {
                var t = end - 1.5 + i * 0.1;
                book = registry.Apply(new ObjectObservation3D
                {
                    TrackId = 901,
                    Label = "book",
                    Timestamp = t,
                    Position = new Vector3(0f, -0.98f, 0.6f),
                    Orientation = Quaternion.identity,
                    Extents = new Vector3(0.2f, 0.04f, 0.15f),
                    Confidence3D = 0.9f,
                    DepthQuality = DepthQuality.Good,
                    UsedDepth = true,
                    ValidDepthSamples = 100,
                }, t);
            }

            Assert.That(book, Is.Not.Null);
            Assert.That(book.State, Is.EqualTo(ObjectState.TrackedStatic).Or.EqualTo(ObjectState.TrackedMoving), "setup: the book is tracked");
            return book.StableId;
        }

        [UnityTest]
        public IEnumerator LeavingFreeBuilderRemovesPropsBindingsAndGestureListeners()
        {
            var input = Object.FindFirstObjectByType<InteractionInput>();
            Assert.That(input, Is.Not.Null, "Bootstrap has the input service");
            var inputBaseline = input.SubscriberCount;
            var flowBaseline = _flow.SubscriberCount;
            var settingsBaseline = _settings.SubscriberCount;

            for (var cycle = 0; cycle < Cycles; cycle++)
            {
                var label = "cycle " + cycle;
                Assert.That(_flow.SelectMode(GameMode.FreeBuilder), Is.True, label);
                yield return WaitFor(() => _flow.State == AppState.ModePlaying, label + " to start playing");
                yield return WaitFor(() => Services.Current.TryGet<IBindingService>(out _), label + " binding service");

                var builder = Object.FindFirstObjectByType<BuilderController>();
                Assert.That(builder, Is.Not.Null, label + ": the scene has the Builder");
                Assert.That(builder.Catalog, Is.Not.Null, label + ": with its palette");
                Assert.That(Object.FindFirstObjectByType<BuilderView>(), Is.Not.Null, label + ": and its buttons");
                Assert.That(input.SubscriberCount, Is.EqualTo(inputBaseline + 2), label + ": the Builder and its Mark object tool listen to gestures");

                var bookId = AddTrackedBook();
                var tower = builder.PlaceAt(builder.Catalog.Find("tower"), new Vector3(0f, -0.96f, 0.6f), 0f);
                builder.PlaceAt(builder.Catalog.Find("ball"), new Vector3(0.2f, -1f, 0.6f), 0f);
                builder.PlaceAt(builder.Catalog.Find("pillar"), new Vector3(-0.2f, -1f, 0.6f), 0f);
                builder.Select(tower);
                Assert.That(builder.BindSelected(), Is.True, label + ": " + builder.Hint);
                Assert.That(tower.BoundEntityId, Is.EqualTo(bookId));
                Services.Current.TryGet<IBindingService>(out var bindings);
                Assert.That(bindings.Count, Is.EqualTo(1), label);
                yield return null;

                Assert.That(_flow.Pause(), Is.True, label + ": pause");
                Assert.That(_flow.RequestReturnToMenu(), Is.True, label + ": request return");
                Assert.That(_flow.ConfirmReturnToMenu(), Is.True, label + ": confirm return");
                yield return WaitFor(() => SceneLoaded(SceneModeLoader.MenuScene) && !SceneLoaded(SceneModeLoader.SceneNameFor(GameMode.FreeBuilder)), label + " to return to menu");
                yield return null;

                Assert.That(bindings.Count, Is.EqualTo(0), label + ": no binding outlives the mode");
                Assert.That(Services.Current.TryGet<IBindingService>(out _), Is.False, label + ": binding service unregistered");
                Assert.That(Object.FindObjectsByType<PlacedProp>(FindObjectsInactive.Include, FindObjectsSortMode.None), Is.Empty, label + ": no props left");
                Assert.That(Object.FindObjectsByType<BuilderController>(FindObjectsInactive.Include, FindObjectsSortMode.None), Is.Empty, label + ": no Builder left");
                Assert.That(input.SubscriberCount, Is.EqualTo(inputBaseline), label + ": gesture listeners");
                Assert.That(_flow.SubscriberCount, Is.EqualTo(flowBaseline), label + ": flow subscribers");
                Assert.That(_settings.SubscriberCount, Is.EqualTo(settingsBaseline), label + ": settings subscribers");
            }
        }

        [UnityTest]
        public IEnumerator TheSavePanelSavesRenamesLoadsAndDeletesWithConfirmation()
        {
            Assert.That(_flow.SelectMode(GameMode.FreeBuilder), Is.True);
            yield return WaitFor(() => _flow.State == AppState.ModePlaying, "playing");
            var builder = Object.FindFirstObjectByType<BuilderController>();
            var panel = Object.FindFirstObjectByType<BuilderSavePanel>();
            Assert.That(panel, Is.Not.Null, "the scene has the save panel");

            // Never touch the real saves on this machine.
            var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rf-builder-panel-" + Guid.NewGuid().ToString("N"));
            builder.ConfigureSaves(dir);
            try
            {
                panel.Open();
                Assert.That(panel.IsOpen, Is.True);

                builder.PlaceAt(builder.Catalog.Find("block"), new Vector3(0f, -1f, 0.6f), 0f);
                panel.Save(1);
                Assert.That(builder.Saves.Describe(1).PropCount, Is.EqualTo(1), "an empty slot saves on the first tap");

                builder.PlaceAt(builder.Catalog.Find("pillar"), new Vector3(0.1f, -1f, 0.6f), 0f);
                panel.Save(1);
                Assert.That(builder.Saves.Describe(1).PropCount, Is.EqualTo(1), "saving over a scene asks first");
                panel.Save(1);
                Assert.That(builder.Saves.Describe(1).PropCount, Is.EqualTo(2), "the second tap saves over it");

                panel.BeginRename(1);
                panel.ConfirmRename("Kitchen");
                Assert.That(builder.Saves.Describe(1).Name, Is.EqualTo("Kitchen"));

                builder.ResetScene();
                panel.Load(1);
                Assert.That(builder.Props, Has.Count.EqualTo(2));
                Assert.That(panel.IsOpen, Is.False, "loading closes the panel");

                panel.Open();
                panel.Delete(1);
                Assert.That(builder.Saves.Describe(1).IsEmpty, Is.False, "deleting asks first");
                panel.Delete(1);
                Assert.That(builder.Saves.Describe(1).IsEmpty, Is.True);
            }
            finally
            {
                if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
            }
        }
    }
}
