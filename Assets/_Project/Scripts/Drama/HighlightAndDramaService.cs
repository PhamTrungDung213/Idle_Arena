using System;
using System.Collections.Generic;
using System.Text;
using AIArena.AI;
using AIArena.Combat;
using AIArena.Core;
using AIArena.Data;
using AIArena.Diplomacy;
using UnityEngine;

namespace AIArena.Drama
{
    /// <summary>
    /// Pure-data, zero-gameplay-impact Part 5 engine:
    /// - HighlightDetector (all 14 HighlightTypes + novelty decay + Top-3/round & Top-50/history)
    /// - RivalryTracker (0–3 display-only tiers persisted inside AIMemoryStore)
    /// - DramaMetrics & BoringHiepRate calculator (headless-ready for Parts 4 & 6)
    /// Strictly observes PUBLIC events only; toggling OFF/ON never alters combat RNG or results!
    /// </summary>
    public sealed class HighlightAndDramaService : IDisposable
    {
        private readonly HighlightAndCommentaryConfigSO _config;
        private readonly EventBus _bus;
        private readonly AIMemoryStore _memory;
        private readonly AIChronicleStore _chronicle;
        private readonly Func<IReadOnlyList<HeroUnit>> _unitsProvider;
        private readonly Func<DiplomacyService> _diplomacyProvider;
        private readonly Func<int> _sectionProvider;
        private readonly Func<int> _roundProvider;

        private readonly List<HighlightEvent> _currentRoundHighlights = new(16);
        private readonly List<HighlightEvent> _lastRoundTop3 = new(3);
        private readonly List<HighlightEvent> _historyTop50 = new(56);
        private readonly List<RoundDramaMetrics> _roundMetricsHistory = new(64);
        private readonly Queue<List<HighlightType>> _noveltyWindow = new(8);

        // Per-round tracking state (publicly observable combat facts only)
        private readonly float[] _minHpRatioReached = { 1f, 1f, 1f, 1f };
        private readonly int[] _lastDamagerOf = { -1, -1, -1, -1 };
        private readonly float[] _preHitHpRatio = { 1f, 1f, 1f, 1f };
        private readonly int[] _winStreak = { 0, 0, 0, 0 };
        private readonly int[] _turnsHeldTopOver80 = { 0, 0, 0, 0 };
        private readonly int[] _prevRoundKillerOf = { -1, -1, -1, -1 };
        private readonly int[] _prevRoundBetrayerOf = { -1, -1, -1, -1 };
        private readonly int[] _shieldAbsorbThisTurn = { 0, 0, 0, 0 };
        private readonly int[] _healThisTurn = { 0, 0, 0, 0 };

        private int _preRoundUnderdogAiId = -1;
        private int _currentTurn;
        private bool _firstBloodRecorded;
        private bool _finalDuelRecorded;
        private int _bigHitsThisRound;
        private int _clutchDefensesThisRound;
        private int _timeToFirstBlood;
        private int _currentHpLeaderId = -1;
        private int _leadChanges;
        private int _stallTurns;
        private int _turnDamageAccum;
        private int _roundBetrayals;
        private int _roundAlliances;
        private int _roundProposals;
        private bool _subscribed;

        public HighlightAndCommentaryConfigSO Config => _config;
        public bool IsEnabled => _config != null && _config.EnableHighlightsAndCommentary;
        public IReadOnlyList<HighlightEvent> LastRoundTop3 => _lastRoundTop3;
        public IReadOnlyList<HighlightEvent> HistoryTop50 => _historyTop50;
        public IReadOnlyList<RoundDramaMetrics> RoundMetricsHistory => _roundMetricsHistory;
        public RoundDramaMetrics LastRoundMetrics { get; private set; }

        public event Action<HighlightEvent> OnHighlightDetected;

