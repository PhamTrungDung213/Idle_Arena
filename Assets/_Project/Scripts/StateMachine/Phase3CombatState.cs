using System.Collections.Generic;
using AIArena.AI;
using AIArena.Chat;
using AIArena.Combat;
using AIArena.Core;
using AIArena.Data;
using AIArena.Diplomacy;
using UnityEngine;

namespace AIArena.StateMachine
{
    /// <summary>
    /// Phase 3 (Round Combat):
    /// - Handles Round 1 conflict edge-cases (0 active -> draw/cancel, 1 active -> walkover win).
    /// - Rolls 6-sided dice (D6) for turn order (highest first).
    /// - Runs a brief Pre-Combat Diplomacy Window (Part 2) in D6 order before Turn 1.
    /// - Enforces strict 40s per-turn timer with automatic Basic Attack fallback on timeout.
    /// - Supports continuous Public/Private chat during combat + Round Coin rewards (+7 win / +10 lose / 0 eliminated R1).
    /// </summary>
    public sealed class Phase3CombatState : ISkippablePhaseState
    {
        private enum SubStep
        {
            DicePresentation,
            DiplomacyWindow,
            TurnThinking,
            MageMultiCastDelay,
            PostActionBeat,
            RoundFinished
        }

        private readonly SectionController _ctrl;
        private SubStep _step;
        private int[] _turnOrder;
        private int _turnIndex;
        private int _totalTurnsExecuted;

        private float _stepTimer;
        private float _turnRemaining;
        private float _plannedThinkDelay;
        private float _uiTickTimer;
        private int _activeAiId = -1;
        private bool _roundConcluded;
        private CombatActionCommand _plannedCommand;
        private CombatActionCommand _pendingFollowUpCmd;

        public string StateName => "Phase3_Combat";

        public Phase3CombatState(SectionController ctrl)
        {
            _ctrl = ctrl;
        }

