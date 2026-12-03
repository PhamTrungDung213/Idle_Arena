using System;
using System.IO;
using AIArena.Data;
using AIArena.Tuning;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AIArena.Tests
{
    /// <summary>
    /// Complete SPEC 6.8 Verification Suite (all 8 criteria):
    /// 1. 8D Sphere convergence
    /// 2. Determinism & bit-identical checkpoint resume
    /// 3. Bounds clamping & strict Frozen-List Validator rejection
    /// 4. Simulation isolation (0 static leakage across repeated genome evals)
    /// 5. Every fitness penalty & hard constraint
    /// 6. Apply + Backup + Revert exact field restoration
    /// 7. Batchmode smoke test generating TuningResult.json & tuning_report.md
    /// 8. Validation overfitting rejection (good on S_train, poor on S_val -> rejected!)
    /// </summary>
    public sealed class SelfPlayTuningTests
    {
        private GameDatabaseConfig _db;
        private TuningSpaceSO _space;
        private TuningObjectiveSO _objective;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            _db = AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>("Assets/_Project/Configs/Game/GameDatabaseConfig.asset");
            Assert.IsNotNull(_db);
            TuningRunner.EnsureDefaultTuningAssets(_db, out _space, out _objective);
            Assert.IsNotNull(_space);
            Assert.IsNotNull(_objective);
        }

        [Test]
        public void Test01_CemOptimizer_8DSphereConvergence()
        {
            // Target optimum inside [0, 1]^8
            float[] target = { 0.2f, 0.8f, 0.35f, 0.72f, 0.15f, 0.90f, 0.45f, 0.65f };
            float SphereFitness(float[] g, int gen, int seed)
            {
                float sq = 0f;
                for (int i = 0; i < 8; i++) { float d = g[i] - target[i]; sq += d * d; }
                return -sq;
            }

            var cfg = new CemConfig { Dimensions = 8, PopulationSize = 24, Generations = 30, EliteRatio = 0.25f, MasterSeed = 12345 };
            var opt = new CemOptimizer(cfg);
            var finalState = opt.Run(SphereFitness);

            Assert.Greater(finalState.BestFitness, -0.02f, $"8D Sphere CEM should converge close to 0 (got {finalState.BestFitness:0.0000}).");
            for (int i = 0; i < 8; i++)
            {
                Assert.That(finalState.BestGenome[i], Is.InRange(target[i] - 0.10f, target[i] + 0.10f), $"Dim {i} did not converge.");
            }
        }

        [Test]
        public void Test02_CemOptimizer_Determinism_AndCheckpointResumeBitIdentical()
        {
            float EvalFn(float[] g, int gen, int seed)
            {
                float s = 0f;
                for (int i = 0; i < g.Length; i++) s -= (g[i] - (0.1f * (i + 1))) * (g[i] - (0.1f * (i + 1)));
                return s + (seed % 7) * 0.0001f;
            }

            var cfg = new CemConfig { Dimensions = 6, PopulationSize = 12, Generations = 10, EliteRatio = 0.25f, MasterSeed = 98765 };

            // 1. Uninterrupted run (10 gens)
            var fullA = new CemOptimizer(cfg).Run(EvalFn);
            var fullB = new CemOptimizer(cfg).Run(EvalFn);
            Assert.AreEqual(fullA.BestFitness, fullB.BestFitness, 0f, "Same config + seed must produce bit-identical BestFitness.");

            // 2. Split run: 4 gens -> JSON checkpoint -> resume for remaining 6 gens -> MUST be bit-identical!
            var part1 = new CemOptimizer(cfg);
            part1.Run(EvalFn, maxGenerationsOverride: 4);
            Assert.AreEqual(4, part1.State.CompletedGenerations);
            string ckptJson = part1.SaveToJson();

            var resumed = CemOptimizer.ResumeFromJson(cfg, ckptJson);
            var fullResumed = resumed.Run(EvalFn);

            Assert.AreEqual(10, fullResumed.CompletedGenerations);
            Assert.AreEqual(fullA.BestFitness, fullResumed.BestFitness, 0f, "Checkpoint resume MUST be bit-identical to uninterrupted run!");
            for (int i = 0; i < 6; i++)
            {
                Assert.AreEqual(fullA.BestGenome[i], fullResumed.BestGenome[i], 0f, $"BestGenome[{i}] mismatch after resume!");
                Assert.AreEqual(fullA.Mean[i], fullResumed.Mean[i], 0f, $"Mean[{i}] mismatch after resume!");
            }
        }

        [Test]
        public void Test03_TuningSpace_BoundsClamping_AndFrozenListValidatorRejection()
        {
            Assert.IsTrue(_space.ValidateSpace(out string okErr), $"Default TuningSpace must be valid: {okErr}");
            Assert.LessOrEqual(_space.GetEnabledParams().Count, TuningSpaceSO.MaxAllowedParams);

            // 1. Out-of-bounds values strictly clamped into [Min, Max]
            var p = _space.GetEnabledParams()[0];
            Assert.AreEqual(p.Min, p.ClampRaw(p.Min - 999f), 0.0001f);
            Assert.AreEqual(p.Max, p.ClampRaw(p.Max + 999f), 0.0001f);

            // 2. Frozen list validator blocks base class stats, skills, weapons, drop rates, base prices, test thresholds!
            Assert.IsTrue(TuningSpaceSO.IsFrozenPath("Assets/_Project/Configs/Classes/Class_Warrior.asset", "MaxHp"));
            Assert.IsTrue(TuningSpaceSO.IsFrozenPath("Assets/_Project/Configs/Weapons/Swords/sword_common_1.asset", "AttackBonus"));
            Assert.IsTrue(TuningSpaceSO.IsFrozenPath("Assets/_Project/Configs/Game/EconomyConfig.asset", "BaseLegendaryPercent"));
            Assert.IsTrue(TuningSpaceSO.IsFrozenPath("Assets/_Project/Configs/Game/GameRulesConfig.asset", "MaxTurnsPerRound"));
            Assert.IsTrue(TuningSpaceSO.IsFrozenPath("Assets/_Project/Configs/AI/HighlightAndCommentaryConfig.asset", "BoringThreshold"));

            // Even if manually injected into a TuningSpaceSO, ValidateSpace & WriteParamValue MUST reject!
            var poisoned = UnityEngine.Object.Instantiate(_space);
            poisoned.Params.Add(new TunableParamSpec
            {
                Key = "Hack.WarriorMaxHp",
                AssetPath = "Assets/_Project/Configs/Classes/Class_Warrior.asset",
                FieldPath = "MaxHp",
                Min = 50f, Max = 300f, DefaultValue = 134f, Enabled = true
            });
            Assert.IsFalse(poisoned.ValidateSpace(out string blockedErr), "Frozen parameter MUST be rejected by ValidateSpace!");
            StringAssert.Contains("FROZEN", blockedErr);

            using var clone = new TunableDatabaseClone(_db);
            Assert.IsFalse(TuningSpaceSO.WriteParamValue(clone.ClonedDb, poisoned.Params[poisoned.Params.Count - 1], 200f, out _),
                "WriteParamValue MUST block frozen parameters!");

            UnityEngine.Object.DestroyImmediate(poisoned);
        }

        [Test]
        public void Test04_HeadlessEvaluation_ZeroStaticLeakage_IdenticalRepeatedRuns()
        {
            float[] genome = _space.ExtractCurrentNormalizedGenome(_db);
            var cfg = new SelfPlayEvalConfig { SectionsPerSeedPerScenario = 2, TrainSeeds = new[] { 4242 } };

            var m1 = SelfPlayEvaluator.EvaluateGenome(_db, _space, _objective, genome, cfg.TrainSeeds, cfg, out var b1);
            var m2 = SelfPlayEvaluator.EvaluateGenome(_db, _space, _objective, genome, cfg.TrainSeeds, cfg, out var b2);

            Assert.AreEqual(m1.TotalRounds, m2.TotalRounds);
            Assert.AreEqual(m1.MeanDramaScore, m2.MeanDramaScore, 0.0001f);
            Assert.AreEqual(m1.BoringHiepRate, m2.BoringHiepRate, 0.0001f);
            Assert.AreEqual(m1.MinAiSignatureDistance, m2.MinAiSignatureDistance, 0.0001f);
            Assert.AreEqual(b1.Fitness, b2.Fitness, 0.0001f, "Two consecutive runs with same genome + seed MUST produce identical metrics (zero static leakage)!");
        }

        [Test]
        public void Test05_FitnessObjective_AllPenalties_AndHardConstraints()
        {
            TuningMetrics MakeIdeal()
            {
                var m = new TuningMetrics
                {
                    TotalRounds = 200,
                    ClassWinRates = new[] { 0.25f, 0.25f, 0.25f, 0.25f },
                    AiWinRates = new[] { 0.25f, 0.25f, 0.25f, 0.25f },
                    MeanDramaScore = 65f,
                    BoringHiepRate = 0.10f,
                    AllianceRoundRate = 0.50f,
                    BetrayalPerAllianceRate = 0.30f,
                    MinAiSignatureDistance = 0.30f
                };
                return m;
            }

            var ideal = MakeIdeal();
            float fIdeal = _objective.EvaluateFitness(ideal, out var bIdeal);
            Assert.IsFalse(bIdeal.Rejected);
            Assert.AreEqual(0f, bIdeal.BalancePenalty, 0.0001f);
            Assert.AreEqual(0f, bIdeal.AiParityPenalty, 0.0001f);
            Assert.AreEqual(0f, bIdeal.HomogeneityPenalty, 0.0001f);
            Assert.AreEqual(0f, bIdeal.DiplomacyPenalty, 0.0001f);

            // Soft penalties: class imbalance, AI disparity, homogeneity, diplomacy out-of-band
            var unbalanced = MakeIdeal(); unbalanced.ClassWinRates = new[] { 0.35f, 0.15f, 0.25f, 0.25f };
            Assert.Less(_objective.EvaluateFitness(unbalanced, out var bUnbal), fIdeal);
            Assert.Greater(bUnbal.BalancePenalty, 0f);

            var aiSkew = MakeIdeal(); aiSkew.AiWinRates = new[] { 0.40f, 0.15f, 0.25f, 0.20f };
            Assert.Less(_objective.EvaluateFitness(aiSkew, out var bAi), fIdeal);
            Assert.Greater(bAi.AiParityPenalty, 0f);

            var clones = MakeIdeal(); clones.MinAiSignatureDistance = 0.02f;
            Assert.Less(_objective.EvaluateFitness(clones, out var bHom), fIdeal);
            Assert.Greater(bHom.HomogeneityPenalty, 0f);

            var deadDiplo = MakeIdeal(); deadDiplo.AllianceRoundRate = 0.05f;
            Assert.Less(_objective.EvaluateFitness(deadDiplo, out var bDip), fIdeal);
            Assert.Greater(bDip.DiplomacyPenalty, 0f);

            // Hard constraints: immediate rejection!
            var hardClass = MakeIdeal(); hardClass.ClassWinRates = new[] { 0.45f, 0.10f, 0.22f, 0.23f };
            _objective.EvaluateFitness(hardClass, out var bHC);
            Assert.IsTrue(bHC.Rejected, "Class outside [12%, 40%] MUST trigger hard reject.");

            var hardStall = MakeIdeal(); hardStall.HardStallHits = 1;
            _objective.EvaluateFitness(hardStall, out var bHS);
            Assert.IsTrue(bHS.Rejected, "Hard stall > 1.5x MaxTurns MUST trigger hard reject.");

            var hardErr = MakeIdeal(); hardErr.HasExceptionOrInvalidParam = true;
            _objective.EvaluateFitness(hardErr, out var bHE);
            Assert.IsTrue(bHE.Rejected, "Exception/NaN param MUST trigger hard reject.");
        }

        [Test]
        public void Test06_ApplyWithBackup_AndRevertExactFieldRestoration()
        {
            string tempBackupRoot = Path.Combine(Path.GetTempPath(), "AIArena_TuningBackupTest_" + Guid.NewGuid().ToString("N"));
            float origAccept = _db.DiplomacyConfig.AcceptThreshold;
            float origTargetBias = _db.IntentConfig.TargetBiasScale;
            float origK = _db.OpponentModelConfig.ConfidenceK;

            try
            {
                float[] baseG = _space.ExtractCurrentNormalizedGenome(_db);
                var modG = (float[])baseG.Clone();
                for (int i = 0; i < modG.Length; i++) modG[i] = Mathf.Clamp01(baseG[i] > 0.5f ? baseG[i] - 0.15f : baseG[i] + 0.15f);

                var fakeRes = new TuningResultData { Accepted = true, BestNormalizedGenome = modG };
                bool applied = TuningRunner.ApplyResultWithBackup(_db, _space, fakeRes, tempBackupRoot, out string backupDir, out string err);
                Assert.IsTrue(applied, $"Apply failed: {err}");
                Assert.IsTrue(Directory.Exists(backupDir), "Backup folder must be created.");
                Assert.IsTrue(File.Exists(Path.Combine(backupDir, "backup_manifest.json")));
                Assert.AreNotEqual(origAccept, _db.DiplomacyConfig.AcceptThreshold, "Asset value should have changed after Apply.");

                bool reverted = TuningRunner.RevertLastBackup(tempBackupRoot, out _, out string revErr);
                Assert.IsTrue(reverted, $"Revert failed: {revErr}");

                // Reload assets from disk and verify EXACT field restoration!
                var reloadedDip = AssetDatabase.LoadAssetAtPath<DiplomacyConfigSO>("Assets/_Project/Configs/AI/DiplomacyConfig.asset");
                var reloadedInt = AssetDatabase.LoadAssetAtPath<IntentConfigSO>("Assets/_Project/Configs/AI/IntentConfig.asset");
                var reloadedOm = AssetDatabase.LoadAssetAtPath<OpponentModelConfigSO>("Assets/_Project/Configs/AI/OpponentModelConfig.asset");
                Assert.AreEqual(origAccept, reloadedDip.AcceptThreshold, 0.0001f);
                Assert.AreEqual(origTargetBias, reloadedInt.TargetBiasScale, 0.0001f);
                Assert.AreEqual(origK, reloadedOm.ConfidenceK, 0.0001f);
            }
            finally
            {
                if (Directory.Exists(tempBackupRoot)) Directory.Delete(tempBackupRoot, recursive: true);
            }
        }

        [Test]
        public void Test07_BatchmodeSmokeTest_GeneratesJsonAndMarkdownReport()
        {
            string outDir = Path.Combine(Path.GetTempPath(), "AIArena_TuningSmoke_" + Guid.NewGuid().ToString("N"));
            try
            {
                var smokeCfg = new TuningRunConfigJson
                {
                    OutputDirectory = outDir,
                    PopulationSize = 4,
                    Generations = 1,
                    SectionsPerSeedPerScenario = 1,
                    TrainSeeds = new[] { 101 },
                    ValSeeds = new[] { 202 },
                    ResumeFromCheckpoint = false
                };

                var res = TuningRunner.RunPipeline(_db, _space, _objective, smokeCfg);
                Assert.IsNotNull(res);
                Assert.IsTrue(File.Exists(Path.Combine(outDir, "TuningResult.json")), "TuningResult.json must exist.");
                Assert.IsTrue(File.Exists(Path.Combine(outDir, "tuning_report.md")), "tuning_report.md must exist.");
                Assert.IsTrue(File.Exists(Path.Combine(outDir, "cem_checkpoint.json")), "cem_checkpoint.json must exist.");

                string md = File.ReadAllText(Path.Combine(outDir, "tuning_report.md"));
                StringAssert.Contains("Baseline", md);
                StringAssert.Contains("DramaScore", md);
                StringAssert.Contains("BoringHiepRate", md);
            }
            finally
            {
                if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
            }
        }

        [Test]
        public void Test08_ValidationOverfittingRejection_GoodOnTrainBadOnVal()
        {
            string outDir = Path.Combine(Path.GetTempPath(), "AIArena_TuningOverfit_" + Guid.NewGuid().ToString("N"));
            try
            {
                float[] baseG = _space.ExtractCurrentNormalizedGenome(_db);
                var cfg = new TuningRunConfigJson
                {
                    OutputDirectory = outDir,
                    PopulationSize = 6,
                    Generations = 2,
                    TrainSeeds = new[] { 111 },
                    ValSeeds = new[] { 999 },
                    ResumeFromCheckpoint = false
                };

                // Synthetic evaluator: distance from baseline scores HUGE on S_train (seed 111),
                // but TERRIBLY on S_val (seed 999) -> classic overfitting MUST be rejected!
                var res = TuningRunner.RunPipeline(_db, _space, _objective, cfg, customEvalOverride: (g, seeds) =>
                {
                    bool isVal = seeds != null && seeds.Length > 0 && seeds[0] == 999;
                    float distFromBase = 0f;
                    for (int i = 0; i < g.Length; i++) distFromBase += Mathf.Abs(g[i] - baseG[i]);
                    distFromBase /= g.Length;

                    float fit = isVal
                        ? (0.50f - distFromBase * 2.0f) // Baseline = 0.50, overfitted candidates < 0.50 on S_val!
                        : (0.50f + distFromBase * 2.0f); // Overfitted candidates look amazing on S_train!

                    var m = new TuningMetrics { TotalRounds = 100, ClassWinRates = new[] { 0.25f, 0.25f, 0.25f, 0.25f }, AiWinRates = new[] { 0.25f, 0.25f, 0.25f, 0.25f } };
                    var b = new FitnessBreakdown { Rejected = false, Fitness = fit };
                    return (m, b);
                });

                Assert.IsFalse(res.Accepted, "Candidate that improves on S_train but underperforms on S_val MUST be rejected!");
                StringAssert.Contains("Không có cải thiện đáng tin cậy", res.DecisionMessage);
            }
            finally
            {
                if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
            }
        }
    }
}
