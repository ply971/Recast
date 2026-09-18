using System;
using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;

namespace RealityForge.Tests.EditMode
{
    /// <summary>Mock loader. Completes instantly, or fails, or waits for the test to complete it.</summary>
    sealed class MockModeLoader : IModeLoader
    {
        public event Action<GameMode> Loaded;
        public event Action<GameMode, string> Failed;

        public bool AutoComplete = true;
        public string FailWith;
        public readonly List<string> Calls = new List<string>();
        public GameMode Pending;

        public void LoadMode(GameMode mode)
        {
            Calls.Add("mode:" + mode);
            Pending = mode;
            if (!AutoComplete) return;
            Complete();
        }

        public void LoadMenu() => Calls.Add("menu");

        public void Complete()
        {
            if (FailWith != null) Failed?.Invoke(Pending, FailWith);
            else Loaded?.Invoke(Pending);
        }

        public int SubscriberCount => (Loaded?.GetInvocationList().Length ?? 0) + (Failed?.GetInvocationList().Length ?? 0);
    }

    public class AppFlowTests
    {
        MockModeLoader _loader;
        AppFlow _flow;

        [SetUp]
        public void SetUp()
        {
            _loader = new MockModeLoader();
            _flow = new AppFlow(_loader);
        }

        [TearDown]
        public void TearDown() => _flow.Dispose();

        [Test]
        public void StartShowsMenu()
        {
            _flow.Start();
            Assert.That(_loader.Calls, Is.EqualTo(new[] { "menu" }));
        }

        [Test]
        public void SelectModeLoadsAndStartsPlaying()
        {
            Assert.That(_flow.SelectMode(GameMode.TinyWorld), Is.True);
            Assert.That(_flow.State, Is.EqualTo(AppState.ModePlaying));
            Assert.That(_flow.Mode, Is.EqualTo(GameMode.TinyWorld));
            Assert.That(_loader.Calls, Is.EqualTo(new[] { "mode:TinyWorld" }));
        }

        [Test]
        public void SlowLoadStaysInLoadingUntilCompleted()
        {
            _loader.AutoComplete = false;
            _flow.SelectMode(GameMode.FreeBuilder);
            Assert.That(_flow.State, Is.EqualTo(AppState.ModeLoading));
            _loader.Complete();
            Assert.That(_flow.State, Is.EqualTo(AppState.ModePlaying));
        }

        [Test]
        public void SecondSelectWhileLoadingIsRejected()
        {
            _loader.AutoComplete = false;
            _flow.SelectMode(GameMode.FreeBuilder);
            Assert.That(_flow.SelectMode(GameMode.RealityDefense), Is.False);
            Assert.That(_loader.Calls.Count, Is.EqualTo(1));
        }

        [Test]
        public void LoadFailureReturnsToMenuWithErrorAndShowsMenu()
        {
            _loader.FailWith = "scene missing";
            _flow.SelectMode(GameMode.RealityPuzzle);
            Assert.That(_flow.State, Is.EqualTo(AppState.MainMenu));
            Assert.That(_flow.LastError, Is.EqualTo("scene missing"));
            Assert.That(_loader.Calls, Is.EqualTo(new[] { "mode:RealityPuzzle", "menu" }));
        }

        [Test]
        public void StaleLoadCompletionIsIgnored()
        {
            _loader.AutoComplete = false;
            _flow.SelectMode(GameMode.FreeBuilder);
            _loader.Pending = GameMode.TinyWorld;
            _loader.Complete();
            Assert.That(_flow.State, Is.EqualTo(AppState.ModeLoading));
        }

        [Test]
        public void RestartReloadsSameMode()
        {
            _flow.SelectMode(GameMode.RealityDefense);
            _flow.Pause();
            Assert.That(_flow.RestartMode(), Is.True);
            Assert.That(_flow.State, Is.EqualTo(AppState.ModePlaying));
            Assert.That(_loader.Calls, Is.EqualTo(new[] { "mode:RealityDefense", "mode:RealityDefense" }));
        }

        // ---- Back behavior: close modal, then pause, then menu confirmation ----

        [Test]
        public void BackFromMenuAsksToExit()
        {
            Assert.That(_flow.HandleBack(), Is.EqualTo(BackResult.ExitConfirmShown));
            Assert.That(_flow.Modal, Is.EqualTo(Modal.ExitConfirm));
        }

        [Test]
        public void BackAgainClosesTheExitDialog()
        {
            _flow.HandleBack();
            Assert.That(_flow.HandleBack(), Is.EqualTo(BackResult.ClosedModal));
            Assert.That(_flow.Modal, Is.EqualTo(Modal.None));
            Assert.That(_flow.State, Is.EqualTo(AppState.MainMenu));
        }

        [Test]
        public void BackClosesSettingsBeforeAnythingElse()
        {
            _flow.OpenSettings();
            Assert.That(_flow.HandleBack(), Is.EqualTo(BackResult.ClosedModal));
            Assert.That(_flow.Modal, Is.EqualTo(Modal.None));
        }

