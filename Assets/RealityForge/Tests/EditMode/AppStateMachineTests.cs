using NUnit.Framework;
using RealityForge.Core;

namespace RealityForge.Tests.EditMode
{
    public class AppStateMachineTests
    {
        static AppStateMachine InState(AppState target, GameMode mode = GameMode.TinyWorld)
        {
            var m = new AppStateMachine();
            if (target == AppState.MainMenu) return m;
            m.BeginLoad(mode);
            if (target == AppState.ModeLoading) return m;
            m.LoadCompleted();
            if (target == AppState.ModePlaying) return m;
            if (target == AppState.Paused) { m.Pause(); return m; }
            m.Finish();
            return m;
        }

        [Test]
        public void StartsInMainMenuWithNoMode()
        {
            var m = new AppStateMachine();
            Assert.That(m.State, Is.EqualTo(AppState.MainMenu));
            Assert.That(m.Mode, Is.EqualTo(GameMode.None));
        }

        [Test]
        public void HappyPathWalksEveryState()
        {
            var m = new AppStateMachine();
            Assert.That(m.BeginLoad(GameMode.FreeBuilder), Is.True);
            Assert.That(m.State, Is.EqualTo(AppState.ModeLoading));
            Assert.That(m.LoadCompleted(), Is.True);
            Assert.That(m.Pause(), Is.True);
            Assert.That(m.Resume(), Is.True);
            Assert.That(m.Finish(), Is.True);
            Assert.That(m.State, Is.EqualTo(AppState.Results));
            Assert.That(m.Restart(), Is.True);
            Assert.That(m.State, Is.EqualTo(AppState.ModeLoading));
            Assert.That(m.Mode, Is.EqualTo(GameMode.FreeBuilder));
            m.LoadCompleted();
            m.Pause();
            Assert.That(m.ReturnToMenu(), Is.True);
            Assert.That(m.State, Is.EqualTo(AppState.MainMenu));
            Assert.That(m.Mode, Is.EqualTo(GameMode.None));
        }

        [Test]
        public void LoadFailureReturnsToMenuAndClearsMode()
        {
            var m = InState(AppState.ModeLoading);
            Assert.That(m.LoadFailed(), Is.True);
            Assert.That(m.State, Is.EqualTo(AppState.MainMenu));
            Assert.That(m.Mode, Is.EqualTo(GameMode.None));
        }

        [Test]
        public void CannotBeginLoadWithNoMode()
        {
            var m = new AppStateMachine();
            Assert.That(m.BeginLoad(GameMode.None), Is.False);
            Assert.That(m.State, Is.EqualTo(AppState.MainMenu));
        }

        [TestCase(AppState.ModeLoading)]
        [TestCase(AppState.ModePlaying)]
        [TestCase(AppState.Paused)]
        [TestCase(AppState.Results)]
        public void BeginLoadIsOnlyLegalFromMainMenu(AppState from)
        {
            var m = InState(from);
            Assert.That(m.BeginLoad(GameMode.RealityPuzzle), Is.False);
            Assert.That(m.State, Is.EqualTo(from));
        }

        [TestCase(AppState.MainMenu)]
        [TestCase(AppState.ModePlaying)]
        [TestCase(AppState.ModeLoading)]
        public void RestartAndReturnAreIllegalOutsidePausedAndResults(AppState from)
        {
            var m = InState(from);
            Assert.That(m.Restart(), Is.False);
            Assert.That(m.ReturnToMenu(), Is.False);
            Assert.That(m.State, Is.EqualTo(from));
        }

        [TestCase(AppState.MainMenu)]
        [TestCase(AppState.ModeLoading)]
        [TestCase(AppState.Paused)]
        [TestCase(AppState.Results)]
        public void PauseAndFinishAreOnlyLegalWhilePlaying(AppState from)
        {
            var m = InState(from);
            Assert.That(m.Pause(), Is.False);
            Assert.That(m.Finish(), Is.False);
        }

        [TestCase(AppState.MainMenu)]
        [TestCase(AppState.ModePlaying)]
        [TestCase(AppState.Results)]
        public void ResumeIsOnlyLegalWhilePaused(AppState from)
        {
            Assert.That(InState(from).Resume(), Is.False);
        }

        [Test]
        public void IllegalTransitionRaisesNoEvent()
        {
            var m = new AppStateMachine();
            var fired = 0;
            m.StateChanged += (a, b) => fired++;
            m.Pause();
            m.Resume();
            m.LoadCompleted();
            Assert.That(fired, Is.EqualTo(0));
        }

        [Test]
        public void EventReportsPreviousAndNextState()
        {
            var m = new AppStateMachine();
            AppState from = AppState.Results, to = AppState.Results;
            m.StateChanged += (a, b) => { from = a; to = b; };
            m.BeginLoad(GameMode.TinyWorld);
            Assert.That(from, Is.EqualTo(AppState.MainMenu));
            Assert.That(to, Is.EqualTo(AppState.ModeLoading));
        }
    }
}
