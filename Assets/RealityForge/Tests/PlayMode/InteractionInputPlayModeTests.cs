using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Interaction;
using UnityEngine;
using UnityEngine.TestTools;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>S3-T05: the input service in real frames, with simulated touches and a scripted hand.</summary>
    public class InteractionInputPlayModeTests
    {
        sealed class MemoryStorage : ISettingsStorage
        {
            string _text;

            public string Read() => _text;

            public void Write(string text) => _text = text;
        }

        GameObject _host;
        InteractionInput _input;
        SimulatedPointerSource _pointers;
        MockHandPoseProvider _handProvider;
        SettingsService _settings;
        SettingsService _previousSettings;
        readonly List<InteractionEvent> _events = new List<InteractionEvent>();

        [SetUp]
        public void SetUp()
        {
            var services = Services.Current;
            services.TryGet(out _previousSettings);
            services.Unregister<SettingsService>();
            _settings = new SettingsService(new MemoryStorage());
            _settings.Load();
            services.Register(_settings);

            _pointers = new SimulatedPointerSource();
            _handProvider = new MockHandPoseProvider();
            _host = new GameObject("Input");
            _host.SetActive(false);
            _input = _host.AddComponent<InteractionInput>();
            _host.SetActive(true);
            _input.SetPointerSource(_pointers);
            _input.SetHandProvider(_handProvider);
            _input.Gesture += e => _events.Add(e);
            _events.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(_host);
            var services = Services.Current;
            services.Unregister<SettingsService>();
            if (_previousSettings != null) services.Register(_previousSettings);
        }

        List<GestureKind> Kinds(InputSource? source = null)
        {
            var list = new List<GestureKind>();
            foreach (var e in _events)
                if (source == null || e.Source == source) list.Add(e.Kind);
            return list;
        }

        static HandPose Hand(float confidence, float pinch) => new HandPose { Tracked = true, Confidence = confidence, PinchStrength = pinch, ScreenPoint = new Vector2(300, 300) };

        [UnityTest]
        public IEnumerator ATapInRealFramesIsASelectForListeners()
        {
            Assert.IsTrue(Services.Current.TryGet(out IInteractionInput registered));
            Assert.AreSame(_input, registered);

            _pointers.Press(0, new Vector2(200, 200));
            yield return null;
            _pointers.Release();
            yield return null;

            CollectionAssert.AreEqual(new[] { GestureKind.Select }, Kinds());
            Assert.AreEqual(InputSource.Simulated, _input.LastSource);
        }

        [UnityTest]
        public IEnumerator DragPinchAndRotateAllArrive()
        {
            _pointers.Press(0, new Vector2(200, 200));
            yield return null;
            for (var i = 1; i <= 5; i++)
            {
                _pointers.Press(0, new Vector2(200 + i * 20, 200));
                yield return null;
            }

            _pointers.Release();
            yield return null;
            _pointers.Press(0, new Vector2(400, 300));
            _pointers.Press(1, new Vector2(500, 300));
            yield return null;
            _pointers.Press(1, new Vector2(400 + 150 * Mathf.Cos(0.3f), 300 + 150 * Mathf.Sin(0.3f)));
            yield return null;
            _pointers.Release();
            yield return null;

            var kinds = Kinds();
            CollectionAssert.Contains(kinds, GestureKind.DragStart);
            CollectionAssert.Contains(kinds, GestureKind.Drag);
            CollectionAssert.Contains(kinds, GestureKind.DragEnd);
            CollectionAssert.Contains(kinds, GestureKind.Pinch);
            CollectionAssert.Contains(kinds, GestureKind.Rotate);
        }

        [UnityTest]
        public IEnumerator TouchesThatStartOverUiNeverReachTheGame()
        {
            _pointers.Press(0, new Vector2(200, 200), overUi: true);
            yield return null;
            _pointers.Release();
            yield return null;
            Assert.AreEqual(0, _events.Count);
        }

        [UnityTest]
        public IEnumerator HandGesturesStayOffUntilTheSettingIsOn()
        {
            _handProvider.Pose = Hand(0.9f, 0f);
            yield return null;
            yield return null;
            Assert.AreEqual(0, Kinds(InputSource.Hand).Count);
            Assert.AreEqual(HandState.Off, _input.HandState);

            _settings.Update(s => s.handTrackingEnabled = true);
            yield return null;
            yield return null;
            Assert.Greater(Kinds(InputSource.Hand).Count, 0, "Switched on at runtime, no restart.");
            Assert.IsTrue(_input.HandActive);
        }

        [UnityTest]
        public IEnumerator TurningTheSettingOffMidGrabCancelsAndTouchKeepsWorking()
        {
            _settings.Update(s => s.handTrackingEnabled = true);
            _handProvider.Pose = Hand(0.9f, 0.95f);
            var end = Time.unscaledTime + 0.3f;
            while (Time.unscaledTime < end) yield return null;
            Assert.IsTrue(Kinds().Contains(GestureKind.Grab));

            _settings.Update(s => s.handTrackingEnabled = false);
            yield return null;
            Assert.IsTrue(Kinds().Contains(GestureKind.Cancel));
            Assert.IsFalse(Kinds().Contains(GestureKind.Release));

            _events.Clear();
            _pointers.Press(0, new Vector2(100, 100));
            yield return null;
            _pointers.Release();
            yield return null;
            CollectionAssert.AreEqual(new[] { GestureKind.Select }, Kinds());
        }

        [UnityTest]
        public IEnumerator AHandDropoutFallsBackToTouchWithoutInterruption()
        {
            _settings.Update(s => s.handTrackingEnabled = true);
            _handProvider.Pose = Hand(0.9f, 0f);
            yield return null;
            Assert.IsTrue(_input.HandActive);

            _handProvider.Pose = Hand(0.2f, 0f);
            _pointers.Press(0, new Vector2(100, 100));
            yield return null;
            _pointers.Release();
            yield return null;

            Assert.IsFalse(_input.HandActive);
            Assert.AreEqual(HandState.Searching, _input.HandState);
            Assert.IsTrue(Kinds(InputSource.Simulated).Contains(GestureKind.Select), "Touch worked in the same frames.");
        }

        [UnityTest]
        public IEnumerator AnUnsupportedHandProviderIsReportedAndIgnored()
        {
            _handProvider.IsSupported = false;
            _settings.Update(s => s.handTrackingEnabled = true);
            _handProvider.Pose = Hand(0.9f, 0.9f);
            yield return null;
            yield return null;

            Assert.IsFalse(_input.HandTrackingSupported);
            Assert.AreEqual(HandState.Unavailable, _input.HandState);
            Assert.AreEqual(0, Kinds(InputSource.Hand).Count);
            StringAssert.Contains("not available", _input.Describe());
        }

        [UnityTest]
        public IEnumerator DisablingTheServiceUnregistersIt()
        {
            _host.SetActive(false);
            yield return null;
            Assert.IsFalse(Services.Current.TryGet(out IInteractionInput _));
            Assert.IsFalse(Services.Current.TryGet(out IInteractionStatus _));
        }
    }
}