        [Test]
        public void BackWhilePlayingPauses()
        {
            _flow.SelectMode(GameMode.TinyWorld);
            Assert.That(_flow.HandleBack(), Is.EqualTo(BackResult.Paused));
            Assert.That(_flow.State, Is.EqualTo(AppState.Paused));
        }

        [Test]
        public void BackWhilePausedAsksToReturnThenClosesThenAsksAgain()
        {
            _flow.SelectMode(GameMode.TinyWorld);
            _flow.HandleBack();
            Assert.That(_flow.HandleBack(), Is.EqualTo(BackResult.ReturnConfirmShown));
            Assert.That(_flow.HandleBack(), Is.EqualTo(BackResult.ClosedModal));
            Assert.That(_flow.State, Is.EqualTo(AppState.Paused));
            Assert.That(_flow.HandleBack(), Is.EqualTo(BackResult.ReturnConfirmShown));
        }

        [Test]
        public void BackWhileLoadingIsIgnored()
        {
            _loader.AutoComplete = false;
            _flow.SelectMode(GameMode.TinyWorld);
            Assert.That(_flow.HandleBack(), Is.EqualTo(BackResult.Ignored));
            Assert.That(_flow.State, Is.EqualTo(AppState.ModeLoading));
        }

        [Test]
        public void ConfirmedReturnGoesToMenuAndReloadsMenu()
        {
            _flow.SelectMode(GameMode.TinyWorld);
            _flow.Pause();
            _flow.RequestReturnToMenu();
            Assert.That(_flow.ConfirmReturnToMenu(), Is.True);
            Assert.That(_flow.State, Is.EqualTo(AppState.MainMenu));
            Assert.That(_flow.Modal, Is.EqualTo(Modal.None));
            Assert.That(_loader.Calls[_loader.Calls.Count - 1], Is.EqualTo("menu"));
        }

        [Test]
        public void ConfirmWithoutRequestDoesNothing()
        {
            _flow.SelectMode(GameMode.TinyWorld);
            _flow.Pause();
            Assert.That(_flow.ConfirmReturnToMenu(), Is.False);
            Assert.That(_flow.ConfirmExit(), Is.False);
            Assert.That(_flow.State, Is.EqualTo(AppState.Paused));
        }

        [Test]
        public void ConfirmedExitRaisesExitRequested()
        {
            var exits = 0;
            _flow.ExitRequested += () => exits++;
            _flow.RequestExit();
            Assert.That(_flow.ConfirmExit(), Is.True);
            Assert.That(exits, Is.EqualTo(1));
        }

        [Test]
        public void ModalBlocksModeSelection()
        {
            _flow.OpenSettings();
            Assert.That(_flow.SelectMode(GameMode.TinyWorld), Is.False);
            Assert.That(_flow.State, Is.EqualTo(AppState.MainMenu));
        }

        [Test]
        public void SettingsAndExitDialogsOnlyOpenFromMenu()
        {
            _flow.SelectMode(GameMode.TinyWorld);
            Assert.That(_flow.OpenSettings(), Is.False);
            Assert.That(_flow.RequestExit(), Is.False);
        }

        [Test]
        public void ResultsScreenCanReturnToMenu()
        {
            _flow.SelectMode(GameMode.RealityPuzzle);
            Assert.That(_flow.ShowResults(), Is.True);
            Assert.That(_flow.HandleBack(), Is.EqualTo(BackResult.ReturnConfirmShown));
            Assert.That(_flow.ConfirmReturnToMenu(), Is.True);
            Assert.That(_flow.State, Is.EqualTo(AppState.MainMenu));
        }

        // ---- Leak checks (S1-T03 acceptance) ----

        static readonly GameMode[] AllModes =
        {
            GameMode.FreeBuilder, GameMode.TinyWorld, GameMode.RealityDefense, GameMode.RealityPuzzle,
        };

        [Test]
        public void TwentyEnterExitCyclesPerRouteLeaveNoExtraSubscribers()
        {
            var flowBase = _flow.SubscriberCount;
            var loaderBase = _loader.SubscriberCount;

            foreach (var mode in AllModes)
            {
                for (var i = 0; i < 20; i++)
                {
                    Assert.That(_flow.SelectMode(mode), Is.True, $"{mode} cycle {i}");
                    Assert.That(_flow.State, Is.EqualTo(AppState.ModePlaying));
                    _flow.Pause();
                    _flow.RequestReturnToMenu();
                    Assert.That(_flow.ConfirmReturnToMenu(), Is.True);
                    Assert.That(_flow.State, Is.EqualTo(AppState.MainMenu));
                    Assert.That(_flow.Modal, Is.EqualTo(Modal.None));
                }
            }

            Assert.That(_flow.SubscriberCount, Is.EqualTo(flowBase));
            Assert.That(_loader.SubscriberCount, Is.EqualTo(loaderBase));
        }

        [Test]
        public void DisposeUnsubscribesFromLoader()
        {
            _flow.Dispose();
            Assert.That(_loader.SubscriberCount, Is.EqualTo(0));
            _flow = new AppFlow(_loader);
        }
    }
}
