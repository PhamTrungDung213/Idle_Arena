using System.Collections.Generic;
using AIArena.AI;
using AIArena.Chat;
using AIArena.Core;
using AIArena.Data;
using AIArena.Economy;
using UnityEngine;

namespace AIArena.StateMachine
{
    /// <summary>
    /// Phase 2 (5m, repeats before each round):
    /// - Optional VCoin -> Coin (1:10) conversion at start of a new section.
    /// - Truly random weapon drop (56-weapon pool with escalating 1% + 0.5% Legendary Pity) to all 4 AIs.
    /// - Private 5-weapon + 3-consumable shop per AI (buy max 1 weapon & 1 consumable).
    /// - Active Public/Private trade negotiation with persuasion, deception, insults, silence, recall & delete!
    /// </summary>
    public sealed class Phase2EquipTradeState : ISkippablePhaseState
    {
        private readonly SectionController _ctrl;
        private readonly HashSet<string> _rejectedTradeKeys = new();
        private float _totalDuration;
        private float _remaining;
        private float _uiTickTimer;
        private float _nextSocialBeatTimer;
        private int _tradeRoundsCompleted;
        private int _nextDropAiIndex;
        private int _nextShopAiIndex;
        private float _setupStepTimer;
        private bool _setupFinished;
        private bool _shortened;
        private bool _done;

        public string StateName => "Phase2_EquipTrade";
        public float RemainingSeconds => _remaining;
        public int SubStageIndex => !_setupFinished ? (_nextDropAiIndex < _ctrl.Agents.Count ? 0 : 1) : 2;
        private float _resumeRemainingOverride = -1f;

        public Phase2EquipTradeState(SectionController ctrl)
        {
            _ctrl = ctrl;
        }

        public void SetResumeState(float remainingSeconds)
        {
            _resumeRemainingOverride = remainingSeconds;
        }