        public HighlightAndDramaService(
            HighlightAndCommentaryConfigSO config,
            EventBus bus = null,
            AIMemoryStore memory = null,
            AIChronicleStore chronicle = null,
            Func<IReadOnlyList<HeroUnit>> unitsProvider = null,
            Func<DiplomacyService> diplomacyProvider = null,
            Func<int> sectionProvider = null,
            Func<int> roundProvider = null)
        {
            _config = config;
            _bus = bus ?? EventBus.Instance;
            _memory = memory;
            _chronicle = chronicle;
            _unitsProvider = unitsProvider;
            _diplomacyProvider = diplomacyProvider;
            _sectionProvider = sectionProvider;
            _roundProvider = roundProvider;

            SubscribeEvents();
        }

        private void SubscribeEvents()
        {
            if (_subscribed || _bus == null) return;
            _subscribed = true;
            _bus.Subscribe<DamageDealtEvent>(OnDamageDealt);
            _bus.Subscribe<HealAppliedEvent>(OnHealApplied);
            _bus.Subscribe<DiplomacyPactChangedEvent>(OnPactChanged);
            _bus.Subscribe<DiplomacyBetrayalEvent>(OnBetrayal);
            _bus.Subscribe<WantedStatusChangedEvent>(OnWantedChanged);
            _bus.Subscribe<TradeResolvedEvent>(OnTradeResolved);
            _bus.Subscribe<WeaponDroppedEvent>(OnWeaponDropped);
        }

        public void Dispose()
        {
            if (!_subscribed || _bus == null) return;
            _subscribed = false;
            _bus.Unsubscribe<DamageDealtEvent>(OnDamageDealt);
            _bus.Unsubscribe<HealAppliedEvent>(OnHealApplied);
            _bus.Unsubscribe<DiplomacyPactChangedEvent>(OnPactChanged);
            _bus.Unsubscribe<DiplomacyBetrayalEvent>(OnBetrayal);
            _bus.Unsubscribe<WantedStatusChangedEvent>(OnWantedChanged);
            _bus.Unsubscribe<TradeResolvedEvent>(OnTradeResolved);
            _bus.Unsubscribe<WeaponDroppedEvent>(OnWeaponDropped);
        }

        public void OnRoundStarted(IReadOnlyList<HeroUnit> units = null)
        {
            units ??= _unitsProvider?.Invoke();
            _currentRoundHighlights.Clear();
            _currentTurn = 0;
            _firstBloodRecorded = false;
            _finalDuelRecorded = false;
            _bigHitsThisRound = 0;
            _clutchDefensesThisRound = 0;
            _timeToFirstBlood = 0;
            _currentHpLeaderId = -1;
            _leadChanges = 0;
            _stallTurns = 0;
            _turnDamageAccum = 0;
            _roundBetrayals = 0;
            _roundAlliances = 0;
            _roundProposals = 0;

            for (int i = 0; i < 4; i++)
            {
                _minHpRatioReached[i] = 1f;
                _lastDamagerOf[i] = -1;
                _preHitHpRatio[i] = 1f;
                _turnsHeldTopOver80[i] = 0;
                _shieldAbsorbThisTurn[i] = 0;
                _healThisTurn[i] = 0;
            }

            _preRoundUnderdogAiId = StrengthEstimator.FindUnderdogAiId(units, out _);
            SnapshotCurrentHpRatios(units);
        }

        /// <summary>
        /// Refreshes pre-combat underdog & HP baselines right before Turn 1 WITHOUT clearing Phase 2/Pre-Combat highlights or diplomacy counters.
        /// </summary>
        public void RefreshPreCombatBaseline(IReadOnlyList<HeroUnit> units)
        {
            _preRoundUnderdogAiId = StrengthEstimator.FindUnderdogAiId(units, out _);
            SnapshotCurrentHpRatios(units);
        }

        public void OnProposalAttempted()
        {
            if (!IsEnabled) return;
            _roundProposals++;
        }

