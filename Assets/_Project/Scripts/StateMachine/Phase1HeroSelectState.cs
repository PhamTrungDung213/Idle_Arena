using System.Collections.Generic;
using AIArena.AI;
using AIArena.Chat;
using AIArena.Core;
using AIArena.Data;
using UnityEngine;

namespace AIArena.StateMachine
{
    /// <summary>
    /// Phase 1 (1m15s): All 4 AIs simultaneously pick 1 of 4 classes.
    /// Conflicting picks trigger Public & Private persuasion/threats/yields.
    /// Any AIs still conflicting when time expires are eliminated for Round 1 (0 Coin),
    /// then auto-assigned free slots starting Round 2.
    /// </summary>
    public sealed class Phase1HeroSelectState : ISkippablePhaseState
    {
        private readonly SectionController _ctrl;
        private float _totalDuration;
        private float _remaining;
        private float _nextActionTimer;
        private float _openingClaimTimer;
        private int _nextOpeningClaimIndex;
        private float _uiTickTimer;
        private bool _resolved;

        public string StateName => "Phase1_HeroSelect";
        public float RemainingSeconds => _remaining;
        private float _resumeRemainingOverride = -1f;

        public Phase1HeroSelectState(SectionController ctrl)
        {
            _ctrl = ctrl;
        }

        public void SetResumeState(float remainingSeconds)
        {
            _resumeRemainingOverride = remainingSeconds;
        }

        public void OnEnter()
        {
            _totalDuration = _ctrl.Database.Rules.Phase1DraftDuration;
            bool isResuming = _resumeRemainingOverride > 0f;
            _remaining = isResuming ? Mathf.Min(_totalDuration, _resumeRemainingOverride) : _totalDuration;
            _resumeRemainingOverride = -1f;
            _nextActionTimer = 2.6f;
            _openingClaimTimer = 0.25f;
            _nextOpeningClaimIndex = isResuming ? _ctrl.Agents.Count : 0;
            _uiTickTimer = 0f;
            _resolved = false;

            if (!isResuming)
            {
                // Simultaneous initial pick by all 4 AIs (using learned class experience & opponent stubbornness!)
                for (int i = 0; i < _ctrl.Agents.Count; i++)
                {
                    AIAgent agent = _ctrl.Agents[i];
                    HeroClassType picked = agent.PickInitialDraftClass(_ctrl.Rng, _ctrl.Agents);
                    _ctrl.AssignClassToAgent(agent, picked);
                }
            }

            PublishDraftStates();
        }

        public void OnTick(float deltaTime)
        {
            if (_resolved) return;

            _remaining -= deltaTime;
            _uiTickTimer -= deltaTime;
            if (_uiTickTimer <= 0f)
            {
                _uiTickTimer = 0.25f;
                EventBus.Instance.Publish(new PhaseTimerUpdatedEvent
                {
                    Phase = GamePhaseType.HeroSelection,
                    RemainingSeconds = Mathf.Max(0f, _remaining),
                    TotalSeconds = _totalDuration
                });
            }

            // Pace the 4 opening draft announcements smoothly (0.45s apart) before negotiations begin
            if (_nextOpeningClaimIndex < _ctrl.Agents.Count)
            {
                _openingClaimTimer -= deltaTime;
                if (_openingClaimTimer <= 0f)
                {
                    AIAgent a = _ctrl.Agents[_nextOpeningClaimIndex++];
                    _openingClaimTimer = 0.45f;
                    if (ChatManager.HasInstance)
                    {
                        var ctx = _ctrl.BuildDialogueContext(a, ChatIntentType.DraftClaim, allowSilence: false);
                        ChatManager.Instance.PostGeneratedMessageAsync(ChatManager.PublicChannelId, ctx, a.Personality.ThemeColor);
                    }
                }
            }
            else
            {
                _nextActionTimer -= deltaTime;
                if (_nextActionTimer <= 0f)
                {
                    _nextActionTimer = Mathf.Lerp(3.2f, 5.5f, (float)_ctrl.Rng.NextDouble());
                    RunNegotiationBeat();
                }
            }

            if (_remaining <= 0f)
            {
                FinalizeDraft();
            }
        }

        public void OnExit() { }

        public void ForceComplete()
        {
            if (!_resolved) FinalizeDraft();
        }

