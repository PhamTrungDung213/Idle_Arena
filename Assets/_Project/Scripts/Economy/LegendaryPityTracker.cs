using System;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Economy
{
    /// <summary>
    /// Tracks escalating Legendary drop rate: starts at 1.0% and increases by +0.5% on every roll
    /// that does not yield a Legendary, resetting to 1.0% once a Legendary drops.
    /// </summary>
    public sealed class LegendaryPityTracker
    {
        private readonly EconomyConfig _config;
        public AIArena.Seasons.RuleModifierService RuleModifiers { get; set; }
        public float CurrentLegendaryPercent { get; private set; }
        public int RollsSinceLastLegendary { get; private set; }

        public LegendaryPityTracker(EconomyConfig config)
        {
            _config = config;
            CurrentLegendaryPercent = config != null ? config.BaseLegendaryPercent : 1.0f;
            RollsSinceLastLegendary = 0;
        }

        public ItemRarity RollRarity(System.Random rng)
        {
            float shift = RuleModifiers != null && RuleModifiers.HasActiveModifiers ? RuleModifiers.GetRarityWeightShift() : 0f;
            float rareScale = Mathf.Clamp(1f + shift, 0.35f, 1.65f);
            float legPct = CurrentLegendaryPercent * rareScale;
            float epicPct = (_config != null ? _config.BaseEpicPercent : 9f) * rareScale;
            float rarePct = (_config != null ? _config.BaseRarePercent : 25f) * rareScale;

            double roll = rng.NextDouble() * 100.0;
            ItemRarity result;

            if (roll < legPct)
            {
                result = ItemRarity.Legendary;
            }
            else if (roll < legPct + epicPct)
            {
                result = ItemRarity.Epic;
            }
            else if (roll < legPct + epicPct + rarePct)
            {
                result = ItemRarity.Rare;
            }
            else
            {
                result = ItemRarity.Common;
            }

            RecordRollOutcome(result);
            return result;
        }

        public void RestoreState(float currentLegendaryPercent, int rollsSinceLast)
        {
            float baseLeg = _config != null ? _config.BaseLegendaryPercent : 1.0f;
            float cap = _config != null ? _config.MaxLegendaryPercent : 50f;
            CurrentLegendaryPercent = Mathf.Clamp(currentLegendaryPercent, baseLeg, cap);
            RollsSinceLastLegendary = Mathf.Max(0, rollsSinceLast);
        }

        public void RecordRollOutcome(ItemRarity rolled)
        {
            float baseLeg = _config != null ? _config.BaseLegendaryPercent : 1.0f;
            float step = _config != null ? _config.LegendaryPityIncrementPercent : 0.5f;
            float cap = _config != null ? _config.MaxLegendaryPercent : 50f;

            if (rolled == ItemRarity.Legendary)
            {
                CurrentLegendaryPercent = baseLeg;
                RollsSinceLastLegendary = 0;
            }
            else
            {
                RollsSinceLastLegendary++;
                CurrentLegendaryPercent = Mathf.Min(cap, CurrentLegendaryPercent + step);
            }
        }
    }
}