        public void OnTurnStarted(int turnNumber, IReadOnlyList<HeroUnit> units = null)
        {
            if (!IsEnabled) return;
            units ??= _unitsProvider?.Invoke();

            if (_currentTurn > 0 && _turnDamageAccum == 0)
            {
                _stallTurns++;
            }

            _currentTurn = turnNumber;
            _turnDamageAccum = 0;
            for (int i = 0; i < 4; i++)
            {
                _shieldAbsorbThisTurn[i] = 0;
                _healThisTurn[i] = 0;
            }

            EvaluateBoardLeadAndFinalDuel(units);
            SnapshotCurrentHpRatios(units);
        }

        public RoundDramaMetrics OnRoundEnded(int winnerAiId, int totalTurns, IReadOnlyList<HeroUnit> units = null)
        {
            units ??= _unitsProvider?.Invoke();
            if (!IsEnabled)
            {
                LastRoundMetrics = default;
                return default;
            }

            if (_currentTurn > 0 && _turnDamageAccum == 0) _stallTurns++;

            bool comebackFlag = false;
            if (winnerAiId >= 0 && winnerAiId < 4)
            {
                HeroUnit winner = CombatResolver.FindById(units, winnerAiId);
                string wName = winner != null ? winner.DisplayName : $"AI {winnerAiId}";
                string wClass = winner != null ? winner.ClassType.ToString() : "";

                // Comeback detection: won after dipping <= ComebackHpThreshold (15%) HP!
                if (_minHpRatioReached[winnerAiId] <= _config.ComebackHpThreshold)
                {
                    comebackFlag = true;
                    EmitHighlight(HighlightType.Comeback, winnerAiId, wName, -1, "", wClass,
                        Mathf.RoundToInt(_minHpRatioReached[winnerAiId] * 100f));
                }

                // Upset detection: pre-round weakest strength hero won the round!
                if (_preRoundUnderdogAiId == winnerAiId)
                {
                    EmitHighlight(HighlightType.Upset, winnerAiId, wName, -1, "", wClass, 0);
                }

                // Streak detection: 3+ consecutive round wins!
                for (int i = 0; i < 4; i++)
                {
                    if (i == winnerAiId) _winStreak[i]++;
                    else _winStreak[i] = 0;
                }
                if (_winStreak[winnerAiId] >= _config.StreakRoundsRequired)
                {
                    EmitHighlight(HighlightType.Streak, winnerAiId, wName, -1, "", wClass, _winStreak[winnerAiId], _winStreak[winnerAiId]);
                }
            }

            // Select Top 3 highlights for this round & merge into Top 50 persistent history
            _currentRoundHighlights.Sort((a, b) => b.FinalScore.CompareTo(a.FinalScore));
            _lastRoundTop3.Clear();
            float sumTop3 = 0f;
            float maxScore = 0f;
            int maxPerRound = Mathf.Max(1, _config.MaxHighlightsPerRound);

            var roundTypes = new List<HighlightType>(_currentRoundHighlights.Count);
            for (int i = 0; i < _currentRoundHighlights.Count; i++)
            {
                var h = _currentRoundHighlights[i];
                roundTypes.Add(h.Type);
                if (i < maxPerRound)
                {
                    _lastRoundTop3.Add(h);
                    sumTop3 += h.FinalScore;
                    if (h.FinalScore > maxScore) maxScore = h.FinalScore;
                }
                MergeIntoHistoryTop50(h);
            }

            _noveltyWindow.Enqueue(roundTypes);
            while (_noveltyWindow.Count > Mathf.Max(1, _config.NoveltyWindowRounds))
            {
                _noveltyWindow.Dequeue();
            }

            // Compute pure-data RoundDramaMetrics (SPEC 5.7)
            int effTurns = Mathf.Max(1, totalTurns > 0 ? totalTurns : _currentTurn);
            float domIdx = (winnerAiId >= 0 && winnerAiId < 4)
                ? Mathf.Clamp01((float)_turnsHeldTopOver80[winnerAiId] / effTurns)
                : 0f;

            float normHighlights = Mathf.Clamp01(sumTop3 / 180f);
            float normLead = Mathf.Clamp01(_leadChanges / 4f);
            float normDiplo = Mathf.Clamp01((_roundAlliances * 0.5f + _roundBetrayals * 1.0f + _roundProposals * 0.15f) / 2.2f);
            float normPace = _firstBloodRecorded ? Mathf.Clamp01(1f - ((_timeToFirstBlood - 1f) / 6f)) : 0f;
            float normClose = _finalDuelRecorded ? 1f : Mathf.Clamp01(1f - domIdx);
            float stallRatio = Mathf.Clamp01((float)_stallTurns / effTurns);

            float rawDrama = normHighlights * _config.DramaWeightHighlights
                             + normLead * _config.DramaWeightLeadChanges
                             + (comebackFlag ? _config.DramaWeightComeback : 0f)
                             + normDiplo * _config.DramaWeightDiplomacy
                             + normPace * _config.DramaWeightActionPace
                             + normClose * _config.DramaWeightCloseFight
                             - stallRatio * _config.DramaPenaltyStall
                             - domIdx * _config.DramaPenaltyDominance;

            float dramaScore = Mathf.Clamp(rawDrama, 0f, 100f);

            var metrics = new RoundDramaMetrics
            {
                Section = _sectionProvider != null ? _sectionProvider() : 1,
                Round = _roundProvider != null ? _roundProvider() : 1,
                HighlightCount = _currentRoundHighlights.Count,
                MaxHighlightScore = maxScore,
                SumTop3Score = sumTop3,
                LeadChanges = _leadChanges,
                TimeToFirstBlood = _timeToFirstBlood,
                ComebackFlag = comebackFlag,
                BetrayalCount = _roundBetrayals,
                AllianceCount = _roundAlliances,
                ProposalCount = _roundProposals,
                StallTurns = _stallTurns,
                TotalTurns = effTurns,
                DominanceIndex = domIdx,
                DramaScore = dramaScore,
                IsBoring = dramaScore < _config.BoringDramaThreshold
            };

            LastRoundMetrics = metrics;
            _roundMetricsHistory.Add(metrics);

            _chronicle?.Append(new ChronicleRecord
            {
                Section = metrics.Section,
                Round = metrics.Round,
                AiId = winnerAiId,
                Kind = ChronicleEntryKind.Event,
                Subject = "DramaMetrics",
                EmotionalWeight = dramaScore / 100f,
                Text = $"Độ kịch tính Hiệp {metrics.Round}: {dramaScore:0.0}/100 ({metrics.HighlightCount} khoảnh khắc, đổi ngôi {metrics.LeadChanges}×, phản bội {metrics.BetrayalCount})."
            });

            return metrics;
        }

