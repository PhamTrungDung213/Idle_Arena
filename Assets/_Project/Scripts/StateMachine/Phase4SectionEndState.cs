using System.Collections.Generic;
using AIArena.AI;
using AIArena.Chat;
using AIArena.Core;
using AIArena.Data;
using UnityEngine;

namespace AIArena.StateMachine
{
    /// <summary>
    /// Phase 4 (2m): Honors the first AI to reach 3 Round Wins, awards +10 VCoin (persistent across sections),
    /// lets each AI react once (boast, get salty, or reflect silently), saves long-term AI Memory, then loops to Section N+1.
    /// </summary>
    public sealed class Phase4SectionEndState : ISkippablePhaseState
    {
        private readonly SectionController _ctrl;
        private readonly Queue<int> _pendingSpeakers = new(4);
        private float _totalDuration;
        private float _remaining;
        private float _uiTickTimer;
        private float _nextChatTimer;
        private bool _done;

        public string StateName => "Phase4_SectionEnd";
        public float RemainingSeconds => _remaining;
        private float _resumeRemainingOverride = -1f;

        public Phase4SectionEndState(SectionController ctrl)
        {
            _ctrl = ctrl;
        }

        public void SetResumeState(float remainingSeconds)
        {
            _resumeRemainingOverride = remainingSeconds;
        }

        public void OnEnter()
        {
            _totalDuration = _ctrl.Database.Rules.Phase4SectionEndDuration;
            bool isResuming = _resumeRemainingOverride > 0f;
            _remaining = isResuming ? Mathf.Min(_totalDuration, _resumeRemainingOverride) : _totalDuration;
            _resumeRemainingOverride = -1f;
            _uiTickTimer = 0f;
            _nextChatTimer = 2.0f;
            _done = false;
            BuildAftermathSpeakerQueue();

            if (isResuming)
            {
                int wId = _ctrl.LastSectionWinnerAiId;
                if (wId >= 0)
                {
                    EventBus.Instance.Publish(new SectionVictoryEvent
                    {
                        SectionNumber = _ctrl.SectionNumber,
                        WinnerAiId = wId,
                        VCoinAwarded = _ctrl.Database.Economy.SectionWinnerVCoinReward
                    });
                }
                return;
            }

            int winnerId = _ctrl.LastSectionWinnerAiId;
            int vcoinReward = _ctrl.Database.Economy.SectionWinnerVCoinReward;
            AIAgent champ = _ctrl.GetAgent(winnerId);

            if (champ != null)
            {
                champ.Hero.Wallet.AddVCoin(vcoinReward);
                _ctrl.MemoryStore.RecordSectionWin(champ.AiId, champ.Hero.Wallet.VCoin);
                _ctrl.MemoryStore.CheckAndCompressEra(_ctrl.SectionNumber, _ctrl.Agents);
                _ctrl.MemoryStore.Save();
                _ctrl.ChronicleStore?.Flush();

                EventBus.Instance.Publish(new SectionVictoryEvent
                {
                    SectionNumber = _ctrl.SectionNumber,
                    WinnerAiId = champ.AiId,
                    VCoinAwarded = vcoinReward
                });

                if (ChatManager.HasInstance)
                {
                    ChatManager.Instance.PostSystemMessage(
                        $"{champ.DisplayName} đứng đầu Vòng {_ctrl.SectionNumber} (+{vcoinReward} VCoin).");
                }
            }
        }

        public void OnTick(float deltaTime)
        {
            if (_done) return;

            _remaining -= deltaTime;
            _uiTickTimer -= deltaTime;
            if (_uiTickTimer <= 0f)
            {
                _uiTickTimer = 0.25f;
                EventBus.Instance.Publish(new PhaseTimerUpdatedEvent
                {
                    Phase = GamePhaseType.SectionEnd,
                    RemainingSeconds = Mathf.Max(0f, _remaining),
                    TotalSeconds = _totalDuration
                });
            }

            if (_pendingSpeakers.Count > 0)
            {
                _nextChatTimer -= deltaTime;
                if (_nextChatTimer <= 0f)
                {
                    _nextChatTimer = Mathf.Lerp(5.5f, 9.5f, (float)_ctrl.Rng.NextDouble());
                    PostAftermathBanter();
                }
            }

            if (_remaining <= 0f)
            {
                FinishSection();
            }
        }

