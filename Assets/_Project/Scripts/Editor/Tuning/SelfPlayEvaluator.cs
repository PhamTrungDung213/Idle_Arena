using System;
using System.Collections.Generic;
using System.Diagnostics;
using AIArena.Combat;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Tuning
{
    [Serializable]
    public sealed class SelfPlayEvalConfig
    {
        public int SectionsPerSeedPerScenario = 6;   // 6 sections * ~6.5 rounds * 3 scenarios = ~115 rounds/seed
        public int[] TrainSeeds = { 10101, 20202, 30303, 40404, 50505, 60606 };
        public int[] ValSeeds   = { 70707, 80808, 90909, 11111, 22222, 33333, 44444, 55555 };
        public string FixedScenarioMod1Id = "season_extreme";
        public string FixedScenarioMod2Id = "season_treachery";
        public int MaxTurnsPerRound = 60;
    }

    /// <summary>
    /// Isolated headless evaluator across 3 fixed SPEC 6.3 scenarios:
    /// {No Rules, Fixed Season Rule #1, Fixed Season Rule #2}.
    /// Computes DramaScore, BoringHiepRate, 4-Class & 4-AI balance, Diplomacy band,
    /// and 8D Behavioral Signature per AI for PenaltyHomogeneity.
    /// Zero static leakage; clones ONLY tunable configs in memory per evaluation.
    /// </summary>
    public static class SelfPlayEvaluator
    {
        public static TuningMetrics EvaluateGenome(
            GameDatabaseConfig baseDb,
            TuningSpaceSO space,
            TuningObjectiveSO objective,
            float[] normalizedGenome,
            int[] seeds,
            SelfPlayEvalConfig evalCfg,
            out FitnessBreakdown breakdown)
        {
            breakdown = default;
            var metrics = new TuningMetrics();
            if (baseDb == null || space == null || objective == null || seeds == null || seeds.Length == 0)
            {
                metrics.HasExceptionOrInvalidParam = true;
                if (objective != null) objective.EvaluateFitness(metrics, out breakdown);
                else breakdown = new FitnessBreakdown { Rejected = true, Fitness = -1000f, RejectReason = "Null objective" };
                return metrics;
            }

            try
            {
                using var clone = new TunableDatabaseClone(baseDb);
                if (!space.ApplyNormalizedGenome(clone.ClonedDb, normalizedGenome, out string applyErr))
                {
                    metrics.HasExceptionOrInvalidParam = true;
                    objective.EvaluateFitness(metrics, out breakdown);
                    breakdown.RejectReason = applyErr;
                    return metrics;
                }

                var mod1 = clone.ClonedDb.SeasonConfig?.FindModifierById(evalCfg.FixedScenarioMod1Id);
                var mod2 = clone.ClonedDb.SeasonConfig?.FindModifierById(evalCfg.FixedScenarioMod2Id);

                var scenarios = new List<IReadOnlyList<RuleModifierSO>>(3)
                {
                    null,
                    mod1 != null ? new[] { mod1 } : null,
                    mod2 != null ? new[] { mod2 } : null
                };

                var classWins = new int[4];
                var aiWins = new int[4];
                var aggBehavior = new AiBehaviorCounters[4] { new(), new(), new(), new() };

                int totalRounds = 0;
                int totalMaxTurnHits = 0;
                int totalHardStalls = 0;
                float dramaWeightedSum = 0f;
                float dramaP10WeightedSum = 0f;
                float boringWeightedSum = 0f;
                float allianceWeightedSum = 0f;
                int allianceSumRounds = 0;
                float betrayWeightedSum = 0f;
                int betrayDenom = 0;

                var perSeedFitness = new float[seeds.Length];

                for (int sIdx = 0; sIdx < seeds.Length; sIdx++)
                {
                    int baseSeed = seeds[sIdx];
                    var seedMetrics = new TuningMetrics();
                    int sRounds = 0;
                    var sClassW = new int[4];
                    var sAiW = new int[4];
                    var sBeh = new AiBehaviorCounters[4] { new(), new(), new(), new() };
                    float sDrama = 0f, sBore = 0f, sAll = 0f, sBet = 0f;
                    int sBetDen = 0;

                    for (int sc = 0; sc < scenarios.Count; sc++)
                    {
                        var sum = HeadlessArenaSimulator.Run(clone.ClonedDb, new HeadlessSimOptions
                        {
                            Seed = unchecked(baseSeed * 31 + sc * 997),
                            Sections = Mathf.Max(1, evalCfg.SectionsPerSeedPerScenario),
                            MaxTurnsPerRound = evalCfg.MaxTurnsPerRound,
                            EnableEconomy = true,
                            EnableTrades = true,
                            EnableDiplomacy = true,
                            EnableIntents = true,
                            EnableOpponentModeling = true,
                            EnableDramaMetrics = true,
                            EnableSeasons = false,
                            PersistMemoryAcrossSections = false,
                            FixedModifiersOverride = scenarios[sc]
                        });

                        int r = sum.TotalRounds;
                        totalRounds += r;
                        sRounds += r;
                        totalMaxTurnHits += sum.MaxTurnLimitHits;
                        totalHardStalls += sum.HardStallHits;
                        seedMetrics.MaxTurnLimitHits += sum.MaxTurnLimitHits;
                        seedMetrics.HardStallHits += sum.HardStallHits;

                        for (int c = 0; c < 4; c++)
                        {
                            classWins[c] += sum.RoundWinsByClass[c + 1];
                            sClassW[c] += sum.RoundWinsByClass[c + 1];
                            aiWins[c] += sum.RoundWinsByAi[c];
                            sAiW[c] += sum.RoundWinsByAi[c];
                            AccumulateBehavior(aggBehavior[c], sum.BehaviorByAi[c]);
                            AccumulateBehavior(sBeh[c], sum.BehaviorByAi[c]);
                        }

                        var ds = sum.DramaStats;
                        int dr = Mathf.Max(1, ds.Rounds);
                        dramaWeightedSum += ds.MeanDramaScore * dr;
                        dramaP10WeightedSum += ds.P10DramaScore * dr;
                        boringWeightedSum += ds.BoringHiepRate * dr;
                        allianceWeightedSum += ds.AllianceRoundRate * dr;
                        allianceSumRounds += dr;
                        int estAlliances = Mathf.RoundToInt(ds.AllianceRoundRate * dr);
                        if (estAlliances > 0)
                        {
                            betrayWeightedSum += ds.BetrayalPerAllianceRate * estAlliances;
                            betrayDenom += estAlliances;
                            sBet += ds.BetrayalPerAllianceRate * estAlliances;
                            sBetDen += estAlliances;
                        }

                        sDrama += ds.MeanDramaScore * dr;
                        sBore += ds.BoringHiepRate * dr;
                        sAll += ds.AllianceRoundRate * dr;
                    }

                    // Compute per-seed fitness for 95% CI calculation on S_val!
                    seedMetrics.TotalRounds = sRounds;
                    for (int c = 0; c < 4; c++)
                    {
                        seedMetrics.ClassWinRates[c] = sRounds > 0 ? (float)sClassW[c] / sRounds : 0.25f;
                        seedMetrics.AiWinRates[c] = sRounds > 0 ? (float)sAiW[c] / sRounds : 0.25f;
                    }
                    seedMetrics.MeanDramaScore = sRounds > 0 ? sDrama / sRounds : 0f;
                    seedMetrics.BoringHiepRate = sRounds > 0 ? sBore / sRounds : 1f;
                    seedMetrics.AllianceRoundRate = sRounds > 0 ? sAll / sRounds : 0f;
                    seedMetrics.BetrayalPerAllianceRate = sBetDen > 0 ? sBet / sBetDen : 0f;
                    FillBehavioralSignatures(sBeh, sRounds, seedMetrics.BehaviorSignaturesFlat);
                    seedMetrics.MinAiSignatureDistance = TuningObjectiveSO.ComputeMinPairwiseSignatureDistance(seedMetrics.BehaviorSignaturesFlat);
                    perSeedFitness[sIdx] = objective.EvaluateFitness(seedMetrics, out _);
                }

                metrics.TotalRounds = totalRounds;
                metrics.MaxTurnLimitHits = totalMaxTurnHits;
                metrics.HardStallHits = totalHardStalls;
                for (int c = 0; c < 4; c++)
                {
                    metrics.ClassWinRates[c] = totalRounds > 0 ? (float)classWins[c] / totalRounds : 0.25f;
                    metrics.AiWinRates[c] = totalRounds > 0 ? (float)aiWins[c] / totalRounds : 0.25f;
                }

                int dDen = Mathf.Max(1, allianceSumRounds);
                metrics.MeanDramaScore = dramaWeightedSum / dDen;
                metrics.DramaScoreP10 = dramaP10WeightedSum / dDen;
                metrics.BoringHiepRate = boringWeightedSum / dDen;
                metrics.AllianceRoundRate = allianceWeightedSum / dDen;
                metrics.BetrayalPerAllianceRate = betrayDenom > 0 ? (betrayWeightedSum / betrayDenom) : 0f;

                FillBehavioralSignatures(aggBehavior, totalRounds, metrics.BehaviorSignaturesFlat);
                metrics.MinAiSignatureDistance = TuningObjectiveSO.ComputeMinPairwiseSignatureDistance(metrics.BehaviorSignaturesFlat);

                // Mean & Standard Error across seeds
                float meanF = 0f;
                for (int i = 0; i < perSeedFitness.Length; i++) meanF += perSeedFitness[i];
                meanF /= perSeedFitness.Length;
                float varF = 0f;
                for (int i = 0; i < perSeedFitness.Length; i++) { float d = perSeedFitness[i] - meanF; varF += d * d; }
                float stdF = perSeedFitness.Length > 1 ? Mathf.Sqrt(varF / (perSeedFitness.Length - 1)) : 0f;
                metrics.MeanFitnessAcrossSeeds = meanF;
                metrics.FitnessStdError = stdF / Mathf.Sqrt(perSeedFitness.Length);

                objective.EvaluateFitness(metrics, out breakdown);
                return metrics;
            }
            catch (Exception ex)
            {
                metrics.HasExceptionOrInvalidParam = true;
                objective.EvaluateFitness(metrics, out breakdown);
                breakdown.RejectReason = $"Exception: {ex.Message}";
                return metrics;
            }
        }

        public static double MeasureThroughputRoundsPerSecond(GameDatabaseConfig db)
        {
            var sw = Stopwatch.StartNew();
            var sum = HeadlessArenaSimulator.Run(db, new HeadlessSimOptions
            {
                Seed = 99991, Sections = 4, MaxTurnsPerRound = 60,
                EnableEconomy = true, EnableTrades = true, EnableDiplomacy = true,
                EnableIntents = true, EnableOpponentModeling = true, EnableDramaMetrics = true
            });
            sw.Stop();
            double sec = Math.Max(0.001, sw.Elapsed.TotalSeconds);
            return sum.TotalRounds / sec;
        }

        private static void AccumulateBehavior(AiBehaviorCounters dst, AiBehaviorCounters src)
        {
            dst.TotalActions += src.TotalActions;
            dst.AttackActions += src.AttackActions;
            dst.DefensiveActions += src.DefensiveActions;
            dst.TradeOffers += src.TradeOffers;
            dst.TradeAccepts += src.TradeAccepts;
            dst.TradeScams += src.TradeScams;
            dst.PactProposals += src.PactProposals;
            dst.Betrayals += src.Betrayals;
            dst.Kills += src.Kills;
            dst.KillHpRatioSum += src.KillHpRatioSum;
        }

        /// <summary>
        /// Builds 8D normalized Behavioral Signature per AI (SPEC 6.3):
        /// [0] AttackRate, [1] DefensiveRate, [2] TradeOfferPerRound, [3] TradeAcceptPerRound,
        /// [4] ScamRate, [5] PactProposePerRound, [6] BetrayPerRound, [7] MeanHpAtKill.
        /// </summary>
        private static void FillBehavioralSignatures(AiBehaviorCounters[] beh, int totalRounds, float[] flatOut32)
        {
            float rDen = Mathf.Max(1f, totalRounds);
            for (int i = 0; i < 4; i++)
            {
                var b = beh[i];
                float aDen = Mathf.Max(1f, b.TotalActions);
                int o = i * 8;
                flatOut32[o + 0] = Mathf.Clamp01(b.AttackActions / aDen);
                flatOut32[o + 1] = Mathf.Clamp01(b.DefensiveActions / aDen);
                flatOut32[o + 2] = Mathf.Clamp01(b.TradeOffers / rDen);
                flatOut32[o + 3] = Mathf.Clamp01(b.TradeAccepts / rDen);
                flatOut32[o + 4] = b.TradeOffers > 0 ? Mathf.Clamp01((float)b.TradeScams / b.TradeOffers) : 0f;
                flatOut32[o + 5] = Mathf.Clamp01(b.PactProposals / rDen);
                flatOut32[o + 6] = Mathf.Clamp01(b.Betrayals / (rDen * 0.5f));
                flatOut32[o + 7] = b.Kills > 0 ? Mathf.Clamp01(b.KillHpRatioSum / b.Kills) : 0.5f;
            }
        }
    }
}
