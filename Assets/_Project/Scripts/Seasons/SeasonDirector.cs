using System;
using System.Collections.Generic;
using System.Text;
using AIArena.AI;
using AIArena.AI.OpponentModel;
using AIArena.Combat;
using AIArena.Core;
using AIArena.Data;
using AIArena.Diplomacy;
using AIArena.Drama;
using UnityEngine;

namespace AIArena.Seasons
{
    /// <summary>
    /// Part 4 Season Director & Lifecycle Manager:
    /// - Counter-meta PlanNextSeason() using Part 5 DramaStats + class win rates + NoRepeat + exclusiveWith + NetPowerCap.
    /// - Deterministic seeded Round Events (respecting blocksEvents).
    /// - Season Transition Hooks: OpponentModelService.OnRuleChange, partial ClassExperience reset (affected classes ONLY),
    ///   TrustMatrix gentle regression, CoreMilestones preserved 100%!
    /// - Automatic Season Titles & Hall of Fame History + legacy save migration to "Mùa 1: Khởi Nguyên".
    /// </summary>
    public sealed class SeasonDirector
    {
        private readonly SeasonConfigSO _config;
        private readonly RuleModifierService _rules;
        private readonly AIMemoryStore _memory;
        private readonly AIChronicleStore _chronicle;
        private readonly EventBus _bus;

        public SeasonState State { get; private set; } = new();
        public RuleModifierService Rules => _rules;
        public SeasonConfigSO Config => _config;
        public bool IsEnabled => _config != null && _config.EnableSeasons;

        public SeasonDirector(
            SeasonConfigSO config,
            RuleModifierService rules,
            AIMemoryStore memory = null,
            AIChronicleStore chronicle = null,
            EventBus bus = null)
        {
            _config = config;
            _rules = rules ?? new RuleModifierService(config);
            _memory = memory;
            _chronicle = chronicle;
            _bus = bus ?? EventBus.Instance;
            InitializeOriginSeason(1, emitEvent: false);
        }

        /// <summary>
        /// Initializes "Mùa 1: Khởi Nguyên" (0 active modifiers — used for fresh runs AND legacy save migration!).
        /// </summary>
        public void InitializeOriginSeason(int currentSection, bool emitEvent = true, int seed = 202601)
        {
            State = new SeasonState
            {
                SeasonNumber = 1,
                SeasonName = "Mùa 1: Khởi Nguyên",
                SectionInSeason = Mathf.Max(1, currentSection),
                SelectionReason = "Khởi nguyên cân bằng — chưa áp dụng luật biến thể.",
                RngSeed = seed,
                RngStepCount = 0
            };
            State.EnsureArraySizes();
            _rules.ClearAllModifiers();

            if (emitEvent && IsEnabled)
            {
                _bus?.Publish(new SeasonChangedEvent
                {
                    SeasonNumber = State.SeasonNumber,
                    SeasonName = State.SeasonName,
                    Reason = State.SelectionReason,
                    RulesSummary = "Luật chuẩn",
                    IsMigrationInit = true
                });
            }
        }

        public void RestoreOrMigrateState(string seasonStateJson, int currentSection)
        {
            if (string.IsNullOrWhiteSpace(seasonStateJson))
            {
                InitializeOriginSeason(currentSection, emitEvent: false);
                return;
            }

            try
            {
                var loaded = JsonUtility.FromJson<SeasonState>(seasonStateJson);
                if (loaded == null || loaded.SeasonNumber <= 0)
                {
                    InitializeOriginSeason(currentSection, emitEvent: false);
                    return;
                }
                loaded.EnsureArraySizes();
                State = loaded;
                ApplyStateModifiersToService(restoredRandomSkill: State.RolledDisabledSkill);
            }
            catch
            {
                InitializeOriginSeason(currentSection, emitEvent: false);
            }
        }

        public string SerializeStateJson() => JsonUtility.ToJson(State);

        private System.Random CreateSteppedRng()
        {
            var rng = new System.Random(State.RngSeed);
            for (int i = 0; i < State.RngStepCount; i++) rng.Next();
            return rng;
        }