        public void OnExit() { }

        public void ForceComplete()
        {
            if (!_done) FinishSection();
        }

        private void BuildAftermathSpeakerQueue()
        {
            _pendingSpeakers.Clear();
            if (_ctrl.Agents == null || _ctrl.Agents.Count == 0) return;

            int champId = _ctrl.LastSectionWinnerAiId;
            if (champId >= 0) _pendingSpeakers.Enqueue(champId);

            var others = new List<int>(4);
            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                if (_ctrl.Agents[i].AiId != champId) others.Add(_ctrl.Agents[i].AiId);
            }
            for (int i = others.Count - 1; i > 0; i--)
            {
                int j = _ctrl.Rng.Next(i + 1);
                (others[i], others[j]) = (others[j], others[i]);
            }
            for (int i = 0; i < others.Count; i++) _pendingSpeakers.Enqueue(others[i]);
        }

        private void PostAftermathBanter()
        {
            if (!ChatManager.HasInstance || _pendingSpeakers.Count == 0) return;

            int speakerId = _pendingSpeakers.Dequeue();
            AIAgent speaker = _ctrl.GetAgent(speakerId);
            if (speaker == null) return;

            AIAgent champ = _ctrl.GetAgent(_ctrl.LastSectionWinnerAiId);
            bool isChamp = speaker.AiId == _ctrl.LastSectionWinnerAiId;

            // Champion always celebrates aloud once; losers either react in character or reflect silently in 'Nội tâm'
            bool quietReflection = !isChamp && _ctrl.Rng.NextDouble() < (0.25 + speaker.Personality.SilenceOnGoodLootTendency * 0.35f);
            ChatIntentType intent = quietReflection
                ? ChatIntentType.PostMatchSilence
                : (isChamp ? ChatIntentType.VictoryBoast : ChatIntentType.DefeatSalty);

            var ctx = _ctrl.BuildDialogueContext(
                speaker,
                intent,
                target: champ,
                vcoin: _ctrl.Database.Economy.SectionWinnerVCoinReward,
                allowSilence: !isChamp,
                thoughtOnly: quietReflection);

            ChatManager.Instance.PostGeneratedMessageAsync(
                ChatManager.PublicChannelId,
                ctx,
                speaker.Personality.ThemeColor,
                recallChance: !isChamp ? speaker.Personality.RecallMessageTendency * 0.35f : 0f);
        }

        private void FinishSection()
        {
            _done = true;
            if (_ctrl.SeasonDirector != null && _ctrl.SeasonDirector.IsEnabled)
            {
                var recentStats = _ctrl.DramaService != null ? _ctrl.DramaService.ComputeAggregateStats() : default;
                bool seasonSwitched = _ctrl.SeasonDirector.OnSectionCompleted(
                    _ctrl.LastSectionWinnerAiId,
                    _ctrl.Agents,
                    recentStats,
                    _ctrl.OpponentModelService,
                    _ctrl.DiplomacyService);
                if (seasonSwitched && ChatManager.HasInstance)
                {
                    ChatManager.Instance.PostSystemMessage(
                        $"KHAI MỞ {_ctrl.SeasonDirector.State.SeasonName}! {_ctrl.SeasonDirector.BuildRulesSummaryLine()} ({_ctrl.SeasonDirector.State.SelectionReason})");
                }
                _ctrl.MemoryStore?.Save();
            }
            _ctrl.StartNewSection();
        }
    }
}