        public void OnEnter()
        {
            _roundConcluded = false;
            _totalTurnsExecuted = 0;
            _turnIndex = 0;
            _uiTickTimer = 0f;
            _plannedCommand = null;
            _pendingFollowUpCmd = null;
            _ctrl.CombatResolver.CurrentRoundTurnCount = 0;
            _ctrl.OpponentModelService?.OnRoundStarted();
            _ctrl.DramaService?.OnRoundStarted(_ctrl.Heroes);
            EventBus.Instance.Subscribe<DamageDealtEvent>(OnDamageDealtForLearning);

            var activeUnits = new List<HeroUnit>(4);
            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                HeroUnit h = _ctrl.Agents[i].Hero;
                if (!h.IsEliminatedThisRound)
                {
                    h.PrepareForRound();
                    activeUnits.Add(h);
                }
                EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = h.AiId });
            }

            // Edge case 1: 0 valid heroes in Round 1 (e.g. 2 duplicate pairs) -> draw/cancel Round 1
            if (activeUnits.Count == 0)
            {
                if (ChatManager.HasInstance)
                {
                    ChatManager.Instance.PostSystemMessage("Cả bốn cùng trùng tướng, Hiệp 1 bỏ trống.");
                }
                ConcludeRound(winnerAiId: -1, wasWalkover: true);
                return;
            }

            // Edge case 2: Only 1 valid hero in Round 1 -> automatic walkover win
            if (activeUnits.Count == 1)
            {
                HeroUnit sole = activeUnits[0];
                if (ChatManager.HasInstance)
                {
                    ChatManager.Instance.PostSystemMessage($"Chỉ mình {sole.DisplayName} giữ được tướng — thắng trắng Hiệp 1.");
                }
                ConcludeRound(winnerAiId: sole.AiId, wasWalkover: true);
                return;
            }

            // Roll 6-sided dice for descending turn order (shown cleanly in CombatTurnStripView, no chat spam!)
            _ctrl.IntentScheduler?.EnsureRoundIntentsReadyBeforeCombat(_ctrl);
            _turnOrder = TurnOrderRoller.RollTurnOrder(activeUnits, _ctrl.Rng, out _);

            _step = SubStep.DicePresentation;
            _stepTimer = _ctrl.Database.Rules.DiceRollDisplaySeconds;
        }

        public void OnTick(float deltaTime)
        {
            if (_roundConcluded) return;

            switch (_step)
            {
                case SubStep.DicePresentation:
                    _stepTimer -= deltaTime;
                    if (_stepTimer <= 0f)
                    {
                        RunPreCombatDiplomacyAndAdvance();
                    }
                    break;

                case SubStep.DiplomacyWindow:
                    _stepTimer -= deltaTime;
                    if (_stepTimer <= 0f)
                    {
                        BeginNextTurn();
                    }
                    break;

                case SubStep.TurnThinking:
                    _turnRemaining -= deltaTime;
                    _plannedThinkDelay -= deltaTime;
                    _uiTickTimer -= deltaTime;

                    if (_uiTickTimer <= 0f)
                    {
                        _uiTickTimer = 0.2f;
                        EventBus.Instance.Publish(new PhaseTimerUpdatedEvent
                        {
                            Phase = GamePhaseType.Combat,
                            RemainingSeconds = Mathf.Max(0f, _turnRemaining),
                            TotalSeconds = _ctrl.Database.Rules.Phase3TurnTimeout
                        });
                    }

                    if (_turnRemaining <= 0f)
                    {
                        // Strict 40s timeout rule: force Basic Attack and advance turn!
                        ExecuteCurrentTurn(forceBasicAttack: true);
                    }
                    else if (_plannedThinkDelay <= 0f)
                    {
                        ExecuteCurrentTurn(forceBasicAttack: false);
                    }
                    break;

                case SubStep.MageMultiCastDelay:
                    _stepTimer -= deltaTime;
                    if (_stepTimer <= 0f)
                    {
                        ExecutePendingFollowUp();
                    }
                    break;

                case SubStep.PostActionBeat:
                    _stepTimer -= deltaTime;
                    if (_stepTimer <= 0f)
                    {
                        if (!CheckForRoundEnd())
                        {
                            BeginNextTurn();
                        }
                    }
                    break;
            }
        }

        public void OnExit()
        {
            _pendingFollowUpCmd = null;
            EventBus.Instance.Unsubscribe<DamageDealtEvent>(OnDamageDealtForLearning);
        }

        private void OnDamageDealtForLearning(DamageDealtEvent e)
        {
            // Only the exact AI that actually took Paladin shield detonation damage learns higher ShieldRespectWeight!
            if (e.IsShieldDetonation && e.Amount > 0 && e.TargetAiId >= 0)
            {
                _ctrl.MemoryStore?.LearnFromShieldDetonationHit(e.TargetAiId, e.Amount);
            }

            // Record real kill/defeat episodic memory when a hero falls!
            if (e.AttackerAiId >= 0 && e.TargetAiId >= 0 && e.AttackerAiId != e.TargetAiId)
            {
                var killer = _ctrl.GetAgent(e.AttackerAiId);
                var victim = _ctrl.GetAgent(e.TargetAiId);
                if (killer != null && victim != null && !victim.Hero.IsAlive)
                {
                    _ctrl.MemoryStore?.RecordCombatKill(killer.AiId, killer.DisplayName, victim.AiId, victim.DisplayName, _ctrl.SectionNumber);
                    _ctrl.SeasonDirector?.RecordSectionStatsForTitles(killerId: killer.AiId);
                    // Optional mid-round replan on elimination (only fires if IntentConfigSO.EnableMidRoundReplan == true)
                    for (int i = 0; i < _ctrl.Agents.Count; i++)
                    {
                        if (_ctrl.Agents[i].Hero.IsAlive)
                        {
                            _ctrl.IntentScheduler?.TryTriggerMidRoundReplan(_ctrl, _ctrl.Agents[i], "elimination");
                        }
                    }
                }
                else if (victim != null && victim.Hero.IsAlive)
                {
                    float lowHpThresh = _ctrl.Database != null && _ctrl.Database.IntentConfig != null
                        ? _ctrl.Database.IntentConfig.ReplanLowHpThreshold
                        : 0.30f;
                    if (victim.Hero.HpRatio < lowHpThresh)
                    {
                        _ctrl.IntentScheduler?.TryTriggerMidRoundReplan(_ctrl, victim, "low_hp");
                    }
                }
            }
        }

        public void ForceComplete()
        {
            if (_roundConcluded) return;

            // Fast-resolve remaining turns synchronously for Skip button
            int guard = 0;
            while (!_roundConcluded && guard++ < 100)
            {
                if (_step == SubStep.DicePresentation)
                {
                    RunPreCombatDiplomacyAndAdvance(immediate: true);
                }
                if (_step == SubStep.DiplomacyWindow || _step == SubStep.PostActionBeat)
                {
                    BeginNextTurn();
                }
                if (!_roundConcluded && _step == SubStep.TurnThinking)
                {
                    ExecuteCurrentTurn(forceBasicAttack: false);
                }
                if (!_roundConcluded && _step == SubStep.MageMultiCastDelay)
                {
                    ExecutePendingFollowUp();
                }
                if (!_roundConcluded)
                {
                    CheckForRoundEnd();
                }
            }
        }

        private void RunPreCombatDiplomacyAndAdvance(bool immediate = false)
        {
            var dip = _ctrl.DiplomacyService;
            if (dip != null && dip.IsEnabled)
            {
                int proposals = ProposalResolver.RunPreCombatDiplomacyWindow(
                    dip, _turnOrder, _ctrl.Agents, _ctrl.Heroes, _ctrl.Rng, postChat: true, opponentModel: _ctrl.OpponentModelService);
                if (!immediate && proposals > 0)
                {
                    _step = SubStep.DiplomacyWindow;
                    _stepTimer = dip.Config != null ? dip.Config.PreCombatDiplomacyDelaySeconds : 1.2f;
                    return;
                }
            }
            BeginNextTurn();
        }

        private void BeginNextTurn()
        {
            if (CheckForRoundEnd()) return;

            int attempts = 0;
            HeroUnit actor = null;
            while (attempts < _turnOrder.Length)
            {
                int id = _turnOrder[_turnIndex % _turnOrder.Length];
                _turnIndex++;
                attempts++;
                HeroUnit candidate = _ctrl.GetAgent(id)?.Hero;
                if (candidate != null && candidate.IsAlive)
                {
                    actor = candidate;
                    break;
                }
            }

            if (actor == null)
            {
                CheckForRoundEnd();
                return;
            }

            _activeAiId = actor.AiId;
            _totalTurnsExecuted++;
            _ctrl.OpponentModelService?.OnTurnAdvanced();
            _ctrl.DramaService?.OnTurnStarted(_totalTurnsExecuted, _ctrl.Heroes);
            int prevFrenzy = _ctrl.CombatResolver.GetSuddenDeathSteps();
            _ctrl.CombatResolver.CurrentRoundTurnCount = _totalTurnsExecuted;
            int nowFrenzy = _ctrl.CombatResolver.GetSuddenDeathSteps();
            if (nowFrenzy > prevFrenzy && ChatManager.HasInstance)
            {
                int bonusPct = Mathf.RoundToInt(nowFrenzy * _ctrl.Database.Rules.SuddenDeathDamagePerStep * 100f);
                ChatManager.Instance.PostSystemMessage($"Huyết Khí Sục Sôi cấp {nowFrenzy}! Sát thương toàn sân +{bonusPct}%, giảm hồi máu!");
            }

            // 0. Part 2 Diplomacy: tick personal cooldowns & Ceasefire timers + optional turn-start proposal (max 1/turn)
            if (_ctrl.DiplomacyService != null && _ctrl.DiplomacyService.IsEnabled)
            {
                _ctrl.DiplomacyService.TickActorTurnStart(actor.AiId, _ctrl.Heroes);
                var actingAgent = _ctrl.GetAgent(actor.AiId);
                ProposalResolver.TryRunTurnStartProposal(
                    _ctrl.DiplomacyService, actingAgent, _ctrl.Agents, _ctrl.Heroes, _totalTurnsExecuted, _ctrl.Rng, postChat: true, opponentModel: _ctrl.OpponentModelService);
            }

            // 1. Tick status effects (Burn, Debuffs)
            _ctrl.CombatResolver.TickStartOfTurnStatus(actor, _ctrl.Heroes);
            if (!actor.IsAlive)
            {
                _step = SubStep.PostActionBeat;
                _stepTimer = _ctrl.Database.Rules.PostActionDelaySeconds;
                return;
            }

            // 2. Class OnTurnStart (Paladin shield countdown/detonation, Mage mana regen & channeled combo release!)
            //    Shield detonation learning is handled precisely per-victim via OnDamageDealtForLearning!
            bool wasChannelingCombo = actor.IsChannelingCombo;
            int channeledTargetId = actor.ChanneledTargetAiId;
            bool turnConsumed = actor.Behavior.OnTurnStart(actor, _ctrl.Heroes, _ctrl.CombatResolver, _ctrl.Rng);
            PublishAllHeroStatsUpdated();

            if (turnConsumed)
            {
                if (wasChannelingCombo)
                {
                    EventBus.Instance.Publish(new CombatActionTelegraphEvent
                    {
                        ActorAiId = actor.AiId,
                        TargetAiIds = channeledTargetId >= 0 ? new[] { channeledTargetId } : new int[0],
                        ActionType = CombatActionType.MageChannelCombo,
                        SkillShortName = "Xả Combo Nguyên Tố",
                        ReactionTag = string.Empty,
                        IsExecuting = true,
                        IsFollowUp = false,
                        SummaryText = $"{actor.DisplayName} giải phóng Combo Nguyên Tố!"
                    });
                }
                _step = SubStep.PostActionBeat;
                _stepTimer = _ctrl.Database.Rules.PostActionDelaySeconds;
                return;
            }

            if (CheckForRoundEnd())
            {
                _step = SubStep.PostActionBeat;
                _stepTimer = _ctrl.Database.Rules.PostActionDelaySeconds;
                return;
            }

            _turnRemaining = _ctrl.Database.Rules.Phase3TurnTimeout;
            float minT = _ctrl.Database.Rules.MinAiThinkSeconds;
            float maxT = _ctrl.Database.Rules.MaxAiThinkSeconds;
            _plannedThinkDelay = Mathf.Lerp(minT, maxT, (float)_ctrl.Rng.NextDouble());

            EventBus.Instance.Publish(new TurnStartedEvent
            {
                ActiveAiId = _activeAiId,
                TurnDuration = _turnRemaining
            });

            // Pre-compute the exact combat command right at the start of TurnThinking (0% balance impact)
            // so the minimalist skill telegraph & target aim line can preview it before impact!
            _plannedCommand = PlanCombatCommand(_ctrl.GetAgent(_activeAiId));
            PublishTelegraph(_plannedCommand, isExecuting: false, isFollowUp: false, summaryText: null);

            _step = SubStep.TurnThinking;
        }

        private CombatActionCommand PlanCombatCommand(AIAgent agent)
        {
            if (agent == null || !agent.Hero.IsAlive) return null;
            CombatActionCommand cmd = agent.ChooseCombatAction(_ctrl.Heroes, _ctrl.Rng, _ctrl.DiplomacyService, _ctrl.OpponentModelService);
            if (cmd == null)
            {
                HeroUnit fallbackTarget = FindFirstAliveEnemy(agent.AiId);
                if (fallbackTarget != null)
                {
                    cmd = CombatActionCommand.CreateBasicAttack(agent.AiId, fallbackTarget.AiId);
                }
            }
            return cmd;
        }

        private void PublishTelegraph(CombatActionCommand cmd, bool isExecuting, bool isFollowUp, string summaryText, string overrideReactionTag = null)
        {
            if (cmd == null) return;
            string reaction = overrideReactionTag ?? CombatSkillDisplayFormatter.PredictReactionTag(cmd, _ctrl.Heroes);
            EventBus.Instance.Publish(new CombatActionTelegraphEvent
            {
                ActorAiId = cmd.ActorAiId,
                TargetAiIds = cmd.TargetAiIds != null ? cmd.TargetAiIds.ToArray() : new int[0],
                ActionType = cmd.ActionType,
                SkillShortName = CombatSkillDisplayFormatter.GetSkillShortName(cmd),
                ReactionTag = reaction,
                IsExecuting = isExecuting,
                IsFollowUp = isFollowUp,
                SummaryText = summaryText ?? string.Empty
            });
        }

        private void PublishAllHeroStatsUpdated()
        {
            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = _ctrl.Agents[i].AiId });
            }
        }

        private void ExecuteCurrentTurn(bool forceBasicAttack)
        {
            AIAgent agent = _ctrl.GetAgent(_activeAiId);
            CombatActionCommand prePlanned = _plannedCommand;
            _plannedCommand = null;

            if (agent == null || !agent.Hero.IsAlive)
            {
                _step = SubStep.PostActionBeat;
                _stepTimer = 0.25f;
                return;
            }

            CombatActionCommand cmd = null;
            if (!forceBasicAttack)
            {
                cmd = prePlanned ?? agent.ChooseCombatAction(_ctrl.Heroes, _ctrl.Rng, _ctrl.DiplomacyService, _ctrl.OpponentModelService);
            }

            if (cmd == null)
            {
                HeroUnit fallbackTarget = FindFirstAliveEnemy(agent.AiId);
                if (fallbackTarget == null)
                {
                    CheckForRoundEnd();
                    return;
                }
                cmd = CombatActionCommand.CreateBasicAttack(agent.AiId, fallbackTarget.AiId);
            }

            string reactionBeforeCast = CombatSkillDisplayFormatter.PredictReactionTag(cmd, _ctrl.Heroes);
            string desc = agent.Hero.Behavior.ExecuteAction(agent.Hero, cmd, _ctrl.Heroes, _ctrl.CombatResolver, _ctrl.Rng);
            PublishTelegraph(cmd, isExecuting: true, isFollowUp: false, summaryText: desc, overrideReactionTag: reactionBeforeCast);
            PublishAllHeroStatsUpdated();

            // Track StrategicIntent follow-through rate and gentle per-turn decay
            if (cmd.ActionType != CombatActionType.PaladinRaiseShield && cmd.ActionType != CombatActionType.MageHealTarget)
            {
                int primaryTargetId = cmd.TargetAiIds != null && cmd.TargetAiIds.Count > 0 ? cmd.TargetAiIds[0] : -1;
                _ctrl.IntentScheduler?.RecordCombatAttackTarget(agent.AiId, primaryTargetId, agent);
            }
            agent.DecayIntentForTurn(_ctrl.Database != null ? _ctrl.Database.IntentConfig : null);

            // Other AIs observe & learn from this action!
            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                AIAgent obs = _ctrl.Agents[i];
                if (obs.AiId == agent.AiId) continue;
                bool targetedObs = cmd.TargetAiIds.Contains(obs.AiId);
                _ctrl.MemoryStore.ObserveCombatHabit(obs.AiId, agent.AiId, cmd.ActionType, targetedObs);
            }

            EventBus.Instance.Publish(new CombatActionExecutedEvent
            {
                ActorAiId = agent.AiId,
                TargetAiIds = cmd.TargetAiIds.ToArray(),
                ActionType = cmd.ActionType,
                Description = desc
            });

            TryPostCombatChat(agent, cmd);

            // Mage multi-cast: allow a 2nd distinct skill in the same turn after 1s cooldown/pacing delay if mana permits!
            if (!forceBasicAttack &&
                agent.Hero.ClassType == HeroClassType.Mage &&
                agent.Hero.IsAlive &&
                !CheckForRoundEnd() &&
                MageBehavior.CanCastFollowUpSkill(agent.Hero))
            {
                CombatActionCommand followUp = agent.ChooseFollowUpCombatAction(_ctrl.Heroes, _ctrl.Rng, _ctrl.DiplomacyService, _ctrl.OpponentModelService);
                if (followUp != null)
                {
                    _pendingFollowUpCmd = followUp;
                    PublishTelegraph(followUp, isExecuting: false, isFollowUp: true, summaryText: null);
                    _step = SubStep.MageMultiCastDelay;
                    _stepTimer = agent.Hero.ClassConfig != null ? agent.Hero.ClassConfig.MageMultiCastDelaySeconds : 1.0f;
                    return;
                }
            }

            _step = SubStep.PostActionBeat;
            _stepTimer = _ctrl.Database.Rules.PostActionDelaySeconds;
        }

        private void ExecutePendingFollowUp()
        {
            CombatActionCommand cmd = _pendingFollowUpCmd;
            _pendingFollowUpCmd = null;

            AIAgent agent = _ctrl.GetAgent(_activeAiId);
            if (cmd == null || agent == null || !agent.Hero.IsAlive || CheckForRoundEnd())
            {
                _step = SubStep.PostActionBeat;
                _stepTimer = _ctrl.Database.Rules.PostActionDelaySeconds;
                return;
            }

            string reactionBeforeCast = CombatSkillDisplayFormatter.PredictReactionTag(cmd, _ctrl.Heroes);
            string desc = agent.Hero.Behavior.ExecuteAction(agent.Hero, cmd, _ctrl.Heroes, _ctrl.CombatResolver, _ctrl.Rng);
            PublishTelegraph(cmd, isExecuting: true, isFollowUp: true, summaryText: desc, overrideReactionTag: reactionBeforeCast);
            PublishAllHeroStatsUpdated();

            if (cmd.ActionType != CombatActionType.PaladinRaiseShield && cmd.ActionType != CombatActionType.MageHealTarget)
            {
                int primaryTargetId = cmd.TargetAiIds != null && cmd.TargetAiIds.Count > 0 ? cmd.TargetAiIds[0] : -1;
                _ctrl.IntentScheduler?.RecordCombatAttackTarget(agent.AiId, primaryTargetId, agent);
            }

            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                AIAgent obs = _ctrl.Agents[i];
                if (obs.AiId == agent.AiId) continue;
                bool targetedObs = cmd.TargetAiIds.Contains(obs.AiId);
                _ctrl.MemoryStore.ObserveCombatHabit(obs.AiId, agent.AiId, cmd.ActionType, targetedObs);
            }

            EventBus.Instance.Publish(new CombatActionExecutedEvent
            {
                ActorAiId = agent.AiId,
                TargetAiIds = cmd.TargetAiIds.ToArray(),
                ActionType = cmd.ActionType,
                Description = desc
            });

            _step = SubStep.PostActionBeat;
            _stepTimer = _ctrl.Database.Rules.PostActionDelaySeconds;
        }

        private void TryPostCombatChat(AIAgent actor, CombatActionCommand cmd)
        {
            if (!ChatManager.HasInstance) return;
            if (cmd.ActionType == CombatActionType.MageHealTarget || cmd.ActionType == CombatActionType.PaladinRaiseShield) return;
            if (_ctrl.Rng.NextDouble() > 0.42) return; // Natural chat frequency without flooding

            HeroUnit primaryTarget = cmd.TargetAiIds.Count > 0 ? CombatResolver.FindById(_ctrl.Heroes, cmd.TargetAiIds[0]) : null;
            if (primaryTarget == null || primaryTarget.AiId == actor.AiId) return;
            AIAgent targetAgent = _ctrl.GetAgent(primaryTarget.AiId);

            // Occasional private alliance whisper when someone is at 2/3 round wins!
            AIAgent leader = FindLeaderNearWin(actor.AiId);
            if (leader != null && targetAgent != null && targetAgent.AiId != leader.AiId && _ctrl.Rng.NextDouble() < actor.Personality.PrivateChatTendency)
            {
                var priv = ChatManager.Instance.GetOrCreatePrivateChannel(actor.AiId, actor.DisplayName, targetAgent.AiId, targetAgent.DisplayName);
                var allyCtx = _ctrl.BuildDialogueContext(
                    actor,
                    ChatIntentType.CombatAlliance,
                    target: leader,
                    isPrivate: true,
                    roundWins: leader.Hero.RoundWins,
                    allowSilence: true);
                ChatManager.Instance.PostGeneratedMessageAsync(
                    priv.ChannelId,
                    allyCtx,
                    actor.Personality.ThemeColor,
                    deleteChance: actor.Personality.DeleteMessageTendency * 0.4f);
                return;
            }

            ChatIntentType intent = actor.Hero.HpRatio < 0.35f
                ? ChatIntentType.CombatPanic
                : ChatIntentType.CombatTaunt;

            var combatCtx = _ctrl.BuildDialogueContext(
                actor,
                intent,
                target: targetAgent,
                allowSilence: true);

            ChatManager.Instance.PostGeneratedMessageAsync(
                ChatManager.PublicChannelId,
                combatCtx,
                actor.Personality.ThemeColor,
                recallChance: actor.Personality.RecallMessageTendency * 0.35f);
        }

        private bool CheckForRoundEnd()
        {
            if (_roundConcluded) return true;

            HeroUnit lastStanding = null;
            int aliveCount = 0;
            for (int i = 0; i < _ctrl.Heroes.Count; i++)
            {
                if (_ctrl.Heroes[i].IsAlive)
                {
                    aliveCount++;
                    lastStanding = _ctrl.Heroes[i];
                }
            }

            if (aliveCount <= 1 || _totalTurnsExecuted >= _ctrl.Database.Rules.MaxTurnsPerRound)
            {
                if (aliveCount > 1)
                {
                    // Tie-breaker by highest remaining HP if max turn limit reached
                    lastStanding = FindHighestHpAlive();
                }

                ConcludeRound(lastStanding != null ? lastStanding.AiId : -1, wasWalkover: false);
                return true;
            }

            return false;
        }

        private void ConcludeRound(int winnerAiId, bool wasWalkover)
        {
            _roundConcluded = true;
            _step = SubStep.RoundFinished;
            _ctrl.OpponentModelService?.OnRoundEnded();
            _ctrl.DramaService?.OnRoundEnded(winnerAiId, _totalTurnsExecuted, _ctrl.Heroes);

            EconomyConfig eco = _ctrl.Database.Economy;
            float coinMult = _ctrl.RuleModifierService != null && _ctrl.RuleModifierService.HasActiveModifiers
                ? _ctrl.RuleModifierService.GetCoinGainMult()
                : 1f;
            bool sectionWon = false;

            HeroUnit winHero = winnerAiId >= 0 ? _ctrl.GetAgent(winnerAiId)?.Hero : null;
            _ctrl.SeasonDirector?.RecordRoundResult(winHero, _ctrl.Heroes);

            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                AIAgent a = _ctrl.Agents[i];
                bool isWinner = a.AiId == winnerAiId;

                if (isWinner)
                {
                    a.Hero.RoundWins++;
                    a.Hero.Wallet.AddCoin(Mathf.Max(1, Mathf.RoundToInt(eco.RoundWinnerCoinReward * coinMult)));
                    if (a.Hero.RoundWins >= _ctrl.Database.Rules.RoundsToWinSection)
                    {
                        sectionWon = true;
                    }
                }
                else if (a.Hero.IsEliminatedThisRound)
                {
                    a.Hero.Wallet.AddCoin(Mathf.RoundToInt(eco.Round1EliminatedCoinReward * coinMult));
                }
                else if (winnerAiId >= 0)
                {
                    a.Hero.Wallet.AddCoin(Mathf.Max(1, Mathf.RoundToInt(eco.RoundLoserCoinReward * coinMult)));
                }

                _ctrl.MemoryStore.RecordRoundOutcome(a.AiId, isWinner, winnerAiId, a.Personality.MaskDecaySpeed);
                _ctrl.MemoryStore.RecordClassRoundExperience(a.AiId, a.Hero.ClassType, isWinner);
                EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = a.AiId });
            }

            _ctrl.DiplomacyService?.OnRoundEnded();
            _ctrl.IntentScheduler?.FlushRoundFollowThroughToChronicle(_ctrl);
            _ctrl.MemoryStore.Save();

            EventBus.Instance.Publish(new RoundEndedEvent
            {
                WinnerAiId = winnerAiId,
                RoundNumber = _ctrl.RoundNumber,
                WasWalkover = wasWalkover
            });

            if (winnerAiId >= 0 && ChatManager.HasInstance)
            {
                AIAgent winAgent = _ctrl.GetAgent(winnerAiId);
                ChatManager.Instance.PostSystemMessage(
                    $"{winAgent.DisplayName} thắng Hiệp {_ctrl.RoundNumber} ({winAgent.Hero.RoundWins}/{_ctrl.Database.Rules.RoundsToWinSection}).");
            }

            if (sectionWon && winnerAiId >= 0)
            {
                _ctrl.EnterSectionEnd(winnerAiId);
            }
            else
            {
                _ctrl.BeginNextRound();
            }
        }

        private HeroUnit FindFirstAliveEnemy(int myAiId)
        {
            for (int i = 0; i < _ctrl.Heroes.Count; i++)
            {
                if (_ctrl.Heroes[i].AiId != myAiId && _ctrl.Heroes[i].IsAlive) return _ctrl.Heroes[i];
            }
            return null;
        }

        private HeroUnit FindHighestHpAlive()
        {
            HeroUnit best = null;
            for (int i = 0; i < _ctrl.Heroes.Count; i++)
            {
                if (_ctrl.Heroes[i].IsAlive && (best == null || _ctrl.Heroes[i].CurrentHp > best.CurrentHp))
                {
                    best = _ctrl.Heroes[i];
                }
            }
            return best;
        }

        private AIAgent FindLeaderNearWin(int excludeAiId)
        {
            int targetWins = _ctrl.Database.Rules.RoundsToWinSection - 1;
            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                AIAgent a = _ctrl.Agents[i];
                if (a.AiId != excludeAiId && a.Hero.IsAlive && a.Hero.RoundWins >= targetWins)
                {
                    return a;
                }
            }
            return null;
        }
    }
}
