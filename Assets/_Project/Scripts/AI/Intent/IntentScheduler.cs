using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AIArena.Chat;
using AIArena.Core;
using AIArena.Data;
using AIArena.StateMachine;
using UnityEngine;

namespace AIArena.AI.Intent
{
    /// <summary>
    /// Coordinates per-round StrategicIntent generation for all 4 AIs (start of Phase 2 + optional mid-round replan),
    /// manages CancellationToken hot-swap safety, discards late LLM results after Phase 3 begins,
    /// publishes intent dialogue/thoughts, and logs follow-through rates into AIChronicleStore.
    /// </summary>
    public sealed class IntentScheduler : IDisposable
    {
        private readonly RuleBasedIntentProvider _ruleProvider = new();
        private readonly Dictionary<int, bool> _replannedThisRound = new(4);
        private readonly Dictionary<int, int> _roundAttackCount = new(4);
        private readonly Dictionary<int, int> _roundFollowTargetCount = new(4);
        private readonly HashSet<int> _announcedPublicThisRound = new();

        private CancellationTokenSource _roundCts;
        private int _scheduledRound = -1;
        private int _scheduledSection = -1;
        private int _capturedProviderEpoch = -1;

        public RuleBasedIntentProvider RuleProvider => _ruleProvider;

        public void CancelInFlightRequests()
        {
            if (_roundCts != null)
            {
                try { _roundCts.Cancel(); } catch { }
                _roundCts.Dispose();
                _roundCts = null;
            }
        }

        public void OnAiBackendHotSwapped(SectionController ctrl)
        {
            CancelInFlightRequests();
            if (ctrl == null || !ctrl.IsInitialized) return;

            IntentConfigSO cfg = ctrl.Database != null ? ctrl.Database.IntentConfig : null;
            if (cfg == null || !cfg.EnableStrategicIntent) return;

            // Keep current round moving cleanly on deterministic RuleBased intents; next round uses the new backend!
            for (int i = 0; i < ctrl.Agents.Count; i++)
            {
                var a = ctrl.Agents[i];
                if (a.ActiveIntent == null || a.ActiveIntent.Source == IntentSource.None)
                {
                    var ctx = BuildIntentContext(ctrl, a, cfg);
                    var fallback = _ruleProvider.BuildDeterministicIntent(a, ctx);
                    a.ApplyStrategicIntent(fallback, cfg);
                }
            }
        }

        public void BeginRoundPlanning(SectionController ctrl)
        {
            CancelInFlightRequests();
            _replannedThisRound.Clear();
            _roundAttackCount.Clear();
            _roundFollowTargetCount.Clear();
            _announcedPublicThisRound.Clear();

            if (ctrl == null || !ctrl.IsInitialized) return;
            IntentConfigSO cfg = ctrl.Database != null ? ctrl.Database.IntentConfig : null;
            if (cfg == null || !cfg.EnableStrategicIntent)
            {
                for (int i = 0; i < ctrl.Agents.Count; i++) ctrl.Agents[i].ClearIntentForNewRound();
                return;
            }

            _scheduledSection = ctrl.SectionNumber;
            _scheduledRound = ctrl.RoundNumber;
            _capturedProviderEpoch = ChatManager.HasInstance ? ChatManager.Instance.ProviderEpoch : 0;
            _roundCts = new CancellationTokenSource();
            CancellationToken ct = _roundCts.Token;

            bool useLlm = ChatManager.HasInstance && ChatManager.Instance.IsLlmAvailable;
            IIntentProvider provider = useLlm
                ? (IIntentProvider)new LlmIntentProvider(ChatManager.Instance, _ruleProvider)
                : _ruleProvider;

            for (int i = 0; i < ctrl.Agents.Count; i++)
            {
                AIAgent agent = ctrl.Agents[i];
                if (agent.Hero.IsEliminatedThisRound)
                {
                    agent.ClearIntentForNewRound();
                    continue;
                }

                IntentContext ctx = BuildIntentContext(ctrl, agent, cfg);
                if (!useLlm)
                {
                    // Synchronous deterministic RuleBased path in Offline mode (0 frame latency!)
                    StrategicIntent intent = _ruleProvider.BuildDeterministicIntent(agent, ctx);
                    ApplyAndAnnounceIntent(ctrl, agent, intent, cfg, isReplan: false);
                }
                else
                {
                    // Clear stale previous-round intent while LLM runs asynchronously off main thread;
                    // if LLM finishes before Phase 3 starts it applies cleanly, otherwise RuleBased takes over before Combat.
                    agent.ClearIntentForNewRound();
                    _ = RequestAgentIntentAsync(ctrl, agent, provider, ctx, cfg, _scheduledSection, _scheduledRound, _capturedProviderEpoch, isReplan: false, ct);
                }
            }
        }