        private int NextDeterministicInt(int maxExclusive)
        {
            var rng = CreateSteppedRng();
            State.RngStepCount++;
            return rng.Next(maxExclusive);
        }

        private double NextDeterministicDouble()
        {
            var rng = CreateSteppedRng();
            State.RngStepCount++;
            return rng.NextDouble();
        }

        public void RecordRoundResult(HeroUnit winner, IReadOnlyList<HeroUnit> heroes)
        {
            if (!IsEnabled) return;
            State.EnsureArraySizes();

            if (heroes != null)
            {
                for (int i = 0; i < heroes.Count; i++)
                {
                    var h = heroes[i];
                    if (h == null || h.IsEliminatedThisRound) continue;
                    int c = (int)h.ClassType;
                    if (c >= 1 && c <= 4) State.ClassRoundsPlayed[c]++;
                }
            }

            if (winner != null)
            {
                if (winner.AiId >= 0 && winner.AiId < 4) State.RoundWinsByAi[winner.AiId]++;
                int wc = (int)winner.ClassType;
                if (wc >= 1 && wc <= 4) State.ClassRoundWins[wc]++;
            }
        }

        public void RecordSectionStatsForTitles(int betrayerId = -1, int killerId = -1, int scammerId = -1)
        {
            if (!IsEnabled) return;
            State.EnsureArraySizes();
            if (betrayerId >= 0 && betrayerId < 4) State.SeasonBetrayalsByAi[betrayerId]++;
            if (killerId >= 0 && killerId < 4) State.SeasonKillsByAi[killerId]++;
            if (scammerId >= 0 && scammerId < 4) State.SeasonScamsByAi[scammerId]++;
        }

        /// <summary>
        /// Called at the start of every new Section: rolls an optional 1-Section Round Event
        /// (blocked if any active Season Modifier has blocksEvents == true).
        /// </summary>
        public RuleModifierSO RollRoundEventForNewSection()
        {
            if (!IsEnabled || _config == null) return null;

            State.ActiveRoundEventId = string.Empty;
            ApplyStateModifiersToService(restoredRandomSkill: State.RolledDisabledSkill);

            if (_rules.BlocksRoundEvents || _config.RoundEvents == null || _config.RoundEvents.Count == 0)
                return null;

            if (NextDeterministicDouble() >= _config.RoundEventChance)
                return null;

            var enabledEvents = new List<RuleModifierSO>(_config.RoundEvents.Count);
            for (int i = 0; i < _config.RoundEvents.Count; i++)
            {
                if (_config.RoundEvents[i] != null && _config.RoundEvents[i].Enabled)
                    enabledEvents.Add(_config.RoundEvents[i]);
            }
            if (enabledEvents.Count == 0) return null;

            var picked = enabledEvents[NextDeterministicInt(enabledEvents.Count)];
            State.ActiveRoundEventId = picked.Id;
            ApplyStateModifiersToService(restoredRandomSkill: State.RolledDisabledSkill);

            _bus?.Publish(new RoundEventTriggeredEvent
            {
                SectionNumber = State.SectionInSeason,
                EventId = picked.Id,
                DisplayName = picked.DisplayName,
                Description = picked.Description
            });

            return picked;
        }

