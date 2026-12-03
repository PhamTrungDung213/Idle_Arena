using UnityEngine;

namespace AIArena.Data
{
    /// <summary>
    /// All tunable constants for Part 1 Strategic Intent ("LLM Strategist + Utility Executor").
    /// Zero hard-coded magic numbers in gameplay logic; includes a master enable/disable toggle.
    /// </summary>
    [CreateAssetMenu(fileName = "IntentConfig", menuName = "AI Arena/Config/Strategic Intent Config")]
    public sealed class IntentConfigSO : ScriptableObject
    {
        [Header("Feature Toggles")]
        public bool EnableStrategicIntent = true;
        public bool EnableMidRoundReplan = false;
        [Range(0.1f, 0.5f)] public float ReplanLowHpThreshold = 0.30f;

        [Header("LLM Request Limits")]
        [Range(2f, 20f)] public float IntentTimeoutSeconds = 8.0f;
        [Range(64, 512)] public int LlmMaxOutputTokens = 320;
        [Range(0.1f, 1.2f)] public float LlmTemperature = 0.70f;

        [Header("Utility Influence Caps (Calibrated to CpuUtilityEvaluator ~15-65 scale)")]
        [Tooltip("Absolute ceiling for total intent bias added to any Utility combat action score.")]
        [Range(1f, 25f)] public float MaxIntentInfluence = 14.0f;
        [Range(1f, 20f)] public float TargetBiasScale = 12.0f;
        [Range(0f, 12f)] public float AggressionBiasScale = 5.5f;
        [Range(0f, 12f)] public float CautionBiasScale = 6.5f;
        [Range(0f, 15f)] public float GreedShopScale = 9.0f;
        [Range(0f, 0.25f)] public float IntentDecayPerTurn = 0.08f;
        [Range(0.2f, 1.0f)] public float MinDecayFactor = 0.40f;

        [Header("Validation Limits")]
        public int MaxTargetEntries = 3;
        public int MaxPublicLineChars = 120;
        public int MaxInnerThoughtChars = 160;
        public int MaxPlanSummaryChars = 80;
    }
}
