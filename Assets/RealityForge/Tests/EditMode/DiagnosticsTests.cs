using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NUnit.Framework;
using RealityForge.Core;

namespace RealityForge.Tests.EditMode
{
    public class LogRingTests
    {
        [Test]
        public void KeepsEntriesInOrder()
        {
            var ring = new LogRing(10);
            ring.Add(LogCategory.App, LogSeverity.Info, "one");
            ring.Add(LogCategory.AR, LogSeverity.Warning, "two");
            var list = new List<LogEntry>();
            ring.Snapshot(list);
            Assert.That(list.Count, Is.EqualTo(2));
            Assert.That(list[0].Message, Is.EqualTo("one"));
            Assert.That(list[1].Category, Is.EqualTo(LogCategory.AR));
        }

        [Test]
        public void OverwritesOldestWhenFullAndStaysBounded()
        {
            var ring = new LogRing(5);
            for (var i = 0; i < 12; i++) ring.Add(LogCategory.App, LogSeverity.Info, "m" + i);
            var list = new List<LogEntry>();
            ring.Snapshot(list);
            Assert.That(ring.Count, Is.EqualTo(5));
            Assert.That(ring.TotalAdded, Is.EqualTo(12));
            Assert.That(list[0].Message, Is.EqualTo("m7"));
            Assert.That(list[4].Message, Is.EqualTo("m11"));
        }

        [Test]
        public void SeverityFilterHidesLowerEntries()
        {
            var ring = new LogRing(10);
            ring.Add(LogCategory.App, LogSeverity.Trace, "t");
            ring.Add(LogCategory.App, LogSeverity.Error, "e");
            var list = new List<LogEntry>();
            ring.Snapshot(list, LogSeverity.Warning);
            Assert.That(list.Count, Is.EqualTo(1));
            Assert.That(list[0].Message, Is.EqualTo("e"));
        }

        [Test]
        public void ClearEmptiesTheRing()
        {
            var ring = new LogRing(3);
            ring.Add(LogCategory.App, LogSeverity.Info, "x");
            ring.Clear();
            Assert.That(ring.Count, Is.EqualTo(0));
            Assert.That(ring.TotalAdded, Is.EqualTo(0));
        }

        [Test]
        public void FormatsStructuredLines()
        {
            var ring = new LogRing(3);
            ring.Add(LogCategory.ML, LogSeverity.Error, "model failed");
            var text = ring.ToText();
            Assert.That(text, Does.Contain("[Error  ]"));
            Assert.That(text, Does.Contain("[ML     ]"));
            Assert.That(text, Does.Contain("model failed"));
            Assert.That(text, Does.Match(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z "));
        }

        [Test]
        public void NullMessageBecomesEmpty()
        {
            var ring = new LogRing(2);
            Assert.DoesNotThrow(() => ring.Add(LogCategory.App, LogSeverity.Info, null));
            Assert.That(ring.Count, Is.EqualTo(1));
        }

        [Test]
        public void ConcurrentWritersNeitherLoseCountNorCorruptTheRing()
        {
            var ring = new LogRing(50);
            var threads = new Thread[4];
            for (var t = 0; t < threads.Length; t++)
            {
                var id = t;
                threads[t] = new Thread(() =>
                {
                    for (var i = 0; i < 500; i++) ring.Add(LogCategory.App, LogSeverity.Info, $"t{id}-{i}");
                });
                threads[t].Start();
            }

            foreach (var th in threads) th.Join();
            Assert.That(ring.TotalAdded, Is.EqualTo(2000));
            Assert.That(ring.Count, Is.EqualTo(50));
            var list = new List<LogEntry>();
            ring.Snapshot(list);
            Assert.That(list.Count, Is.EqualTo(50));
            foreach (var e in list) Assert.That(e.Message, Does.StartWith("t"));
        }

        [Test]
        public void ZeroCapacityIsRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new LogRing(0));
        }
    }