        /// <summary>
        /// Called when a Section completes: awards Season point to winner, checks if season ended,
        /// and if so closes the season, records Hall of Fame + Titles, runs counter-meta PlanNextSeason,
        /// and fires all Season Transition forgetting hooks (SPEC 4.4)!
        /// </summary>
        public bool OnSectionCompleted(
            int sectionWinnerAiId,
            IReadOnlyList<AIAgent> agents,
            DramaStats recentDramaStats,
            OpponentModelService opponentModel = null,
            DiplomacyService diplomacy = null)
        {
            if (!IsEnabled || _config == null) return false;
            State.EnsureArraySizes();

            if (sectionWinnerAiId >= 0 && sectionWinnerAiId < 4)
            {
                State.SectionPointsByAi[sectionWinnerAiId]++;
            }

            // Round Event expires strictly at end of its single Section!
            State.ActiveRoundEventId = string.Empty;

            if (State.SectionInSeason < _config.SectionsPerSeason)
            {
                State.SectionInSeason++;
                ApplyStateModifiersToService(restoredRandomSkill: State.RolledDisabledSkill);
                return false;
            }

            // ---- END OF SEASON: Crown Champion, Award Titles, Record History, Plan Next Season! ----
            var hist = _memory?.SeasonHistory;
            var closedRecord = CloseCurrentSeasonAndAwardTitles(agents, recentDramaStats);
            hist?.Add(closedRecord);

            float[] classRates = ComputeCurrentSeasonClassWinRates();
            var rng = CreateSteppedRng();
            State.RngStepCount += 5;
            SeasonPlan nextPlan = PlanNextSeason(hist, classRates, recentDramaStats, rng, State.SeasonNumber + 1);

            ApplyTransitionToNextSeason(nextPlan, rng, opponentModel, diplomacy);
            return true;
        }