        public DramaStats ComputeAggregateStats(int lastNRounds = -1)
        {
            int count = _roundMetricsHistory.Count;
            if (count == 0) return default;

            int start = (lastNRounds > 0 && lastNRounds < count) ? count - lastNRounds : 0;
            int n = count - start;

            var scores = new List<float>(n);
            float sumDrama = 0f, sumHl = 0f, sumDom = 0f;
            int boring = 0, allianceRounds = 0, totalAlliances = 0, totalBetrayals = 0;

            for (int i = start; i < count; i++)
            {
                var m = _roundMetricsHistory[i];
                scores.Add(m.DramaScore);
                sumDrama += m.DramaScore;
                sumHl += m.HighlightCount;
                sumDom += m.DominanceIndex;
                if (m.IsBoring) boring++;
                if (m.AllianceCount > 0) allianceRounds++;
                totalAlliances += m.AllianceCount;
                totalBetrayals += m.BetrayalCount;
            }

            scores.Sort();
            int p10Idx = Mathf.Clamp(Mathf.FloorToInt(n * 0.10f), 0, n - 1);

            return new DramaStats
            {
                Rounds = n,
                MeanDramaScore = sumDrama / n,
                P10DramaScore = scores[p10Idx],
                BoringHiepRate = (float)boring / n,
                AvgHighlightsPerRound = sumHl / n,
                AllianceRoundRate = (float)allianceRounds / n,
                BetrayalPerAllianceRate = totalAlliances > 0 ? Mathf.Clamp01((float)totalBetrayals / totalAlliances) : 0f,
                MeanDominanceIndex = sumDom / n
            };
        }

