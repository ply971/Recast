namespace RealityForge.Gameplay.Defense
{
    /// <summary>Why an enemy left the field.</summary>
    public enum EnemyRemoval
    {
        Killed,

        /// <summary>It reached the Core and spent itself on it.</summary>
        ReachedCore,

        /// <summary>The session ended or restarted.</summary>
        Cleared,
    }
}