    public class LogFacadeTests
    {
        [SetUp]
        public void SetUp() => Log.ResetForTests();

        [Test]
        public void EveryCategoryAndSeverityLandsInTheRing()
        {
            Log.ConsoleMinimum = LogSeverity.Error + 1; // keep the test console quiet
            foreach (LogCategory c in Enum.GetValues(typeof(LogCategory)))
            {
                Log.Trace(c, "t");
                Log.Info(c, "i");
                Log.Warning(c, "w");
                Log.Error(c, "e");
            }

            var expected = Enum.GetValues(typeof(LogCategory)).Length * 4;
            Assert.That(Log.Ring.Count, Is.EqualTo(expected));
        }

        [Test]
        public void TraceNeverReachesTheConsoleByDefault()
        {
            Assert.That(Log.ConsoleMinimum, Is.EqualTo(LogSeverity.Info));
            Log.Trace(LogCategory.App, "quiet");
            Assert.That(Log.Ring.Count, Is.EqualTo(1));
        }
    }

    public class PerformanceCountersTests
    {
        [Test]
        public void RegisterIsIdempotentByName()
        {
            var c = new PerformanceCounters();
            var a = c.Register("detector_ms");
            var b = c.Register("detector_ms");
            Assert.That(b, Is.EqualTo(a));
            Assert.That(c.NameOf(a), Is.EqualTo("detector_ms"));
        }

        [Test]
        public void AverageLastAndMaxTrackSamples()
        {
            var c = new PerformanceCounters();
            var h = c.Register("x");
            c.Record(h, 10f);
            c.Record(h, 30f);
            c.Record(h, 20f);
            Assert.That(c.Average(h), Is.EqualTo(20f).Within(0.001f));
            Assert.That(c.Last(h), Is.EqualTo(20f));
            Assert.That(c.Max(h), Is.EqualTo(30f));
            Assert.That(c.SampleCount(h), Is.EqualTo(3));
        }

        [Test]
        public void MedianHandlesEmptyOddEvenAndOverwrittenWindowsWithoutChangingLast()
        {
            var counters = new PerformanceCounters();
            var handle = counters.Register("movement");
            Assert.AreEqual(0f, counters.Median(handle));
            counters.Record(handle, 10f);
            counters.Record(handle, 90f);
            Assert.AreEqual(50f, counters.Median(handle));
            counters.Record(handle, 20f);
            Assert.AreEqual(20f, counters.Median(handle));
            Assert.AreEqual(20f, counters.Last(handle));
            for (var i = 0; i < PerformanceCounters.Window; i++) counters.Record(handle, 30f);
            Assert.AreEqual(30f, counters.Median(handle));
        }

        [Test]
        public void WindowRollsOverAndForgetsOldSamples()
        {
            var c = new PerformanceCounters();
            var h = c.Register("x");
            for (var i = 0; i < PerformanceCounters.Window; i++) c.Record(h, 1000f);
            for (var i = 0; i < PerformanceCounters.Window; i++) c.Record(h, 10f);
            Assert.That(c.Average(h), Is.EqualTo(10f).Within(0.01f));
            Assert.That(c.Max(h), Is.EqualTo(10f));
            Assert.That(c.SampleCount(h), Is.EqualTo(PerformanceCounters.Window));
        }

        [Test]
        public void FpsComesFromAverageFrameTime()
        {
            var c = new PerformanceCounters();
            for (var i = 0; i < 30; i++) c.Record(c.FrameMs, 16.6667f);
            Assert.That(c.AverageFps(), Is.EqualTo(60f).Within(0.1f));
        }

        [Test]
        public void EmptyCountersReturnZero()
        {
            var c = new PerformanceCounters();
            Assert.That(c.AverageFps(), Is.EqualTo(0f));
            Assert.That(c.Last(c.FrameMs), Is.EqualTo(0f));
        }

