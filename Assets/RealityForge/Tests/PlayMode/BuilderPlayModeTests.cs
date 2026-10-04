using System;
using System.Collections;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Gameplay.Builder;
using RealityForge.Interaction;
using RealityForge.PhysicsProxies;
using RealityForge.WorldModel;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>
    /// S4-T01: the Free Builder against the scripted mock world, in real frames and real physics. Gestures come from
    /// a fake input service, surfaces from a flat desk at y = 0. No camera feed and no ML.
    /// </summary>
    public class BuilderPlayModeTests
    {
        const string CatalogPath = "Assets/RealityForge/Gameplay/Builder/Data/PropCatalog.asset";
        static readonly Vector3 BookPosition = new Vector3(0f, 0.02f, 0f);
        static readonly Vector3 BookExtents = new Vector3(0.2f, 0.04f, 0.15f);
        const float BookTop = 0.04f;

        sealed class FakeInput : IInteractionInput
        {
            public event Action<InteractionEvent> Gesture;
            public InputSource LastSource => InputSource.Simulated;
            public bool HandActive => false;
            public int Subscribers => Gesture?.GetInvocationList().Length ?? 0;

            public void Raise(GestureKind kind, Vector2 position, float scale = 1f, float degrees = 0f) =>
                Gesture?.Invoke(new InteractionEvent { Kind = kind, Source = InputSource.Simulated, Position = position, Scale = scale, RotationDegrees = degrees });
        }

        /// <summary>A flat desk at y = 0 seen through the main camera.</summary>
        sealed class FlatDesk : IPlaneProvider
        {
            public int PlaneCount => 1;
            public event Action PlanesChanged { add { } remove { } }

            public bool TryRaycast(Vector2 screenPoint, out PlaneHit hit)
            {
                hit = default;
                var ray = Camera.main.ScreenPointToRay(screenPoint);
                if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out var distance)) return false;
                hit = new PlaneHit { Pose = new Pose(ray.GetPoint(distance), Quaternion.identity), Distance = distance, PlaneId = "desk" };
                return true;
            }

            public bool TryGetSupportPlane(out Plane plane)
            {
                plane = new Plane(Vector3.up, Vector3.zero);
                return true;
            }
        }

        PropCatalog _catalog;
        MockWorldProvider _mock;
        FakeInput _input;
        GameObject _camera, _desk, _bindingHost, _proxyHost, _builderHost;
        BuilderController _builder;
        string _saveDir;

        [SetUp]
        public void SetUp()
        {
#if UNITY_EDITOR
            _catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<PropCatalog>(CatalogPath);
#endif
            if (_catalog == null) Assert.Ignore("The Builder palette is only loadable in the editor.");

            Services.ResetForTests();
            _mock = new MockWorldProvider();
            _input = new FakeInput();
            Services.Current.Register<IRealityWorld>(_mock.World);
            Services.Current.Register<IInteractionInput>(_input);
            Services.Current.Register<IPlaneProvider>(new FlatDesk());

            _camera = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" };
            _camera.transform.position = new Vector3(0f, 0.45f, -0.45f);
            _camera.transform.LookAt(new Vector3(0f, 0f, 0.05f));

            // The desk's proxy: real props land on it like they land on ProxyManager's surface collider.
            _desk = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _desk.name = "DeskProxy";
            _desk.layer = PhysicsLayers.RealProxy;
            _desk.transform.position = new Vector3(0f, -0.005f, 0f);
            _desk.transform.localScale = new Vector3(2f, 0.01f, 2f);

            _bindingHost = new GameObject("Bindings", typeof(BindingRuntime));
            _saveDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rf-builder-play-" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in new[] { _builderHost, _proxyHost, _bindingHost, _desk, _camera })
                if (go != null) Object.Destroy(go);
            Services.ResetForTests();
            if (_saveDir != null && System.IO.Directory.Exists(_saveDir)) System.IO.Directory.Delete(_saveDir, true);
        }

        IEnumerator StartBuilder(bool withProxies = false)
        {
            ProxyManager proxies = null;
            if (withProxies)
            {
                _proxyHost = new GameObject("Proxies");
                proxies = _proxyHost.AddComponent<ProxyManager>();
                proxies.Bind(_mock.World);
            }

            _builderHost = new GameObject("Builder");
            _builderHost.SetActive(false);
            _builder = _builderHost.AddComponent<BuilderController>();
            _builder.Configure(_catalog, proxies);
            _builder.ConfigureSaves(_saveDir);
            _builderHost.SetActive(true);
            yield return null;
            yield return new WaitForFixedUpdate();
        }

        /// <summary>Lets the mock world and the frame loop run until the mock clock reaches the time.</summary>
        IEnumerator Run(double until)
        {
            while (_mock.Now < until)
            {
                _mock.Update(_mock.Now + Math.Max(Time.deltaTime, 0.02));
                yield return null;
            }
        }

        static Vector2 ScreenOf(Vector3 world) => Camera.main.WorldToScreenPoint(world);

        PropDefinition Prop(string id)
        {
            var p = _catalog.Find(id);
            Assert.That(p, Is.Not.Null, id);
            return p;
        }

        IBindingService Bindings
        {
            get
            {
                Assert.That(Services.Current.TryGet<IBindingService>(out var b), Is.True, "binding service registered");
                return b;
            }
        }

        [UnityTest]
        public IEnumerator TappingTheDeskWithAPropPickedPlacesItThereAndSelectsIt()
        {
            yield return StartBuilder();
            _builder.Arm(Prop("tower"));
            Assert.That(_builder.Hint, Does.Contain("place the tower"));

            var target = new Vector3(0.1f, 0f, 0.12f);
            _input.Raise(GestureKind.Select, ScreenOf(target));

            Assert.That(_builder.Props.Count, Is.EqualTo(1));
            var tower = _builder.Props[0];
            Assert.That(Vector3.Distance(tower.transform.position, target), Is.LessThan(0.005f), "stands where the desk was tapped");
            Assert.That(_builder.Selected, Is.SameAs(tower));
            Assert.That(_builder.Armed, Is.Null, "one placement per pick");

            // It faces the camera.
            var toCamera = _camera.transform.position - tower.transform.position;
            toCamera.y = 0f;
            Assert.That(Vector3.Angle(tower.transform.forward, toCamera), Is.LessThan(1f));
        }

        [UnityTest]
        public IEnumerator ATapOnAPropSelectsItAndATapOnEmptyDeskDeselects()
        {
            yield return StartBuilder();
            var block = _builder.PlaceAt(Prop("block"), new Vector3(-0.1f, 0f, 0.1f), 0f);
            var pillar = _builder.PlaceAt(Prop("pillar"), new Vector3(0.12f, 0f, 0.1f), 0f);
            yield return new WaitForFixedUpdate();

            _input.Raise(GestureKind.Select, ScreenOf(block.transform.position + Vector3.up * 0.025f));
            Assert.That(_builder.Selected, Is.SameAs(block));
            _input.Raise(GestureKind.Select, ScreenOf(pillar.transform.position + Vector3.up * 0.05f));
            Assert.That(_builder.Selected, Is.SameAs(pillar));
            _input.Raise(GestureKind.Select, ScreenOf(new Vector3(0f, 0f, 0.4f)));
            Assert.That(_builder.Selected, Is.Null);
        }

        [UnityTest]
        public IEnumerator DraggingAPropMovesItAlongTheDesk()
        {
            yield return StartBuilder();
            var block = _builder.PlaceAt(Prop("block"), Vector3.zero, 0f);
            yield return new WaitForFixedUpdate();

            _input.Raise(GestureKind.DragStart, ScreenOf(Vector3.zero));
            Assert.That(_builder.Selected, Is.SameAs(block), "dragging a prop selects it");
            _input.Raise(GestureKind.Drag, ScreenOf(new Vector3(0.08f, 0f, 0.05f)));
            _input.Raise(GestureKind.Drag, ScreenOf(new Vector3(0.15f, 0f, 0.1f)));
            _input.Raise(GestureKind.DragEnd, ScreenOf(new Vector3(0.15f, 0f, 0.1f)));

            Assert.That(Vector3.Distance(block.transform.position, new Vector3(0.15f, 0f, 0.1f)), Is.LessThan(0.01f));

            // A drag that starts on empty desk moves nothing.
            _input.Raise(GestureKind.DragStart, ScreenOf(new Vector3(-0.2f, 0f, 0.3f)));
            _input.Raise(GestureKind.Drag, ScreenOf(new Vector3(-0.1f, 0f, 0.3f)));
            _input.Raise(GestureKind.DragEnd, ScreenOf(new Vector3(-0.1f, 0f, 0.3f)));
            Assert.That(Vector3.Distance(block.transform.position, new Vector3(0.15f, 0f, 0.1f)), Is.LessThan(0.01f));
        }

        [UnityTest]
        public IEnumerator PinchAndTwistScaleAndTurnTheSelectedProp()
        {
            yield return StartBuilder();
            var tower = _builder.PlaceAt(Prop("tower"), Vector3.zero, 40f);
            _builder.Select(tower);

            _input.Raise(GestureKind.Pinch, Vector2.zero, scale: 1.5f);
            Assert.That(tower.Scale, Is.EqualTo(1.5f).Within(1e-4f));
            Assert.That(tower.transform.localScale.x, Is.EqualTo(1.5f).Within(1e-4f));
            _input.Raise(GestureKind.Pinch, Vector2.zero, scale: 10f);
            Assert.That(tower.Scale, Is.EqualTo(tower.Definition.MaxScale), "clamped");

            _input.Raise(GestureKind.Rotate, Vector2.zero, degrees: 30f);
            Assert.That(tower.Yaw, Is.EqualTo(10f).Within(0.01f), "counter-clockwise on screen turns it counter-clockwise from above");
        }

        [UnityTest]
        public IEnumerator TheButtonsDoEveryEditWithoutGestures()
        {
            yield return StartBuilder();
            var block = _builder.PlaceAt(Prop("block"), Vector3.zero, 0f);
            _builder.Select(block);

            _builder.StepScaleSelected(1);
            Assert.That(block.Scale, Is.EqualTo(BuilderEdits.ScaleStep).Within(1e-4f));
            _builder.StepScaleSelected(-1);
            Assert.That(block.Scale, Is.EqualTo(1f).Within(1e-4f));

            _builder.RotateSelected(BuilderEdits.RotateStep);
            Assert.That(block.Yaw, Is.EqualTo(BuilderEdits.RotateStep).Within(0.01f));

            // The camera looks along +Z, so right is +X and away is +Z.
            _builder.Nudge(NudgeDirection.Right);
            _builder.Nudge(NudgeDirection.Away);
            _builder.Nudge(NudgeDirection.Away);
            Assert.That(block.transform.position.x, Is.EqualTo(BuilderEdits.NudgeStep).Within(1e-4f));
            Assert.That(block.transform.position.z, Is.EqualTo(2f * BuilderEdits.NudgeStep).Within(1e-4f));
            _builder.Nudge(NudgeDirection.Left);
            _builder.Nudge(NudgeDirection.Toward);
            Assert.That(block.transform.position.x, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(block.transform.position.z, Is.EqualTo(BuilderEdits.NudgeStep).Within(1e-4f));

            _builder.Deselect();
            Assert.That(_builder.Selected, Is.Null);
        }

        [UnityTest]
        public IEnumerator ABoundPropFollowsItsRealObjectAndDeletingItLeavesNoBinding()
        {
            _mock.Hold(0, 1.0, 1, "book", BookPosition, BookExtents)
                .Slide(1.0, 2.0, 1, "book", BookPosition, BookPosition + new Vector3(0.3f, 0f, 0f), BookExtents)
                .Hold(2.0, 3.0, 1, "book", BookPosition + new Vector3(0.3f, 0f, 0f), BookExtents);
            yield return StartBuilder();
            yield return Run(0.9);

            var tower = _builder.PlaceAt(Prop("tower"), new Vector3(0.02f, BookTop, 0f), 0f);
            _builder.Select(tower);
            Assert.That(_builder.BindSelected(), Is.True, _builder.Hint);
            Assert.That(tower.IsBound, Is.True);
            Assert.That(_builder.Hint, Does.Contain("rides on the book"));
            Assert.That(Bindings.Count, Is.EqualTo(1));

            yield return Run(2.9);
            Assert.That(tower.transform.position.x, Is.EqualTo(0.32f).Within(0.03f), "the tower followed the book");
            Assert.That(tower.transform.position.y, Is.EqualTo(BookTop).Within(0.01f), "and stayed on top of it");

            _builder.DeleteSelected();
            Assert.That(_builder.Props.Count, Is.EqualTo(0));
            Assert.That(Bindings.Count, Is.EqualTo(0), "no orphaned binding");
        }

        [UnityTest]
        public IEnumerator ABoundPropDraggedAcrossItsObjectStaysBoundAndDraggedOffItIsReleased()
        {
            _mock.Hold(0, 30.0, 1, "book", BookPosition, BookExtents);
            yield return StartBuilder(withProxies: true);
            yield return Run(0.9);

            var tower = _builder.PlaceAt(Prop("tower"), new Vector3(-0.05f, BookTop, 0f), 0f);
            _builder.Select(tower);
            Assert.That(_builder.BindSelected(), Is.True);
            yield return new WaitForFixedUpdate();

            // Along the book's top: still on it.
            _input.Raise(GestureKind.DragStart, ScreenOf(new Vector3(-0.05f, BookTop, 0f)));
            _input.Raise(GestureKind.Drag, ScreenOf(new Vector3(0.05f, BookTop, 0f)));
            _input.Raise(GestureKind.DragEnd, ScreenOf(new Vector3(0.05f, BookTop, 0f)));
            Assert.That(tower.IsBound, Is.True, _builder.Hint);
            Assert.That(Bindings.Count, Is.EqualTo(1));
            yield return new WaitForFixedUpdate();

            // Off the book, far across the desk: released.
            _input.Raise(GestureKind.DragStart, ScreenOf(tower.transform.position));
            _input.Raise(GestureKind.Drag, ScreenOf(new Vector3(0.4f, 0f, 0.2f)));
            _input.Raise(GestureKind.DragEnd, ScreenOf(new Vector3(0.4f, 0f, 0.2f)));
            Assert.That(tower.IsBound, Is.False);
            Assert.That(Bindings.Count, Is.EqualTo(0));
            Assert.That(_builder.Hint, Does.Contain("no longer bound"));
        }

        [UnityTest]
        public IEnumerator BindingNeedsATrackedObjectNearbyAndBallsCannotBeBound()
        {
            _mock.Hold(0, 30.0, 1, "book", BookPosition, BookExtents);
            yield return StartBuilder();
            yield return Run(0.9);

            var far = _builder.PlaceAt(Prop("tower"), new Vector3(0f, 0f, 0.5f), 0f);
            _builder.Select(far);
            Assert.That(_builder.BindSelected(), Is.False);
            Assert.That(far.IsBound, Is.False);
            Assert.That(_builder.Hint, Does.Contain("No tracked real object near"));

            var ball = _builder.PlaceAt(Prop("ball"), new Vector3(0f, BookTop, 0f), 0f);
            _builder.Select(ball);
            Assert.That(_builder.BindSelected(), Is.False);
            Assert.That(_builder.Hint, Does.Contain("cannot be bound"));
            Assert.That(Bindings.Count, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator DuplicatingABoundPropMakesAnUnboundCopyBesideIt()
        {
            _mock.Hold(0, 30.0, 1, "book", BookPosition, BookExtents);
            yield return StartBuilder();
            yield return Run(0.9);

            var robot = _builder.PlaceAt(Prop("robot"), new Vector3(0f, BookTop, 0f), 0f);
            _builder.Select(robot);
            _builder.StepScaleSelected(1);
            Assert.That(_builder.BindSelected(), Is.True);

            var copy = _builder.DuplicateSelected();
            Assert.That(copy, Is.Not.Null);
            Assert.That(copy, Is.Not.SameAs(robot));
            Assert.That(_builder.Selected, Is.SameAs(copy));
            Assert.That(copy.IsBound, Is.False);
            Assert.That(copy.Scale, Is.EqualTo(robot.Scale).Within(1e-4f));
            Assert.That(copy.Definition, Is.SameAs(robot.Definition));
            var gap = Vector3.Distance(copy.transform.position, robot.transform.position);
            Assert.That(gap, Is.GreaterThanOrEqualTo(robot.Definition.Size.x * robot.Scale), "beside it, not inside it");
            Assert.That(Bindings.Count, Is.EqualTo(1), "only the original is bound");

            _builder.Delete(robot);
            Assert.That(Bindings.Count, Is.EqualTo(0));
            Assert.That(_builder.Props, Has.Count.EqualTo(1).And.Contains(copy));
        }

        [UnityTest]
        public IEnumerator ResetRemovesEveryPropAndBinding()
        {
            _mock.Hold(0, 30.0, 1, "book", BookPosition, BookExtents);
            yield return StartBuilder();
            yield return Run(0.9);

            var tower = _builder.PlaceAt(Prop("tower"), new Vector3(0f, BookTop, 0f), 0f);
            _builder.Select(tower);
            _builder.BindSelected();
            _builder.PlaceAt(Prop("ball"), new Vector3(0.2f, 0f, 0.1f), 0f);
            _builder.PlaceAt(Prop("crate"), new Vector3(-0.2f, 0f, 0.1f), 0f);
            _builder.Arm(Prop("portal"));
            Assert.That(Bindings.Count, Is.EqualTo(1));

            _builder.ResetScene();
            yield return null;

            Assert.That(_builder.Props.Count, Is.EqualTo(0));
            Assert.That(_builder.Selected, Is.Null);
            Assert.That(_builder.Armed, Is.Null);
            Assert.That(Bindings.Count, Is.EqualTo(0));
            Assert.That(Object.FindObjectsByType<PlacedProp>(FindObjectsSortMode.None), Is.Empty);
        }

        [UnityTest]
        public IEnumerator ABallDroppedOnARealObjectRestsOnItsProxy()
        {
            _mock.Hold(0, 1.0, 1, "book", BookPosition, BookExtents);
            _mock.Update(1.0);
            yield return StartBuilder(withProxies: true);
            yield return new WaitForSeconds(0.2f);

            var ball = _builder.PlaceAt(Prop("ball"), new Vector3(0.03f, BookTop, 0.02f), 0f);
            Assert.That(ball.transform.position.y, Is.EqualTo(BookTop + BuilderController.DropHeight).Within(1e-4f), "balls start above the point");
            yield return new WaitForSeconds(2f);

            Assert.That(ball.transform.position.y, Is.GreaterThan(BookTop - 0.005f), "it rests on the book's proxy, not on the desk");
            Assert.That(Mathf.Abs(ball.transform.position.x), Is.LessThan(0.1f));
            Assert.That(Mathf.Abs(ball.transform.position.z), Is.LessThan(0.075f));

            var crate = _builder.PlaceAt(Prop("crate"), new Vector3(0.4f, 0f, 0f), 0f);
            yield return new WaitForSeconds(1.5f);
            Assert.That(crate.transform.position.y, Is.EqualTo(0f).Within(0.01f), "a crate beside the book lands on the desk");
        }

        [UnityTest]
        public IEnumerator OnlyTwelveBallsAndCratesAtOnce()
        {
            yield return StartBuilder();
            var tower = _builder.PlaceAt(Prop("tower"), new Vector3(0.3f, 0f, 0.3f), 0f);
            var first = _builder.PlaceAt(Prop("ball"), new Vector3(-0.3f, 0f, 0f), 0f);
            for (var i = 1; i < BuilderController.MaxDynamic + 3; i++)
                _builder.PlaceAt(Prop(i % 2 == 0 ? "ball" : "crate"), new Vector3(-0.3f + i * 0.05f, 0f, 0f), 0f);
            yield return null;

            var dynamicCount = 0;
            foreach (var p in _builder.Props)
                if (p.Definition.Dynamic) dynamicCount++;
            Assert.That(dynamicCount, Is.EqualTo(BuilderController.MaxDynamic));
            Assert.That(first == null, Is.True, "the oldest ball went first");
            Assert.That(_builder.Props, Contains.Item(tower), "static props are never trimmed");
        }

        [UnityTest]
        public IEnumerator DisablingTheBuilderReleasesPropsBindingsAndInput()
        {
            _mock.Hold(0, 30.0, 1, "book", BookPosition, BookExtents);
            yield return StartBuilder();
            yield return Run(0.9);
            Assert.That(_input.Subscribers, Is.EqualTo(1));

            var tower = _builder.PlaceAt(Prop("tower"), new Vector3(0f, BookTop, 0f), 0f);
            _builder.Select(tower);
            _builder.BindSelected();
            _builder.PlaceAt(Prop("ball"), new Vector3(0.2f, 0f, 0f), 0f);
            _builder.ToggleAxes();
            yield return null;

            _builderHost.SetActive(false);
            yield return null;

            Assert.That(_input.Subscribers, Is.EqualTo(0), "gesture subscription released");
            Assert.That(Bindings.Count, Is.EqualTo(0), "bindings released");
            Assert.That(Object.FindObjectsByType<PlacedProp>(FindObjectsSortMode.None), Is.Empty, "props removed");
            Assert.That(Object.FindObjectsByType<WorldAxes>(FindObjectsSortMode.None), Is.Empty, "axes removed");
        }

        [UnityTest]
        public IEnumerator ARealObjectThatIsForgottenReleasesItsPropWhereItStands()
        {
            _mock.Hold(0, 1.0, 1, "book", BookPosition, BookExtents).Lose(1.2, 1);
            yield return StartBuilder();
            yield return Run(0.9);

            var tower = _builder.PlaceAt(Prop("tower"), new Vector3(0f, BookTop, 0f), 0f);
            _builder.Select(tower);
            Assert.That(_builder.BindSelected(), Is.True);

            // Lost objects are remembered for a while; run until the registry forgets the book.
            var deadline = Time.realtimeSinceStartup + 30f;
            while (tower.IsBound && Time.realtimeSinceStartup < deadline)
            {
                _mock.Update(_mock.Now + 1.0);
                yield return null;
            }

            Assert.That(tower.IsBound, Is.False, "the binding ended when the book was forgotten");
            Assert.That(_builder.Props, Contains.Item(tower), "the prop stays");
            Assert.That(Bindings.Count, Is.EqualTo(0));
        }

        // ---- S4-T02: save and load ----

        /// <summary>Builds a small scene on the book, saves it to slot 1 and closes the Builder, as leaving the mode would.</summary>
        IEnumerator SaveASceneWithATowerOnTheBook()
        {
            var tower = _builder.PlaceAt(Prop("tower"), new Vector3(0.03f, BookTop, 0.01f), 25f);
            _builder.Select(tower);
            _builder.StepScaleSelected(1);
            Assert.That(_builder.BindSelected(), Is.True, _builder.Hint);
            _builder.PlaceAt(Prop("block"), new Vector3(0.3f, 0f, 0.2f), 70f);
            var crate = _builder.PlaceAt(Prop("crate"), new Vector3(-0.3f, 0f, 0.1f), 0f);
            yield return new WaitForSeconds(1.2f);
            Assert.That(crate.transform.position.y, Is.EqualTo(0f).Within(0.01f), "setup: the crate has landed");

            Assert.That(_builder.SaveToSlot(1, "Desk"), Is.True, _builder.Hint);
            Assert.That(_builder.Hint, Does.Contain("Saved 3 props"));
            Object.Destroy(_builderHost);
            yield return null;
            Assert.That(Bindings.Count, Is.EqualTo(0), "closing the Builder released the binding");
        }

        [UnityTest]
        public IEnumerator ASavedSceneLoadsIntoAFreshBuilderAndRidesOnTheSameObjectAgain()
        {
            // The book stays until 1 s (the save and the load happen before that on the mock clock), then slides 20 cm.
            _mock.Surface(0, 1, new Vector3(0f, 0f, 0.1f), new Vector2(1.2f, 0.8f))
                .Hold(0, 1.0, 1, "book", BookPosition, BookExtents)
                .Slide(1.0, 2.0, 1, "book", BookPosition, BookPosition + new Vector3(0.2f, 0f, 0f), BookExtents)
                .Hold(2.0, 4.0, 1, "book", BookPosition + new Vector3(0.2f, 0f, 0f), BookExtents);
            yield return StartBuilder();
            yield return Run(0.9);
            yield return SaveASceneWithATowerOnTheBook();

            yield return StartBuilder();
            Assert.That(_builder.Props, Is.Empty, "a fresh Builder starts empty");
            Assert.That(_builder.LoadFromSlot(1), Is.True, _builder.Hint);

            Assert.That(_builder.Props, Has.Count.EqualTo(3));
            var tower = Find("tower");
            Assert.That(tower.IsBound, Is.True, "rides on the book again");
            Assert.That(tower.MissingBindingLabel, Is.Null);
            Assert.That(tower.Scale, Is.EqualTo(BuilderEdits.ScaleStep).Within(1e-4f));
            Assert.That(Vector3.Distance(tower.transform.position, new Vector3(0.03f, BookTop, 0.01f)), Is.LessThan(0.005f));
            Assert.That(tower.Yaw, Is.EqualTo(25f).Within(0.5f));
            Assert.That(Bindings.Count, Is.EqualTo(1));

            var block = Find("block");
            Assert.That(Vector3.Distance(block.transform.position, new Vector3(0.3f, 0f, 0.2f)), Is.LessThan(0.005f));
            Assert.That(block.Yaw, Is.EqualTo(70f).Within(0.5f));
            Assert.That(Find("crate").transform.position.y, Is.EqualTo(0f).Within(0.01f), "a saved crate comes back where it rested, without a drop");

            Assert.That(_builder.Hint, Does.Contain("Loaded 3 props").And.Contain("rides on its real object again"));
            Assert.That(_builder.Hint, Does.Not.Contain("Re-scan"), "same desk, same place");

            // The binding works: the book moves and the tower follows.
            yield return Run(3.0);
            Assert.That(tower.transform.position.x, Is.EqualTo(0.23f).Within(0.03f));
        }

        [UnityTest]
        public IEnumerator WithoutTheBoundObjectThePropLoadsUnboundAndSaysWhatIsMissing()
        {
            _mock.Surface(0, 1, new Vector3(0f, 0f, 0.1f), new Vector2(1.2f, 0.8f)).Hold(0, 60.0, 1, "book", BookPosition, BookExtents);
            yield return StartBuilder();
            yield return Run(0.9);
            yield return SaveASceneWithATowerOnTheBook();

            // A new session in which the book is not on the desk.
            var empty = new MockWorldProvider();
            empty.Surface(0, 1, new Vector3(0f, 0f, 0.1f), new Vector2(1.2f, 0.8f));
            empty.Update(0.5);
            Services.Current.Unregister<IRealityWorld>();
            Services.Current.Register<IRealityWorld>(empty.World);
            yield return null;

            yield return StartBuilder();
            Assert.That(_builder.LoadFromSlot(1), Is.True);
            var tower = Find("tower");
            Assert.That(tower.IsBound, Is.False);
            Assert.That(tower.MissingBindingLabel, Is.EqualTo("book"));
            Assert.That(Vector3.Distance(tower.transform.position, new Vector3(0.03f, BookTop, 0.01f)), Is.LessThan(0.005f), "at its last known place");
            Assert.That(Bindings.Count, Is.EqualTo(0), "no broken binding");
            Assert.That(_builder.Hint, Does.Contain("could not find its real object and is unbound"));

            _builder.Select(tower);
            Assert.That(_builder.Hint, Does.Contain("was on a book that is not tracked now"));

            // Saving again keeps the missing binding, so a later load next to the book can restore it.
            Assert.That(_builder.SaveToSlot(2, "Without book"), Is.True);
            var again = _builder.Saves.Load(2).File;
            Assert.That(again.props.Find(p => p.id == "tower").binding.bound, Is.True);
            Assert.That(again.props.Find(p => p.id == "tower").binding.label, Is.EqualTo("book"));
        }

        [UnityTest]
        public IEnumerator ADifferentDeskAsksForARescanAndPutsPropsOnTheDeskAsItIsNow()
        {
            _mock.Surface(0, 1, new Vector3(0f, 0f, 0.1f), new Vector2(1.2f, 0.8f));
            yield return StartBuilder();
            yield return Run(0.5);
            _builder.PlaceAt(Prop("pillar"), new Vector3(0.1f, 0f, 0.1f), 0f);
            Assert.That(_builder.SaveToSlot(3), Is.True);
            Object.Destroy(_builderHost);
            yield return null;

            // The app restarted from another spot: the desk is 12 cm higher in session coordinates.
            var moved = new MockWorldProvider();
            moved.Surface(0, 1, new Vector3(0.05f, 0.12f, 0.1f), new Vector2(1.2f, 0.8f));
            moved.Update(0.5);
            Services.Current.Unregister<IRealityWorld>();
            Services.Current.Register<IRealityWorld>(moved.World);

            yield return StartBuilder();
            Assert.That(_builder.LoadFromSlot(3), Is.True);
            Assert.That(_builder.Hint, Does.Contain("Re-scan may be required"));
            Assert.That(Find("pillar").transform.position.y, Is.EqualTo(0.12f).Within(1e-4f), "standing on the desk, not floating or sunk");
        }

        [UnityTest]
        public IEnumerator WithNoDeskKnownALoadAlsoAsksForARescan()
        {
            yield return StartBuilder();
            _builder.PlaceAt(Prop("block"), Vector3.zero, 0f);
            Assert.That(_builder.SaveToSlot(1), Is.True);
            Assert.That(_builder.LoadFromSlot(1), Is.True);
            Assert.That(_builder.Hint, Does.Contain("Re-scan may be required"));
        }

        [UnityTest]
        public IEnumerator ADamagedOrNewerSaveLeavesTheSceneAsItWas()
        {
            yield return StartBuilder();
            var block = _builder.PlaceAt(Prop("block"), Vector3.zero, 0f);
            var slots = _builder.Saves;
            System.IO.Directory.CreateDirectory(_saveDir);
            System.IO.File.WriteAllText(slots.Store.PathOf(1), "{ \"props\": [ {\"id\": ");
            System.IO.File.WriteAllText(slots.Store.PathOf(2), "{\"schemaVersion\":7,\"props\":[]}");

            Assert.That(_builder.LoadFromSlot(1), Is.False);
            Assert.That(_builder.Hint, Does.Contain("damaged"));
            Assert.That(_builder.LoadFromSlot(2), Is.False);
            Assert.That(_builder.Hint, Does.Contain("newer version"));
            Assert.That(_builder.LoadFromSlot(4), Is.False, "empty slot");
            Assert.That(_builder.Props, Has.Count.EqualTo(1).And.Contains(block), "nothing was cleared");
        }

        [UnityTest]
        public IEnumerator UnknownPropsInASaveAreSkippedAndCounted()
        {
            yield return StartBuilder();
            var file = new BuilderSaveFile { schemaVersion = BuilderSaveFile.CurrentSchema };
            file.props.Add(new SavedProp { id = "block", position = Vector3.zero });
            file.props.Add(new SavedProp { id = "dragon", position = Vector3.one });
            var report = _builder.Restore(file);
            Assert.That(report.Placed, Is.EqualTo(1));
            Assert.That(report.Skipped, Is.EqualTo(1));
            Assert.That(_builder.Hint, Does.Contain("1 could not be loaded"));
        }

        PlacedProp Find(string id)
        {
            foreach (var p in _builder.Props)
                if (p.Definition.Id == id) return p;
            Assert.Fail("no " + id + " in the scene");
            return null;
        }
    }
}
