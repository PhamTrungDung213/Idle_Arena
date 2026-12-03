using UnityEngine;

namespace AIArena.Data
{
    /// <summary>
    /// All tunable constants for Part 2 ("Consequential Diplomacy: Ceasefire, Alliance, Betrayal, Wanted").
    /// Turning EnableDiplomacy off restores exact Part 1 behavior with zero side effects.
    /// </summary>
    [CreateAssetMenu(fileName = "DiplomacyConfig", menuName = "AI Arena/Config/Diplomacy Config")]
    public sealed class DiplomacyConfigSO : ScriptableObject
    {
        [Header("Master Toggle")]
        public bool EnableDiplomacy = true;

        [Header("Pact Lifecycle & Caps")]
        [Range(1, 6)] public int CeasefireTurns = 2;
        [Range(1, 3)] public int MaxAlliancesPerAi = 1;
        [Range(1, 3)] public int MaxCeasefiresPerAi = 1;
        [Range(1, 6)] public int PactCooldownTurns = 2;

        [Header("Combat Modifiers (Applied strictly inside CombatResolver)")]
        [Tooltip("Extra damage when attacking the same enemy as an active Alliance partner in the same turn cycle.")]
        [Range(0f, 0.25f)] public float FocusFireBonusPercent = 0.08f;
        [Tooltip("One-time bonus damage on the FIRST betrayal hit against an active pact partner.")]
        [Range(0.05f, 0.50f)] public float BackstabBonusPercent = 0.25f;

        [Header("Trust & Reputation Consequences")]
        [Range(-1.5f, -0.2f)] public float TrustBetrayalVictimDelta = -1.0f;
        [Range(-1.0f, 0f)] public float TrustBetrayalWitnessDelta = -0.4f;
        [Range(0f, 0.5f)] public float TrustHonoredDelta = 0.15f;
        [Range(0f, 0.35f)] public float BetrayalCivilityMaskDecay = 0.12f;

        [Header("Wanted (Bounty) System")]
        [Range(1, 5)] public int WantedDurationRounds = 2;
        [Range(0, 20)] public int WantedKillRewardCoin = 8;

        [Header("AI Utility & Proposal Tuning")]
        [Range(4f, 35f)] public float PactTargetPenalty = 11.0f;
        [Range(2f, 25f)] public float WantedTargetBonus = 8.0f;
        [Range(-15f, 15f)] public float BetrayalThresholdBias = 0.5f;
        [Range(-0.5f, 1.0f)] public float AcceptThreshold = 0.78f;
        [Range(0f, 4f)] public float PreCombatDiplomacyDelaySeconds = 1.2f;
    }
}
