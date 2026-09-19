using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    public class PerceptionPipelineTests
    {
        double _now;
        SyntheticScene _scene;
        SyntheticDetector _detector;
        SyntheticFrameSource _source;
        ObjectTracker _tracker;
        PerformanceCounters _counters;
        PerceptionPipeline _pipeline;

        [SetUp]
        public void SetUp()
        {
            _now = 0;
            _scene = SyntheticScene.CreateDemo(11);
            _detector = new SyntheticDetector(_scene, () => _now, 0.06);
            _source = new SyntheticFrameSource(() => _now);
            _tracker = new ObjectTracker();
            _counters = new PerformanceCounters();
            _pipeline = new PerceptionPipeline(_source, _detector, _tracker, _counters);
        }

        void RunFor(double seconds, double fps = 60.0)
        {
            var end = _now + seconds;
            while (_now < end)
            {
                _pipeline.Tick(_now);
                _now += 1.0 / fps;
            }
        }

        [Test]
        public void DetectorRunsAtTheConfiguredRateNotEveryFrame()
        {
            _pipeline.DetectorHz = 10f;
            RunFor(5.0);
            Assert.That(_pipeline.FramesSubmitted, Is.InRange(45, 52), "about 10 per second over 5 seconds, not 300 render frames");
            Assert.That(_pipeline.MeasuredDetectorHz, Is.EqualTo(10f).Within(1.5f));
            Assert.That(_pipeline.State, Is.EqualTo(PerceptionState.Running));
        }

        [Test]
        public void LowerRateSubmitsFewerFrames()
        {
            _pipeline.DetectorHz = 4f;
            RunFor(5.0);
            Assert.That(_pipeline.FramesSubmitted, Is.InRange(18, 22));
        }

        [Test]
        public void ResultsFeedTheTrackerAndProduceTracks()
        {
            RunFor(5.0);
            Assert.That(_tracker.ConfirmedCount, Is.EqualTo(3));
            Assert.That(_pipeline.ResultsCollected, Is.GreaterThan(30));
        }

        [Test]
        public void TimingsAreRecordedInTheCounters()
        {
            RunFor(3.0);
            var inference = _counters.Register("inference_ms");
            var latency = _counters.Register("detect_latency_ms");
            Assert.That(_counters.Average(inference), Is.EqualTo(60f).Within(0.5f));
            Assert.That(_counters.Average(latency), Is.GreaterThan(55f).And.LessThan(90f));
        }

        [Test]
        public void DelayedStartupKeepsLatencyAndTrackExpiryOnTheFrameClock()
        {
            // Reproduce the phone scenario: the app has been open for minutes before a mode starts.
            _now = 145.0;
            _scene = new SyntheticScene(7) { PositionNoise = 0f, SizeNoise = 0f, MissProbability = 0f, ConfidenceNoise = 0f };
            _scene.Add(0, "bottle", new Vector2(0.1f, 0.2f), _ => new Vector2(0.5f, 0.5f));
            _detector = new SyntheticDetector(_scene, () => _now, 0.15);
            _pipeline = new PerceptionPipeline(_source, _detector, _tracker, _counters);

            RunFor(1.0);
            Assert.That(_tracker.ConfirmedCount, Is.EqualTo(1));
            Assert.That(_tracker.Tracks[0].LastSeen, Is.InRange(145.0, _now));
            Assert.That(_counters.Average(_counters.Register("detect_latency_ms")), Is.InRange(149f, 175f));

            // No detector answers now. Tracks must still age out on the same clock as capture.
            _detector.NeverAnswer = true;
            RunFor(1.5);
            Assert.That(_tracker.Tracks.Count, Is.EqualTo(0));
            Assert.That(_tracker.TracksLost, Is.EqualTo(1));
        }

        [Test]
        public void FailedModelIsReportedAndNothingRuns()
        {
            _detector.SimulateFailure("model file missing");
            Assert.DoesNotThrow(() => RunFor(2.0));
            Assert.That(_pipeline.State, Is.EqualTo(PerceptionState.Failed));
            Assert.That(_pipeline.Message, Is.EqualTo("model file missing"));
            Assert.That(_pipeline.FramesSubmitted, Is.EqualTo(0));
            Assert.That(_tracker.Tracks.Count, Is.EqualTo(0));
        }

        [Test]
        public void FailureWithoutMessageStillExplainsItself()
        {
            _detector.SimulateFailure(string.Empty);
            RunFor(0.1);
            Assert.That(_pipeline.Message, Is.Not.Empty);
        }

        [Test]
        public void LoadingModelWaitsThenStartsOnceReady()
        {
            _detector.SimulateLoading();
            RunFor(1.0);
            Assert.That(_pipeline.State, Is.EqualTo(PerceptionState.Loading));
            Assert.That(_pipeline.FramesSubmitted, Is.EqualTo(0));

            _detector.SimulateReady();
            RunFor(1.0);
            Assert.That(_pipeline.State, Is.EqualTo(PerceptionState.Running));
            Assert.That(_pipeline.FramesSubmitted, Is.GreaterThan(5));
        }

        [Test]
        public void WatchdogRecoversFromADetectorThatNeverAnswers()
        {
            _detector.NeverAnswer = true;
            RunFor(7.0);
            Assert.That(_pipeline.Stalls, Is.GreaterThanOrEqualTo(2));
            Assert.That(_pipeline.State, Is.EqualTo(PerceptionState.Running));

            // After each stall the pipeline cancels the stuck frame and submits a fresh one.
            Assert.That(_pipeline.FramesSubmitted, Is.GreaterThanOrEqualTo(3));

            // Once the detector recovers, results flow again.
            _detector.NeverAnswer = false;
            RunFor(2.5);
            Assert.That(_pipeline.ResultsCollected, Is.GreaterThan(5));
        }

        [Test]
        public void SlowDetectorSkipsFramesInsteadOfQueueing()
        {
            var slow = new SyntheticDetector(_scene, () => _now, 0.5);
            _pipeline = new PerceptionPipeline(_source, slow, _tracker, _counters) { DetectorHz = 10f };
            RunFor(5.0);
            Assert.That(_pipeline.ResultsCollected, Is.LessThanOrEqualTo(10), "half a second per frame caps the rate at 2 Hz");
            Assert.That(_pipeline.FramesSubmitted - _pipeline.ResultsCollected, Is.LessThanOrEqualTo(1));
        }

        [Test]
        public void ConstructorRejectsMissingParts()
        {
            Assert.Throws<System.ArgumentNullException>(() => new PerceptionPipeline(null, _detector, _tracker));
            Assert.Throws<System.ArgumentNullException>(() => new PerceptionPipeline(_source, null, _tracker));
            Assert.Throws<System.ArgumentNullException>(() => new PerceptionPipeline(_source, _detector, null));
        }
    }

    public class ClassMapTests
    {
        const string Json = "{\"version\":1,\"classes\":[{\"id\":39,\"label\":\"bottle\",\"roles\":[\"obstacle\",\"cover\"]},{\"id\":41,\"label\":\"cup\",\"roles\":[\"obstacle\"]},{\"id\":73,\"label\":\"book\",\"roles\":[]}]}";

        [Test]
        public void ParsesLabelsAndRoles()
        {
            var map = ClassMap.Parse(Json);
            Assert.That(map.Count, Is.EqualTo(3));
            Assert.That(map.LabelFor(41), Is.EqualTo("cup"));
            Assert.That(map.HasRole(39, "cover"), Is.True);
            Assert.That(map.HasRole(41, "cover"), Is.False);
            Assert.That(map.HasRole(73, "obstacle"), Is.False);
        }

        [Test]
        public void UnknownClassGetsAReadableFallbackLabel()
        {
            Assert.That(ClassMap.Parse(Json).LabelFor(999), Is.EqualTo("class 999"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("{not json")]
        public void BadInputGivesAnEmptyMapWithoutThrowing(string json)
        {
            var map = ClassMap.Parse(json);
            Assert.That(map.Count, Is.EqualTo(0));
            Assert.That(map.HasRole(1, "obstacle"), Is.False);
        }
    }
}
