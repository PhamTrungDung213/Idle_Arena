using System;
using System.Collections.Generic;
using AIArena.Data;
using AIArena.Drama;

namespace AIArena.Seasons
{
    [Serializable]
    public sealed class SeasonTitleAward
    {
        public int SeasonNumber;
        public int AiId;
        public string AiName = string.Empty;
        public string TitleName = string.Empty;
        public string Detail = string.Empty;
    }

    [Serializable]
    public sealed class SeasonHistoryRecord
    {
        public int SeasonNumber;
        public string SeasonName = string.Empty;
        public List<string> ModifierIds = new();
        public List<string> ModifierNames = new();
        public string SelectionReason = string.Empty;
        public int ChampionAiId = -1;
        public string ChampionName = string.Empty;
        public int[] SectionPointsByAi = new int[4];
        public int[] RoundWinsByAi = new int[4];
        public DramaStats DramaStats;
        public List<SeasonTitleAward> Titles = new();
    }

    /// <summary>
    /// Serializable mid-season state stored inside SectionProgressSaveData.SeasonStateJson.
    /// Legacy saves without this state migrate cleanly to "Mùa 1: Khởi Nguyên" (0 active modifiers).
    /// </summary>
    [Serializable]
    public sealed class SeasonState
    {
        public int SeasonNumber = 1;
        public string SeasonName = "Mùa 1: Khởi Nguyên";
        public int SectionInSeason = 1;
        public List<string> ActiveModifierIds = new();
        public string ActiveRoundEventId = string.Empty;
        public string SelectionReason = "Khởi nguyên cân bằng — chưa có luật biến thể.";
        public CombatActionType RolledDisabledSkill = CombatActionType.BasicAttack; // BasicAttack = none disabled
        public int[] SectionPointsByAi = new int[4];
        public int[] RoundWinsByAi = new int[4];
        public int[] ClassRoundWins = new int[5];
        public int[] ClassRoundsPlayed = new int[5];
        public int[] SeasonBetrayalsByAi = new int[4];
        public int[] SeasonKillsByAi = new int[4];
        public int[] SeasonScamsByAi = new int[4];
        public int RngSeed = 202601;
        public int RngStepCount;

        public void EnsureArraySizes()
        {
            if (SectionPointsByAi == null || SectionPointsByAi.Length != 4) SectionPointsByAi = new int[4];
            if (RoundWinsByAi == null || RoundWinsByAi.Length != 4) RoundWinsByAi = new int[4];
            if (ClassRoundWins == null || ClassRoundWins.Length != 5) ClassRoundWins = new int[5];
            if (ClassRoundsPlayed == null || ClassRoundsPlayed.Length != 5) ClassRoundsPlayed = new int[5];
            if (SeasonBetrayalsByAi == null || SeasonBetrayalsByAi.Length != 4) SeasonBetrayalsByAi = new int[4];
            if (SeasonKillsByAi == null || SeasonKillsByAi.Length != 4) SeasonKillsByAi = new int[4];
            if (SeasonScamsByAi == null || SeasonScamsByAi.Length != 4) SeasonScamsByAi = new int[4];
            if (ActiveModifierIds == null) ActiveModifierIds = new List<string>();
        }
    }

    public sealed class SeasonPlan
    {
        public int SeasonNumber;
        public string SeasonName = string.Empty;
        public List<RuleModifierSO> ChosenModifiers = new();
        public string Reason = string.Empty;
    }

    public struct SeasonChangedEvent
    {
        public int SeasonNumber;
        public string SeasonName;
        public string Reason;
        public string RulesSummary;
        public bool IsMigrationInit;
    }

    public struct RoundEventTriggeredEvent
    {
        public int SectionNumber;
        public string EventId;
        public string DisplayName;
        public string Description;
    }
}
