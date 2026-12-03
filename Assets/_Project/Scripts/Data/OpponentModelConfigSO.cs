using UnityEngine;

namespace AIArena.Data
{
    /// <summary>
    /// All tunable parameters for Part 3 (Opponent Modeling).
    /// Set EnableOpponentModeling = false to restore exact pre-Part-3 behavior.
    /// </summary>
    [CreateAssetMenu(fileName = "OpponentModelConfig", menuName = "AI Arena/Config/Opponent Model Config")]
    public sealed class OpponentModelConfigSO : ScriptableObject
    {
        [Header("Master Toggle")]
        public bool EnableOpponentModeling = true;

        [Header("Beta Estimation & Forgetting")]
        [Tooltip("Confidence saturation constant k in confidence = n / (n + k).")]
        [Range(1f, 30f)] public float ConfidenceK = 6f;

        [Tooltip("Minimum confidence before predictions depart from neutral prior.")]
        [Range(0.05f, 0.8f)] public float MinConfidenceToAct = 0.22f;

        [Tooltip("Minimum samples in a contextual bucket before using conditional estimate instead of unconditional fallback.")]
        [Range(1f, 20f)] public float MinSamplesForContext = 4f;

        [Tooltip("Per-round multiplicative decay applied to alpha/beta so models stay adaptive.")]
        [Range(0.85f, 1.0f)] public float ModelDecayPerHiep = 0.97f;

        [Tooltip("Effective sample ceiling per feature (alpha + beta <= MaxEffectiveSamples).")]
        [Range(10f, 150f)] public float MaxEffectiveSamples = 60f;

        [Header("Utility Influence Cap (Normalized Fraction * Reference Scale)")]
        [Tooltip("Strict normalized influence cap (0.20 = 20% of ReferenceUtilityScale = ±12 utility pts).")]
        [Range(0.05f, 0.40f)] public float MaxModelInfluence = 0.20f;

        [Tooltip("Reference raw utility scale matching CpuUtilityEvaluator (~60 raw pts; 0.20 * 60 = ±12 pts).")]
        [Range(20f, 150f)] public float ReferenceUtilityScale = 60f;

        [Header("Target Prediction Softmax Weights")]
        [Range(0f, 6f)] public float WeightHitLowestHp = 3.2f;
        [Range(0f, 6f)] public float WeightHitLeader = 2.8f;
        [Range(0f, 6f)] public float WeightRevenge = 3.0f;
        [Range(0f, 6f)] public float WeightHitMe = 1.6f;
        [Range(0f, 6f)] public float WeightFocusFire = 1.8f;
        [Range(0.2f, 2.0f)] public float SoftmaxTemperature = 0.65f;

        [Header("Reaction Weights")]
        [Range(0f, 1.5f)] public float DefendWhenTargetedWeight = 0.35f;
        [Range(0f, 1.5f)] public float PreemptAttackerWeight = 0.45f;
        [Range(0f, 1.5f)] public float PileOnWeakTargetWeight = 0.75f;
        [Range(0f, 2.5f)] public float AvoidGrudgerWeight = 1.45f;
        [Range(0f, 1.5f)] public float TradeDeceiveAcceptPenalty = 12f;
        [Range(0f, 0.6f)] public float TradeDeceiveDetectBonus = 0.25f;
        [Range(0f, 1.5f)] public float DiplomacyBetrayAcceptWeight = 0.65f;
        [Range(0f, 20f)] public float DiplomacyPreemptBetrayWeight = 11f;

        [Header("Self-Calibration (Brier Skill EMA -> ModelTrust)")]
        [Range(0.03f, 0.40f)] public float AccuracyEmaAlpha = 0.14f;
        [Range(0.05f, 0.60f)] public float TrustSaturationSkill = 0.26f;
        [Range(1, 20)] public int MinPredictionsForTrust = 3;

        [Header("Display & Milestones")]
        [Range(0.55f, 0.95f)] public float InsightHighlightThreshold = 0.68f;
        [Range(0.70f, 0.98f)] public float CoreMilestoneConfidence = 0.85f;
        [Range(1, 10)] public int InnerThoughtCooldownRounds = 3;

        public float MaxRawUtilityBias => Mathf.Max(0.5f, MaxModelInfluence * ReferenceUtilityScale);
    }
}
