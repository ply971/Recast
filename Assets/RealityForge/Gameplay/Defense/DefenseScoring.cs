using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// Score rules (PROJECT_SPEC.md section 2.11): points for every kill by enemy kind, a bonus for every cleared
    /// wave that grows with the wave number, and on a win a bonus for every point of Core health left. Deterministic.
    /// </summary>
    public static class DefenseScoring
    {
        public static int Kill(EnemyArchetype enemy) => enemy != null ? Mathf.Max(0, enemy.ScoreValue) : 0;

        /// <summary>Bonus for clearing the wave with this number (1 is the first).</summary>
        public static int WaveClear(int waveNumber, int perWave) => Mathf.Max(0, waveNumber) * Mathf.Max(0, perWave);

        /// <summary>Bonus for winning with this much Core health left. Partial points round up.</summary>
        public static int Victory(float coreHealth, int perPoint)
        {
            if (!(coreHealth > 0f)) return 0;
            return Mathf.CeilToInt(coreHealth - 1e-4f) * Mathf.Max(0, perPoint);
        }
    }
}