        /// <summary>
        /// Called when transitioning from Phase 2 to Phase 3 Combat so any AI whose async LLM request
        /// has not returned yet gets a deterministic RuleBased intent immediately (late LLM responses are discarded).
        /// </summary>
        public void EnsureRoundIntentsReadyBeforeCombat(SectionController ctrl)
        {
            if (ctrl == null || !ctrl.IsInitialized) return;
            IntentConfigSO cfg = ctrl.Database != null ? ctrl.Database.IntentConfig : null;
            if (cfg == null || !cfg.EnableStrategicIntent) return;

            for (int i = 0; i < ctrl.Agents.Count; i++)
            {
                var a = ctrl.Agents[i];
                if (a.Hero.IsEliminatedThisRound) continue;
                if (a.ActiveIntent == null || a.ActiveIntent.Source == IntentSource.None)
                {
                    var ctx = BuildIntentContext(ctrl, a, cfg);
                    var fb = _ruleProvider.BuildDeterministicIntent(a, ctx);
                    ApplyAndAnnounceIntent(ctrl, a, fb, cfg, isReplan: false, allowPublicBark: true);
                }
                else
                {
                    TryAnnounceHeldPublicLine(a);
                }
            }
        }

        /// <summary>
        /// Marks restored mid-Combat intents as already announced so restarting the game
        /// does not replay identical opening combat barks into Public Chat on every resume.
        /// </summary>
        public void MarkRestoredIntentsAlreadyAnnounced(SectionController ctrl)
        {
            if (ctrl == null) return;
            for (int i = 0; i < ctrl.Agents.Count; i++)
            {
                var a = ctrl.Agents[i];
                if (a != null && a.ActiveIntent != null && a.ActiveIntent.Source != IntentSource.None)
                {
                    _announcedPublicThisRound.Add(a.AiId);
                }
            }
        }

        private void TryAnnounceHeldPublicLine(AIAgent agent)
        {
            if (agent == null || agent.ActiveIntent == null || !ChatManager.HasInstance) return;
            if (_announcedPublicThisRound.Contains(agent.AiId)) return;
            if (string.IsNullOrWhiteSpace(agent.ActiveIntent.public_line)) return;

            _announcedPublicThisRound.Add(agent.AiId);
            ChatManager.Instance.PostRawMessage(
                ChatManager.PublicChannelId,
                agent.AiId,
                agent.DisplayName,
                agent.Personality.ThemeColor,
                agent.ActiveIntent.public_line);
        }

        /// <summary>
        /// Optional mid-round replan (only active when IntentConfigSO.EnableMidRoundReplan == true, max 1/AI/round).
        /// </summary>
        public void TryTriggerMidRoundReplan(SectionController ctrl, AIAgent agent, string triggerReason)
        {
            if (ctrl == null || agent == null || !agent.Hero.IsAlive) return;
            IntentConfigSO cfg = ctrl.Database != null ? ctrl.Database.IntentConfig : null;
            if (cfg == null || !cfg.EnableStrategicIntent || !cfg.EnableMidRoundReplan) return;
            if (_replannedThisRound.TryGetValue(agent.AiId, out bool done) && done) return;

            _replannedThisRound[agent.AiId] = true;
            var ctx = BuildIntentContext(ctrl, agent, cfg);
            var ct = _roundCts != null ? _roundCts.Token : CancellationToken.None;
            bool useLlm = ChatManager.HasInstance && ChatManager.Instance.IsLlmAvailable;
            IIntentProvider provider = useLlm
                ? (IIntentProvider)new LlmIntentProvider(ChatManager.Instance, _ruleProvider)
                : _ruleProvider;

            if (!useLlm)
            {
                var intent = _ruleProvider.BuildDeterministicIntent(agent, ctx);
                ApplyAndAnnounceIntent(ctrl, agent, intent, cfg, isReplan: true);
            }
            else
            {
                int epoch = ChatManager.HasInstance ? ChatManager.Instance.ProviderEpoch : 0;
                _ = RequestAgentIntentAsync(ctrl, agent, provider, ctx, cfg, ctrl.SectionNumber, ctrl.RoundNumber, epoch, isReplan: true, ct);
            }
        }