        public void OnEnter()
        {
            _totalDuration = _ctrl.Database.Rules.Phase2EquipTradeDuration;
            bool isResuming = _resumeRemainingOverride > 0f;
            _remaining = isResuming ? Mathf.Min(_totalDuration, _resumeRemainingOverride) : _totalDuration;
            _resumeRemainingOverride = -1f;
            _uiTickTimer = 0f;
            _nextSocialBeatTimer = 2.0f;
            _tradeRoundsCompleted = 0;
            _rejectedTradeKeys.Clear();
            _shortened = false;
            _done = false;

            // Restore clean full HP/Mana & clear stale previous-round shields/debuffs so Corner HUDs & Inspector
            // display healthy live stats throughout Phase 2 Market (without consuming pending shop consumables!).
            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                var h = _ctrl.Agents[i].Hero;
                if (!h.IsEliminatedThisRound)
                {
                    h.RefreshReadyForPhase2();
                }
                EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = h.AiId });
            }

            if (isResuming)
            {
                _setupFinished = true;
                _nextDropAiIndex = _ctrl.Agents.Count;
                _nextShopAiIndex = _ctrl.Agents.Count;
                for (int i = 0; i < _ctrl.Agents.Count; i++)
                {
                    _ctrl.Agents[i].IsPhase2Ready = false;
                    EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = _ctrl.Agents[i].AiId });
                }
                _ctrl.IntentScheduler?.EnsureRoundIntentsReadyBeforeCombat(_ctrl);
                return;
            }

            // 1. At Round 1 of a new Section, AIs holding VCoin may convert 1 VCoin -> 10 Coin
            if (_ctrl.RoundNumber == 1)
            {
                for (int i = 0; i < _ctrl.Agents.Count; i++)
                {
                    AIAgent a = _ctrl.Agents[i];
                    a.DecideVCoinToCoinExchange(_ctrl.Database.Economy, _ctrl.Rng);
                }
            }

            // 1b. Pay out Eco Coin Pouch investments from previous round's shop!
            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                AIAgent a = _ctrl.Agents[i];
                int ecoPayout = a.Hero.Inventory.ConsumePendingEcoCoinPayout();
                if (ecoPayout > 0)
                {
                    a.Hero.Wallet.AddCoin(ecoPayout);
                    EventBus.Instance.Publish(new EcoCoinPayoutEvent
                    {
                        AiId = a.AiId,
                        CoinGained = ecoPayout
                    });
                    EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = a.AiId });
                }
            }

            // 1c. Request per-round StrategicIntent for all active AIs (Offline RuleBased immediately, LLM async off main thread)
            _ctrl.IntentScheduler?.BeginRoundPlanning(_ctrl);

            // 2. Pace Chest Random Drops (step 1: Keep or Sell) & Private 5+4 Shop Purchases (step 2) sequentially
            //    so the player can clearly watch every AI open chests & browse the 5+4 shop UI!
            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                _ctrl.Agents[i].IsPhase2Ready = false;
                _ctrl.Agents[i].StayedSilentAboutGoodLoot = false;
            }
            _nextDropAiIndex = 0;
            _nextShopAiIndex = 0;
            _setupStepTimer = 0.35f;
            _setupFinished = false;
        }

        private void ExecuteDropForAgent(int index)
        {
            if (index < 0 || index >= _ctrl.Agents.Count) return;
            AIAgent a = _ctrl.Agents[index];
            WeaponConfig dropped = _ctrl.DropService.RollDropCandidate(_ctrl.Rng);
            if (dropped != null)
            {
                if (a.DecideSellDirectDrop(dropped, _ctrl.ShopService, _ctrl.Rng))
                {
                    _ctrl.ShopService.SellDirectDropWeapon(a.AiId, dropped, a.Hero.Wallet);
                }
                else
                {
                    _ctrl.DropService.KeepDroppedWeapon(a.AiId, dropped, a.Hero.ClassType, a.Hero.Inventory);
                    if (a.ShouldStaySilentAboutLoot(dropped, _ctrl.Rng) && ChatManager.HasInstance)
                    {
                        var ctx = _ctrl.BuildDialogueContext(
                            a,
                            ChatIntentType.TradeSilence,
                            weaponName: dropped.DisplayName,
                            rarityName: SectionController.GetRarityNameVi(dropped.Rarity),
                            allowSilence: true,
                            thoughtOnly: true);
                        ChatManager.Instance.PostGeneratedMessageAsync(ChatManager.PublicChannelId, ctx, a.Personality.ThemeColor);
                    }
                    else if (dropped.Rarity == ItemRarity.Legendary && ChatManager.HasInstance)
                    {
                        ChatManager.Instance.PostSystemMessage($"{a.DisplayName} mở được món Huyền Thoại: {dropped.DisplayName}.");
                    }
                }
            }
            if (!a.Hero.IsEliminatedThisRound) a.Hero.RecalculateMaxVitals(resetCurrent: true);
            EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = a.AiId });
        }

        private void ExecuteShopForAgent(int index)
        {
            if (index < 0 || index >= _ctrl.Agents.Count) return;
            AIAgent a = _ctrl.Agents[index];

            bool isFinalRoundThreat = false;
            int targetWins = _ctrl.Database.Rules.RoundsToWinSection - 1;
            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                if (_ctrl.Agents[i].Hero.RoundWins >= targetWins)
                {
                    isFinalRoundThreat = true;
                    break;
                }
            }

            _ctrl.ShopService.GenerateShopForAI(a.AiId, _ctrl.Rng);
            a.PerformShopDecisions(_ctrl.ShopService, _ctrl.Rng, isFinalRoundThreat);
            if (!a.Hero.IsEliminatedThisRound) a.Hero.RecalculateMaxVitals(resetCurrent: true);
            EventBus.Instance.Publish(new ShopOpenedForAiEvent { AiId = a.AiId });
            EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = a.AiId });
        }

        private void EnsureAllDropsAndShopsComplete()
        {
            while (_nextDropAiIndex < _ctrl.Agents.Count)
            {
                ExecuteDropForAgent(_nextDropAiIndex++);
            }
            while (_nextShopAiIndex < _ctrl.Agents.Count)
            {
                ExecuteShopForAgent(_nextShopAiIndex++);
            }
            if (!_setupFinished)
            {
                _setupFinished = true;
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
                    Phase = GamePhaseType.EquipAndTrade,
                    RemainingSeconds = Mathf.Max(0f, _remaining),
                    TotalSeconds = _totalDuration
                });
            }

            if (!_setupFinished)
            {
                _setupStepTimer -= deltaTime;
                if (_setupStepTimer <= 0f)
                {
                    if (_nextDropAiIndex < _ctrl.Agents.Count)
                    {
                        ExecuteDropForAgent(_nextDropAiIndex++);
                        _setupStepTimer = 0.55f;
                    }
                    else if (_nextShopAiIndex < _ctrl.Agents.Count)
                    {
                        ExecuteShopForAgent(_nextShopAiIndex++);
                        _setupStepTimer = 1.45f;
                    }
                    else
                    {
                        EnsureAllDropsAndShopsComplete();
                        _nextSocialBeatTimer = 1.6f;
                    }
                }
            }
            else
            {
                _nextSocialBeatTimer -= deltaTime;
                if (_nextSocialBeatTimer <= 0f)
                {
                    _nextSocialBeatTimer = Mathf.Lerp(3.8f, 6.8f, (float)_ctrl.Rng.NextDouble());
                    RunTradeSocialBeat();
                }
            }

            if (_remaining <= 0f)
            {
                FinishPhase2();
            }
        }

        public void OnExit() { }

        public void ForceComplete()
        {
            if (!_done)
            {
                EnsureAllDropsAndShopsComplete();
                FinishPhase2();
            }
        }

        private void RunTradeSocialBeat()
        {
            _tradeRoundsCompleted++;

            // Pick a random AI to inspect its gear and try negotiating (skipping already-rejected exact proposals!)
            AIAgent initiator = _ctrl.Agents[_ctrl.Rng.Next(_ctrl.Agents.Count)];
            TradeProposal proposal = initiator.TryBuildTradeProposal(_ctrl.Agents, _ctrl.Rng, _rejectedTradeKeys);

            if (proposal == null)
            {
                initiator.IsPhase2Ready = true;
                CheckAllReadyShorten();
                return;
            }

            AIAgent target = _ctrl.GetAgent(proposal.TargetAiId);
            if (target == null) return;

            // Choose Public vs Private chat tab (schemers & bluffers love private tabs!)
            bool usePrivate = _ctrl.Rng.NextDouble() < (initiator.Personality.PrivateChatTendency + (proposal.IsDeception ? 0.25f : 0f));
            string channelId = ChatManager.PublicChannelId;
            if (usePrivate && ChatManager.HasInstance)
            {
                var priv = ChatManager.Instance.GetOrCreatePrivateChannel(initiator.AiId, initiator.DisplayName, target.AiId, target.DisplayName);
                channelId = priv.ChannelId;
            }

            string coinNote = proposal.CoinSweetenerFromInitiator > 0
                ? $" (+{proposal.CoinSweetenerFromInitiator} Coin)"
                : (proposal.CoinSweetenerFromInitiator < 0 ? $" (đòi thêm {-proposal.CoinSweetenerFromInitiator} Coin)" : "");

            string tradeCard = $"{initiator.DisplayName}: [{proposal.OfferedWeapon.DisplayName} ({SectionController.GetRarityNameVi(proposal.ClaimedOfferedRarity)})]{coinNote} <-> {target.DisplayName}: [{proposal.RequestedWeapon.DisplayName}]";

            if (ChatManager.HasInstance)
            {
                var offerCtx = _ctrl.BuildDialogueContext(
                    initiator,
                    proposal.IsDeception ? ChatIntentType.TradeDeceive : ChatIntentType.TradeOffer,
                    target: target,
                    isPrivate: usePrivate,
                    weaponName: proposal.OfferedWeapon.DisplayName,
                    rarityName: SectionController.GetRarityNameVi(proposal.OfferedWeapon.Rarity),
                    claimedRarityName: SectionController.GetRarityNameVi(proposal.ClaimedOfferedRarity),
                    allowSilence: false);

                ChatManager.Instance.PostGeneratedMessageAsync(
                    channelId,
                    offerCtx,
                    initiator.Personality.ThemeColor,
                    hasTradeCard: true,
                    tradeSummary: tradeCard,
                    recallChance: proposal.IsDeception ? initiator.Personality.RecallMessageTendency * 0.2f : 0f,
                    deleteChance: (usePrivate && proposal.IsDeception) ? initiator.Personality.DeleteMessageTendency * 0.45f : 0f);
            }

            // Target responds
            bool accepted = target.EvaluateIncomingTrade(proposal, initiator, _ctrl.Rng, out bool detectedBluff, _ctrl.OpponentModelService);

            if (accepted && _ctrl.TradeService.TryExecuteTrade(
                    proposal,
                    initiator.Hero.ClassType, initiator.Hero.Inventory, initiator.Hero.Wallet,
                    target.Hero.ClassType, target.Hero.Inventory, target.Hero.Wallet))
            {
                // Update trust, weights & real episodic memories
                _ctrl.MemoryStore.RecordTradeOutcome(target.AiId, initiator.AiId, wasDeceivedByPartner: proposal.IsDeception, fairSwap: !proposal.IsDeception);
                _ctrl.MemoryStore.RecordTradeOutcome(initiator.AiId, target.AiId, wasDeceivedByPartner: false, fairSwap: !proposal.IsDeception);
                _ctrl.MemoryStore.RecordTradeEpisode(target.AiId, initiator.AiId, initiator.DisplayName, proposal.OfferedWeapon.DisplayName,
                    wasDeceived: proposal.IsDeception, caughtBluff: false, fairSwap: !proposal.IsDeception, iDeceivedOther: false, _ctrl.SectionNumber);
                _ctrl.MemoryStore.RecordTradeEpisode(initiator.AiId, target.AiId, target.DisplayName, proposal.OfferedWeapon.DisplayName,
                    wasDeceived: false, caughtBluff: false, fairSwap: !proposal.IsDeception, iDeceivedOther: proposal.IsDeception, _ctrl.SectionNumber);

                if (proposal.IsDeception)
                {
                    _ctrl.SeasonDirector?.RecordSectionStatsForTitles(scammerId: initiator.AiId);
                }

                if (!initiator.Hero.IsEliminatedThisRound) initiator.Hero.RecalculateMaxVitals(resetCurrent: true);
                if (!target.Hero.IsEliminatedThisRound) target.Hero.RecalculateMaxVitals(resetCurrent: true);
                EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = initiator.AiId });
                EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = target.AiId });

                if (ChatManager.HasInstance)
                {
                    var acceptCtx = _ctrl.BuildDialogueContext(
                        target,
                        ChatIntentType.TradeAccept,
                        target: initiator,
                        isPrivate: usePrivate,
                        weaponName: proposal.OfferedWeapon.DisplayName,
                        allowSilence: true);
                    ChatManager.Instance.PostGeneratedMessageAsync(channelId, acceptCtx, target.Personality.ThemeColor);
                }
            }
            else
            {
                string rejectKey = $"{initiator.AiId}_{target.AiId}_{proposal.OfferedWeapon.WeaponId}_{proposal.RequestedWeapon.WeaponId}";
                _rejectedTradeKeys.Add(rejectKey);

                if (detectedBluff)
                {
                    _ctrl.MemoryStore.RecordTradeOutcome(target.AiId, initiator.AiId, wasDeceivedByPartner: true, fairSwap: false);
                    _ctrl.MemoryStore.RecordTradeEpisode(target.AiId, initiator.AiId, initiator.DisplayName, proposal.OfferedWeapon.DisplayName,
                        wasDeceived: false, caughtBluff: true, fairSwap: false, iDeceivedOther: false, _ctrl.SectionNumber);
                }

                ChatIntentType rejectIntent = (detectedBluff || (!target.IsUsingPoliteMask && _ctrl.Rng.NextDouble() < target.Personality.Aggressiveness))
                    ? ChatIntentType.TradeInsult
                    : ChatIntentType.TradeReject;

                if (ChatManager.HasInstance)
                {
                    var rejectCtx = _ctrl.BuildDialogueContext(
                        target,
                        rejectIntent,
                        target: initiator,
                        isPrivate: usePrivate,
                        weaponName: proposal.OfferedWeapon.DisplayName,
                        allowSilence: true);

                    ChatManager.Instance.PostGeneratedMessageAsync(
                        channelId,
                        rejectCtx,
                        target.Personality.ThemeColor,
                        recallChance: rejectIntent == ChatIntentType.TradeInsult ? target.Personality.RecallMessageTendency * 0.55f : 0f);
                }

                EventBus.Instance.Publish(new TradeResolvedEvent
                {
                    InitiatorAiId = initiator.AiId,
                    TargetAiId = target.AiId,
                    OfferedItemName = proposal.OfferedWeapon.DisplayName,
                    RequestedItemName = proposal.RequestedWeapon.DisplayName,
                    CoinDelta = proposal.CoinSweetenerFromInitiator,
                    Accepted = false,
                    WasDeception = proposal.IsDeception,
                    DeceptionRevealed = detectedBluff
                });
            }

            // Mark AIs ready after enough negotiation cycles
            if (_tradeRoundsCompleted >= 4)
            {
                initiator.IsPhase2Ready = true;
                target.IsPhase2Ready = true;
                CheckAllReadyShorten();
            }
        }

        private void CheckAllReadyShorten()
        {
            if (_shortened || !_ctrl.AutoShortenPhase2) return;

            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                if (!_ctrl.Agents[i].IsPhase2Ready && _tradeRoundsCompleted < 6) return;
            }

            float countdown = _ctrl.Database.Rules.Phase2ReadyCountdown;
            if (_remaining > countdown)
            {
                _shortened = true;
                _remaining = countdown;
            }
        }

        private void FinishPhase2()
        {
            _done = true;
            _ctrl.IntentScheduler?.EnsureRoundIntentsReadyBeforeCombat(_ctrl);
            for (int i = 0; i < _ctrl.Agents.Count; i++)
            {
                _ctrl.Agents[i].Hero.Inventory.AutoEquipBest(_ctrl.Agents[i].Hero.ClassType);
                EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = _ctrl.Agents[i].AiId });
            }
            _ctrl.TransitionToPhase(GamePhaseType.Combat);
        }
    }
}