        /// <summary>
        /// Counter-meta Season Rule selector (SPEC 4.5):
        /// Enforces NoRepeatSeasons, exclusiveWith, NetPowerCap, category diversity,
        /// and weighted counter-meta boosts from class win rates & Part 5 DramaStats.
        /// </summary>
        public SeasonPlan PlanNextSeason(
            IReadOnlyList<SeasonHistoryRecord> history,
            float[] prevClassWinRates,
            DramaStats prevDramaStats,
            System.Random rng,
            int nextSeasonNumber)
        {
            var plan = new SeasonPlan
            {
                SeasonNumber = nextSeasonNumber,
                SeasonName = $"Mùa {nextSeasonNumber}"
            };
            if (_config == null || _config.SeasonModifiers == null || _config.SeasonModifiers.Count == 0)
            {
                plan.Reason = "Chưa có thư viện luật mùa.";
                return plan;
            }

            // 1. Exclude modifiers used in last NoRepeatSeasons seasons
            var bannedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var prevCategories = new HashSet<RuleModifierCategory>();
            if (history != null && history.Count > 0)
            {
                int lookback = Mathf.Min(_config.NoRepeatSeasons, history.Count);
                for (int i = history.Count - lookback; i < history.Count; i++)
                {
                    var rec = history[i];
                    if (rec?.ModifierIds == null) continue;
                    for (int m = 0; m < rec.ModifierIds.Count; m++)
                    {
                        bannedIds.Add(rec.ModifierIds[m]);
                        if (i == history.Count - 1)
                        {
                            var found = _config.FindModifierById(rec.ModifierIds[m]);
                            if (found != null) prevCategories.Add(found.Category);
                        }
                    }
                }
            }

            var candidates = new List<RuleModifierSO>(_config.SeasonModifiers.Count);
            for (int i = 0; i < _config.SeasonModifiers.Count; i++)
            {
                var m = _config.SeasonModifiers[i];
                if (m != null && m.Enabled && !m.IsRoundEvent && !bannedIds.Contains(m.Id))
                    candidates.Add(m);
            }
            if (candidates.Count == 0)
            {
                // Fallback if pool smaller than lookback
                for (int i = 0; i < _config.SeasonModifiers.Count; i++)
                    if (_config.SeasonModifiers[i] != null && _config.SeasonModifiers[i].Enabled && !_config.SeasonModifiers[i].IsRoundEvent)
                        candidates.Add(_config.SeasonModifiers[i]);
            }

            // 2. Analyze meta signals for counter-meta weighting & human-readable reason
            int domClass = -1, weakClass = -1;
            float maxWr = 0f, minWr = 1f;
            if (prevClassWinRates != null && prevClassWinRates.Length >= 5)
            {
                for (int c = 1; c <= 4; c++)
                {
                    if (prevClassWinRates[c] > maxWr) { maxWr = prevClassWinRates[c]; domClass = c; }
                    if (prevClassWinRates[c] < minWr) { minWr = prevClassWinRates[c]; weakClass = c; }
                }
            }
            bool hasDominant = domClass >= 1 && maxWr > _config.DominantClassThreshold;
            bool hasWeak = weakClass >= 1 && minWr < _config.WeakClassThreshold;
            bool highBoring = prevDramaStats.Rounds > 0 && prevDramaStats.BoringHiepRate > _config.HighBoringRateThreshold;
            bool diploOutOfBand = prevDramaStats.Rounds > 0 && (prevDramaStats.AllianceRoundRate < 0.25f || prevDramaStats.AllianceRoundRate > 0.85f);

            int targetCount = nextSeasonNumber <= 3 ? _config.ModifiersSeasons1To3 : _config.ModifiersSeason4Plus;
            targetCount = Mathf.Clamp(targetCount, 1, Mathf.Max(1, candidates.Count));

            var netDelta = new float[4];
            var reasons = new List<string>(3);

            for (int pickIdx = 0; pickIdx < targetCount; pickIdx++)
            {
                var valid = new List<RuleModifierSO>(candidates.Count);
                var weights = new List<float>(candidates.Count);
                float weightSum = 0f;

                for (int i = 0; i < candidates.Count; i++)
                {
                    var cand = candidates[i];
                    if (plan.ChosenModifiers.Contains(cand)) continue;
                    if (ViolatesExclusive(cand, plan.ChosenModifiers)) continue;
                    if (ViolatesNetPowerCap(cand, netDelta, _config.NetPowerCap)) continue;

                    // Encourage category diversity vs previous season
                    bool diffCat = prevCategories.Count == 0 || !prevCategories.Contains(cand.Category);
                    if (pickIdx == 0 && prevCategories.Count > 0 && !diffCat && HasAnyDifferentCategoryCandidate(candidates, plan.ChosenModifiers, netDelta, prevCategories, _config.NetPowerCap))
                        continue;

                    float w = 1.0f;
                    if (hasDominant && cand.GetClassDelta((HeroClassType)domClass) < -0.02f) w += 2.2f;
                    if (hasWeak && cand.GetClassDelta((HeroClassType)weakClass) > 0.02f) w += 2.0f;
                    if (highBoring && (cand.Tags & RuleModifierTags.Drama) != 0) w += 2.4f;
                    if (diploOutOfBand && (cand.Tags & RuleModifierTags.Diplomacy) != 0) w += 1.8f;
                    if (diffCat) w += 0.6f;

                    valid.Add(cand);
                    weights.Add(w);
                    weightSum += w;
                }

                if (valid.Count == 0) break;

                double roll = (rng != null ? rng.NextDouble() : 0.5) * weightSum;
                RuleModifierSO chosen = valid[valid.Count - 1];
                float acc = 0f;
                for (int i = 0; i < valid.Count; i++)
                {
                    acc += weights[i];
                    if (roll <= acc) { chosen = valid[i]; break; }
                }

                plan.ChosenModifiers.Add(chosen);
                for (int c = 0; c < 4; c++) netDelta[c] += chosen.GetClassDelta((HeroClassType)(c + 1));
            }

            if (plan.ChosenModifiers.Count > 0)
            {
                plan.SeasonName = plan.ChosenModifiers.Count == 1
                    ? $"Mùa {nextSeasonNumber}: {plan.ChosenModifiers[0].DisplayName}"
                    : $"Mùa {nextSeasonNumber}: {plan.ChosenModifiers[0].DisplayName} & {plan.ChosenModifiers[1].DisplayName}";
            }

            if (hasDominant) reasons.Add($"{GetClassNameVi((HeroClassType)domClass)} thắng {Mathf.RoundToInt(maxWr * 100f)}% mùa trước");
            else if (hasWeak) reasons.Add($"hỗ trợ {GetClassNameVi((HeroClassType)weakClass)} ({Mathf.RoundToInt(minWr * 100f)}%)");
            if (highBoring) reasons.Add($"tăng kịch tính (tỉ lệ hiệp nhàm {Mathf.RoundToInt(prevDramaStats.BoringHiepRate * 100f)}%)");
            if (diploOutOfBand) reasons.Add("kích hoạt biến số ngoại giao");
            if (reasons.Count == 0) reasons.Add("xoay vòng cân bằng meta theo chu kỳ");

            plan.Reason = "Lý do: " + string.Join("; ", reasons) + ".";
            return plan;
        }

