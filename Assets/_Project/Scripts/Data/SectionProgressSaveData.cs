using System;
using System.Collections.Generic;

namespace AIArena.Data
{
    [Serializable]
    public sealed class HeroProgressSnapshot
    {
        public int AiId;
        public HeroClassType DraftedClass;
        public HeroClassType AssignedClass;
        public bool IsEliminatedThisRound;
        public int RoundWins;
        public int Coin;
        public string EquippedWeaponId;
        public List<string> ReserveWeaponIds = new();
        public int PendingBonusHp;
        public float PendingDamageBuffPercent;
        public int PendingCooldownReduction;
        public int PendingBlockCharges;
        public int PendingEcoCoinPayout;
        public int SectionDamageDealt;
        public int SectionKills;
        public string ActiveIntentJson;
    }

    /// <summary>
    /// Persistent mid-section snapshot allowing seamless resume across restarts
    /// (exact Section, Round, Phase, remaining timer, Legendary Pity, Coins, Weapons, Buffs, RoundWins).
    /// </summary>
    [Serializable]
    public sealed class SectionProgressSaveData
    {
        public const int CurrentSaveVersion = 2;

        public int SaveVersion = CurrentSaveVersion;
        public bool HasActiveSection;
        public string SavedAtLocal;
        public int SectionNumber;
        public int RoundNumber;
        public GamePhaseType CurrentPhase;
        public float PhaseRemainingSeconds;
        public float LegendaryPityPercent = 1.0f;
        public int RollsSinceLastLegendary;
        public int LastSectionWinnerAiId = -1;
        public string DiplomacyStateJson;
        public string SeasonStateJson;
        public List<HeroProgressSnapshot> Heroes = new();
    }
}
