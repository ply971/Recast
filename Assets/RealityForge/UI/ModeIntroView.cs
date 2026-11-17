using RealityForge.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace RealityForge.UI
{
    /// <summary>
    /// The short setup card a mode opens with (S7-T04): find the desk, bring in real objects, then how to play. One
    /// or two sentences per step. "Don't show again" is saved in the settings (completedTutorials) and Settings can
    /// bring the intros back. The card covers the screen, so taps cannot reach the game while it shows.
    /// </summary>
    public sealed class ModeIntroView : FlowView
    {
        /// <summary>Settings key prefix; the full key is the prefix plus the mode name.</summary>
        public const string KeyPrefix = "intro:";

        [SerializeField] GameMode _mode;
        [SerializeField] GameObject _panel;
        [SerializeField] Text _title;
        [SerializeField] Text _body;
        [SerializeField] Text _progress;
        [SerializeField] Button _next;
        [SerializeField] Text _nextLabel;
        [SerializeField] Toggle _dontShowAgain;

        UnityAction _onNext;
        int _step;
        bool _closed;

        public static string KeyFor(GameMode mode) => KeyPrefix + mode;

        /// <summary>The card is on screen.</summary>
        public bool Showing => _panel != null && _panel.activeSelf;

        public int Step => _step;

        public static int StepCount => 3;

        protected override void Bind()
        {
            _onNext = Next;
            _next.onClick.AddListener(_onNext);
            _closed = Settings != null && Settings.Current.completedTutorials.Contains(KeyFor(_mode));
            _step = 0;
            if (_dontShowAgain != null) _dontShowAgain.isOn = false;
        }

        protected override void Unbind() => _next.onClick.RemoveListener(_onNext);

        /// <summary>Goes to the next step; after the last one the card closes and the game starts taking taps.</summary>
        public void Next()
        {
            if (_closed) return;
            _step++;
            if (_step >= StepCount)
            {
                _closed = true;
                if (_dontShowAgain != null && _dontShowAgain.isOn && Settings != null)
                {
                    var key = KeyFor(_mode);
                    Settings.Update(s =>
                    {
                        if (!s.completedTutorials.Contains(key)) s.completedTutorials.Add(key);
                    });
                }

                Log.Info(LogCategory.UI, $"{_mode} intro closed{(_dontShowAgain != null && _dontShowAgain.isOn ? " for good" : string.Empty)}");
            }

            Refresh();
        }

        protected override void Refresh()
        {
            var show = !_closed && Flow.State == AppState.ModePlaying && Flow.Modal == Modal.None;
            if (_panel.activeSelf != show) _panel.SetActive(show);
            if (!show) return;

            var (title, body) = Content(_mode, _step);
            _title.text = title;
            _body.text = body;
            if (_progress != null) _progress.text = $"{_step + 1} of {StepCount}";
            if (_nextLabel != null) _nextLabel.text = _step == StepCount - 1 ? "Play" : "Next";
        }

        protected override void OnUnavailable()
        {
            if (_panel != null) _panel.SetActive(false);
        }

        /// <summary>The words for one step of a mode's intro.</summary>
        public static (string title, string body) Content(GameMode mode, int step)
        {
            switch (step)
            {
                case 0:
                    return PlaySpace.Area == PlayArea.Ground
                        ? ("Find the ground", "Point the phone at the floor or the lawn and walk slowly until the ground lights up. Play on 3 to 4 meters of open space.")
                        : ("Find the desk", "Point the phone at your desk and move it slowly until the desk lights up.");
                case 1:
                    return ("Bring in real objects",
                        PlaySpace.Area == PlayArea.Ground
                            ? "Lay the big ground cards on the ground or on boxes, or tap Mark object and tap where a real object stands. They become solid in the game."
                            : "Lay the printed marker cards on the desk, or tap Mark object and tap where a real object stands. They become solid in the game.");
                default:
                    switch (mode)
                    {
                        case GameMode.FreeBuilder:
                            return ("Build", $"Pick a prop on the left and tap the {PlaySpace.Surface} to place it. Drop props on real objects and watch them react.");
                        case GameMode.TinyWorld:
                            return ("Guide the robot", "Tap to place the robot, then the flag. It collects the energy cells on its way; move real objects to change its path.");
                        case GameMode.RealityDefense:
                            return ("Defend the Core",
                                "Place the Core, then a portal. Buy towers, tap Start and tap enemies to zap them. Real objects block their way.");
                        default:
                            return ("Play", "Have fun.");
                    }
            }
        }

        /// <summary>For tests and the generator: which mode this card belongs to.</summary>
        public GameMode Mode => _mode;

        /// <summary>Clears the card's state, as if the mode just opened. For tests.</summary>
        public void ResetForTests()
        {
            _closed = Settings != null && Settings.Current.completedTutorials.Contains(KeyFor(_mode));
            _step = 0;
            if (Flow != null) Refresh();
        }
    }
}
