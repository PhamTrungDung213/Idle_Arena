using System.Collections.Generic;
using UnityEngine;

namespace AIArena.Data
{
    /// <summary>
    /// Master configuration for Part 4 (Seasons, Rule Modifiers, Round Events & Counter-Meta Director).
    /// Set EnableSeasons = false to restore exact pre-Part-4 behavior (0 modifiers, 0 seasons).
    /// </summary>
    [CreateAssetMenu(fileName = "SeasonConfig", menuName = "AI Arena/Config/Season Config")]
    public sealed class SeasonConfigSO : ScriptableObject
    {
        [Header("Master Toggle")]
        public bool EnableSeasons = true;

        [Header("Season Structure")]
        [Range(2, 25)] public int SectionsPerSeason = 10;
        [Range(0f, 1f)] public float RoundEventChance = 0.35f;
        [Range(1, 5)] public int NoRepeatSeasons = 2;
        [Range(1, 3)] public int ModifiersSeasons1To3 = 1;
        [Range(1, 3)] public int ModifiersSeason4Plus = 2;

        [Header("Safety & Balance Bounds")]
        [Range(0.25f, 1.0f)] public float MultCapMin = 0.50f;
        [Range(1.0f, 3.0f)] public float MultCapMax = 2.00f;
        [Range(0.05f, 0.40f)] public float NetPowerCap = 0.15f;
        [Range(0.26f, 0.45f)] public float DominantClassThreshold = 0.30f;
        [Range(0.08f, 0.24f)] public float WeakClassThreshold = 0.18f;
        [Range(0.15f, 0.75f)] public float HighBoringRateThreshold = 0.35f;

        [Header("Season Transition Forgetting Hooks (SPEC 4.4)")]
        [Range(0f, 0.9f)] public float SeasonChangeConfidenceDecay = 0.50f;
        [Range(0f, 0.8f)] public float SeasonChangeExperienceReset = 0.30f;
        [Range(0f, 0.8f)] public float SeasonTrustRegression = 0.25f;

        [Header("Catalog (12 Season Modifiers + 4 Round Events)")]
        public List<RuleModifierSO> SeasonModifiers = new();
        public List<RuleModifierSO> RoundEvents = new();

        [Header("Zero-Emoji Pixel Icons")]
        public Sprite IconSeasonCrown;
        public Sprite IconSeasonRule;
        public Sprite IconRoundEvent;

        public RuleModifierSO FindModifierById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < SeasonModifiers.Count; i++)
                if (SeasonModifiers[i] != null && SeasonModifiers[i].Id == id) return SeasonModifiers[i];
            for (int i = 0; i < RoundEvents.Count; i++)
                if (RoundEvents[i] != null && RoundEvents[i].Id == id) return RoundEvents[i];
            return null;
        }
    }
}
