namespace RealityForge.Gameplay.Defense
{
    /// <summary>One enemy the wave scheduler wants on the field now.</summary>
    public struct SpawnRequest
    {
        public EnemyArchetype Enemy;

        /// <summary>Index of the portal it comes out of.</summary>
        public int Portal;

        /// <summary>Index of its group in the wave, and its place in that group.</summary>
        public int Group;

        public int Index;
    }
}
