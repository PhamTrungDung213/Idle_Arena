using System.Threading.Tasks;
using AIArena.Data;

namespace AIArena.Chat
{
    public struct DialogueContext
    {
        public int SenderAiId;
        public string SenderName;
        public AIPersonalityType SenderPersonality;
        public float CivilityMask;
        public bool IsPrivateChannel;

        public string TargetName;
        public ChatIntentType Intent;
        public GamePhaseType Phase;

        public string ClassName;
        public string TargetClassName;
        public string WeaponName;
        public string RarityName;
        public string ClaimedRarityName;
        public int DamageAmount;
        public int RoundWins;
        public int VCoin;

        // Shared Mind Snapshot (strictly sender's own memory & thoughts — never another AI's private thoughts!)
        public float SelfAwareness;
        public AIEmotionState Emotion;
        public int SectionNumber;
        public int TotalRoundsPlayed;
        public float TargetTrustScore;
        public string[] RecentMemories;
        public string[] RecentSelfThoughts;
        public bool AllowSilence;
        public bool ThoughtOnly;
    }

    public struct DialogueTurnResult
    {
        public string InnerThought;
        public string SpokenLine;
        public bool ChoseSilence;
    }

    public struct ProviderConnectionTestResult
    {
        public bool Success;
        public long LatencyMs;
        public string Message;
    }

    /// <summary>
    /// Stateless strategy contract for AI mind & dialogue generation.
    /// Because all persistent memory lives in AIMemoryStore, switching providers at runtime
    /// (Offline <-> Local Model <-> External API Key) is 100% seamless and preserves full continuity.
    /// </summary>
    public interface IAIDialogueProvider
    {
        string ProviderName { get; }
        Task<DialogueTurnResult> GenerateTurnAsync(DialogueContext ctx);
        Task<string> GenerateLineAsync(DialogueContext ctx);
    }
}