        public void RecordCombatAttackTarget(int actorAiId, int primaryTargetAiId, AIAgent actor)
        {
            if (actor == null || primaryTargetAiId < 0 || primaryTargetAiId == actorAiId) return;
            if (!actor.ActiveModifiers.IsActive || actor.ActiveModifiers.PrimaryTargetAiId < 0) return;

            _roundAttackCount[actorAiId] = (_roundAttackCount.TryGetValue(actorAiId, out int total) ? total : 0) + 1;
            if (primaryTargetAiId == actor.ActiveModifiers.PrimaryTargetAiId)
            {
                _roundFollowTargetCount[actorAiId] = (_roundFollowTargetCount.TryGetValue(actorAiId, out int hits) ? hits : 0) + 1;
            }
        }

        public void FlushRoundFollowThroughToChronicle(SectionController ctrl)
        {
            if (ctrl == null || ctrl.ChronicleStore == null) return;
            for (int i = 0; i < ctrl.Agents.Count; i++)
            {
                var a = ctrl.Agents[i];
                if (!_roundAttackCount.TryGetValue(a.AiId, out int total) || total <= 0) continue;
                int hits = _roundFollowTargetCount.TryGetValue(a.AiId, out int h) ? h : 0;
                int pct = Mathf.RoundToInt(hits * 100f / total);
                string plan = a.ActiveIntent != null ? a.ActiveIntent.plan_summary : "";
                ctrl.ChronicleStore.Append(new ChronicleRecord
                {
                    Section = ctrl.SectionNumber,
                    Round = ctrl.RoundNumber,
                    AiId = a.AiId,
                    SenderName = a.DisplayName,
                    Kind = ChronicleEntryKind.Event,
                    Subject = "IntentFollowThrough",
                    EmotionalWeight = 0.15f,
                    Text = $"Mức bám kế hoạch Hiệp {ctrl.RoundNumber}: {hits}/{total} ({pct}%) — {plan}"
                });
            }
            _roundAttackCount.Clear();
            _roundFollowTargetCount.Clear();
        }

        private async Task RequestAgentIntentAsync(
            SectionController ctrl,
            AIAgent agent,
            IIntentProvider provider,
            IntentContext ctx,
            IntentConfigSO cfg,
            int expectedSection,
            int expectedRound,
            int expectedEpoch,
            bool isReplan,
            CancellationToken ct)
        {
            StrategicIntent result = null;
            try
            {
                result = await provider.RequestIntentAsync(agent, ctx, ct);
            }
            catch
            {
                result = null;
            }

            if (ctrl == null || !ctrl.IsInitialized || ct.IsCancellationRequested) return;
            if (ctrl.SectionNumber != expectedSection || ctrl.RoundNumber != expectedRound) return;

            // Hot-swap safety: if backend changed mid-request, ignore stale LLM output and ensure RuleBased fallback
            if (ChatManager.HasInstance && ChatManager.Instance.ProviderEpoch != expectedEpoch) return;

            // Spec 1.8: discard late LLM arrival if Phase 3 Combat already started (for Phase 2 pre-round requests)
            if (!isReplan && ctrl.CurrentPhase != GamePhaseType.EquipAndTrade)
            {
                Debug.Log($"[IntentScheduler] Discarded late LLM intent for {agent.DisplayName} (already in {ctrl.CurrentPhase}).");
                if (agent.ActiveIntent == null || agent.ActiveIntent.Source == IntentSource.None)
                {
                    var fb = _ruleProvider.BuildDeterministicIntent(agent, ctx);
                    agent.ApplyStrategicIntent(fb, cfg);
                }
                return;
            }

            if (result == null)
            {
                result = _ruleProvider.BuildDeterministicIntent(agent, ctx);
            }

            ApplyAndAnnounceIntent(ctrl, agent, result, cfg, isReplan);
        }

