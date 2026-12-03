using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AIArena.Chat;
using AIArena.Data;

namespace AIArena.AI.Intent
{
    /// <summary>
    /// Snapshot of round context passed to an IIntentProvider so async LLM calls never read mutating scene objects.
    /// </summary>
    public sealed class IntentContext
    {
        public int SectionNumber;
        public int RoundNumber;
        public int RoundsToWinSection = 3;
        public IReadOnlyList<AIAgent> AllAgents;
        public IReadOnlyList<KnownAiSlot> KnownSlots;
        public string[] RelevantMemories;
        public IntentConfigSO Config;
        public System.Random Rng;
        public DialogueBankSO OfflineDialogueBank;
        public bool IncludeDiplomacySchema;
        public string DiplomacySummary;
        public int WantedAiId = -1;
        public bool IsOnPactCooldown;
        public OpponentModel.OpponentModelService OpponentModel;
        public string OpponentInsightsPromptBlock;
        public Seasons.RuleModifierService RuleModifiers;
        public string SeasonRulesPromptBlock;
    }

    public interface IIntentProvider
    {
        Task<StrategicIntent> RequestIntentAsync(AIAgent agent, IntentContext ctx, CancellationToken ct);
    }

    /// <summary>
    /// Lightweight raw prompt transport implemented by ChatManager's active Local/External LLM provider
    /// (and easily mocked in EditMode unit tests for timeout / error / garbage JSON verification).
    /// </summary>
    public interface IRawLlmCompleter
    {
        bool IsLlmAvailable { get; }
        Task<string> CompleteRawPromptAsync(string prompt, float timeoutSeconds, float temperature, int maxTokens, CancellationToken ct);
    }
}