        private void ApplyTransitionToNextSeason(
            SeasonPlan plan,
            System.Random rng,
            OpponentModelService opponentModel,
            DiplomacyService diplomacy)
        {
            State = new SeasonState
            {
                SeasonNumber = plan.SeasonNumber,
                SeasonName = plan.SeasonName,
                SectionInSeason = 1,
                SelectionReason = plan.Reason,
                RngSeed = rng != null ? rng.Next() : State.RngSeed + 97,
                RngStepCount = 0
            };
            State.EnsureArraySizes();
            for (int i = 0; i < plan.ChosenModifiers.Count; i++)
            {
                State.ActiveModifierIds.Add(plan.ChosenModifiers[i].Id);
            }

            ApplyStateModifiersToService(restoredRandomSkill: null, rngForRandomSkill: rng);
            State.RolledDisabledSkill = _rules.RolledRandomDisabledSkill;

            // ---- SPEC 4.4 SEASON TRANSITION FORGETTING HOOKS ----
            // 1. Opponent Model confidence decay (AI must re-learn under new rules!)
            opponentModel?.OnRuleChange(_config.SeasonChangeConfidenceDecay);

            // 2. Partial ClassExperience reset ONLY for classes affected by active modifiers (|classPowerDelta| > 0)!
            //    CoreMilestones remain 100% untouched!
            if (_memory != null)
            {
                var affectedClasses = new bool[5];
                for (int m = 0; m < plan.ChosenModifiers.Count; m++)
                {
                    var mod = plan.ChosenModifiers[m];
                    for (int c = 1; c <= 4; c++)
                    {
                        if (Mathf.Abs(mod.GetClassDelta((HeroClassType)c)) > 0.001f)
                            affectedClasses[c] = true;
                    }
                }

                float resetRatio = Mathf.Clamp01(_config.SeasonChangeExperienceReset);
                for (int ai = 0; ai < 4; ai++)
                {
                    var prof = _memory.GetProfile(ai);
                    if (prof?.ClassExperiences == null) continue;
                    for (int j = 0; j < prof.ClassExperiences.Count; j++)
                    {
                        var exp = prof.ClassExperiences[j];
                        int cIdx = (int)exp.ClassType;
                        if (cIdx >= 1 && cIdx <= 4 && affectedClasses[cIdx] && exp.RoundsPlayed > 0)
                        {
                            // Pull experience sample counts smoothly toward neutral (0.5 winrate) by resetRatio
                            int keptPlayed = Mathf.Max(0, Mathf.RoundToInt(exp.RoundsPlayed * (1f - resetRatio)));
                            float targetWr = Mathf.Lerp(exp.WinRate, 0.5f, resetRatio);
                            exp.RoundsPlayed = keptPlayed;
                            exp.RoundsWon = Mathf.Clamp(Mathf.RoundToInt(keptPlayed * targetWr), 0, keptPlayed);
                        }
                    }
                }

                // 3. TrustMatrix gentle regression toward 0 ("người ta quên dần")
                float trustRetain = Mathf.Clamp01(1f - _config.SeasonTrustRegression);
                _memory.SoftRelaxTrustForNewSection(trustRetain);
            }

            // Log SeasonPlan + Reason to Chronicle
            string rulesDesc = BuildRulesSummaryLine();
            _chronicle?.Append(new ChronicleRecord
            {
                Section = 1, Round = 1, AiId = -1,
                Kind = ChronicleEntryKind.Narrator,
                Subject = "SeasonStart",
                EmotionalWeight = 0.8f,
                Text = $"KHAI MỞ {State.SeasonName}! {rulesDesc} ({State.SelectionReason})"
            });

            _bus?.Publish(new SeasonChangedEvent
            {
                SeasonNumber = State.SeasonNumber,
                SeasonName = State.SeasonName,
                Reason = State.SelectionReason,
                RulesSummary = rulesDesc,
                IsMigrationInit = false
            });
        }

