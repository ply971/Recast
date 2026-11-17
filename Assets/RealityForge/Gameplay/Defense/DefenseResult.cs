namespace RealityForge.Gameplay.Defense
{
    /// <summary>What the results screen shows when a session ends, and what the progress file records.</summary>
    public struct DefenseResult
    {
        public bool Won;

        /// <summary>The wave the session ended in (1 to WaveCount). On a win, the last wave.</summary>
        public int WaveReached;

        public int WaveCount;
        public float CoreHealth;
        public float CoreMaxHealth;
        public int Score;
        public int Kills;

        /// <summary>Enemies that reached the Core.</summary>
        public int Leaks;

        /// <summary>Times an enemy was caught making no progress (each one re-planned).</summary>
        public int StuckCount;

        /// <summary>Seconds of play, without pauses.</summary>
        public float Seconds;

        /// <summary>Waves fully survived.</summary>
        public int WavesSurvived => Won ? WaveReached : WaveReached - 1;
    }
}