        // =====================================================================
        // PUBLIC EVENT HANDLERS -> 14 HIGHLIGHT TYPES & RIVALRY TRACKING
        // =====================================================================

        private void OnDamageDealt(DamageDealtEvent e)
        {
            if (!IsEnabled || e.Amount <= 0) return;

            var units = _unitsProvider?.Invoke();
            HeroUnit attacker = CombatResolver.FindById(units, e.AttackerAiId);
            HeroUnit target = CombatResolver.FindById(units, e.TargetAiId);
            string aName = attacker != null ? attacker.DisplayName : $"AI {e.AttackerAiId}";
            string tName = target != null ? target.DisplayName : $"AI {e.TargetAiId}";
            string aClass = attacker != null ? attacker.ClassType.ToString() : "";

            _turnDamageAccum += e.Amount;

            // 1. FirstBlood
            if (!_firstBloodRecorded && e.AttackerAiId >= 0 && e.AttackerAiId != e.TargetAiId)
            {
                _firstBloodRecorded = true;
                _timeToFirstBlood = Mathf.Max(1, _currentTurn);
                EmitHighlight(HighlightType.FirstBlood, e.AttackerAiId, aName, e.TargetAiId, tName, aClass, e.Amount);
            }

            if (target != null && target.AiId >= 0 && target.AiId < 4)
            {
                float priorHpRatio = _preHitHpRatio[target.AiId];
                float nowHpRatio = target.HpRatio;
                if (nowHpRatio < _minHpRatioReached[target.AiId]) _minHpRatioReached[target.AiId] = nowHpRatio;

                // 2. BigHit (>= 35% target MaxHp in one hit; cap 1 per round so highlights stay special & 1–4/round!)
                if (_bigHitsThisRound < 1 && target.MaxHp > 0 && (float)e.Amount / target.MaxHp >= _config.BigHitHpRatio && e.AttackerAiId >= 0)
                {
                    _bigHitsThisRound++;
                    EmitHighlight(HighlightType.BigHit, e.AttackerAiId, aName, e.TargetAiId, tName, aClass, e.Amount);
                }

                // 3. ClutchDefense (Paladin shield absorption >= 40% MaxHp in a turn; cap 1 per round)
                if (_clutchDefensesThisRound < 1 && e.HitShield && target.MaxHp > 0)
                {
                    _shieldAbsorbThisTurn[target.AiId] += e.Amount;
                    if ((float)_shieldAbsorbThisTurn[target.AiId] / target.MaxHp >= _config.ClutchDefenseHpRatio)
                    {
                        _clutchDefensesThisRound++;
                        EmitHighlight(HighlightType.ClutchDefense, target.AiId, tName, e.AttackerAiId, aName, target.ClassType.ToString(), _shieldAbsorbThisTurn[target.AiId]);
                        _shieldAbsorbThisTurn[target.AiId] = -99999; // once per turn
                    }
                }

                // Kill-related highlights (Revenge, KillSteal, AllianceEndsInBlood, Rivalry update)
                if (!target.IsAlive && e.AttackerAiId >= 0 && e.AttackerAiId != e.TargetAiId)
                {
                    int prevDamager = _lastDamagerOf[target.AiId];
                    // 4. KillSteal (finishing blow on target already chipped by someone else down to <= 10% HP)
                    if (prevDamager >= 0 && prevDamager != e.AttackerAiId && priorHpRatio > 0f && priorHpRatio <= _config.KillStealPriorHpThreshold)
                    {
                        EmitHighlight(HighlightType.KillSteal, e.AttackerAiId, aName, e.TargetAiId, tName, aClass, e.Amount);
                    }

                    // 5. Revenge (killing someone who previously betrayed or eliminated us!)
                    bool hadGrudge = (e.AttackerAiId < 4 && (_prevRoundKillerOf[e.AttackerAiId] == target.AiId || _prevRoundBetrayerOf[e.AttackerAiId] == target.AiId));
                    if (!hadGrudge && _memory != null)
                    {
                        var rec = _memory.GetProfile(e.AttackerAiId).GetOrCreateOpponent(target.AiId);
                        if (rec.TimesBetrayedMe > 0) hadGrudge = true;
                    }
                    if (hadGrudge)
                    {
                        var riv = GetOrCreateRivalry(e.AttackerAiId, target.AiId);
                        if (riv != null) riv.Revenges++;
                        EmitHighlight(HighlightType.Revenge, e.AttackerAiId, aName, e.TargetAiId, tName, aClass, e.Amount);
                    }

                    // 6. AllianceEndsInBlood (killed own active alliance partner!)
                    var dip = _diplomacyProvider?.Invoke();
                    if (dip != null && dip.IsEnabled && dip.HasActiveAlliance(e.AttackerAiId, out int allyId) && allyId == target.AiId)
                    {
                        EmitHighlight(HighlightType.AllianceEndsInBlood, e.AttackerAiId, aName, e.TargetAiId, tName, aClass, e.Amount);
                    }

                    // Update Rivalry kill counter & remember killer for next round's Revenge check
                    _prevRoundKillerOf[target.AiId] = e.AttackerAiId;
                    RecordRivalryKill(e.AttackerAiId, target.AiId);
                }

                if (e.AttackerAiId >= 0 && e.AttackerAiId != target.AiId)
                {
                    _lastDamagerOf[target.AiId] = e.AttackerAiId;
                }
                _preHitHpRatio[target.AiId] = nowHpRatio;
            }
        }

