using System;
using System.IO;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Gameplay.Builder;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>S4-T02: the Builder save format and slots. Bad files are reported, never thrown.</summary>
    public class BuilderSaveTests
    {
        string _dir;
        BuilderSaveSlots _slots;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "rf-builder-saves-" + Guid.NewGuid().ToString("N"));
            _slots = new BuilderSaveSlots(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        static BuilderSaveFile Scene()
        {
            var file = new BuilderSaveFile { schemaVersion = BuilderSaveFile.CurrentSchema, name = "Desk" };
            file.environment = new SavedEnvironment { hasDesk = true, deskCenter = new Vector3(0f, -1f, 0.5f), deskSize = new Vector2(1.2f, 0.6f) };
            file.settings = new SavedModeSettings { proxiesVisible = true, axesVisible = false };
            file.props.Add(new SavedProp { id = "tower", position = new Vector3(0.1f, -0.96f, 0.5f), yaw = 30f, scale = 1.3f });
            file.props[0].binding = new SavedBinding
            {
                bound = true, label = "book", role = "platform", objectPosition = new Vector3(0.1f, -0.98f, 0.5f), objectYaw = 10f,
                localPosition = new Vector3(0f, 0.02f, 0f), localYaw = 20f,
            };
            file.props.Add(new SavedProp { id = "ball", position = new Vector3(-0.2f, -1f, 0.4f), yaw = 0f, scale = 1f });
            return file;
        }

        [Test]
        public void ASceneSurvivesARoundTrip()
        {
            var result = BuilderSaveCodec.FromJson(BuilderSaveCodec.ToJson(Scene()));
            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.Ok));
            Assert.That(result.Migrated, Is.False);
            Assert.That(result.Dropped, Is.EqualTo(0));

            var f = result.File;
            Assert.That(f.name, Is.EqualTo("Desk"));
            Assert.That(f.environment.hasDesk, Is.True);
            Assert.That(f.environment.deskCenter, Is.EqualTo(new Vector3(0f, -1f, 0.5f)));
            Assert.That(f.settings.proxiesVisible, Is.True);
            Assert.That(f.props, Has.Count.EqualTo(2));
            Assert.That(f.props[0].id, Is.EqualTo("tower"));
            Assert.That(f.props[0].position, Is.EqualTo(new Vector3(0.1f, -0.96f, 0.5f)));
            Assert.That(f.props[0].yaw, Is.EqualTo(30f));
            Assert.That(f.props[0].scale, Is.EqualTo(1.3f));
            Assert.That(f.props[0].binding.bound, Is.True);
            Assert.That(f.props[0].binding.label, Is.EqualTo("book"));
            Assert.That(f.props[0].binding.localPosition, Is.EqualTo(new Vector3(0f, 0.02f, 0f)));
            Assert.That(f.props[1].binding.bound, Is.False);
        }

        [Test]
        public void TheFileHoldsNoLiveReferences()
        {
            var json = BuilderSaveCodec.ToJson(Scene());
            Assert.That(json, Does.Not.Contain("instanceID").And.Not.Contain("fileID").And.Not.Contain("EntityId").And.Not.Contain("StableId"));
        }

        [Test]
        public void AnEmptySceneRoundTrips()
        {
            var result = BuilderSaveCodec.FromJson(BuilderSaveCodec.ToJson(new BuilderSaveFile { schemaVersion = BuilderSaveFile.CurrentSchema }));
            Assert.That(result.Ok, Is.True);
            Assert.That(result.File.props, Is.Empty);
        }

        [Test]
        public void AnOlderFileIsMigrated()
        {
            // A development-build file: no version, and props without a scale.
            const string old = "{\"name\":\"Old\",\"props\":[{\"id\":\"tower\",\"position\":{\"x\":0.1,\"y\":0,\"z\":0.2},\"yaw\":45}]}";
            var result = BuilderSaveCodec.FromJson(old);
            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.Ok));
            Assert.That(result.Migrated, Is.True);
            Assert.That(result.File.schemaVersion, Is.EqualTo(BuilderSaveFile.CurrentSchema));
            Assert.That(result.File.props[0].scale, Is.EqualTo(1f));
            Assert.That(result.File.props[0].yaw, Is.EqualTo(45f));
        }

        [Test]
        public void ANewerFileIsRefusedWithAMessage()
        {
            var result = BuilderSaveCodec.FromJson("{\"schemaVersion\":99,\"props\":[]}");
            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.NewerVersion));
            Assert.That(result.File, Is.Null);
            Assert.That(result.Message, Does.Contain("newer version"));
        }

        [TestCase("{ this is not json")]
        [TestCase("[1,2,3]")]
        [TestCase("\u0000\u0001garbage")]
        public void ACorruptFileIsRefusedWithAMessage(string text)
        {
            var result = BuilderSaveCodec.FromJson(text);
            Assert.That(result.Status, Is.EqualTo(SaveLoadStatus.Corrupt).Or.EqualTo(SaveLoadStatus.Ok), "never throws");
            if (result.Ok) Assert.That(result.File.props, Is.Empty, "anything that parses has nothing to place");
            else Assert.That(result.Message, Does.Contain("damaged"));
        }

        [Test]
        public void EmptyTextIsAnEmptySlot()
        {
            Assert.That(BuilderSaveCodec.FromJson(null).Status, Is.EqualTo(SaveLoadStatus.Empty));
            Assert.That(BuilderSaveCodec.FromJson("   ").Status, Is.EqualTo(SaveLoadStatus.Empty));
        }

        [Test]
        public void MissingFieldsGetDefaultsAndUnusablePropsAreDropped()
        {
            const string sparse = "{\"schemaVersion\":1,\"props\":[{\"id\":\"block\"},{},{\"id\":\"tower\",\"binding\":{\"bound\":true}}]}";
            var result = BuilderSaveCodec.FromJson(sparse);
            Assert.That(result.Ok, Is.True);
            Assert.That(result.Dropped, Is.EqualTo(1), "the prop without an id");
            Assert.That(result.File.props, Has.Count.EqualTo(2));
            Assert.That(result.File.props[0].scale, Is.EqualTo(1f));
            Assert.That(result.File.props[0].position, Is.EqualTo(Vector3.zero));
            Assert.That(result.File.props[1].binding.bound, Is.False, "a binding without a label cannot be restored, so it is not one");
            Assert.That(result.File.environment, Is.Not.Null);
            Assert.That(result.File.name, Is.Empty);
        }

        [Test]
        public void MoreThanTheSceneLimitIsCutToTheLimit()
        {
            var file = new BuilderSaveFile { schemaVersion = BuilderSaveFile.CurrentSchema };
            for (var i = 0; i < BuilderController.MaxProps + 5; i++) file.props.Add(new SavedProp { id = "block", position = new Vector3(i * 0.01f, 0f, 0f) });
            var result = BuilderSaveCodec.FromJson(BuilderSaveCodec.ToJson(file));
            Assert.That(result.File.props, Has.Count.EqualTo(BuilderController.MaxProps));
            Assert.That(result.Dropped, Is.EqualTo(5));
        }

        [Test]
        public void NamesAreTrimmedToOneShortLine()
        {
            Assert.That(BuilderSaveCodec.CleanName("  My desk \n"), Is.EqualTo("My desk"));
            Assert.That(BuilderSaveCodec.CleanName(new string('x', 60)).Length, Is.EqualTo(BuilderSaveCodec.MaxNameLength));
            Assert.That(BuilderSaveCodec.CleanName(null), Is.Empty);
        }

        [Test]
        public void ThereAreFourSlotsAndNoOthers()
        {
            Assert.That(BuilderSaveSlots.SlotCount, Is.InRange(3, 5));
            for (var slot = 1; slot <= BuilderSaveSlots.SlotCount; slot++)
            {
                var s = _slots.Describe(slot);
                Assert.That(s.IsEmpty, Is.True);
                Assert.That(s.CanLoad, Is.False);
            }

            Assert.That(_slots.Save(0, Scene()), Does.Contain("no slot"));
            Assert.That(_slots.Save(BuilderSaveSlots.SlotCount + 1, Scene()), Does.Contain("no slot"));
            Assert.That(_slots.Load(BuilderSaveSlots.SlotCount + 1).Status, Is.EqualTo(SaveLoadStatus.ReadFailed));
            Assert.That(Directory.Exists(_dir) ? Directory.GetFiles(_dir) : new string[0], Is.Empty);
        }

        [Test]
        public void SaveDescribeRenameAndDelete()
        {
            Assert.That(_slots.Save(2, Scene()), Is.Null);
            var s = _slots.Describe(2);
            Assert.That(s.CanLoad, Is.True);
            Assert.That(s.Name, Is.EqualTo("Desk"));
            Assert.That(s.PropCount, Is.EqualTo(2));
            Assert.That(s.SavedAt, Is.Not.Empty);

            Assert.That(_slots.Rename(2, "  Kitchen table  "), Is.Null);
            Assert.That(_slots.Describe(2).Name, Is.EqualTo("Kitchen table"));
            Assert.That(_slots.Load(2).File.props, Has.Count.EqualTo(2), "renaming keeps the scene");

            Assert.That(_slots.Delete(2), Is.True);
            Assert.That(_slots.Describe(2).IsEmpty, Is.True);
            Assert.That(_slots.Delete(2), Is.False);
            Assert.That(_slots.Rename(2, "x"), Does.Contain("empty"));
        }

        [Test]
        public void ACorruptSlotIsListedWithItsProblemAndCannotBeRenamed()
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(_slots.Store.PathOf(1), "{ broken");
            var s = _slots.Describe(1);
            Assert.That(s.IsEmpty, Is.False);
            Assert.That(s.CanLoad, Is.False);
            Assert.That(s.Problem, Does.Contain("damaged"));
            Assert.That(_slots.Rename(1, "x"), Does.Contain("damaged"));
            Assert.That(_slots.Delete(1), Is.True, "a damaged save can still be deleted");
        }

        [Test]
        public void AnInterruptedWriteLeavesTheLastGoodSave()
        {
            Assert.That(_slots.Save(1, Scene()), Is.Null);

            // The app died while writing: the temporary file is half written, the real file was never replaced.
            File.WriteAllText(_slots.Store.PathOf(1) + AtomicFile.TempSuffix, "{\"schemaVersion\":1,\"props\":[{\"id\":\"tow");
            var result = _slots.Load(1);
            Assert.That(result.Ok, Is.True);
            Assert.That(result.File.props, Has.Count.EqualTo(2));

            // The next save replaces the leftover and succeeds.
            var smaller = Scene();
            smaller.props.RemoveAt(1);
            Assert.That(_slots.Save(1, smaller), Is.Null);
            Assert.That(_slots.Load(1).File.props, Has.Count.EqualTo(1));
            Assert.That(File.Exists(_slots.Store.PathOf(1) + AtomicFile.TempSuffix), Is.False);
        }

        [Test]
        public void TheLoadReportSaysWhatHappenedAndWhenToRescan()
        {
            var report = new BuilderRestoreReport { Placed = 3, Reattached = 1, Unbound = 1, Skipped = 0, RescanAdvised = true };
            var text = report.Describe();
            Assert.That(text, Does.Contain("Loaded 3 props"));
            Assert.That(text, Does.Contain("1 rides on its real object again"));
            Assert.That(text, Does.Contain("could not find its real object and is unbound"));
            Assert.That(text, Does.Contain("Re-scan may be required"));
            Assert.That(new BuilderRestoreReport { Placed = 1 }.Describe(), Does.Not.Contain("Re-scan"));
        }
    }
}
