namespace RealityForge.Gameplay.Defense
{
    /// <summary>The answer to a placement request: the Core, a portal or (S5-T02) a tower.</summary>
    public enum PlacementResult
    {
        Ok,

        /// <summary>The layout can only change before the first wave or after the session ended.</summary>
        NotNow,

        /// <summary>The navigation field has no surface yet: the desk is not scanned.</summary>
        NoSurface,

        /// <summary>A real object covers that spot.</summary>
        Blocked,

        /// <summary>A portal needs the Core first.</summary>
        NoCore,

        /// <summary>Too close to the Core or to another portal.</summary>
        TooClose,

        /// <summary>Every slot of this kind is taken.</summary>
        Full,

        /// <summary>The thing is placed already. Start a new layout to move it.</summary>
        AlreadyPlaced,

        /// <summary>Not enough coins for the tower.</summary>
        NoCoins,
    }
}
