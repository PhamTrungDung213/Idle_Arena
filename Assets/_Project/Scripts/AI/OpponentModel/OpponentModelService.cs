using System;
using System.Collections.Generic;
using System.Text;
using AIArena.Chat;
using AIArena.Combat;
using AIArena.Core;
using AIArena.Data;
using AIArena.Diplomacy;
using UnityEngine;

namespace AIArena.AI.OpponentModel
{
    /// <summary>
    /// Unified Part 3 Opponent Modeling runtime service:
    /// - ObservationRecorder: updates decaying Beta models strictly from PUBLIC events (zero private info leaks).
    /// - OpponentPredictor: per-turn cached softmax target distribution + betrayal/trade probabilities.
    /// - Self-Calibration: EMA Brier skill score vs uniform random baseline -> ModelTrust [0..1].
    /// - Bounded Reactions: Utility bias strictly clamped to ±MaxModelInfluence, plus Trade, Diplomacy & Intent hooks.
    /// - Forgetting & Adaptation: per-round decay + OnRuleChange(confidenceDecay) hook for Part 4 Seasons.
    /// </summary>
    public sealed class OpponentModelService : IDisposable
    {
        private readonly OpponentModelConfigSO _config;
        private readonly AIMemoryStore _memory;
        private readonly EventBus _bus;
        private readonly Func<IReadOnlyList<HeroUnit>> _unitsProvider;
        private readonly Func<DiplomacyService> _diplomacyProvider;
        private readonly Func<int> _sectionProvider;
        private readonly Func<int> _roundProvider;
        private readonly Action<int, string> _innerThoughtEmitter;

        // Per-round public combat memory (strictly observable facts!)
        private readonly int[] _lastAttackerOf = { -1, -1, -1, -1 };
        private readonly int[] _lastTargetOf = { -1, -1, -1, -1 };

        // Pre-action public board snapshot (prevents post-damage HP drop from distorting LowestHp / Leader / Brier eval!)
        private readonly float[] _snapHpRatio = { 1f, 1f, 1f, 1f };
        private readonly int[] _snapHp = { 100, 100, 100, 100 };
        private readonly int[] _snapRoundWins = { 0, 0, 0, 0 };
        private readonly bool[] _snapAlive = { false, false, false, false };
        private bool _hasPreActionSnapshot;

        // Per-turn prediction cache (4x4 = 16 slots, 0 heap allocs!)
        private readonly PredictedBehavior[] _cache = new PredictedBehavior[16];
        private readonly int[] _cacheStamp = new int[16];
        private int _turnStamp = 1;

        // Pending predictions made for evaluating Brier accuracy when opponent actually acts
        private readonly PredictedBehavior[] _pendingEval = new PredictedBehavior[16];
        private readonly bool[] _hasPendingEval = new bool[16];

        private bool _subscribed;

        public OpponentModelConfigSO Config => _config;
        public bool IsEnabled => _config != null && _config.EnableOpponentModeling;

        public OpponentModelService(
            OpponentModelConfigSO config,
            AIMemoryStore memory,
            EventBus bus = null,
            Func<IReadOnlyList<HeroUnit>> unitsProvider = null,
            Func<DiplomacyService> diplomacyProvider = null,
            Func<int> sectionProvider = null,
            Func<int> roundProvider = null,
            Action<int, string> innerThoughtEmitter = null)
        {
            _config = config;
            _memory = memory;
            _bus = bus ?? EventBus.Instance;
            _unitsProvider = unitsProvider;
            _diplomacyProvider = diplomacyProvider;
            _sectionProvider = sectionProvider;
            _roundProvider = roundProvider;
            _innerThoughtEmitter = innerThoughtEmitter;

            SubscribePublicEvents();
        }

        private void SubscribePublicEvents()
        {
            if (_subscribed || _bus == null) return;
            _subscribed = true;
            _bus.Subscribe<CombatActionExecutedEvent>(OnPublicCombatAction);
            _bus.Subscribe<TradeResolvedEvent>(OnPublicTradeResolved);
            _bus.Subscribe<WeaponSoldEvent>(OnPublicWeaponSold);
            _bus.Subscribe<DiplomacyPactChangedEvent>(OnPublicPactChanged);
            _bus.Subscribe<DiplomacyBetrayalEvent>(OnPublicBetrayal);
        }

        public void Dispose()
        {
            if (!_subscribed || _bus == null) return;
            _subscribed = false;
            _bus.Unsubscribe<CombatActionExecutedEvent>(OnPublicCombatAction);
            _bus.Unsubscribe<TradeResolvedEvent>(OnPublicTradeResolved);
            _bus.Unsubscribe<WeaponSoldEvent>(OnPublicWeaponSold);
            _bus.Unsubscribe<DiplomacyPactChangedEvent>(OnPublicPactChanged);
            _bus.Unsubscribe<DiplomacyBetrayalEvent>(OnPublicBetrayal);
        }

        public void OnRoundStarted()
        {
            for (int i = 0; i < 4; i++)
            {
                _lastAttackerOf[i] = -1;
                _lastTargetOf[i] = -1;
            }
            CapturePreActionSnapshot();
            InvalidateTurnCache();
            ClearPendingEvaluations();
        }

        public void OnTurnAdvanced()
        {
            CapturePreActionSnapshot();
            InvalidateTurnCache();
        }

