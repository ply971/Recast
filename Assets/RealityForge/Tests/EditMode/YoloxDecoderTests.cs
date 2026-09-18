using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    [Serializable]
    class ParityPrediction
    {
        public int index;
        public float[] raw;
        public float objectness;
        public int class_id;
        public float class_score;
    }

    [Serializable]
    class ParityDetection
    {
        public int class_id;
        public float score;
        public float[] box;
    }

    [Serializable]
    class ParityLetterbox
    {
        public int image_width;
        public int image_height;
        public float scale;
        public float pad_x;
        public float pad_y;
    }

    [Serializable]
    class ParityFixture
    {
        public int input_size;
        public int[] supported_classes;
        public float score_threshold;
        public float nms_iou;
        public ParityPrediction[] predictions;
        public ParityDetection[] expected_stretched;
        public ParityLetterbox letterbox;
        public ParityDetection[] expected_letterboxed;
    }

    /// <summary>
    /// The C# decoder must agree with MLTools/rf_ml/decode.py. The fixture is produced by the Python code
    /// (MLTools/make_parity_fixture.py), so a change to either side that breaks agreement fails here.
    /// </summary>
    public class YoloxDecoderTests
    {
        const int Row = 85;
        ParityFixture _fixture;
        float[] _output;

        static string FixturePath => Path.Combine(Application.dataPath, "RealityForge", "Tests", "EditMode", "Fixtures", "yolox_parity.json");

        [SetUp]
        public void SetUp()
        {
            _fixture = JsonUtility.FromJson<ParityFixture>(File.ReadAllText(FixturePath));
            var decoder = new YoloxDecoder(_fixture.input_size);
            _output = new float[decoder.PredictionCount * Row];
            foreach (var p in _fixture.predictions)
            {
                var o = p.index * Row;
                Array.Copy(p.raw, 0, _output, o, 4);
                _output[o + 4] = p.objectness;
                _output[o + 5 + p.class_id] = p.class_score;
            }
        }

        YoloxDecoder.Settings Settings() => new YoloxDecoder.Settings
        {
            ScoreThreshold = _fixture.score_threshold,
            NmsIou = _fixture.nms_iou,
            AllowedClasses = new HashSet<int>(_fixture.supported_classes),
        };

        static void AssertMatches(List<ObjectObservation2D> actual, ParityDetection[] expected)
        {
            Assert.That(actual.Count, Is.EqualTo(expected.Length));
            for (var i = 0; i < expected.Length; i++)
            {
                var e = expected[i];
                Assert.That(actual[i].ClassId, Is.EqualTo(e.class_id), "class of detection " + i);
                Assert.That(actual[i].Confidence, Is.EqualTo(e.score).Within(1e-4f), "score " + i);
                Assert.That(actual[i].Box.xMin, Is.EqualTo(e.box[0]).Within(1e-4f), "x1 " + i);
                Assert.That(actual[i].Box.yMin, Is.EqualTo(e.box[1]).Within(1e-4f), "y1 " + i);
                Assert.That(actual[i].Box.xMax, Is.EqualTo(e.box[2]).Within(1e-4f), "x2 " + i);
                Assert.That(actual[i].Box.yMax, Is.EqualTo(e.box[3]).Within(1e-4f), "y2 " + i);
            }
        }

        [Test]
        public void FixtureIsNotEmpty()
        {
            Assert.That(_fixture.predictions.Length, Is.GreaterThanOrEqualTo(5));
            Assert.That(_fixture.expected_stretched.Length, Is.EqualTo(3));
        }

        [Test]
        public void StretchedInputMatchesThePythonDecoder()
        {
            var decoder = new YoloxDecoder(_fixture.input_size);
            var results = new List<ObjectObservation2D>();
            decoder.Decode(_output, Settings(), results, 1, 0.0);
            AssertMatches(results, _fixture.expected_stretched);
        }

        [Test]
        public void LetterboxedInputMatchesThePythonDecoder()
        {
            var decoder = new YoloxDecoder(_fixture.input_size);
            var lb = _fixture.letterbox;
            var results = new List<ObjectObservation2D>();
            decoder.Decode(_output, Settings(), results, 1, 0.0, null, new YoloxDecoder.Letterbox(lb.scale, lb.pad_x, lb.pad_y, lb.image_width, lb.image_height));
            AssertMatches(results, _fixture.expected_letterboxed);
        }

        [Test]
        public void DuplicatesAreSuppressedAndUnsupportedOrWeakOnesAreDropped()
        {
            var decoder = new YoloxDecoder(_fixture.input_size);
            var results = new List<ObjectObservation2D>();
            decoder.Decode(_output, Settings(), results, 1, 0.0);
            var classes = new List<int>();
            foreach (var r in results) classes.Add(r.ClassId);
            Assert.That(classes, Is.EquivalentTo(new[] { 39, 41, 73 }), "one bottle despite two overlapping predictions, no person, no weak bowl");
        }

        [Test]
        public void WithoutAClassFilterEveryClassIsReturned()
        {
            var decoder = new YoloxDecoder(_fixture.input_size);
            var settings = Settings();
            settings.AllowedClasses = null;
            var results = new List<ObjectObservation2D>();
            decoder.Decode(_output, settings, results, 1, 0.0);
            var classes = new List<int>();
            foreach (var r in results) classes.Add(r.ClassId);
            Assert.That(classes, Does.Contain(0), "the person is kept without a filter");
        }

        [Test]
        public void LabelsComeFromTheClassMap()
        {
            var decoder = new YoloxDecoder(_fixture.input_size);
            var results = new List<ObjectObservation2D>();
            decoder.Decode(_output, Settings(), results, 1, 0.0, ClassMap.LoadFromResources());
            Assert.That(results.Exists(r => r.Label == "bottle"), Is.True);
            Assert.That(results.Exists(r => r.Label == "cup"), Is.True);
            Assert.That(results.Exists(r => r.Label == "book"), Is.True);
        }

        [Test]
        public void FrameIdAndTimestampAreCarriedThrough()
        {
            var decoder = new YoloxDecoder(_fixture.input_size);
            var results = new List<ObjectObservation2D>();
            decoder.Decode(_output, Settings(), results, 42, 12.5);
            Assert.That(results, Is.Not.Empty);
            foreach (var r in results)
            {
                Assert.That(r.FrameId, Is.EqualTo(42));
                Assert.That(r.Timestamp, Is.EqualTo(12.5));
            }
        }

        [Test]
        public void HigherThresholdKeepsFewerDetections()
        {
            var decoder = new YoloxDecoder(_fixture.input_size);
            var settings = Settings();
            settings.ScoreThreshold = 0.7f;
            var results = new List<ObjectObservation2D>();
            decoder.Decode(_output, settings, results, 1, 0.0);
            Assert.That(results.Count, Is.EqualTo(2), "the book at 0.64 falls below 0.7");
        }

        [Test]
        public void WrongOutputSizeIsRejectedWithAClearMessage()
        {
            var decoder = new YoloxDecoder(_fixture.input_size);
            var ex = Assert.Throws<ArgumentException>(() => decoder.Decode(new float[100], Settings(), new List<ObjectObservation2D>(), 1, 0.0));
            Assert.That(ex.Message, Does.Contain("Expected"));
        }

        [Test]
        public void PredictionCountMatchesYoloxAt416()
        {
            Assert.That(new YoloxDecoder(416).PredictionCount, Is.EqualTo(3549));
        }

        [Test]
        public void EmptyOutputGivesNoDetections()
        {
            var decoder = new YoloxDecoder(_fixture.input_size);
            var results = new List<ObjectObservation2D>();
            Assert.That(decoder.Decode(new float[decoder.PredictionCount * Row], Settings(), results, 1, 0.0), Is.EqualTo(0));
            Assert.That(results, Is.Empty);
        }

        [Test]
        public void DecodingAllocatesNothingAfterWarmUp()
        {
            var decoder = new YoloxDecoder(_fixture.input_size);
            var settings = Settings();
            var results = new List<ObjectObservation2D>(16);
            for (var i = 0; i < 20; i++)
            {
                results.Clear();
                decoder.Decode(_output, settings, results, i, 0.0);
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 200; i++)
            {
                results.Clear();
                decoder.Decode(_output, settings, results, i, 0.0);
            }

            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThanOrEqualTo(0L));
        }
    }
}
