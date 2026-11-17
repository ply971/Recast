namespace RealityForge.Gameplay.Defense
{
    /// <summary>How a projectile's flight ended.</summary>
    public enum ProjectileEnd
    {
        /// <summary>It reached its target or the point it was fired at.</summary>
        Hit,

        /// <summary>A real object's proxy was in the way (cover).</summary>
        Blocked,

        /// <summary>It flew too long without reaching anything.</summary>
        Expired,

        /// <summary>The wave or the session ended.</summary>
        Cleared,
    }
}
