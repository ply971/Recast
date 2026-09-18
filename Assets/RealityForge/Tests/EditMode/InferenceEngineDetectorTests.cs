using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.TestTools;

namespace RealityForge.Tests.EditMode
{
    public class InferenceEngineDetectorTests
    {
        [Test]
        public void MissingModelAssetFailsCleanlyInsteadOfThrowing()
        {
            LogAssert.Expect(LogType.Error, new Regex("detector nothing failed to load"));
            InferenceEngineDetector detector = null;
            Assert.DoesNotThrow(() => detector = new InferenceEngineDetector(null, "nothing", new ClassMap()));
            Assert.That(detector.State, Is.EqualTo(DetectorState.Failed));
            Assert.That(detector.FailureMessage, Does.Contain("Model could not be loaded"));
            Assert.That(detector.TrySubmit(default), Is.False);
            Assert.That(detector.TryCollect(new List<ObjectObservation2D>(), out _), Is.False);
            Assert.DoesNotThrow(() => detector.Dispose());
            Assert.That(detector.State, Is.EqualTo(DetectorState.Failed), "a failure is never reported as unloaded");
        }

        [Test]
        public void FactoryNeverReturnsNullAndAlwaysExplainsAFailure()
        {
            foreach (DetectorModel model in System.Enum.GetValues(typeof(DetectorModel)))
            {
                using (var detector = DetectorFactory.CreateForDevice(new ClassMap(), model))
                {
                    Assert.That(detector, Is.Not.Null);
                    Assert.That(detector.State == DetectorState.Ready || detector.State == DetectorState.Failed, Is.True);
                    if (detector.State == DetectorState.Failed) Assert.That(detector.FailureMessage, Is.Not.Empty);
                    Assert.That(detector.ModelName, Does.StartWith("yolox_"));
                }
            }
        }

        [Test]
        public void ResourceNamesMatchTheInstallScript()
        {
            Assert.That(DetectorFactory.ResourceNameFor(DetectorModel.Nano), Is.EqualTo("Models/yolox_nano"));
            Assert.That(DetectorFactory.ResourceNameFor(DetectorModel.Tiny), Is.EqualTo("Models/yolox_tiny"));
        }
    }

