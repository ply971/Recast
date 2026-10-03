using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using RealityForge.AR;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RealityForge.Tests.EditMode
{
    public class CameraInputQualityTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject _root;
        ArFoundationFrameSource _source;
        Action<int, int, int> _ensure;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Camera input QA");
            _source = _root.AddComponent<ArFoundationFrameSource>();
            typeof(ArFoundationFrameSource).GetMethod("Awake", Private)?.Invoke(_source, null);
            _ensure = (Action<int, int, int>)Delegate.CreateDelegate(typeof(Action<int, int, int>), _source,
                typeof(ArFoundationFrameSource).GetMethod("EnsureTextures", Private));
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        Texture2D Texture(string name) => (Texture2D)typeof(ArFoundationFrameSource).GetField(name, Private).GetValue(_source);

        [Test]
        public void SmallerCropCannotLeaveOldCameraPixelsInPadding()
        {
            _ensure(64, 64, 48);
            var content = Texture("_content");
            var red = new Color32[64 * 48];
            for (var i = 0; i < red.Length; i++) red[i] = new Color32(255, 0, 0, 255);
            content.SetPixels32(red);
            content.Apply(false);
            Graphics.CopyTexture(content, 0, 0, 0, 0, 64, 48, Texture("_square"), 0, 0, 0, 16);
            _ensure(64, 32, 24);

            var rt = RenderTexture.GetTemporary(64, 64, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var readback = new Texture2D(64, 64, TextureFormat.RGBA32, false, true);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(Texture("_square"), rt);
                RenderTexture.active = rt;
                readback.ReadPixels(new Rect(0, 0, 64, 64), 0, 0);
                readback.Apply(false);
                var pixel = readback.GetPixel(50, 40);
                Assert.That(Mathf.Abs(pixel.r - pixel.g), Is.LessThan(0.01f), "Padding must be grey, not stale red pixels.");
                Assert.That(Mathf.Abs(pixel.g - pixel.b), Is.LessThan(0.01f));
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(readback);
            }
        }

        [Test]
        public void AlternatingWarmedCropShapesReuseTexturesWithoutAllocating()
        {
            _ensure(64, 64, 48);
            var full = Texture("_content");
            _ensure(64, 32, 24);
            _ensure(64, 64, 48);
            Assert.That(Texture("_content"), Is.SameAs(full), "Do not destroy and recreate the full-frame texture after every tile.");
            AllocationAssert.None(() =>
            {
                for (var i = 0; i < 20; i++)
                {
                    _ensure(64, 32, 24);
                    _ensure(64, 64, 48);
                }
            });
        }

        [Test]
        public void DisabledCaptureDoesNotAllocateInAcquisition()
        {
            Assert.That(File.Exists(Path.Combine(Application.persistentDataPath, "capture_detector_input")), Is.False,
                "This test requires no pending developer capture request.");
            var capture = (Action<Rect>)Delegate.CreateDelegate(typeof(Action<Rect>), _source,
                typeof(ArFoundationFrameSource).GetMethod("CaptureIfRequested", Private));
            capture(new Rect(0, 0, 1, 1));
            AllocationAssert.None(() => capture(new Rect(0, 0, 1, 1)));
        }
    }
}