        private void OnHealApplied(HealAppliedEvent e)
        {
            if (!IsEnabled || e.Amount <= 0 || e.TargetAiId < 0 || e.TargetAiId > 3) return;
            var units = _unitsProvider?.Invoke();
            HeroUnit target = CombatResolver.FindById(units, e.TargetAiId);
            if (target == null || target.MaxHp <= 0) return;

            _healThisTurn[e.TargetAiId] += e.Amount;
            if ((float)_healThisTurn[e.TargetAiId] / target.MaxHp >= _config.ClutchDefenseHpRatio)
            {
                EmitHighlight(HighlightType.ClutchDefense, e.TargetAiId, target.DisplayName, -1, "", target.ClassType.ToString(), _healThisTurn[e.TargetAiId]);
                _healThisTurn[e.TargetAiId] = -99999; // once per turn
            }
            _preHitHpRatio[e.TargetAiId] = target.HpRatio;
        }

        private void OnPactChanged(DiplomacyPactChangedEvent e)
        {
            if (!IsEnabled || e.IsSecret) return;
            if (e.Status == PactStatus.Active && e.Type == PactType.Alliance)
            {
                _roundAlliances++;
            }
        }

        private void OnBetrayal(DiplomacyBetrayalEvent e)
        {
            if (!IsEnabled) return;
            _roundBetrayals++;
            if (e.VictimAiId >= 0 && e.VictimAiId < 4) _prevRoundBetrayerOf[e.VictimAiId] = e.BetrayerAiId;

            var riv = GetOrCreateRivalry(e.BetrayerAiId, e.VictimAiId);
            if (riv != null) riv.Betrayals++;
            int repeat = riv != null ? riv.Betrayals : 1;

            EmitHighlight(HighlightType.Betrayal, e.BetrayerAiId, e.BetrayerName, e.VictimAiId, e.VictimName, "", 0, repeat);
        }

