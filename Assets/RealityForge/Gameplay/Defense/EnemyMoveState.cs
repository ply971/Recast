namespace RealityForge.Gameplay.Defense
{
    /// <summary>What an enemy is doing on its way to the Core.</summary>
    public enum EnemyMoveState
    {
        /// <summary>Following a route from the navigation field (or about to get one).</summary>
        Moving,

        /// <summary>
        /// No route reaches the Core: real objects block every way. The enemy holds its position and re-plans when the
        /// navigation field changes. It never walks through a real object and never damages one (decision 2026-11-04).
        /// After BreachSeconds without a route it launches itself at the Core and counts as a leak (S7-T03).
        /// </summary>
        Waiting,
    }
}
