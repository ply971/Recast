using System;

namespace RealityForge.Core
{
    /// <summary>
    /// What the results panel shows when a mode ends (S7-T02). A mode fills it in, then calls AppFlow.ShowResults.
    /// Registered by the app root, so it outlives mode scenes.
    /// </summary>
    public sealed class ModeResults
    {
        public string Headline { get; private set; } = "Results";
        public string Details { get; private set; } = string.Empty;

        public event Action Changed;

        public void Set(string headline, string details)
        {
            Headline = string.IsNullOrEmpty(headline) ? "Results" : headline;
            Details = details ?? string.Empty;
            Changed?.Invoke();
        }

        public void Clear() => Set(null, null);
    }

    /// <summary>
    /// True while the player is marking real objects with the "Mark object" tool (S7-T02). Modes ignore their own taps
    /// meanwhile, so one tap never both marks an object and places something.
    /// </summary>
    public sealed class MarkingState
    {
        public bool Active { get; private set; }

        public event Action<bool> Changed;

        public void Set(bool active)
        {
            if (Active == active) return;
            Active = active;
            Changed?.Invoke(active);
        }
    }
}
