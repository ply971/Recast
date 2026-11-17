using System;
using System.IO;
using NUnit.Framework;
using RealityForge.Core;

namespace RealityForge.Tests.EditMode
{
    sealed class MemoryStorage : ISettingsStorage
    {
        public string Text;
        public bool ThrowOnRead;
        public bool ThrowOnWrite;
        public int Writes;

        public string Read()
        {
            if (ThrowOnRead) throw new IOException("read failed");
            return Text;
        }

        public void Write(string text)
        {
            if (ThrowOnWrite) throw new IOException("disk full");
            Text = text;
            Writes++;
        }
    }

    public class SettingsTests
    {
        MemoryStorage _storage;
        string _warning;
        SettingsService _service;

        [SetUp]
        public void SetUp()
        {
            _storage = new MemoryStorage();
            _warning = null;
            _service = new SettingsService(_storage, w => _warning = w);
        }

        [Test]
        public void MissingFileGivesDefaultsWithoutWarning()
        {
            _service.Load();
            Assert.That(_service.Current.performancePreset, Is.EqualTo(PerformancePreset.Balanced));
            Assert.That(_warning, Is.Null);
        }

        [Test]
        public void DebugOptionsDefaultToOff()
        {
            _service.Load();
            Assert.That(_service.Current.aiVisionMode, Is.EqualTo(AiVisionMode.Off));
            Assert.That(_service.Current.debugOverlayEnabled, Is.False);
            Assert.That(_service.Current.handTrackingEnabled, Is.False);
        }

        [Test]
        public void PlayAreaDefaultsToDeskAndRepairsBadValues()
        {
            _service.Load();
            Assert.That(_service.Current.playArea, Is.EqualTo(PlayArea.Desk));
            var s = new AppSettings { playArea = (PlayArea)42 };
            s.Sanitize();
            Assert.That(s.playArea, Is.EqualTo(PlayArea.Desk));
        }

        [Test]
        public void ChangesRoundTripThroughStorage()
        {
            _service.Load();
            _service.Update(s =>
            {
                s.performancePreset = PerformancePreset.Quality;
                s.masterVolume = 0.25f;
                s.reduceMotion = true;
                s.playArea = PlayArea.Ground;
                s.completedTutorials.Add("tiny-world");
            });

            var reloaded = new SettingsService(_storage);
            reloaded.Load();
            Assert.That(reloaded.Current.performancePreset, Is.EqualTo(PerformancePreset.Quality));
            Assert.That(reloaded.Current.playArea, Is.EqualTo(PlayArea.Ground));
            Assert.That(reloaded.Current.masterVolume, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(reloaded.Current.reduceMotion, Is.True);
            Assert.That(reloaded.Current.completedTutorials, Is.EqualTo(new[] { "tiny-world" }));
        }

        [Test]
        public void CorruptFileFallsBackToDefaultsWithWarning()
        {
            _storage.Text = "{ this is not json";
            _service.Load();
            Assert.That(_service.Current.schemaVersion, Is.EqualTo(AppSettings.CurrentSchema));
            Assert.That(_warning, Does.Contain("corrupt"));
        }

        [Test]
        public void UnreadableStorageFallsBackToDefaultsWithWarning()
        {
            _storage.ThrowOnRead = true;
            _service.Load();
            Assert.That(_service.Current, Is.Not.Null);
            Assert.That(_warning, Does.Contain("Could not read"));
        }

        [Test]
        public void NewerSchemaFallsBackToDefaultsWithWarning()
        {
            _storage.Text = "{\"schemaVersion\":99,\"masterVolume\":0.1}";
            _service.Load();
            Assert.That(_service.Current.masterVolume, Is.EqualTo(1f));
            Assert.That(_warning, Does.Contain("newer"));
        }

        [Test]
        public void OlderSchemaKeepsKnownValuesAndDefaultsTheRest()
        {
            _storage.Text = "{\"schemaVersion\":0,\"masterVolume\":0.4}";
            _service.Load();
            Assert.That(_service.Current.masterVolume, Is.EqualTo(0.4f).Within(0.0001f));
            Assert.That(_service.Current.hapticsEnabled, Is.True);
            Assert.That(_service.Current.schemaVersion, Is.EqualTo(AppSettings.CurrentSchema));
        }

        [Test]
        public void OutOfRangeValuesAreClamped()
        {
            _storage.Text = "{\"schemaVersion\":1,\"masterVolume\":7,\"sfxVolume\":-3,\"textScale\":100,\"performancePreset\":42}";
            _service.Load();
            Assert.That(_service.Current.masterVolume, Is.EqualTo(1f));
            Assert.That(_service.Current.sfxVolume, Is.EqualTo(0f));
            Assert.That(_service.Current.textScale, Is.EqualTo(AppSettings.MaxTextScale));
            Assert.That(_service.Current.performancePreset, Is.EqualTo(PerformancePreset.Balanced));
        }

        [Test]
        public void SaveFailureDoesNotThrowAndWarns()
        {
            _service.Load();
            _storage.ThrowOnWrite = true;
            Assert.DoesNotThrow(() => _service.Update(s => s.reduceMotion = true));
            Assert.That(_warning, Does.Contain("Could not save"));
            Assert.That(_service.Current.reduceMotion, Is.True);
        }

        [Test]
        public void UpdateRaisesChangedOnce()
        {
            _service.Load();
            var count = 0;
            _service.Changed += _ => count++;
            _service.Update(s => s.highContrast = true);
            Assert.That(count, Is.EqualTo(1));
        }

        [Test]
        public void ResetRestoresDefaultsAndPersists()
        {
            _service.Load();
            _service.Update(s => s.highContrast = true);
            _service.ResetToDefaults();
            Assert.That(_service.Current.highContrast, Is.False);
            var reloaded = new SettingsService(_storage);
            reloaded.Load();
            Assert.That(reloaded.Current.highContrast, Is.False);
        }

        [Test]
        public void FileStorageWritesAtomicallyAndReplacesExistingFile()
        {
            var dir = Path.Combine(Path.GetTempPath(), "rf-settings-" + Guid.NewGuid().ToString("N"));
            try
            {
                var storage = new FileSettingsStorage(Path.Combine(dir, "settings.json"));
                Assert.That(storage.Read(), Is.Null);
                storage.Write("one");
                storage.Write("two");
                Assert.That(storage.Read(), Is.EqualTo("two"));
                Assert.That(File.Exists(Path.Combine(dir, "settings.json.tmp")), Is.False);
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