        private void ApplyAndAnnounceIntent(
            SectionController ctrl, AIAgent agent, StrategicIntent intent, IntentConfigSO cfg, bool isReplan, bool allowPublicBark = false)
        {
            if (intent == null) return;
            agent.ApplyStrategicIntent(intent, cfg);

            // Publish inner_thought immediately; defer combat public_line until Phase 3 Combat begins (or mid-round replan)
            // so combat taunts ("Ăn trọn dame đi!") never fire prematurely while heroes are still shopping in Phase 2!
            if (ChatManager.HasInstance)
            {
                if (!string.IsNullOrWhiteSpace(intent.inner_thought))
                {
                    string bluffTag = intent.bluff ? " <color=#FF9966>[Đang nói dối]</color>" : "";
                    ChatManager.Instance.PostInnerThoughtDirect(
                        agent.AiId, agent.DisplayName, agent.Personality.ThemeColor, intent.inner_thought + bluffTag);
                }

                bool canSpeakNow = allowPublicBark || isReplan || (ctrl != null && ctrl.CurrentPhase == GamePhaseType.Combat);
                if (canSpeakNow && !string.IsNullOrWhiteSpace(intent.public_line))
                {
                    _announcedPublicThisRound.Add(agent.AiId);
                    ChatManager.Instance.PostRawMessage(
                        ChatManager.PublicChannelId,
                        agent.AiId,
                        agent.DisplayName,
                        agent.Personality.ThemeColor,
                        intent.public_line);
                }
            }

            // Record applied intent (with source & latency) to Tier 1 Chronicle
            ctrl.ChronicleStore?.Append(new ChronicleRecord
            {
                Section = ctrl.SectionNumber,
                Round = ctrl.RoundNumber,
                AiId = agent.AiId,
                SenderName = agent.DisplayName,
                Kind = ChronicleEntryKind.Event,
                Subject = isReplan ? "IntentReplan" : "StrategicIntent",
                EmotionalWeight = 0.2f,
                Text = $"[{intent.Source} {intent.LatencyMs}ms] Kế hoạch: {intent.plan_summary}" + (intent.bluff ? " (Bluff)" : "")
            });
        }

        public static IntentContext BuildIntentContext(SectionController ctrl, AIAgent agent, IntentConfigSO cfg)
        {
            var slots = new List<KnownAiSlot>(ctrl.Agents.Count);
            for (int i = 0; i < ctrl.Agents.Count; i++)
            {
                var a = ctrl.Agents[i];
                bool alive = !a.Hero.IsEliminatedThisRound && (ctrl.CurrentPhase != GamePhaseType.Combat || a.Hero.IsAlive);
                slots.Add(new KnownAiSlot(a.AiId, a.DisplayName, alive));
            }

            string subject = SectionController.GetClassNameVi(agent.Hero.ClassType);
            string[] mems = LocalMemoryRetriever.RetrieveRelevantMemories(
                agent.Memory,
                ctrl.ChronicleStore,
                Mathf.Max(1, ctrl.SectionNumber),
                targetAiId: -1,
                targetName: null,
                subjectName: subject,
                maxResults: 4);

            // Deterministic per-agent seed derived from SectionController.Rng
            int seed = ctrl.Rng.Next();
            var dip = ctrl.DiplomacyService;
            bool dipEnabled = dip != null && dip.IsEnabled;

            return new IntentContext
            {
                SectionNumber = Mathf.Max(1, ctrl.SectionNumber),
                RoundNumber = Mathf.Max(1, ctrl.RoundNumber),
                RoundsToWinSection = ctrl.Database != null && ctrl.Database.Rules != null ? ctrl.Database.Rules.RoundsToWinSection : 3,
                AllAgents = ctrl.Agents,
                KnownSlots = slots,
                RelevantMemories = mems,
                Config = cfg,
                Rng = new System.Random(seed),
                OfflineDialogueBank = ctrl.Database != null ? ctrl.Database.DialogueBank : null,
                IncludeDiplomacySchema = dipEnabled,
                DiplomacySummary = dipEnabled ? dip.BuildSummaryForAgent(agent.AiId) : string.Empty,
                WantedAiId = dipEnabled ? dip.GetFirstWantedAiId() : -1,
                IsOnPactCooldown = dipEnabled && dip.IsOnCooldown(agent.AiId),
                OpponentModel = ctrl.OpponentModelService,
                OpponentInsightsPromptBlock = ctrl.OpponentModelService != null && ctrl.OpponentModelService.IsEnabled
                    ? ctrl.OpponentModelService.BuildCompactLlmInsightsBlock(agent.AiId, ctrl.Agents)
                    : string.Empty,
                RuleModifiers = ctrl.RuleModifierService,
                SeasonRulesPromptBlock = ctrl.RuleModifierService != null && ctrl.RuleModifierService.HasActiveModifiers && ctrl.SeasonDirector != null
                    ? ctrl.RuleModifierService.BuildCompactLlmRulesBlock(ctrl.SeasonDirector.State.SeasonName)
                    : string.Empty
            };
        }

        public void Dispose()
        {
            CancelInFlightRequests();
        }
    }
}