        private void OnWantedChanged(WantedStatusChangedEvent e)
        {
            if (!IsEnabled) return;
            if (!e.IsWanted && e.ClaimedByAiId >= 0 && e.BountyCoin > 0)
            {
                EmitHighlight(HighlightType.WantedDown, e.ClaimedByAiId, e.ClaimedByName, e.AiId, e.DisplayName, "", e.BountyCoin);
            }
        }

        private void OnTradeResolved(TradeResolvedEvent e)
        {
            if (!IsEnabled) return;
            // STRICT PUBLIC RULE (SPEC 5.4): ONLY fire ScamRevealed when DeceptionRevealed == true!
            if (e.DeceptionRevealed)
            {
                var units = _unitsProvider?.Invoke();
                string initName = CombatResolver.FindById(units, e.InitiatorAiId)?.DisplayName ?? $"AI {e.InitiatorAiId}";
                string tgtName = CombatResolver.FindById(units, e.TargetAiId)?.DisplayName ?? $"AI {e.TargetAiId}";
                EmitHighlight(HighlightType.ScamRevealed, e.InitiatorAiId, initName, e.TargetAiId, tgtName, "", 0);
            }
        }

        private void OnWeaponDropped(WeaponDroppedEvent e)
        {
            if (!IsEnabled || e.Rarity != ItemRarity.Legendary) return;
            var units = _unitsProvider?.Invoke();
            string actorName = CombatResolver.FindById(units, e.AiId)?.DisplayName ?? $"AI {e.AiId}";
            EmitHighlight(HighlightType.LegendaryDrop, e.AiId, actorName, -1, e.WeaponName ?? "", "", 0);
        }

        private void EvaluateBoardLeadAndFinalDuel(IReadOnlyList<HeroUnit> units)
        {
            if (units == null) return;
            int aliveCount = 0;
            int aliveA = -1, aliveB = -1;
            int topHpId = -1;
            float topHpRatio = -1f;

            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u == null || !u.IsAlive) continue;
                aliveCount++;
                if (aliveA < 0) aliveA = u.AiId;
                else if (aliveB < 0) aliveB = u.AiId;

                if (u.HpRatio > topHpRatio)
                {
                    topHpRatio = u.HpRatio;
                    topHpId = u.AiId;
                }
            }

            if (topHpId >= 0)
            {
                if (_currentHpLeaderId >= 0 && _currentHpLeaderId != topHpId) _leadChanges++;
                _currentHpLeaderId = topHpId;
                if (topHpRatio > 0.80f && topHpId < 4) _turnsHeldTopOver80[topHpId]++;
            }