        private SeasonHistoryRecord CloseCurrentSeasonAndAwardTitles(IReadOnlyList<AIAgent> agents, DramaStats dramaStats)
        {
            var rec = new SeasonHistoryRecord
            {
                SeasonNumber = State.SeasonNumber,
                SeasonName = State.SeasonName,
                SelectionReason = State.SelectionReason,
                DramaStats = dramaStats
            };
            Array.Copy(State.SectionPointsByAi, rec.SectionPointsByAi, 4);
            Array.Copy(State.RoundWinsByAi, rec.RoundWinsByAi, 4);

            for (int i = 0; i < State.ActiveModifierIds.Count; i++)
            {
                rec.ModifierIds.Add(State.ActiveModifierIds[i]);
                var m = _config?.FindModifierById(State.ActiveModifierIds[i]);
                rec.ModifierNames.Add(m != null ? m.DisplayName : State.ActiveModifierIds[i]);
            }

            // Determine Season Champion (most Section wins, tiebreak by Round wins)
            int champId = 0;
            for (int i = 1; i < 4; i++)
            {
                if (State.SectionPointsByAi[i] > State.SectionPointsByAi[champId]
                    || (State.SectionPointsByAi[i] == State.SectionPointsByAi[champId] && State.RoundWinsByAi[i] > State.RoundWinsByAi[champId]))
                {
                    champId = i;
                }
            }
            rec.ChampionAiId = champId;
            rec.ChampionName = GetAgentName(agents, champId);

            // Automatic Season Titles (SPEC 4.7)
            rec.Titles.Add(new SeasonTitleAward
            {
                SeasonNumber = State.SeasonNumber, AiId = champId, AiName = rec.ChampionName,
                TitleName = $"Nhà Vô Địch Mùa {State.SeasonNumber}",
                Detail = $"{State.SectionPointsByAi[champId]} Vòng thắng"
            });

            AwardMaxTitle(rec.Titles, State.SeasonBetrayalsByAi, agents, "Kẻ Phản Bội Vĩ Đại", "lần phản bội");
            AwardMaxTitle(rec.Titles, State.SeasonKillsByAi, agents, "Bàn Tay Sắt", "mạng hạ gục");
            AwardMaxTitle(rec.Titles, State.SeasonScamsByAi, agents, "Thương Nhân Gian Xảo", "vụ lừa thành công");

            return rec;
        }

        private void AwardMaxTitle(List<SeasonTitleAward> list, int[] counts, IReadOnlyList<AIAgent> agents, string title, string unit)
        {
            int bestId = -1, bestVal = 0;
            for (int i = 0; i < 4; i++)
            {
                if (counts[i] > bestVal) { bestVal = counts[i]; bestId = i; }
            }
            if (bestId >= 0 && bestVal > 0)
            {
                list.Add(new SeasonTitleAward
                {
                    SeasonNumber = State.SeasonNumber, AiId = bestId, AiName = GetAgentName(agents, bestId),
                    TitleName = title, Detail = $"{bestVal} {unit}"
                });
            }
        }

        private void ApplyStateModifiersToService(CombatActionType? restoredRandomSkill, System.Random rngForRandomSkill = null)
        {
            if (_config == null || !_config.EnableSeasons)
            {
                _rules.ClearAllModifiers();
                return;
            }

            var list = new List<RuleModifierSO>(State.ActiveModifierIds.Count);
            for (int i = 0; i < State.ActiveModifierIds.Count; i++)
            {
                var m = _config.FindModifierById(State.ActiveModifierIds[i]);
                if (m != null) list.Add(m);
            }
            var roundEvt = _config.FindModifierById(State.ActiveRoundEventId);
            _rules.SetActiveModifiers(list, roundEvt, rngForRandomSkill ?? CreateSteppedRng(), restoredRandomSkill);
        }

