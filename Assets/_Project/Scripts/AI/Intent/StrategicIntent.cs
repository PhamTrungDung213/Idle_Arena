using System;
using System.Collections.Generic;

namespace AIArena.AI.Intent
{
    public enum IntentSource
    {
        None = 0,
        RuleBased = 1,
        Llm = 2
    }

    [Serializable]
    public sealed class IntentTargetEntry
    {
        public string name = string.Empty;
        public float priority;
        public int targetAiId = -1;
    }

    [Serializable]
    public sealed class IntentTrustEntry
    {
        public string name = string.Empty;
        public float delta;
        public int targetAiId = -1;
    }

    [Serializable]
    public sealed class IntentDiplomacyProposal
    {
        public string to = string.Empty;
        public string type = string.Empty; // "Alliance" or "Ceasefire"
        public int targetAiId = -1;
    }

    [Serializable]
    public sealed class IntentBetrayPlan
    {
        public string target = string.Empty;
        public string trigger = "never"; // "never" | "opportunistic" | "when_enemy_low" | "when_2_left"
        public int targetAiId = -1;
    }

    [Serializable]
    public sealed class IntentDiplomacyBlock
    {
        public List<IntentDiplomacyProposal> propose = new();
        public IntentBetrayPlan betray_plan;
    }

    /// <summary>
    /// Structured strategic plan emitted once per round by RuleBasedIntentProvider or LlmIntentProvider.
    /// Bias values tilt Utility AI choices within strict caps while keeping gameplay deterministic and rule-safe.
    /// Includes forward-compatible optional 'diplomacy' block used by Part 2.
    /// </summary>
    [Serializable]
    public sealed class StrategicIntent
    {
        public int version = 1;
        public List<IntentTargetEntry> targets = new();
        public float aggression = 0.5f;
        public float caution = 0.5f;
        public float greed = 0.5f;
        public List<IntentTrustEntry> trust = new();
        public bool bluff;
        public string public_line = string.Empty;
        public string inner_thought = string.Empty;
        public string plan_summary = string.Empty;
        public IntentDiplomacyBlock diplomacy;

        // Runtime tracking metadata (persisted across mid-section saves)
        public IntentSource Source = IntentSource.None;
        public int LatencyMs;
        public int RoundNumber;
        public float DecayFactor = 1.0f;

        public static StrategicIntent CreateNeutral(int roundNumber = 0)
        {
            return new StrategicIntent
            {
                version = 1,
                aggression = 0.5f,
                caution = 0.5f,
                greed = 0.5f,
                bluff = false,
                Source = IntentSource.None,
                RoundNumber = roundNumber,
                DecayFactor = 1.0f
            };
        }

        public float GetPriorityForTarget(int aiId)
        {
            if (targets == null || aiId < 0) return 0f;
            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i].targetAiId == aiId) return targets[i].priority;
            }
            return 0f;
        }

        public float GetTrustDeltaForTarget(int aiId)
        {
            if (trust == null || aiId < 0) return 0f;
            for (int i = 0; i < trust.Count; i++)
            {
                if (trust[i].targetAiId == aiId) return trust[i].delta;
            }
            return 0f;
        }
    }
}