            if (!_finalDuelRecorded && aliveCount == 2 && aliveA >= 0 && aliveB >= 0)
            {
                var uA = CombatResolver.FindById(units, aliveA);
                var uB = CombatResolver.FindById(units, aliveB);
                if (uA != null && uB != null && uA.HpRatio <= _config.FinalDuelHpThreshold && uB.HpRatio <= _config.FinalDuelHpThreshold)
                {
                    _finalDuelRecorded = true;
                    EmitHighlight(HighlightType.FinalDuel, uA.AiId, uA.DisplayName, uB.AiId, uB.DisplayName, "", Mathf.RoundToInt(Mathf.Min(uA.HpRatio, uB.HpRatio) * 100f));
                }
            }
        }

        private void SnapshotCurrentHpRatios(IReadOnlyList<HeroUnit> units)
        {
            if (units == null) return;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u != null && u.AiId >= 0 && u.AiId < 4)
                {
                    _preHitHpRatio[u.AiId] = u.HpRatio;
                    if (u.IsAlive && u.HpRatio < _minHpRatioReached[u.AiId]) _minHpRatioReached[u.AiId] = u.HpRatio;
                }
            }
        }

        public HighlightEvent EmitHighlight(
            HighlightType type, int actorId, string actorName, int targetId, string targetName,
            string className, int numericVal, int repeatCount = 1)
        {
            float baseScore = _config.GetBaseScore(type);
            float novelty = ComputeNoveltyFactor(type);
            float finalScore = Mathf.Clamp(baseScore * novelty, 1f, 100f);

            var evt = new HighlightEvent
            {
                Type = type,
                Section = _sectionProvider != null ? _sectionProvider() : 1,
                Round = _roundProvider != null ? _roundProvider() : 1,
                Turn = _currentTurn,
                ActorAiId = actorId,
                ActorName = actorName ?? string.Empty,
                TargetAiId = targetId,
                TargetName = targetName ?? string.Empty,
                ClassName = className ?? string.Empty,
                NumericValue = numericVal,
                RepeatCount = Mathf.Max(1, repeatCount),
                RawScore = baseScore,
                FinalScore = finalScore,
                TemplateCode = type.ToString()
            };

            _currentRoundHighlights.Add(evt);
            OnHighlightDetected?.Invoke(evt);

            _bus?.Publish(new HighlightTriggeredEvent
            {
                Highlight = evt,
                IsStinger = finalScore >= _config.StingerScoreThreshold
            });

            return evt;
        }

        private float ComputeNoveltyFactor(HighlightType type)
        {
            int priorCount = 0;
            foreach (var list in _noveltyWindow)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] == type) { priorCount++; break; }
                }
            }
            if (priorCount < 2) return 1.0f;
            float penalty = Mathf.Clamp(_config.NoveltyPenalty, 0.3f, 1.0f);
            return Mathf.Pow(penalty, priorCount - 1);
        }

        private void MergeIntoHistoryTop50(HighlightEvent evt)
        {
            _historyTop50.Add(evt);
            if (_historyTop50.Count > _config.MaxHistoryHighlights)
            {
                _historyTop50.Sort((a, b) => b.FinalScore.CompareTo(a.FinalScore));
                while (_historyTop50.Count > _config.MaxHistoryHighlights)
                {
                    _historyTop50.RemoveAt(_historyTop50.Count - 1);
                }
            }
        }

        // =====================================================================
        // RIVALRY TRACKER (DISPLAY-ONLY 0..3 TIERS, PERSISTED IN AIMEMORYSTORE)
        // =====================================================================

        public RivalryPairRecord GetOrCreateRivalry(int a, int b)
        {
            if (_memory == null || a < 0 || b < 0 || a == b) return null;
            int minId = Mathf.Min(a, b);
            int maxId = Mathf.Max(a, b);
            return _memory.GetOrCreateRivalryPair(minId, maxId);
        }

        private void RecordRivalryKill(int killerId, int victimId)
        {
            var r = GetOrCreateRivalry(killerId, victimId);
            if (r == null) return;
            if (killerId == r.AiA) r.KillsAOnB++;
            else r.KillsBOnA++;
        }

        public int GetRivalryTier(int a, int b)
        {
            var r = GetOrCreateRivalry(a, b);
            return r != null ? r.GetTier(_config) : 0;
        }

        public string FormatRivalryInspectorSection(int aiId, IReadOnlyList<AIAgent> allAgents)
        {
            if (_memory == null || allAgents == null) return string.Empty;
            var sb = new StringBuilder(220);
            int shown = 0;

            for (int i = 0; i < allAgents.Count; i++)
            {
                var other = allAgents[i];
                if (other == null || other.AiId == aiId) continue;
                var r = GetOrCreateRivalry(aiId, other.AiId);
                if (r == null) continue;
                int tier = r.GetTier(_config);
                if (tier <= 0) continue;

                string tierLabel = tier switch
                {
                    3 => "<color=#FF4D5E><b>Tử thù</b></color>",
                    2 => "<color=#FF9966><b>Kình địch</b></color>",
                    _ => "<color=#F7D774>Đối thủ</color>"
                };
                int kills = r.KillsAOnB + r.KillsBOnA;
                sb.AppendLine($"• {tierLabel}: <b>{other.DisplayName}</b> — hạ nhau {kills}×, phản bội {r.Betrayals}×, trả thù {r.Revenges}×");
                shown++;
            }

            return shown > 0 ? sb.ToString() : string.Empty;
        }
    }
}
