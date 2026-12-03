using System;
using System.Collections.Generic;
using AIArena.Data;

namespace AIArena.Diplomacy
{
    [Serializable]
    public sealed class Pact
    {
        public string PactId = string.Empty;
        public PactType Type = PactType.Ceasefire;
        public int AiA = -1;
        public string NameA = string.Empty;
        public int AiB = -1;
        public string NameB = string.Empty;
        public int StartedTurn;
        public int RemainingTurns; // Used for Ceasefire; -1 for Alliance (lasts until round end or <=2 alive)
        public bool IsSecret;
        public PactStatus Status = PactStatus.Active;
        public int BrokenByAiId = -1;

        public bool Involves(int aiId) => AiA == aiId || AiB == aiId;

        public bool InvolvesPair(int a, int b) => (AiA == a && AiB == b) || (AiA == b && AiB == a);

        public int GetPartnerId(int aiId) => AiA == aiId ? AiB : (AiB == aiId ? AiA : -1);

        public string GetPartnerName(int aiId) => AiA == aiId ? NameB : (AiB == aiId ? NameA : string.Empty);
    }

    [Serializable]
    public sealed class WantedEntry
    {
        public int AiId = -1;
        public string DisplayName = string.Empty;
        public int RemainingRounds;
        public int BountyCoin;
        public int BetrayedVictimAiId = -1;
    }

    [Serializable]
    public sealed class PactCooldownEntry
    {
        public int AiId = -1;
        public int RemainingTurns;
    }

    /// <summary>
    /// Serializable snapshot of all live diplomatic commitments, Wanted bounties, and betrayal cooldowns.
    /// Persisted cleanly inside SectionProgressSaveData.DiplomacyStateJson for mid-section save/resume.
    /// </summary>
    [Serializable]
    public sealed class DiplomacyState
    {
        public List<Pact> ActivePacts = new();
        public List<WantedEntry> WantedList = new();
        public List<PactCooldownEntry> Cooldowns = new();
        public int LastPactSeq;

        public void ClearRoundVolatileState()
        {
            ActivePacts.Clear();
            Cooldowns.Clear();
        }

        public void ClearAll()
        {
            ActivePacts.Clear();
            WantedList.Clear();
            Cooldowns.Clear();
        }
    }
}