    /// <summary>
    /// Runs the real YOLOX-Nano through the Inference Engine on a real photo. Model files and the photo are not in git,
    /// so these tests skip themselves when either is missing. Install the model with Tools/install-models.ps1 and put
    /// the COCO validation photo 000000039769 (two cats on a couch) at MLTools/data/cats.jpg to run them.
    /// They convert textures on the GPU, so run them with: ./Tools/run-unity.ps1 -Tests EditMode -WithGraphics
    /// </summary>
    public class RealModelTests
    {
        static string PhotoPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "MLTools", "data", "cats.jpg"));

        static (ModelAsset asset, Texture2D photo) Require()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("No graphics device. Run with: ./Tools/run-unity.ps1 -Tests EditMode -WithGraphics");
            var asset = Resources.Load<ModelAsset>("Models/yolox_nano");
            if (asset == null) Assert.Ignore("yolox_nano is not installed. Run Tools/install-models.ps1.");
            if (!File.Exists(PhotoPath)) Assert.Ignore("Test photo missing at " + PhotoPath);

            var photo = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            photo.LoadImage(File.ReadAllBytes(PhotoPath));
            return (asset, photo);
        }

        /// <summary>The same picture the AR frame source builds: fit to the input width, top left, grey 114 padding.</summary>
        static FrameInput Letterboxed(Texture2D photo, int size = 416)
        {
            var scale = Mathf.Min(size / (float)photo.width, size / (float)photo.height);
            var cw = Mathf.RoundToInt(photo.width * scale);
            var ch = Mathf.RoundToInt(photo.height * scale);
            var square = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = new Color32(114, 114, 114, 255);
            for (var y = 0; y < ch; y++)
            {
                for (var x = 0; x < cw; x++)
                    pixels[(size - ch + y) * size + x] = photo.GetPixelBilinear((x + 0.5f) / cw, (y + 0.5f) / ch);
            }

            square.SetPixels32(pixels);
            square.Apply(false);
            return new FrameInput { FrameId = 7, Timestamp = 3.5, Width = photo.width, Height = photo.height, ContentWidth = cw, ContentHeight = ch, Image = square };
        }

        static FrameInput Stretched(Texture2D photo) =>
            new FrameInput { FrameId = 7, Timestamp = 3.5, Width = photo.width, Height = photo.height, Image = photo };

        static List<ObjectObservation2D> Detect(InferenceEngineDetector detector, FrameInput frame, out DetectionStats stats)
        {
            var results = new List<ObjectObservation2D>();
            Assert.That(detector.TrySubmit(frame), Is.True);
            Assert.That(detector.Busy, Is.True);

            var end = Time.realtimeSinceStartup + 120f;
            DetectionStats s;
            while (!detector.TryCollect(results, out s))
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("The model did not finish in 120 seconds.");
            }

            stats = s;
            return results;
        }

        [Test]
        public void RealNanoFindsBothCatsInTheRightPlacesAndBgrOrderIsCorrect()
        {
            var (asset, photo) = Require();
            using (var detector = new InferenceEngineDetector(asset, "yolox_nano", new ClassMap(), backend: BackendType.CPU))
            {
                Assert.That(detector.State, Is.EqualTo(DetectorState.Ready), detector.FailureMessage);
                var results = Detect(detector, Letterboxed(photo), out var stats);

                var cats = results.FindAll(r => r.ClassId == 15);
                Assert.That(cats.Count, Is.EqualTo(2), "two cats");
                cats.Sort((a, b) => a.Box.center.x.CompareTo(b.Box.center.x));
                Assert.That(cats[0].Box.center.x, Is.LessThan(0.5f), "one cat on the left");
                Assert.That(cats[1].Box.center.x, Is.GreaterThan(0.5f), "one cat on the right");

                // The desktop Python run scored 0.71 and 0.75 with the same letterbox. Matching it proves the colour order,
                // the image orientation and the 0 to 255 scaling are all right. A wrong one gives clearly lower scores.
                Assert.That(cats[0].Confidence, Is.EqualTo(0.71f).Within(0.06f));
                Assert.That(cats[1].Confidence, Is.EqualTo(0.75f).Within(0.06f));

                // Boxes are normalized to the picture, not to the padded square: the left cat starts at the left edge.
                Assert.That(cats[0].Box.xMin, Is.LessThan(0.05f));
                Assert.That(cats[1].Box.xMax, Is.GreaterThan(0.9f));
                Assert.That(cats[1].Box.yMax, Is.LessThanOrEqualTo(1f));

                Assert.That(stats.FrameId, Is.EqualTo(7));
                Assert.That(stats.CaptureTimestamp, Is.EqualTo(3.5));
                Assert.That(stats.InferenceMs, Is.GreaterThan(0));
                Assert.That(detector.Busy, Is.False);
            }
        }

        [Test]
        public void StretchingTheImageCostsConfidenceComparedWithLetterboxing()
        {
            var (asset, photo) = Require();
            using (var detector = new InferenceEngineDetector(asset, "yolox_nano", new ClassMap(), backend: BackendType.CPU))
            {
                var boxed = Detect(detector, Letterboxed(photo), out _).FindAll(r => r.ClassId == 15);
                var stretched = Detect(detector, Stretched(photo), out _).FindAll(r => r.ClassId == 15);
                Assert.That(stretched.Count, Is.EqualTo(2), "stretched input still finds both cats");

                float Best(List<ObjectObservation2D> l) => Mathf.Max(l[0].Confidence, l[1].Confidence);
                Assert.That(Best(boxed), Is.GreaterThan(Best(stretched)), "this is why the AR frame source letterboxes");
            }
        }

        [Test]
        public void RealNanoWithTheClassMapOnlyReturnsSupportedObjects()
        {
            var (asset, photo) = Require();
            var classes = ClassMap.LoadFromResources();
            using (var detector = new InferenceEngineDetector(asset, "yolox_nano", classes, backend: BackendType.CPU))
            {
                var results = Detect(detector, Letterboxed(photo), out _);
                foreach (var r in results) Assert.That(classes.TryGet(r.ClassId, out _), Is.True, r.Label + " is not a supported class");
                Assert.That(results.Exists(r => r.ClassId == 15), Is.False, "cats are not in the supported list");
            }
        }

        [Test]
        public void RealNanoCanBeUsedRepeatedlyAndCancelled()
        {
            var (asset, photo) = Require();
            using (var detector = new InferenceEngineDetector(asset, "yolox_nano", new ClassMap(), backend: BackendType.CPU))
            {
                var frame = Letterboxed(photo);
                Assert.That(detector.TrySubmit(frame), Is.True);
                Assert.That(detector.TrySubmit(frame), Is.False, "busy");
                detector.Cancel();
                Assert.That(detector.Busy, Is.False);

                for (var i = 0; i < 3; i++)
                {
                    var results = Detect(detector, frame, out _);
                    Assert.That(results.FindAll(r => r.ClassId == 15).Count, Is.EqualTo(2), "run " + i);
                }
            }
        }
    }
}