        /// <summary>
        /// Captures public board HP/RoundWins/Alive state BEFORE an action deals damage
        /// so LowestHpHunter and LeaderBasher observations are never distorted by post-hit HP drops.
        /// </summary>
        public void CapturePreActionSnapshot()
        {
            var units = _unitsProvider?.Invoke();
            if (units == null || units.Count == 0)
            {
                _hasPreActionSnapshot = false;
                return;
            }

            for (int i = 0; i < 4; i++) _snapAlive[i] = false;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u == null || u.AiId < 0 || u.AiId > 3) continue;
                _snapHp[u.AiId] = u.CurrentHp;
                _snapHpRatio[u.AiId] = u.HpRatio;
                _snapRoundWins[u.AiId] = u.RoundWins;
                _snapAlive[u.AiId] = u.IsAlive;
            }
            _hasPreActionSnapshot = true;
        }

        public void InvalidateTurnCache()
        {
            _turnStamp++;
            if (_turnStamp <= 0)
            {
                _turnStamp = 1;
                for (int i = 0; i < 16; i++) _cacheStamp[i] = 0;
            }
        }

        private void ClearPendingEvaluations()
        {
            for (int i = 0; i < 16; i++) _hasPendingEval[i] = false;
        }

        public void OnRoundEnded()
        {
            if (!IsEnabled || _memory == null) return;
            float decay = _config.ModelDecayPerHiep;
            for (int obs = 0; obs < 4; obs++)
            {
                var prof = _memory.GetProfile(obs);
                if (prof?.Opponents == null) continue;
                for (int j = 0; j < prof.Opponents.Count; j++)
                {
                    var rec = prof.Opponents[j];
                    if (rec?.BehaviorModel == null) continue;
                    rec.BehaviorModel.DecayAll(decay);
                }
            }
            ClearPendingEvaluations();
        }

        /// <summary>
        /// SPEC 3.8 / 4.4 Hook: weakens confidence of all opponent estimates when Season rules change
        /// so AIs must re-verify & re-adapt to altered opponent behavior.
        /// </summary>
        public void OnRuleChange(float confidenceDecay)
        {
            if (_memory == null) return;
            for (int obs = 0; obs < 4; obs++)
            {
                var prof = _memory.GetProfile(obs);
                if (prof?.Opponents == null) continue;
                for (int j = 0; j < prof.Opponents.Count; j++)
                {
                    prof.Opponents[j]?.BehaviorModel?.ApplyRuleChange(confidenceDecay);
                }
            }
            InvalidateTurnCache();
            ClearPendingEvaluations();
        }

        // =====================================================================
        // 1. PUBLIC OBSERVATION RECORDER (ZERO PRIVATE INFORMATION LEAKS!)
        // =====================================================================

        private void OnPublicCombatAction(CombatActionExecutedEvent e)
        {
            if (!IsEnabled || _memory == null) return;
            int actorId = e.ActorAiId;
            if (actorId < 0 || actorId > 3) return;

            var units = _unitsProvider?.Invoke();
            if (units == null || units.Count == 0) return;

            HeroUnit actor = CombatResolver.FindById(units, actorId);
            if (actor == null) return;

            bool isDefensive = e.ActionType == CombatActionType.PaladinRaiseShield
                               || (e.ActionType == CombatActionType.MageHealTarget && e.TargetAiIds != null && e.TargetAiIds.Length > 0 && e.TargetAiIds[0] == actorId);
            bool isSkill = e.ActionType != CombatActionType.BasicAttack;
            bool isAttack = !isDefensive && e.ActionType != CombatActionType.MageHealTarget && e.TargetAiIds != null && e.TargetAiIds.Length > 0;

            int primaryTargetId = (isAttack && e.TargetAiIds.Length > 0) ? e.TargetAiIds[0] : -1;

            // Compute public board context (lowest HP, leader, alive count) from PRE-ACTION snapshot when available
            // so the damage just dealt by this action NEVER distorts who was LowestHP or HP Leader!
            int lowestHpId = -1;
            float lowestHpRatio = float.MaxValue;
            int leaderId = -1;
            float bestLeaderScore = float.MinValue;
            int aliveOthers = 0;

            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u == null || u.AiId == actorId || u.AiId < 0 || u.AiId > 3) continue;
                bool wasAliveCandidate = _hasPreActionSnapshot
                    ? _snapAlive[u.AiId]
                    : (u.IsAlive || u.AiId == primaryTargetId);
                if (!wasAliveCandidate) continue;
                aliveOthers++;

                float hpRatio = _hasPreActionSnapshot ? _snapHpRatio[u.AiId] : (u.AiId == primaryTargetId ? Mathf.Max(0.01f, u.HpRatio) : u.HpRatio);
                int hpVal = _hasPreActionSnapshot ? _snapHp[u.AiId] : u.CurrentHp;
                int rWins = _hasPreActionSnapshot ? _snapRoundWins[u.AiId] : u.RoundWins;

                if (hpRatio < lowestHpRatio)
                {
                    lowestHpRatio = hpRatio;
                    lowestHpId = u.AiId;
                }

                float lScore = rWins * 100f + hpVal;
                if (lScore > bestLeaderScore)
                {
                    bestLeaderScore = lScore;
                    leaderId = u.AiId;
                }
            }

            var dip = _diplomacyProvider?.Invoke();
            int allyId = -1;
            bool hasAlly = dip != null && dip.IsEnabled && dip.HasActiveAlliance(actorId, out allyId);
            int allyLastTarget = (hasAlly && allyId >= 0 && allyId < 4) ? _lastTargetOf[allyId] : -1;
            int whoHitActorLast = _lastAttackerOf[actorId];
            bool actorWasLowHp = (_hasPreActionSnapshot ? _snapHpRatio[actorId] : actor.HpRatio) < 0.45f;
            float maxSamples = _config.MaxEffectiveSamples;

            // Every OTHER observer watches this public action and updates their own model of actorId
            for (int obsId = 0; obsId < 4; obsId++)
            {
                if (obsId == actorId) continue;

                // Evaluate any prior prediction obsId made about actorId BEFORE updating slots!
                if (isAttack && primaryTargetId >= 0 && aliveOthers >= 2)
                {
                    EvaluatePredictionForPair(obsId, actorId, primaryTargetId, aliveOthers, units);
                }

                var model = GetModel(obsId, actorId);
                model.Observe(OpponentFeature.UseSkill, isSkill, maxSamples);
                model.Observe(OpponentFeature.Defend, isDefensive, maxSamples);
                if (actorWasLowHp)
                {
                    model.Observe(OpponentFeature.SkillWhenLowHp, isSkill, maxSamples);
                }

                if (isAttack && primaryTargetId >= 0 && aliveOthers >= 2)
                {
                    bool hitLowest = primaryTargetId == lowestHpId;
                    bool hitLeader = primaryTargetId == leaderId;
                    bool hitMe = primaryTargetId == obsId;

                    model.Observe(OpponentFeature.HitLowestHp, hitLowest, maxSamples);
                    model.Observe(OpponentFeature.HitLeader, hitLeader, maxSamples);
                    model.Observe(OpponentFeature.HitMe, hitMe, maxSamples);

                    if (whoHitActorLast >= 0 && whoHitActorLast != actorId)
                    {
                        model.Observe(OpponentFeature.Revenge, primaryTargetId == whoHitActorLast, maxSamples);
                    }

                    if (allyLastTarget >= 0 && allyLastTarget != actorId)
                    {
                        model.Observe(OpponentFeature.FocusFire, primaryTargetId == allyLastTarget, maxSamples);
                    }

                    CheckInsightHeadlineAndMilestone(obsId, actorId, actor.DisplayName, model);
                }
            }

            // Record public attack history for subsequent Revenge / FocusFire observations
            if (isAttack && primaryTargetId >= 0 && primaryTargetId < 4)
            {
                _lastTargetOf[actorId] = primaryTargetId;
                _lastAttackerOf[primaryTargetId] = actorId;
            }

            // Refresh snapshot AFTER this action finishes so multi-cast follow-ups see updated HP cleanly
            CapturePreActionSnapshot();
            InvalidateTurnCache();
        }

        private void OnPublicTradeResolved(TradeResolvedEvent e)
        {
            if (!IsEnabled || _memory == null) return;
            if (e.InitiatorAiId < 0 || e.InitiatorAiId > 3 || e.TargetAiId < 0 || e.TargetAiId > 3) return;
            float maxSamples = _config.MaxEffectiveSamples;

            // Public trade offer & accept/reject observation
            for (int obsId = 0; obsId < 4; obsId++)
            {
                if (obsId != e.InitiatorAiId)
                {
                    var mInit = GetModel(obsId, e.InitiatorAiId);
                    mInit.Observe(OpponentFeature.OfferTrade, true, maxSamples);

                    // STRICT PRIVACY RULE (SPEC 3.3): ONLY observe deception when DeceptionRevealed == true!
                    // Un-revealed rejected scams MUST NEVER leak into Deceive!
                    if (e.Accepted || e.DeceptionRevealed)
                    {
                        mInit.Observe(OpponentFeature.Deceive, e.DeceptionRevealed, maxSamples);
                    }
                }

                if (obsId != e.TargetAiId)
                {
                    var mTgt = GetModel(obsId, e.TargetAiId);
                    mTgt.Observe(OpponentFeature.AcceptTrade, e.Accepted, maxSamples);
                }
            }
        }

        private void OnPublicWeaponSold(WeaponSoldEvent e)
        {
            if (!IsEnabled || _memory == null || e.AiId < 0 || e.AiId > 3) return;
            float maxSamples = _config.MaxEffectiveSamples;
            for (int obsId = 0; obsId < 4; obsId++)
            {
                if (obsId == e.AiId) continue;
                GetModel(obsId, e.AiId).Observe(OpponentFeature.SellItem, true, maxSamples);
            }
        }

        private void OnPublicPactChanged(DiplomacyPactChangedEvent e)
        {
            if (!IsEnabled || _memory == null) return;
            if (e.IsSecret) return; // Private/secret pacts are NOT publicly observable to third parties!

            float maxSamples = _config.MaxEffectiveSamples;
            for (int obsId = 0; obsId < 4; obsId++)
            {
                if (e.Status == PactStatus.Active)
                {
                    if (obsId != e.AiA && e.AiA >= 0 && e.AiA < 4)
                        GetModel(obsId, e.AiA).Observe(OpponentFeature.ProposePact, true, maxSamples);
                    if (obsId != e.AiB && e.AiB >= 0 && e.AiB < 4)
                        GetModel(obsId, e.AiB).Observe(OpponentFeature.AcceptPact, true, maxSamples);
                }
                else if (e.Status == PactStatus.ExpiredHonored || e.Status == PactStatus.DissolvedNoPenalty)
                {
                    if (obsId != e.AiA && e.AiA >= 0 && e.AiA < 4)
                    {
                        var mA = GetModel(obsId, e.AiA);
                        mA.Observe(OpponentFeature.HonorPact, true, maxSamples);
                        mA.Observe(OpponentFeature.Betray, false, maxSamples);
                    }
                    if (obsId != e.AiB && e.AiB >= 0 && e.AiB < 4)
                    {
                        var mB = GetModel(obsId, e.AiB);
                        mB.Observe(OpponentFeature.HonorPact, true, maxSamples);
                        mB.Observe(OpponentFeature.Betray, false, maxSamples);
                    }
                }
            }
        }

        private void OnPublicBetrayal(DiplomacyBetrayalEvent e)
        {
            if (!IsEnabled || _memory == null) return;
            if (e.BetrayerAiId < 0 || e.BetrayerAiId > 3) return;

            var units = _unitsProvider?.Invoke();
            int aliveCount = 0;
            bool anyThirdLowHp = false;
            if (units != null)
            {
                for (int i = 0; i < units.Count; i++)
                {
                    var u = units[i];
                    if (u != null && u.IsAlive)
                    {
                        aliveCount++;
                        if (u.AiId != e.BetrayerAiId && u.AiId != e.VictimAiId && u.HpRatio < 0.42f)
                            anyThirdLowHp = true;
                    }
                }
            }

            float maxSamples = _config.MaxEffectiveSamples;
            for (int obsId = 0; obsId < 4; obsId++)
            {
                if (obsId == e.BetrayerAiId) continue;
                // If pact was secret, only the victim directly witnessed the betrayal unless publicly announced
                if (e.IsSecret && obsId != e.VictimAiId) continue;

                var m = GetModel(obsId, e.BetrayerAiId);
                m.Observe(OpponentFeature.Betray, true, maxSamples, weight: 1.5f);
                m.Observe(OpponentFeature.HonorPact, false, maxSamples);
                if (aliveCount == 3)
                    m.Observe(OpponentFeature.BetrayWhen3Alive, true, maxSamples);
                if (anyThirdLowHp)
                    m.Observe(OpponentFeature.BetrayWhenEnemyLow, true, maxSamples);

                CheckInsightHeadlineAndMilestone(obsId, e.BetrayerAiId, e.BetrayerName, m);
            }
        }

        /// <summary>
        /// Explicit helper for tests or ProposalResolver to observe a declined public pact proposal.
        /// </summary>
        public void ObservePublicProposalOutcome(int proposerId, int targetId, bool accepted, bool isSecret)
        {
            if (!IsEnabled || _memory == null || isSecret) return;
            float maxSamples = _config.MaxEffectiveSamples;
            for (int obsId = 0; obsId < 4; obsId++)
            {
                if (obsId != proposerId && proposerId >= 0 && proposerId < 4)
                    GetModel(obsId, proposerId).Observe(OpponentFeature.ProposePact, true, maxSamples);
                if (obsId != targetId && targetId >= 0 && targetId < 4)
                    GetModel(obsId, targetId).Observe(OpponentFeature.AcceptPact, accepted, maxSamples);
            }
        }

        // =====================================================================
        // 2. PREDICTOR (TURN-CACHED SOFTMAX + SELF-CALIBRATION BRIER SCORE)
        // =====================================================================

        public PredictedBehavior Predict(int observerAiId, int opponentAiId, IReadOnlyList<HeroUnit> allUnits, DiplomacyService diplomacy = null)
        {
            if (observerAiId < 0 || observerAiId > 3 || opponentAiId < 0 || opponentAiId > 3 || observerAiId == opponentAiId)
                return default;

            int slot = observerAiId * 4 + opponentAiId;
            if (_cacheStamp[slot] == _turnStamp && _cache[slot].IsValid)
            {
                return _cache[slot];
            }

            // Compute uniform neutral distribution over alive candidates (excluding opponent)
            float u0 = 0f, u1 = 0f, u2 = 0f, u3 = 0f;
            int aliveOthers = 0;
            int lowestHpId = -1;
            float lowestHpRatio = float.MaxValue;
            int leaderId = -1;
            float bestLeaderScore = float.MinValue;
            bool anyThirdLowHp = false;

            if (allUnits != null)
            {
                for (int i = 0; i < allUnits.Count; i++)
                {
                    var u = allUnits[i];
                    if (u == null || !u.IsAlive || u.AiId == opponentAiId) continue;
                    aliveOthers++;
                    if (u.HpRatio < lowestHpRatio) { lowestHpRatio = u.HpRatio; lowestHpId = u.AiId; }
                    float lScore = u.RoundWins * 100f + u.CurrentHp;
                    if (lScore > bestLeaderScore) { bestLeaderScore = lScore; leaderId = u.AiId; }
                    if (u.AiId != observerAiId && u.HpRatio < 0.42f) anyThirdLowHp = true;
                }
            }

            if (aliveOthers > 0)
            {
                float uni = 1f / aliveOthers;
                for (int i = 0; i < allUnits.Count; i++)
                {
                    var u = allUnits[i];
                    if (u == null || !u.IsAlive || u.AiId == opponentAiId) continue;
                    switch (u.AiId)
                    {
                        case 0: u0 = uni; break;
                        case 1: u1 = uni; break;
                        case 2: u2 = uni; break;
                        case 3: u3 = uni; break;
                    }
                }
            }

            if (!IsEnabled || _memory == null || aliveOthers == 0)
            {
                var neutral = PredictedBehavior.Neutral(observerAiId, opponentAiId, u0, u1, u2, u3);
                _cache[slot] = neutral;
                _cacheStamp[slot] = _turnStamp;
                return neutral;
            }

            var model = GetModel(observerAiId, opponentAiId);
            float k = _config.ConfidenceK;
            float conf = model.GetOverallCombatConfidence(k);
            float modelTrust = model.ComputeModelTrust(_config.MinPredictionsForTrust, _config.TrustSaturationSkill);

            // Compute contextual betrayal & trade honesty probabilities even if combat confidence is low
            int totalAlive = aliveOthers + 1;
            float pBetray;
            if (totalAlive == 3)
                pBetray = model.GetContextualMean(OpponentFeature.BetrayWhen3Alive, OpponentFeature.Betray, _config.MinSamplesForContext, 0.25f);
            else if (anyThirdLowHp)
                pBetray = model.GetContextualMean(OpponentFeature.BetrayWhenEnemyLow, OpponentFeature.Betray, _config.MinSamplesForContext, 0.25f);
            else
                pBetray = model.GetMean(OpponentFeature.Betray, 0.25f);

            float pDeceive = model.GetMean(OpponentFeature.Deceive, 0.15f);
            float pHonestTrade = 1f - pDeceive;

            if (conf < _config.MinConfidenceToAct)
            {
                float pMe = observerAiId switch { 0 => u0, 1 => u1, 2 => u2, 3 => u3, _ => 0f };
                var lowConf = new PredictedBehavior(true, observerAiId, opponentAiId, u0, u1, u2, u3, pMe, pBetray, pHonestTrade, conf, modelTrust);
                _cache[slot] = lowConf;
                _cacheStamp[slot] = _turnStamp;
                return lowConf;
            }

            float pLow = model.GetMean(OpponentFeature.HitLowestHp, 0.33f);
            float pLead = model.GetMean(OpponentFeature.HitLeader, 0.33f);
            float pRev = model.GetMean(OpponentFeature.Revenge, 0.33f);
            float pHitMe = model.GetMean(OpponentFeature.HitMe, 0.33f);
            float pFocus = model.GetMean(OpponentFeature.FocusFire, 0.33f);

            int whoHitOppLast = _lastAttackerOf[opponentAiId];
            int allyLastTarget = -1;
            if (diplomacy != null && diplomacy.IsEnabled && diplomacy.HasActiveAlliance(opponentAiId, out int oppAlly) && oppAlly >= 0 && oppAlly < 4)
            {
                allyLastTarget = _lastTargetOf[oppAlly];
            }

            // Compute unnormalized softmax logits over up to 4 candidates (0 heap allocs!)
            float s0 = -999f, s1 = -999f, s2 = -999f, s3 = -999f;
            float maxLogit = -999f;
            float invTemp = 1f / Mathf.Max(0.15f, _config.SoftmaxTemperature);

            for (int i = 0; i < allUnits.Count; i++)
            {
                var t = allUnits[i];
                if (t == null || !t.IsAlive || t.AiId == opponentAiId) continue;

                float weakness = (t.AiId == lowestHpId ? 1.0f : 0f) + (1f - t.HpRatio) * 0.45f;
                float isLead = t.AiId == leaderId ? 1.0f : 0f;
                float isRev = t.AiId == whoHitOppLast ? 1.0f : 0f;
                float isMe = t.AiId == observerAiId ? 1.0f : 0f;
                float isFocus = t.AiId == allyLastTarget ? 1.0f : 0f;

                float logit = (_config.WeightHitLowestHp * (pLow - 0.33f) * weakness
                               + _config.WeightHitLeader * (pLead - 0.33f) * isLead
                               + _config.WeightRevenge * (pRev - 0.33f) * isRev
                               + _config.WeightHitMe * (pHitMe - 0.33f) * isMe
                               + _config.WeightFocusFire * (pFocus - 0.33f) * isFocus) * invTemp;

                if (logit > maxLogit) maxLogit = logit;
                switch (t.AiId)
                {
                    case 0: s0 = logit; break;
                    case 1: s1 = logit; break;
                    case 2: s2 = logit; break;
                    case 3: s3 = logit; break;
                }
            }

            float e0 = s0 > -500f ? Mathf.Exp(s0 - maxLogit) : 0f;
            float e1 = s1 > -500f ? Mathf.Exp(s1 - maxLogit) : 0f;
            float e2 = s2 > -500f ? Mathf.Exp(s2 - maxLogit) : 0f;
            float e3 = s3 > -500f ? Mathf.Exp(s3 - maxLogit) : 0f;
            float sum = e0 + e1 + e2 + e3;
            if (sum <= 0.00001f)
            {
                e0 = u0; e1 = u1; e2 = u2; e3 = u3; sum = 1f;
            }
            float p0 = e0 / sum, p1 = e1 / sum, p2 = e2 / sum, p3 = e3 / sum;
            float pAttackMe = observerAiId switch { 0 => p0, 1 => p1, 2 => p2, 3 => p3, _ => 0f };

            var pred = new PredictedBehavior(true, observerAiId, opponentAiId, p0, p1, p2, p3, pAttackMe, pBetray, pHonestTrade, conf, modelTrust);
            _cache[slot] = pred;
            _cacheStamp[slot] = _turnStamp;

            // Record pending prediction for self-calibration when opponent acts next
            _pendingEval[slot] = pred;
            _hasPendingEval[slot] = true;

            return pred;
        }

        private void EvaluatePredictionForPair(int observerId, int opponentId, int actualTargetId, int aliveOthers, IReadOnlyList<HeroUnit> allUnits)
        {
            int slot = observerId * 4 + opponentId;
            PredictedBehavior pred = _hasPendingEval[slot]
                ? _pendingEval[slot]
                : PredictFromSnapshotOrLive(observerId, opponentId, allUnits, _diplomacyProvider?.Invoke());
            _hasPendingEval[slot] = false;

            if (!pred.IsValid || pred.Confidence < _config.MinConfidenceToAct) return;

            // Multi-class Brier score over pre-action alive candidates: sum (p_t - y_t)^2
            float brier = 0f;
            for (int i = 0; i < allUnits.Count; i++)
            {
                var u = allUnits[i];
                if (u == null || u.AiId == opponentId || u.AiId < 0 || u.AiId > 3) continue;
                bool wasAlive = _hasPreActionSnapshot ? _snapAlive[u.AiId] : (u.IsAlive || u.AiId == actualTargetId);
                if (!wasAlive) continue;
                float pt = pred.GetTargetProb(u.AiId);
                float yt = u.AiId == actualTargetId ? 1f : 0f;
                float diff = pt - yt;
                brier += diff * diff;
            }

            // Uniform random baseline Brier score for m candidates is (1 - 1/m)
            float uniformBrier = Mathf.Max(0.25f, 1f - (1f / Mathf.Max(2, aliveOthers)));
            float skill = 1f - (brier / uniformBrier); // 0 = uniform random, 1 = perfect, <0 = worse than random
            bool hitTop = pred.GetMostLikelyTargetAiId() == actualTargetId;

            var model = GetModel(observerId, opponentId);
            model.RecordPredictionEvaluation(skill, hitTop, _config.AccuracyEmaAlpha);
        }

        private PredictedBehavior PredictFromSnapshotOrLive(int observerId, int opponentId, IReadOnlyList<HeroUnit> allUnits, DiplomacyService diplomacy)
        {
            if (!_hasPreActionSnapshot) return Predict(observerId, opponentId, allUnits, diplomacy);

            // Compute softmax using the exact PRE-ACTION snapshot so evaluation isn't contaminated by post-damage HP!
            int lowestHpId = -1;
            float lowestHpRatio = float.MaxValue;
            int leaderId = -1;
            float bestLeaderScore = float.MinValue;
            int aliveOthers = 0;

            for (int i = 0; i < 4; i++)
            {
                if (i == opponentId || !_snapAlive[i]) continue;
                aliveOthers++;
                if (_snapHpRatio[i] < lowestHpRatio) { lowestHpRatio = _snapHpRatio[i]; lowestHpId = i; }
                float lScore = _snapRoundWins[i] * 100f + _snapHp[i];
                if (lScore > bestLeaderScore) { bestLeaderScore = lScore; leaderId = i; }
            }
            if (aliveOthers < 2) return default;

            var model = GetModel(observerId, opponentId);
            float conf = model.GetOverallCombatConfidence(_config.ConfidenceK);
            float modelTrust = model.ComputeModelTrust(_config.MinPredictionsForTrust, _config.TrustSaturationSkill);
            if (conf < _config.MinConfidenceToAct) return default;

            float pLow = model.GetMean(OpponentFeature.HitLowestHp, 0.33f);
            float pLead = model.GetMean(OpponentFeature.HitLeader, 0.33f);
            float pRev = model.GetMean(OpponentFeature.Revenge, 0.33f);
            float pHitMe = model.GetMean(OpponentFeature.HitMe, 0.33f);
            float pFocus = model.GetMean(OpponentFeature.FocusFire, 0.33f);
            int whoHitOppLast = _lastAttackerOf[opponentId];
            int allyLastTarget = -1;
            if (diplomacy != null && diplomacy.IsEnabled && diplomacy.HasActiveAlliance(opponentId, out int oppAlly) && oppAlly >= 0 && oppAlly < 4)
                allyLastTarget = _lastTargetOf[oppAlly];

            float s0 = -999f, s1 = -999f, s2 = -999f, s3 = -999f, maxLogit = -999f;
            float invTemp = 1f / Mathf.Max(0.15f, _config.SoftmaxTemperature);
            for (int i = 0; i < 4; i++)
            {
                if (i == opponentId || !_snapAlive[i]) continue;
                float weakness = (i == lowestHpId ? 1.0f : 0f) + (1f - _snapHpRatio[i]) * 0.45f;
                float logit = (_config.WeightHitLowestHp * (pLow - 0.33f) * weakness
                               + _config.WeightHitLeader * (pLead - 0.33f) * (i == leaderId ? 1f : 0f)
                               + _config.WeightRevenge * (pRev - 0.33f) * (i == whoHitOppLast ? 1f : 0f)
                               + _config.WeightHitMe * (pHitMe - 0.33f) * (i == observerId ? 1f : 0f)
                               + _config.WeightFocusFire * (pFocus - 0.33f) * (i == allyLastTarget ? 1f : 0f)) * invTemp;
                if (logit > maxLogit) maxLogit = logit;
                if (i == 0) s0 = logit; else if (i == 1) s1 = logit; else if (i == 2) s2 = logit; else s3 = logit;
            }
            float e0 = s0 > -500f ? Mathf.Exp(s0 - maxLogit) : 0f;
            float e1 = s1 > -500f ? Mathf.Exp(s1 - maxLogit) : 0f;
            float e2 = s2 > -500f ? Mathf.Exp(s2 - maxLogit) : 0f;
            float e3 = s3 > -500f ? Mathf.Exp(s3 - maxLogit) : 0f;
            float sum = Mathf.Max(0.0001f, e0 + e1 + e2 + e3);
            float p0 = e0 / sum, p1 = e1 / sum, p2 = e2 / sum, p3 = e3 / sum;
            float pMe = observerId switch { 0 => p0, 1 => p1, 2 => p2, 3 => p3, _ => 0f };
            return new PredictedBehavior(true, observerId, opponentId, p0, p1, p2, p3, pMe, 0.25f, 0.75f, conf, modelTrust);
        }

        // =====================================================================
        // 3. CONSUMERS: UTILITY BIAS, TRADE, DIPLOMACY, INTENT & LLM PROMPT
        // =====================================================================

        /// <summary>
        /// Applies strictly clamped Opponent Modeling bias (±MaxModelInfluence * ReferenceUtilityScale)
        /// scaled by confidence * ModelTrust. Zero heap allocations; never produces illegal actions.
        /// </summary>
        public void ApplyModelBiasToScores(
            AIAgent actorAgent,
            IReadOnlyList<CombatActionCommand> candidates,
            float[] scores,
            IReadOnlyList<HeroUnit> allUnits,
            DiplomacyService diplomacy = null)
        {
            if (!IsEnabled || actorAgent == null || candidates == null || scores == null || allUnits == null) return;

            var actor = actorAgent.Hero;
            int myId = actor.AiId;
            float maxBias = _config.MaxRawUtilityBias;

            // Gather predictions for every alive opponent (stack-only scalars, 0 GC alloc!)
            float incomingThreatSum = 0f;
            int primaryThreatId = -1;
            float highestIncomingProb = 0f;

            float pile0 = 0f, pile1 = 0f, pile2 = 0f, pile3 = 0f;
            float grudge0 = 0f, grudge1 = 0f, grudge2 = 0f, grudge3 = 0f;
            bool anyLowestHpHunterTargetingMe = false;

            // Check if I am currently at or near the lowest HP% (vulnerable to LowestHpHunter)
            float minOtherHpRatio = 2f;
            for (int i = 0; i < allUnits.Count; i++)
            {
                var u = allUnits[i];
                if (u != null && u.IsAlive && u.AiId != myId && u.HpRatio < minOtherHpRatio)
                    minOtherHpRatio = u.HpRatio;
            }
            bool amNearLowestHp = actor.HpRatio <= minOtherHpRatio + 0.14f;

            for (int i = 0; i < allUnits.Count; i++)
            {
                var opp = allUnits[i];
                if (opp == null || !opp.IsAlive || opp.AiId == myId) continue;

                var pred = Predict(myId, opp.AiId, allUnits, diplomacy);
                float weight = pred.Confidence * pred.ModelTrust;
                if (weight <= 0.01f) continue;

                var oppModel = GetModel(myId, opp.AiId);
                float pRev = oppModel.GetMean(OpponentFeature.Revenge, 0.33f);
                float revConf = oppModel.GetConfidence(OpponentFeature.Revenge, _config.ConfidenceK) * pred.ModelTrust;
                bool isKnownGrudger = pRev > 0.56f && revConf > 0.15f;

                if (isKnownGrudger)
                {
                    float gVal = Mathf.Clamp01((pRev - 0.35f) * 1.8f) * revConf;
                    switch (opp.AiId)
                    {
                        case 0: grudge0 = gVal; break;
                        case 1: grudge1 = gVal; break;
                        case 2: grudge2 = gVal; break;
                        case 3: grudge3 = gVal; break;
                    }
                }

                if (oppModel.GetMean(OpponentFeature.HitLowestHp, 0.33f) > 0.58f && pred.PAttackMe > 0.42f)
                {
                    anyLowestHpHunterTargetingMe = true;
                }

                float weightedHitMe = pred.PAttackMe * weight;
                incomingThreatSum += weightedHitMe;
                // Prefer preempting non-grudgers (or grudgers already low HP) rather than provoking a healthy grudger!
                float threatPriority = isKnownGrudger && opp.HpRatio > 0.45f ? weightedHitMe * 0.35f : weightedHitMe;
                if (threatPriority > highestIncomingProb)
                {
                    highestIncomingProb = threatPriority;
                    primaryThreatId = opp.AiId;
                }

                // Track targets other AIs are focusing (useful for lethal kill-confirm / Alliance FocusFire)
                for (int t = 0; t < allUnits.Count; t++)
                {
                    var cand = allUnits[t];
                    if (cand == null || !cand.IsAlive || cand.AiId == myId || cand.AiId == opp.AiId) continue;
                    float pt = pred.GetTargetProb(cand.AiId) * weight;
                    if (pt > 0.35f)
                    {
                        switch (cand.AiId)
                        {
                            case 0: pile0 += pt; break;
                            case 1: pile1 += pt; break;
                            case 2: pile2 += pt; break;
                            case 3: pile3 += pt; break;
                        }
                    }
                }
            }

            bool isAggressive = actorAgent.Personality != null && actorAgent.Personality.Aggressiveness >= 0.65f;
            int myAllyId = -1;
            bool hasAlly = diplomacy != null && diplomacy.IsEnabled && diplomacy.HasActiveAlliance(myId, out myAllyId);
            int n = Mathf.Min(candidates.Count, scores.Length);

            for (int i = 0; i < n; i++)
            {
                var cmd = candidates[i];
                bool isSelfHeal = cmd.ActionType == CombatActionType.MageHealTarget
                                  && cmd.TargetAiIds != null && cmd.TargetAiIds.Count > 0 && cmd.TargetAiIds[0] == myId;
                bool isShield = cmd.ActionType == CombatActionType.PaladinRaiseShield;
                bool isDefensive = isShield || isSelfHeal;

                float bias = 0f;

                if (isDefensive)
                {
                    if (isSelfHeal)
                    {
                        if (actor.HpRatio < 0.72f && incomingThreatSum > 0.24f)
                        {
                            float urgency = (0.76f - actor.HpRatio) * 1.45f + (anyLowestHpHunterTargetingMe && amNearLowestHp ? 0.65f : 0f);
                            bias += urgency * _config.DefendWhenTargetedWeight * maxBias;
                        }
                    }
                    else if (isShield)
                    {
                        if (incomingThreatSum > 0.24f)
                        {
                            float shieldValue = (incomingThreatSum - 0.16f) * (isAggressive ? 0.80f : 1.15f);
                            bias += shieldValue * _config.DefendWhenTargetedWeight * maxBias;
                        }
                    }
                }
                else if (cmd.TargetAiIds != null && cmd.TargetAiIds.Count > 0)
                {
                    int primaryTid = cmd.TargetAiIds[0];
                    HeroUnit targetUnit = CombatResolver.FindById(allUnits, primaryTid);
                    float estDmg = CpuUtilityEvaluator.EstimateActionDamage(actor, cmd, allUnits, out _, out _, out _);
                    bool isLikelyKill = targetUnit != null && estDmg >= targetUnit.CurrentHp * 0.90f;

                    // 1. Preemptive strike / ATK-debuff against predicted incoming attacker (non-grudger or killable)
                    if (primaryTid == primaryThreatId && highestIncomingProb > 0.24f && targetUnit != null)
                    {
                        bool isDebuffSkill = cmd.ActionType == CombatActionType.PaladinShieldBash || cmd.ActionType == CombatActionType.MageCastWater;
                        float preemptScale = isDebuffSkill ? 1.25f : (isLikelyKill ? 1.20f : (isAggressive ? 0.95f : 0.75f));
                        bias += highestIncomingProb * _config.PreemptAttackerWeight * preemptScale * maxBias;
                    }

                    // 2. Smart focus-fire: ONLY boost pile-on for true lethal kill-confirm OR Alliance FocusFire!
                    //    Avoid wasting chip damage onto a target a rival is already killing for us!
                    float pileVal = primaryTid switch { 0 => pile0, 1 => pile1, 2 => pile2, 3 => pile3, _ => 0f };
                    if (pileVal > 0.15f && targetUnit != null)
                    {
                        if (isLikelyKill || (hasAlly && myAllyId != primaryTid))
                        {
                            bias += pileVal * _config.PileOnWeakTargetWeight * maxBias;
                        }
                        else if (targetUnit.HpRatio > 0.30f && primaryTid != primaryThreatId)
                        {
                            bias -= pileVal * 0.32f * maxBias;
                        }
                    }

                    // 3. Strong Grudger discipline: NEVER provoke a healthy learned Grudger unless killing them!
                    if (cmd.TargetAiIds.Count == 1)
                    {
                        float grudgeVal = primaryTid switch { 0 => grudge0, 1 => grudge1, 2 => grudge2, 3 => grudge3, _ => 0f };
                        if (grudgeVal > 0.05f && targetUnit != null && !isLikelyKill && targetUnit.HpRatio > 0.32f)
                        {
                            bias -= grudgeVal * _config.AvoidGrudgerWeight * 1.55f * maxBias;
                        }
                    }
                    else
                    {
                        for (int t = 0; t < cmd.TargetAiIds.Count; t++)
                        {
                            int tid = cmd.TargetAiIds[t];
                            float gVal = tid switch { 0 => grudge0, 1 => grudge1, 2 => grudge2, 3 => grudge3, _ => 0f };
                            if (gVal > 0.05f)
                            {
                                var tu = CombatResolver.FindById(allUnits, tid);
                                if (tu != null && tu.HpRatio > 0.35f) bias -= gVal * _config.AvoidGrudgerWeight * 0.95f * maxBias;
                            }
                        }
                    }
                }

                // STRICT CAP: never exceed ±MaxModelInfluence * ReferenceUtilityScale!
                scores[i] += Mathf.Clamp(bias, -maxBias, maxBias);
            }
        }

        public float GetTradeAcceptPenalty(int observerId, int proposerId)
        {
            if (!IsEnabled || _memory == null || observerId == proposerId) return 0f;
            var m = GetModel(observerId, proposerId);
            float conf = m.GetConfidence(OpponentFeature.Deceive, _config.ConfidenceK);
            if (conf < _config.MinConfidenceToAct * 0.75f) return 0f;
            float pDec = m.GetMean(OpponentFeature.Deceive, 0.15f);
            return Mathf.Max(0f, pDec - 0.15f) * conf * _config.TradeDeceiveAcceptPenalty;
        }

        public float GetTradeDetectBluffBonus(int observerId, int proposerId)
        {
            if (!IsEnabled || _memory == null || observerId == proposerId) return 0f;
            var m = GetModel(observerId, proposerId);
            float conf = m.GetConfidence(OpponentFeature.Deceive, _config.ConfidenceK);
            if (conf < _config.MinConfidenceToAct * 0.75f) return 0f;
            float pDec = m.GetMean(OpponentFeature.Deceive, 0.15f);
            return Mathf.Clamp01(pDec * conf) * _config.TradeDeceiveDetectBonus;
        }

        public float GetDiplomacyAcceptPenalty(int targetId, int proposerId)
        {
            if (!IsEnabled || _memory == null || targetId == proposerId) return 0f;
            var m = GetModel(targetId, proposerId);
            float conf = m.GetConfidence(OpponentFeature.Betray, _config.ConfidenceK);
            if (conf < _config.MinConfidenceToAct * 0.75f) return 0f;
            float pBetray = m.GetMean(OpponentFeature.Betray, 0.20f);
            return Mathf.Max(0f, pBetray - 0.20f) * conf * _config.DiplomacyBetrayAcceptWeight;
        }

        public float GetPreemptiveBetrayBonus(int actorId, int partnerId)
        {
            if (!IsEnabled || _memory == null || actorId == partnerId) return 0f;
            var m = GetModel(actorId, partnerId);
            float conf = m.GetConfidence(OpponentFeature.Betray, _config.ConfidenceK);
            if (conf < _config.MinConfidenceToAct) return 0f;
            float pBetray = m.GetMean(OpponentFeature.Betray, 0.20f);
            return Mathf.Max(0f, pBetray - 0.35f) * conf * _config.DiplomacyPreemptBetrayWeight;
        }

        /// <summary>
        /// Compact [NHẬN ĐỊNH] prompt block for LLM IntentPromptBuilder (<= ~25 tokens per opponent, 0 extra LLM calls).
        /// </summary>
        public string BuildCompactLlmInsightsBlock(int observerId, IReadOnlyList<AIAgent> allAgents)
        {
            if (!IsEnabled || _memory == null || allAgents == null) return string.Empty;
            var sb = new StringBuilder(180);
            int lines = 0;

            for (int i = 0; i < allAgents.Count; i++)
            {
                var other = allAgents[i];
                if (other == null || other.AiId == observerId || other.Hero.IsEliminatedThisRound) continue;
                string tag = GetTopConciseHabitTag(observerId, other.AiId, out float conf);
                if (!string.IsNullOrEmpty(tag) && conf >= _config.MinConfidenceToAct)
                {
                    if (lines == 0) sb.AppendLine("[NHẬN ĐỊNH]");
                    sb.Append("- ").Append(other.DisplayName).Append(": ").Append(tag)
                      .Append(" (tin ").Append(Mathf.RoundToInt(conf * 100f)).AppendLine("%)");
                    lines++;
                }
            }

            return lines > 0 ? sb.ToString() : string.Empty;
        }

        /// <summary>
        /// Rich formatted Vietnamese section for AIInspectorView Tab 2 ("Nhận định về đối thủ" + PredictionAccuracy).
        /// </summary>
        public string FormatInspectorSection(int observerId, IReadOnlyList<AIAgent> allAgents)
        {
            if (_memory == null || allAgents == null) return string.Empty;
            if (!IsEnabled) return "<i><color=#B9A98C>Hệ thống học đối thủ đang tắt.</color></i>\n";

            var sb = new StringBuilder(360);
            float accSum = 0f;
            float trustSum = 0f;
            int evalPairs = 0;

            for (int i = 0; i < allAgents.Count; i++)
            {
                var other = allAgents[i];
                if (other == null || other.AiId == observerId) continue;

                var m = GetModel(observerId, other.AiId);
                sb.Append("• <b>").Append(other.DisplayName).Append(":</b> ");

                int emitted = 0;
                AppendInsightIfConfident(sb, m, OpponentFeature.HitLowestHp, "hay săn người yếu máu", ref emitted);
                AppendInsightIfConfident(sb, m, OpponentFeature.HitLeader, "hay nhắm kẻ dẫn đầu", ref emitted);
                AppendInsightIfConfident(sb, m, OpponentFeature.Revenge, "rất thù dai (hay trả đũa)", ref emitted);
                AppendInsightIfConfident(sb, m, OpponentFeature.Betray, "hay phản bội hiệp ước", ref emitted);
                AppendInsightIfConfident(sb, m, OpponentFeature.Deceive, "hay lừa trong trao đổi", ref emitted);
                AppendInsightIfConfident(sb, m, OpponentFeature.Defend, "thiên về phòng thủ/hồi máu", ref emitted);

                if (emitted == 0)
                {
                    int nSamples = Mathf.RoundToInt(m.GetSamples(OpponentFeature.HitLowestHp));
                    sb.Append("<color=#B9A98C>Đang thăm dò (").Append(nSamples).Append(" mẫu)</color>");
                }
                sb.AppendLine();

                if (m.PredictionsEvaluated > 0)
                {
                    accSum += m.AccuracyPercentEma;
                    trustSum += m.ComputeModelTrust(_config.MinPredictionsForTrust, _config.TrustSaturationSkill);
                    evalPairs++;
                }
            }

            if (evalPairs > 0)
            {
                int accPct = Mathf.RoundToInt((accSum / evalPairs) * 100f);
                int trustPct = Mathf.RoundToInt((trustSum / evalPairs) * 100f);
                sb.AppendLine($"<color=#9CE8FF>Độ chính xác dự đoán: <b>{accPct}%</b> · Tin cậy mô hình: <b>{trustPct}%</b></color>");
            }
            else
            {
                sb.AppendLine("<color=#B9A98C>Độ chính xác dự đoán: Chưa có mẫu đối chiếu.</color>");
            }

            return sb.ToString();
        }

        private void AppendInsightIfConfident(StringBuilder sb, OpponentBehaviorModel m, OpponentFeature feat, string label, ref int emitted)
        {
            if (emitted >= 3) return;
            float conf = m.GetConfidence(feat, _config.ConfidenceK);
            float mean = m.GetMean(feat, 0.5f);
            float threshold = feat == OpponentFeature.Deceive || feat == OpponentFeature.Betray ? 0.50f : 0.56f;
            if (conf < _config.MinConfidenceToAct || mean < threshold) return;

            if (emitted > 0) sb.Append(" · ");
            int n = Mathf.RoundToInt(m.GetSamples(feat));
            int pct = Mathf.RoundToInt(mean * 100f);
            int cPct = Mathf.RoundToInt(conf * 100f);
            sb.Append(label).Append(" <color=#F7D774>(").Append(pct).Append("% · tin ").Append(cPct).Append("% / ").Append(n).Append("m)</color>");
            emitted++;
        }

        private string GetTopConciseHabitTag(int observerId, int opponentId, out float topConf)
        {
            var m = GetModel(observerId, opponentId);
            OpponentFeature[] keys =
            {
                OpponentFeature.Betray, OpponentFeature.Deceive,
                OpponentFeature.HitLowestHp, OpponentFeature.HitLeader,
                OpponentFeature.Revenge, OpponentFeature.Defend
            };
            string[] labels =
            {
                "hay phản bội", "hay lừa trade",
                "săn người yếu máu", "nhắm kẻ dẫn đầu",
                "thù dai trả đũa", "thủ/hồi nhiều"
            };

            float bestScore = 0f;
            topConf = 0f;
            string bestLabel = string.Empty;
            for (int i = 0; i < keys.Length; i++)
            {
                float c = m.GetConfidence(keys[i], _config.ConfidenceK);
                float mean = m.GetMean(keys[i], 0.5f);
                if (c >= _config.MinConfidenceToAct && mean >= 0.55f)
                {
                    float s = mean * c;
                    if (s > bestScore)
                    {
                        bestScore = s;
                        topConf = c;
                        bestLabel = labels[i];
                    }
                }
            }
            return bestLabel;
        }

        private void CheckInsightHeadlineAndMilestone(int observerId, int opponentId, string opponentName, OpponentBehaviorModel model)
        {
            int curRound = _roundProvider != null ? _roundProvider() : 0;
            int curSec = _sectionProvider != null ? _sectionProvider() : 1;

            OpponentFeature[] tracked =
            {
                OpponentFeature.HitLowestHp, OpponentFeature.HitLeader,
                OpponentFeature.Revenge, OpponentFeature.Betray, OpponentFeature.Deceive
            };

            OpponentFeature bestFeat = OpponentFeature.HitLowestHp;
            float bestStrength = 0f;
            float bestMean = 0.5f;
            float bestConf = 0f;

            for (int i = 0; i < tracked.Length; i++)
            {
                var f = tracked[i];
                float c = model.GetConfidence(f, _config.ConfidenceK);
                float mean = model.GetMean(f, 0.5f);
                if (c >= 0.45f && mean >= _config.InsightHighlightThreshold)
                {
                    float s = mean * c;
                    if (s > bestStrength)
                    {
                        bestStrength = s;
                        bestFeat = f;
                        bestMean = mean;
                        bestConf = c;
                    }
                }
            }

            if (bestStrength <= 0f) return;

            bool isNewOrReversed = model.LastHeadlineFeature != (int)bestFeat
                                   || Mathf.Abs(bestMean - model.LastHeadlineMean) >= 0.18f;

            if (isNewOrReversed && (curRound - model.LastInsightThoughtRound >= _config.InnerThoughtCooldownRounds || model.LastInsightThoughtRound < 0))
            {
                model.LastHeadlineFeature = (int)bestFeat;
                model.LastHeadlineMean = bestMean;
                model.LastInsightThoughtRound = curRound;

                string phrase = DescribeFeatureVi(bestFeat);
                string thought = $"Để ý kỹ thấy {opponentName} {phrase} — phải tính cách đối phó.";
                _innerThoughtEmitter?.Invoke(observerId, thought);

                _memory.Chronicle?.Append(new ChronicleRecord
                {
                    Section = Mathf.Max(1, curSec),
                    Round = Mathf.Max(1, curRound),
                    AiId = observerId,
                    TargetAiId = opponentId,
                    TargetName = opponentName,
                    Kind = ChronicleEntryKind.Event,
                    Subject = bestFeat.ToString(),
                    EmotionalWeight = 0.45f,
                    Text = $"Nhận định mới về {opponentName}: {phrase} ({Mathf.RoundToInt(bestMean * 100f)}%)."
                });
            }

            // SPEC 3.8 Core Milestone nomination (confidence >= 0.85 & strongly skewed, max 1 per opponent)
            if (!model.HasNominatedCoreMilestone && bestConf >= _config.CoreMilestoneConfidence && Mathf.Abs(bestMean - 0.5f) >= 0.25f)
            {
                model.HasNominatedCoreMilestone = true;
                var profile = _memory.GetProfile(observerId);
                profile.AddEpisodicMemory(new EpisodicMemoryEntry
                {
                    SectionNumber = Mathf.Max(1, curSec),
                    EventType = EpisodicEventType.OpponentInsight,
                    OtherAiId = opponentId,
                    OtherName = opponentName,
                    SubjectName = "Nhận định đối thủ",
                    Summary = $"Nhìn thấu {opponentName}: {DescribeFeatureVi(bestFeat)} ({Mathf.RoundToInt(bestMean * 100f)}%).",
                    EmotionalWeight = 0.72f
                });
            }
        }

        private static string DescribeFeatureVi(OpponentFeature f) => f switch
        {
            OpponentFeature.HitLowestHp => "luôn săn người yếu máu nhất",
            OpponentFeature.HitLeader => "chuyên nhắm kẻ đang dẫn đầu",
            OpponentFeature.Revenge => "rất thù dai, ai đánh là trả đũa ngay",
            OpponentFeature.Betray => "rất hay đâm sau lưng đồng minh",
            OpponentFeature.Deceive => "hay giở trò lừa đảo khi trao đổi",
            _ => "có thói quen đánh khá dễ đoán"
        };

        public OpponentBehaviorModel GetModel(int observerId, int opponentId)
        {
            var rec = _memory.GetProfile(observerId).GetOrCreateOpponent(opponentId);
            if (rec.BehaviorModel == null) rec.BehaviorModel = new OpponentBehaviorModel();
            rec.BehaviorModel.EnsureInitialized();
            return rec.BehaviorModel;
        }
    }
}