        private float[] ComputeCurrentSeasonClassWinRates()
        {
            var rates = new float[5];
            int totalWins = 0;
            for (int c = 1; c <= 4; c++) totalWins += State.ClassRoundWins[c];
            for (int c = 1; c <= 4; c++)
                rates[c] = totalWins > 0 ? (float)State.ClassRoundWins[c] / totalWins : 0.25f;
            return rates;
        }

        public string BuildRulesSummaryLine()
        {
            if (_rules.ActiveModifiers.Count == 0) return "Luật chuẩn (Khởi Nguyên)";
            var sb = new StringBuilder(120);
            for (int i = 0; i < _rules.ActiveModifiers.Count; i++)
            {
                if (i > 0) sb.Append(" · ");
                sb.Append(_rules.ActiveModifiers[i].DisplayName);
            }
            if (_rules.RolledRandomDisabledSkill != CombatActionType.BasicAttack)
            {
                string skillVi = CombatSkillDisplayFormatter.GetSkillShortName(new CombatActionCommand { ActionType = _rules.RolledRandomDisabledSkill });
                sb.Append($" [Cấm: {skillVi}]");
            }
            return sb.ToString();
        }

        public string FormatBadgesForInspector(int aiId)
        {
            var hist = _memory?.SeasonHistory;
            if (hist == null || hist.Count == 0) return string.Empty;
            var sb = new StringBuilder(160);
            int shown = 0;
            for (int i = hist.Count - 1; i >= 0 && shown < 5; i--)
            {
                var h = hist[i];
                if (h?.Titles == null) continue;
                for (int t = 0; t < h.Titles.Count && shown < 5; t++)
                {
                    if (h.Titles[t].AiId == aiId)
                    {
                        sb.AppendLine($"• <color=#F7D774><b>{h.Titles[t].TitleName}</b></color> ({h.Titles[t].Detail})");
                        shown++;
                    }
                }
            }
            return sb.ToString();
        }

        private static bool ViolatesExclusive(RuleModifierSO cand, List<RuleModifierSO> chosen)
        {
            for (int i = 0; i < chosen.Count; i++)
                if (cand.IsExclusiveWith(chosen[i].Id) || chosen[i].IsExclusiveWith(cand.Id)) return true;
            return false;
        }

        private static bool ViolatesNetPowerCap(RuleModifierSO cand, float[] curNet, float cap)
        {
            for (int c = 0; c < 4; c++)
                if (Mathf.Abs(curNet[c] + cand.GetClassDelta((HeroClassType)(c + 1))) > cap + 0.001f) return true;
            return false;
        }

        private static bool HasAnyDifferentCategoryCandidate(
            List<RuleModifierSO> cands, List<RuleModifierSO> chosen, float[] netDelta, HashSet<RuleModifierCategory> prevCats, float netPowerCap)
        {
            for (int i = 0; i < cands.Count; i++)
            {
                var c = cands[i];
                if (chosen.Contains(c) || ViolatesExclusive(c, chosen)) continue;
                if (ViolatesNetPowerCap(c, netDelta, netPowerCap)) continue;
                if (!prevCats.Contains(c.Category)) return true;
            }
            return false;
        }

        private static string GetAgentName(IReadOnlyList<AIAgent> agents, int aiId)
        {
            if (agents != null)
            {
                for (int i = 0; i < agents.Count; i++)
                    if (agents[i] != null && agents[i].AiId == aiId) return agents[i].DisplayName;
            }
            return aiId switch { 0 => "Bíp", 1 => "Cọc", 2 => "Mưu", 3 => "Keo", _ => $"AI {aiId}" };
        }

        private static string GetClassNameVi(HeroClassType cls) => cls switch
        {
            HeroClassType.Warrior => "Chiến Binh",
            HeroClassType.Mage => "Pháp Sư",
            HeroClassType.Archer => "Xạ Thủ",
            HeroClassType.Paladin => "Hiệp Sĩ",
            _ => "Tướng"
        };
    }
}
