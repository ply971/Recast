using System;
using NUnit.Framework;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    sealed class MockPermission : ICameraPermission
    {
        public CameraPermissionState State { get; set; } = CameraPermissionState.Unknown;

        /// <summary>What the system prompt returns when Request is called.</summary>
        public CameraPermissionState PromptResult = CameraPermissionState.Granted;

        /// <summary>When true the prompt stays open until Answer is called.</summary>
        public bool Deferred;

        public int RefreshCalls, RequestCalls, SettingsCalls;
        Action<CameraPermissionState> _pending;

        public void Refresh() => RefreshCalls++;

        public void Request(Action<CameraPermissionState> done)
        {
            RequestCalls++;
            if (Deferred)
            {
                _pending = done;
                return;
            }
            State = PromptResult;
            done?.Invoke(State);
        }

        public void Answer(CameraPermissionState result)
        {
            State = result;
            var p = _pending;
            _pending = null;
            p?.Invoke(result);
        }

        public void OpenAppSettings() => SettingsCalls++;
    }

    sealed class MockSession : ISessionProvider
    {
        public SessionStatus Status { get; private set; } = SessionStatus.NotStarted;
        public LimitedReason Reason { get; set; }
        public event Action<SessionStatus> StatusChanged;
        public int BeginCalls, EndCalls, ResetCalls;

        public void Begin()
        {
            BeginCalls++;
            Set(SessionStatus.CheckingSupport);
        }

        public void End()
        {
            EndCalls++;
            Set(SessionStatus.NotStarted);
        }

        public void ResetSession() => ResetCalls++;

        public void Set(SessionStatus status)
        {
            Status = status;
            StatusChanged?.Invoke(status);
        }

        public int SubscriberCount => StatusChanged?.GetInvocationList().Length ?? 0;
    }

    public class ArShellLogicTests
    {
        MockPermission _permission;
        MockSession _session;
        ArShellLogic _logic;

        [SetUp]
        public void SetUp()
        {
            _permission = new MockPermission();
            _session = new MockSession();
            _logic = new ArShellLogic(_permission, _session);
        }

        [TearDown]
        public void TearDown() => _logic.Dispose();

        [Test]
        public void GrantedPermissionStartsSessionImmediately()
        {
            _permission.State = CameraPermissionState.Granted;
            _logic.Start();
            Assert.That(_session.BeginCalls, Is.EqualTo(1));
            Assert.That(_permission.RequestCalls, Is.EqualTo(0));
        }

        [Test]
        public void UnknownPermissionAsksThenStartsSessionOnGrant()
        {
            _permission.PromptResult = CameraPermissionState.Granted;
            _logic.Start();
            Assert.That(_permission.RequestCalls, Is.EqualTo(1));
            Assert.That(_session.BeginCalls, Is.EqualTo(1));
        }

        [Test]
        public void DeniedPromptShowsPermissionScreenAndDoesNotStartSession()
        {
            _permission.PromptResult = CameraPermissionState.Denied;
            _logic.Start();
            Assert.That(_logic.Screen, Is.EqualTo(ShellScreen.PermissionNeeded));
            Assert.That(_session.BeginCalls, Is.EqualTo(0));
        }

        [Test]
        public void PermanentDenialShowsBlockedScreenAndRetryOpensSettings()
        {
            _permission.PromptResult = CameraPermissionState.DeniedPermanently;
            _logic.Start();
            Assert.That(_logic.Screen, Is.EqualTo(ShellScreen.PermissionBlocked));
            _logic.Retry();
            Assert.That(_permission.SettingsCalls, Is.EqualTo(1));
            Assert.That(_permission.RequestCalls, Is.EqualTo(1));
        }

        [Test]
        public void RetryAfterDenialAsksAgainAndCanSucceed()
        {
            _permission.PromptResult = CameraPermissionState.Denied;
            _logic.Start();
            _permission.PromptResult = CameraPermissionState.Granted;
            _logic.Retry();
            Assert.That(_session.BeginCalls, Is.EqualTo(1));
            Assert.That(_permission.RequestCalls, Is.EqualTo(2));
        }

        [Test]
        public void ReturningFromSettingsWithPermissionStartsSession()
        {
            _permission.PromptResult = CameraPermissionState.DeniedPermanently;
            _logic.Start();
            _permission.State = CameraPermissionState.Granted; // player enabled it in system settings
            _logic.OnFocusReturned();
            Assert.That(_session.BeginCalls, Is.EqualTo(1));
        }

        [Test]
        public void FocusReturnedDoesNothingOnceTheSessionIsRunning()
        {
            _permission.State = CameraPermissionState.Granted;
            _logic.Start();
            _logic.OnFocusReturned();
            Assert.That(_session.BeginCalls, Is.EqualTo(1));
        }

        [Test]
        public void SecondRequestWhilePromptIsOpenIsIgnored()
        {
            _permission.Deferred = true;
            _logic.Start();
            _logic.Retry();
            Assert.That(_permission.RequestCalls, Is.EqualTo(1));
        }

        [Test]
        public void PromptAnsweredAfterStopDoesNotStartSession()
        {
            _permission.Deferred = true;
            _logic.Start();
            _logic.Stop();
            _permission.Answer(CameraPermissionState.Granted);
            Assert.That(_session.BeginCalls, Is.EqualTo(0));
        }

        [TestCase(SessionStatus.Unsupported, ShellScreen.Unsupported)]
        [TestCase(SessionStatus.NeedsInstall, ShellScreen.NeedsInstall)]
        [TestCase(SessionStatus.Installing, ShellScreen.Installing)]
        [TestCase(SessionStatus.Failed, ShellScreen.Failed)]
        [TestCase(SessionStatus.CheckingSupport, ShellScreen.Starting)]
        [TestCase(SessionStatus.Initializing, ShellScreen.None)]
        [TestCase(SessionStatus.Tracking, ShellScreen.None)]
        [TestCase(SessionStatus.Limited, ShellScreen.None)]
        public void SessionStatusMapsToScreen(SessionStatus status, ShellScreen expected)
        {
            _permission.State = CameraPermissionState.Granted;
            _logic.Start();
            _session.Set(status);
            Assert.That(_logic.Screen, Is.EqualTo(expected));
        }

        [Test]
        public void ScreenChangedFiresOnlyWhenTheScreenChanges()
        {
            _permission.State = CameraPermissionState.Granted;
            var count = 0;
            _logic.ScreenChanged += _ => count++;
            _logic.Start();
            _session.Set(SessionStatus.Initializing);
            var afterInit = count;
            _session.Set(SessionStatus.Tracking);
            _session.Set(SessionStatus.Limited);
            Assert.That(count, Is.EqualTo(afterInit));
        }

        [Test]
        public void RetrySessionRestartsAfterInstallWasDeclined()
        {
            _permission.State = CameraPermissionState.Granted;
            _logic.Start();
            _session.Set(SessionStatus.NeedsInstall);
            _logic.RetrySession();
            Assert.That(_session.EndCalls, Is.EqualTo(1));
            Assert.That(_session.BeginCalls, Is.EqualTo(2));
        }

        [Test]
        public void StopEndsSessionOnceAndIsSafeToRepeat()
        {
            _permission.State = CameraPermissionState.Granted;
            _logic.Start();
            _logic.Stop();
            _logic.Stop();
            Assert.That(_session.EndCalls, Is.EqualTo(1));
        }

        [Test]
        public void ResetSessionOnlyWorksWhileRunning()
        {
            _logic.ResetSession();
            Assert.That(_session.ResetCalls, Is.EqualTo(0));
            _permission.State = CameraPermissionState.Granted;
            _logic.Start();
            _logic.ResetSession();
            Assert.That(_session.ResetCalls, Is.EqualTo(1));
        }

        [Test]
        public void DisposeUnsubscribesFromSession()
        {
            _logic.Dispose();
            Assert.That(_session.SubscriberCount, Is.EqualTo(0));
            _logic = new ArShellLogic(_permission, _session);
        }

        [Test]
        public void TwentyStartStopCyclesLeaveNoSubscribers()
        {
            _permission.State = CameraPermissionState.Granted;
            for (var i = 0; i < 20; i++)
            {
                var logic = new ArShellLogic(_permission, _session);
                logic.Start();
                logic.Stop();
                logic.Dispose();
            }

            Assert.That(_session.SubscriberCount, Is.EqualTo(1)); // only the logic created in SetUp
            Assert.That(_session.BeginCalls, Is.EqualTo(20));
            Assert.That(_session.EndCalls, Is.EqualTo(20));
        }
    }

    public class CoachingAndCopyTests
    {
        [Test]
        public void ScanningPromptsProgressThroughTheTask()
        {
            Assert.That(CoachingText.For(SessionStatus.Initializing, LimitedReason.None, 0, 0), Does.Contain("Starting AR"));
            Assert.That(CoachingText.For(SessionStatus.Tracking, LimitedReason.None, 0, 0), Does.Contain("Scan"));
            Assert.That(CoachingText.For(SessionStatus.Tracking, LimitedReason.None, 1, 0), Does.Contain("Tap"));
            Assert.That(CoachingText.For(SessionStatus.Tracking, LimitedReason.None, 2, 1), Does.Contain("Walk around"));
        }

        [TestCase(LimitedReason.InsufficientLight, "dark")]
        [TestCase(LimitedReason.ExcessiveMotion, "fast")]
        [TestCase(LimitedReason.InsufficientFeatures, "textured")]
        [TestCase(LimitedReason.Relocalizing, "lost")]
        public void LimitedTrackingExplainsTheCause(LimitedReason reason, string keyword)
        {
            Assert.That(CoachingText.For(SessionStatus.Limited, reason, 0, 0), Does.Contain(keyword));
        }

        [Test]
        public void PromptsStayShort()
        {
            foreach (SessionStatus s in Enum.GetValues(typeof(SessionStatus)))
            {
                foreach (LimitedReason r in Enum.GetValues(typeof(LimitedReason)))
                {
                    var text = CoachingText.For(s, r, 1, 0);
                    Assert.That(text.Length, Is.LessThanOrEqualTo(70), $"{s}/{r}: {text}");
                }
            }
        }

        [Test]
        public void IndicatorReflectsTrackingQuality()
        {
            Assert.That(CoachingText.Indicator(SessionStatus.Tracking, 1), Is.EqualTo(TrackingIndicator.Good));
            Assert.That(CoachingText.Indicator(SessionStatus.Tracking, 0), Is.EqualTo(TrackingIndicator.Fair));
            Assert.That(CoachingText.Indicator(SessionStatus.Initializing, 0), Is.EqualTo(TrackingIndicator.Fair));
            Assert.That(CoachingText.Indicator(SessionStatus.Limited, 3), Is.EqualTo(TrackingIndicator.Bad));
            Assert.That(CoachingText.Indicator(SessionStatus.Unsupported, 0), Is.EqualTo(TrackingIndicator.Bad));
        }

        [Test]
        public void EveryBlockingScreenOffersWayOutOrExplains()
        {
            foreach (ShellScreen screen in Enum.GetValues(typeof(ShellScreen)))
            {
                if (screen == ShellScreen.None) continue;
                var copy = ScreenCopy.For(screen);
                Assert.That(copy.Title, Is.Not.Empty, screen.ToString());
                Assert.That(copy.Message, Is.Not.Empty, screen.ToString());
            }
        }

        [TestCase(ShellScreen.PermissionNeeded)]
        [TestCase(ShellScreen.PermissionBlocked)]
        [TestCase(ShellScreen.Unsupported)]
        [TestCase(ShellScreen.NeedsInstall)]
        [TestCase(ShellScreen.Failed)]
        public void ActionableScreensAlwaysAllowLeavingToTheMenu(ShellScreen screen)
        {
            Assert.That(ScreenCopy.For(screen).Secondary, Is.EqualTo(ScreenAction.BackToMenu));
        }
    }

    public class PlacementAndTapTests
    {
        static Pose At(float x) => new Pose(new Vector3(x, 0f, 0f), Quaternion.identity);

        [Test]
        public void PlacementModelHonoursCapAndUndo()
        {
            var m = new PlacementModel(2);
            Assert.That(m.Add(At(0)), Is.True);
            Assert.That(m.Add(At(1)), Is.True);
            Assert.That(m.Add(At(2)), Is.False);
            Assert.That(m.RemoveLast(), Is.True);
            Assert.That(m.Count, Is.EqualTo(1));
            Assert.That(m.Items[0].position.x, Is.EqualTo(0f));
            m.Clear();
            Assert.That(m.RemoveLast(), Is.False);
        }

        [Test]
        public void ShortStillPressIsATap()
        {
            var t = new TapDetector();
            t.Feed(true, new Vector2(100, 200), 0.00f, out _);
            t.Feed(true, new Vector2(102, 201), 0.10f, out _);
            Assert.That(t.Feed(false, new Vector2(102, 201), 0.15f, out var pos), Is.True);
            Assert.That(pos, Is.EqualTo(new Vector2(100, 200)));
        }

        [Test]
        public void DragIsNotATap()
        {
            var t = new TapDetector();
            t.Feed(true, new Vector2(100, 200), 0f, out _);
            t.Feed(true, new Vector2(400, 200), 0.1f, out _);
            Assert.That(t.Feed(false, new Vector2(400, 200), 0.15f, out _), Is.False);
        }

        [Test]
        public void LongPressIsNotATap()
        {
            var t = new TapDetector();
            t.Feed(true, new Vector2(100, 200), 0f, out _);
            t.Feed(true, new Vector2(100, 200), 0.6f, out _);
            Assert.That(t.Feed(false, new Vector2(100, 200), 0.7f, out _), Is.False);
        }

        [Test]
        public void CancelledGestureIsNotATap()
        {
            var t = new TapDetector();
            t.Feed(true, new Vector2(100, 200), 0f, out _);
            t.Cancel();
            Assert.That(t.Feed(false, new Vector2(100, 200), 0.1f, out _), Is.False);
        }

        [Test]
        public void ReleaseWithoutPressDoesNothingAndGesturesAreIndependent()
        {
            var t = new TapDetector();
            Assert.That(t.Feed(false, Vector2.zero, 0f, out _), Is.False);
            t.Feed(true, new Vector2(10, 10), 1f, out _);
            Assert.That(t.Feed(false, new Vector2(10, 10), 1.1f, out _), Is.True);
            t.Feed(true, new Vector2(50, 50), 2f, out _);
            Assert.That(t.Feed(false, new Vector2(50, 50), 2.1f, out var second), Is.True);
            Assert.That(second, Is.EqualTo(new Vector2(50, 50)));
        }
    }
}
