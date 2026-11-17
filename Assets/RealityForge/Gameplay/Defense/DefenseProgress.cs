using System;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// Reality Defense's local records (no accounts, PROJECT_SPEC.md section 2.11). Plain serializable data.
    /// Version history: 0 = a file without a version, read as the oldest format; 1 = first release format.
    /// S5-T05 may fold this into the app-wide progress file; until then it lives in its own file.
    /// </summary>
    [Serializable]
    public sealed class DefenseProgress
    {
        public const int CurrentSchema = 1;

        /// <summary>Starts at 0 so a file without the field reads as the oldest format, not the newest.</summary>
        public int schemaVersion;

        /// <summary>Highest wave reached in any session.</summary>
        public int bestWave;

        /// <summary>True when the best wave was reached in a won session (every wave survived).</summary>
        public bool bestWaveWon;

        public int bestScore;
        public int gamesPlayed;
        public int wins;

        public DefenseProgress Clone() => (DefenseProgress)MemberwiseClone();
    }
}
