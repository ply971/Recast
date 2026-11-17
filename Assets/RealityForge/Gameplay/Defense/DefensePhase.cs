namespace RealityForge.Gameplay.Defense
{
    /// <summary>Where a Reality Defense session is. <see cref="DefenseGame"/> documents the transitions.</summary>
    public enum DefensePhase
    {
        /// <summary>The Core or the first spawn portal is not placed yet.</summary>
        Setup,

        /// <summary>The Core and at least one portal stand on the desk. Waiting for Start.</summary>
        Ready,

        /// <summary>A wave is spawning or its enemies are still alive.</summary>
        Wave,

        /// <summary>A wave was cleared and the next one starts after a short countdown.</summary>
        Intermission,

        /// <summary>Every wave was survived.</summary>
        Won,

        /// <summary>The Core's health reached zero.</summary>
        Lost,
    }
}