        private void RunNegotiationBeat()
        {
            var conflicts = FindConflicts();
            if (conflicts.Count == 0)
            {
                // All 4 picked distinct heroes! Shorten wait gently if plenty of time left
                if (_ctrl.AutoShortenPhase2 && _remaining > 6f)
                {
                    _remaining = 6f;
                }
                return;
            }

            // Pick a conflicting class group to debate
            var group = conflicts[_ctrl.Rng.Next(conflicts.Count)];
            if (group.Count < 2) return;

            AIAgent a = group[_ctrl.Rng.Next(group.Count)];
            AIAgent b = group[(group.IndexOf(a) + 1) % group.Count];
            HeroClassType contestedClass = a.DraftedClass;

            // Decide Public vs Private whisper persuasion
            string channelId = ChatManager.PublicChannelId;
            bool isPrivate = _ctrl.Rng.NextDouble() < a.Personality.PrivateChatTendency * 0.65f;
            if (isPrivate && ChatManager.HasInstance)
            {
                var priv = ChatManager.Instance.GetOrCreatePrivateChannel(a.AiId, a.DisplayName, b.AiId, b.DisplayName);
                channelId = priv.ChannelId;
            }

            bool aggressive = !a.IsUsingPoliteMask && _ctrl.Rng.NextDouble() < a.Personality.Aggressiveness;
            ChatIntentType intent = aggressive ? ChatIntentType.DraftThreaten : ChatIntentType.DraftPersuade;

            if (ChatManager.HasInstance)
            {
                var ctx = _ctrl.BuildDialogueContext(a, intent, target: b, isPrivate: isPrivate, allowSilence: true);
                ChatManager.Instance.PostGeneratedMessageAsync(
                    channelId,
                    ctx,
                    a.Personality.ThemeColor,
                    recallChance: aggressive ? a.Personality.RecallMessageTendency * 0.5f : 0f,
                    deleteChance: isPrivate ? a.Personality.DeleteMessageTendency * 0.35f : 0f);
            }

            // Rival evaluates whether to switch to an unoccupied class
            var freeClasses = GetUnoccupiedClasses();
            float remRatio = Mathf.Clamp01(_remaining / Mathf.Max(1f, _totalDuration));

            if (b.TrySwitchClassToResolveConflict(freeClasses, a, remRatio, _ctrl.Rng))
            {
                _ctrl.AssignClassToAgent(b, b.DraftedClass);
                _ctrl.MemoryStore?.RecordDraftConflict(b.AiId, a.AiId, a.DisplayName, contestedClass, rivalRefused: true, iYielded: true, _ctrl.SectionNumber);
                _ctrl.MemoryStore?.RecordDraftConflict(a.AiId, b.AiId, b.DisplayName, contestedClass, rivalRefused: false, iYielded: false, _ctrl.SectionNumber);
                PublishDraftStates();

                if (ChatManager.HasInstance)
                {
                    var yieldCtx = _ctrl.BuildDialogueContext(b, ChatIntentType.DraftYield, target: a, allowSilence: true);
                    ChatManager.Instance.PostGeneratedMessageAsync(ChatManager.PublicChannelId, yieldCtx, b.Personality.ThemeColor);
                }
            }
            else
            {
                // Conflict raises tension, records rival stubbornness & decays civility masks slightly!
                _ctrl.MemoryStore?.RecordDraftConflict(a.AiId, b.AiId, b.DisplayName, contestedClass, rivalRefused: true, iYielded: false, _ctrl.SectionNumber);
                _ctrl.MemoryStore?.RecordDraftConflict(b.AiId, a.AiId, a.DisplayName, contestedClass, rivalRefused: true, iYielded: false, _ctrl.SectionNumber);
                _ctrl.MemoryStore.DecayCivilityMask(a.AiId, 0.03f);
                _ctrl.MemoryStore.DecayCivilityMask(b.AiId, 0.03f);
            }
        }

        private void FinalizeDraft()
        {
            _resolved = true;
            var picks = new HeroClassType[_ctrl.Agents.Count];
            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                picks[i] = _ctrl.Agents[i].DraftedClass;
            }

            DraftConflictResolver.ResolveRound1Draft(picks, out bool[] conflictFlags, out _, out _);

            var eliminated = new List<int>();
            var active = new List<int>();

            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                AIAgent agent = _ctrl.Agents[i];
                bool conflict = conflictFlags[i];
                agent.Hero.IsEliminatedThisRound = conflict;

                if (conflict)
                {
                    eliminated.Add(agent.AiId);
                    _ctrl.MemoryStore.DecayCivilityMask(agent.AiId, 0.08f);
                }
                else
                {
                    active.Add(agent.AiId);
                    _ctrl.AssignClassToAgent(agent, agent.DraftedClass);
                }

                EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = agent.AiId });
            }

            EventBus.Instance.Publish(new DraftResolvedEvent
            {
                EliminatedRound1AiIds = eliminated.ToArray(),
                ActiveRound1AiIds = active.ToArray()
            });

            if (ChatManager.HasInstance && eliminated.Count > 0)
            {
                var names = new List<string>();
                for (int i = 0; i < eliminated.Count; i++) names.Add(_ctrl.GetAgent(eliminated[i]).DisplayName);
                ChatManager.Instance.PostSystemMessage($"{string.Join(", ", names)} trùng tướng, phải đứng ngoài Hiệp 1.");
            }

            _ctrl.TransitionToPhase(GamePhaseType.EquipAndTrade);
        }

        private void PublishDraftStates()
        {
            var counts = new Dictionary<HeroClassType, int>();
            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                HeroClassType c = _ctrl.Agents[i].DraftedClass;
                counts[c] = counts.TryGetValue(c, out int n) ? n + 1 : 1;
            }

            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                AIAgent a = _ctrl.Agents[i];
                EventBus.Instance.Publish(new HeroDraftUpdatedEvent
                {
                    AiId = a.AiId,
                    SelectedClass = a.DraftedClass,
                    IsConflicting = counts[a.DraftedClass] > 1
                });
            }
        }

        private List<List<AIAgent>> FindConflicts()
        {
            var map = new Dictionary<HeroClassType, List<AIAgent>>();
            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                AIAgent a = _ctrl.Agents[i];
                if (!map.TryGetValue(a.DraftedClass, out var list))
                {
                    list = new List<AIAgent>();
                    map[a.DraftedClass] = list;
                }
                list.Add(a);
            }

            var result = new List<List<AIAgent>>();
            foreach (var kv in map)
            {
                if (kv.Value.Count > 1) result.Add(kv.Value);
            }
            return result;
        }

        private List<HeroClassType> GetUnoccupiedClasses()
        {
            var used = new HashSet<HeroClassType>();
            for (int i = 0; i < _ctrl.Agents.Count; i++) used.Add(_ctrl.Agents[i].DraftedClass);

            var free = new List<HeroClassType>(4);
            HeroClassType[] all = { HeroClassType.Warrior, HeroClassType.Mage, HeroClassType.Archer, HeroClassType.Paladin };
            for (int i = 0; i < all.Length; i++)
            {
                if (!used.Contains(all[i])) free.Add(all[i]);
            }
            return free;
        }
    }

    /// <summary>
    /// Pure deterministic helper for Phase 1 duplicate-pick elimination and Round 2 open-slot assignment.
    /// Shared by live states and EditMode unit tests.
    /// </summary>
    public static class DraftConflictResolver
    {
        private static readonly HeroClassType[] AllClasses =
        {
            HeroClassType.Warrior,
            HeroClassType.Mage,
            HeroClassType.Archer,
            HeroClassType.Paladin
        };

        public static void ResolveRound1Draft(
            IReadOnlyList<HeroClassType> picks,
            out bool[] eliminatedFlags,
            out int activeCount,
            out int walkoverWinnerIndex)
        {
            int n = picks != null ? picks.Count : 0;
            eliminatedFlags = new bool[n];
            activeCount = 0;
            walkoverWinnerIndex = -1;
            if (n == 0) return;

            var counts = new Dictionary<HeroClassType, int>(4);
            for (int i = 0; i < n; i++)
            {
                HeroClassType c = picks[i];
                counts[c] = counts.TryGetValue(c, out int cur) ? cur + 1 : 1;
            }

            int lastValid = -1;
            for (int i = 0; i < n; i++)
            {
                bool conflict = picks[i] == HeroClassType.None || (counts.TryGetValue(picks[i], out int cnt) && cnt > 1);
                eliminatedFlags[i] = conflict;
                if (!conflict)
                {
                    activeCount++;
                    lastValid = i;
                }
            }

            if (activeCount == 1)
            {
                walkoverWinnerIndex = lastValid;
            }
        }

        public static HeroClassType[] AssignRound2OpenSlots(
            IReadOnlyList<HeroClassType> round1Classes,
            IReadOnlyList<bool> wasEliminated)
        {
            int n = round1Classes.Count;
            var result = new HeroClassType[n];
            var used = new HashSet<HeroClassType>();
            var needIndices = new List<int>(n);

            for (int i = 0; i < n; i++)
            {
                if (!wasEliminated[i] && round1Classes[i] != HeroClassType.None)
                {
                    result[i] = round1Classes[i];
                    used.Add(round1Classes[i]);
                }
                else
                {
                    needIndices.Add(i);
                }
            }

            var free = new List<HeroClassType>(4);
            for (int i = 0; i < AllClasses.Length; i++)
            {
                if (!used.Contains(AllClasses[i])) free.Add(AllClasses[i]);
            }

            for (int i = 0; i < needIndices.Count && i < free.Count; i++)
            {
                result[needIndices[i]] = free[i];
            }

            return result;
        }
    }
}
