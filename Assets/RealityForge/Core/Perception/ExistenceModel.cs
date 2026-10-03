using UnityEngine;

namespace RealityForge.Core
{
    /// <summary>
    /// Belief that a tracked object exists, kept as log-odds (S3-T09). A detection adds log(P_D x score / P_FA). A
    /// stretch of time in which the detector could have seen the object and did not adds log(1 - P_D_eff) per
    /// reference pass, where P_D_eff is the detection probability times how visible the object was and how much of it
    /// the pass covered. Time the detector could not have seen it (out of view, not covered, detector idle) changes
    /// nothing, so looking away never deletes an object. Pure maths, no Unity objects, so EditMode tests can drive it.
    /// </summary>
    public static class ExistenceModel
    {
        /// <summary>Lowest and highest belief. The cap bounds how long a once-certain object survives being unseen.</summary>
        public const float MinLogOdds = -4f;
        public const float MaxLogOdds = 6f;

        public static float Probability(float logOdds) => 1f / (1f + Mathf.Exp(-logOdds));

        public static float LogOdds(float probability)
        {
            var p = Mathf.Clamp(probability, 1e-4f, 1f - 1e-4f);
            return Mathf.Log(p / (1f - p));
        }

        public static float Clamp(float logOdds) => Mathf.Clamp(logOdds, MinLogOdds, MaxLogOdds);

        /// <summary>A detection of the object with the given score.</summary>
        public static float Match(float logOdds, float detectionProbability, float score, float falseAlarmRate)
        {
            var evidence = Mathf.Max(1e-4f, detectionProbability * Mathf.Clamp01(score)) / Mathf.Max(1e-4f, falseAlarmRate);
            return Clamp(logOdds + Mathf.Log(evidence));
        }

        /// <summary>
        /// No detection for <paramref name="seconds"/> although the detector looked. Detection probability is per
        /// reference pass, so evidence of absence grows with time looked, not with how many passes happened to run.
        /// </summary>
        public static float Miss(float logOdds, float detectionProbability, float visibleFraction, float coveredFraction, float seconds,
            float referencePassSeconds)
        {
            var p = Mathf.Clamp01(detectionProbability) * Mathf.Clamp01(visibleFraction) * Mathf.Clamp01(coveredFraction);
            if (p <= 0f || seconds <= 0f || referencePassSeconds <= 0f) return Clamp(logOdds);
            var passes = seconds / referencePassSeconds;
            return Clamp(logOdds + passes * Mathf.Log(1f - Mathf.Min(p, 0.999f)));
        }
    }
}