        [Test]
        public void RecordAllocatesNothingAfterRegistration()
        {
            var c = new PerformanceCounters();
            var h = c.Register("x");
            for (var i = 0; i < 1000; i++) c.Record(h, i); // warm up
            AllocationAssert.None(() =>
            {
                for (var i = 0; i < 100000; i++) c.Record(h, i);
            }, "Record must not allocate");
        }

        [Test]
        public void BlankNameIsRejected()
        {
            Assert.Throws<ArgumentException>(() => new PerformanceCounters().Register(""));
        }
    }

    public class LogExporterTests
    {
        static BuildMetadata Build(bool dirty = false) =>
            BuildMetadata.Parse("{\"gitCommit\":\"a1b2c3d4e5f6a7b8c9d0\",\"version\":\"0.1.0\",\"buildDate\":\"2026-09-19T00:00:00Z\",\"dirty\":" + (dirty ? "true" : "false") + "}");

        [Test]
        public void ExportTextHasBuildHashDeviceAndEntries()
        {
            var ring = new LogRing(10);
            ring.Add(LogCategory.AR, LogSeverity.Info, "session started");
            var text = LogExporter.BuildText(ring, Build(), "TestPhone | Android 14", new DateTime(2026, 9, 19, 10, 0, 0, DateTimeKind.Utc));
            Assert.That(text, Does.Contain("build: a1b2c3d"));
            Assert.That(text, Does.Contain("commit: a1b2c3d4e5f6a7b8c9d0"));
            Assert.That(text, Does.Contain("device: TestPhone | Android 14"));
            Assert.That(text, Does.Contain("exported: 2026-09-19T10:00:00Z"));
            Assert.That(text, Does.Contain("session started"));
        }

        [Test]
        public void DirtyBuildIsFlaggedInTheHeader()
        {
            var text = LogExporter.BuildText(new LogRing(2), Build(dirty: true), "d", DateTime.UtcNow);
            Assert.That(text, Does.Contain("+dirty"));
            Assert.That(text, Does.Contain("dirty working tree"));
        }

        [Test]
        public void OverflowIsReportedInTheHeader()
        {
            var ring = new LogRing(3);
            for (var i = 0; i < 10; i++) ring.Add(LogCategory.App, LogSeverity.Info, "m" + i);
            var text = LogExporter.BuildText(ring, Build(), "d", DateTime.UtcNow);
            Assert.That(text, Does.Contain("entries: 3 kept, 10 total"));
        }

        [Test]
        public void ExportWritesAFileNamedWithTheHashAndPrunesOldOnes()
        {
            var dir = Path.Combine(Path.GetTempPath(), "rf-logs-" + Guid.NewGuid().ToString("N"));
            try
            {
                var ring = new LogRing(5);
                ring.Add(LogCategory.App, LogSeverity.Info, "hello");
                string last = null;
                for (var i = 0; i < LogExporter.KeepFiles + 3; i++)
                {
                    last = LogExporter.Export(ring, dir, Build(), "d");
                    // File names carry seconds, so make each one distinct.
                    var renamed = Path.Combine(dir, $"rf-log-a1b2c3d-20260919-0000{i:00}.txt");
                    File.Move(last, renamed);
                    File.SetLastWriteTimeUtc(renamed, new DateTime(2020, 1, 1, 0, 0, i, DateTimeKind.Utc));
                    last = renamed;
                }

                Assert.That(Directory.GetFiles(dir, "rf-log-*.txt").Length, Is.LessThanOrEqualTo(LogExporter.KeepFiles + 1));
                Assert.That(File.ReadAllText(last), Does.Contain("hello"));
                var fresh = LogExporter.Export(ring, dir, Build(), "d");
                Assert.That(Path.GetFileName(fresh), Does.StartWith("rf-log-a1b2c3d-"));
                Assert.That(Directory.GetFiles(dir, "rf-log-*.txt").Length, Is.EqualTo(LogExporter.KeepFiles));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
