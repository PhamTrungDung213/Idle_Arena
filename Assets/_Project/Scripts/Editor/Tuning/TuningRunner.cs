using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using AIArena.Data;
using UnityEditor;
using UnityEngine;

namespace AIArena.Tuning
{
    [Serializable]
    public sealed class TuningRunConfigJson
    {
        public string OutputDirectory = "TuningOutputs";
        public int PopulationSize = 24;
        public int Generations = 30;
        public float EliteRatio = 0.25f;
        public int MasterSeed = 202606;
        public int SectionsPerSeedPerScenario = 6;
        public int[] TrainSeeds = { 10101, 20202, 30303, 40404, 50505, 60606 };
        public int[] ValSeeds   = { 70707, 80808, 90909, 11111, 22222, 33333 };
        public bool ResumeFromCheckpoint = true;
    }

    [Serializable]
    public sealed class TunedParamDiffEntry
    {
        public string Key;
        public string Group;
        public string AssetPath;
        public string FieldPath;
        public float BaselineValue;
        public float BestValue;
    }

    [Serializable]
    public sealed class TuningResultData
    {
        public string TimestampUtc;
        public bool Accepted;
        public string DecisionMessage;
        public float BaselineValFitness;
        public float BestValFitness;
        public float ImprovementMargin;
        public float AcceptMarginRequired;
        public TuningMetrics BaselineValMetrics;
        public TuningMetrics BestValMetrics;
        public FitnessBreakdown BaselineValBreakdown;
        public FitnessBreakdown BestValBreakdown;
        public float[] BaselineNormalizedGenome;
        public float[] BestNormalizedGenome;
        public List<TunedParamDiffEntry> ParamDiffs = new();
        public List<CemGenerationSummary> LearningCurve = new();
    }

    [Serializable]
    public sealed class BackupManifestData
    {
        public string BackupFolder;
        public string CreatedAtUtc;
        public List<string> OriginalAssetPaths = new();
        public List<string> BackupFileNames = new();
    }

    /// <summary>
    /// Editor & Batchmode Self-Play Tuning Runner (SPEC 6.4 - 6.7):
    /// - Batchmode entry: -executeMethod AIArena.Tuning.TuningRunner.Run -tuningConfig <path>
    /// - Disjoint S_train / S_val overfitting guard with AcceptMargin & 95% CI
    /// - Outputs TuningResult.json + human-readable tuning_report.md
    /// - Editor Menus: Create Configs, Run Quick Tuning, Apply Best (with diff & backup), Revert Last Apply.
    /// NEVER auto-applies results!
    /// </summary>
    public static class TuningRunner
    {
        public const string TuningConfigDir = "Assets/_Project/Configs/Tuning";
        public const string SpaceAssetPath = TuningConfigDir + "/TuningSpace.asset";
        public const string ObjectiveAssetPath = TuningConfigDir + "/TuningObjective.asset";
        public const string BackupsRootDir = "Assets/_Project/Configs/Backups";
        public const string DefaultOutputDir = "TuningOutputs";

        /// <summary>
        /// Batchmode CLI entry point (SPEC 6.4):
        /// Unity.exe -batchmode -nographics -projectPath &lt;path&gt; -executeMethod AIArena.Tuning.TuningRunner.Run -tuningConfig &lt;path&gt;
        /// </summary>
        public static void Run()
        {
            string cfgPath = GetCliArg("-tuningConfig");
            TuningRunConfigJson runCfg = (!string.IsNullOrEmpty(cfgPath) && File.Exists(cfgPath))
                ? JsonUtility.FromJson<TuningRunConfigJson>(File.ReadAllText(cfgPath))
                : new TuningRunConfigJson();

            var db = AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>("Assets/_Project/Configs/Game/GameDatabaseConfig.asset");
            EnsureDefaultTuningAssets(db, out var space, out var objective);
            var res = RunPipeline(db, space, objective, runCfg);
            Debug.Log($"[TuningRunner] Batchmode complete. Accepted={res.Accepted} | {res.DecisionMessage}");
        }

        [MenuItem("Tools/AI Arena/Tuning/1. Create Default Tuning Configs (Space + Objective)")]
        public static void MenuCreateDefaultConfigs()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>("Assets/_Project/Configs/Game/GameDatabaseConfig.asset");
            EnsureDefaultTuningAssets(db, out var space, out var obj);
            Debug.Log($"[Tuning] Ready: {SpaceAssetPath} ({space.GetEnabledParams().Count} params) & {ObjectiveAssetPath}");
        }

        [MenuItem("Tools/AI Arena/Tuning/2. Run Quick Self-Play Tuning (Editor Preview)")]
        public static void MenuRunQuickTuning()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>("Assets/_Project/Configs/Game/GameDatabaseConfig.asset");
            EnsureDefaultTuningAssets(db, out var space, out var obj);
            var quickCfg = new TuningRunConfigJson
            {
                OutputDirectory = DefaultOutputDir,
                PopulationSize = 10,
                Generations = 5,
                SectionsPerSeedPerScenario = 2,
                TrainSeeds = new[] { 10101, 20202, 30303 },
                ValSeeds = new[] { 70707, 80808, 90909, 11111 },
                ResumeFromCheckpoint = false
            };
            var res = RunPipeline(db, space, obj, quickCfg);
            Debug.Log($"[Tuning] Quick run finished -> {DefaultOutputDir}/tuning_report.md | Accepted={res.Accepted}: {res.DecisionMessage}");
        }

        [MenuItem("Tools/AI Arena/Tuning/3. Apply Best...")]
        public static void MenuApplyBest()
        {
            string resultPath = Path.Combine(DefaultOutputDir, "TuningResult.json");
            if (!File.Exists(resultPath))
            {
                EditorUtility.DisplayDialog("AI Arena Tuning", $"Không tìm thấy {resultPath}. Hãy chạy Self-Play Tuning trước.", "Đóng");
                return;
            }

            var result = JsonUtility.FromJson<TuningResultData>(File.ReadAllText(resultPath));
            var db = AssetDatabase.LoadAssetAtPath<GameDatabaseConfig>("Assets/_Project/Configs/Game/GameDatabaseConfig.asset");
            EnsureDefaultTuningAssets(db, out var space, out _);

            if (!space.ValidateSpace(out string valErr))
            {
                EditorUtility.DisplayDialog("AI Arena Tuning — Bị chặn", valErr, "Đóng");
                return;
            }

            var sb = new StringBuilder(512);
            sb.AppendLine($"Quyết định kiểm định S_val: {result.DecisionMessage}");
            sb.AppendLine($"Fitness: Baseline {result.BaselineValFitness:0.000} -> Best {result.BestValFitness:0.000}");
            sb.AppendLine();
            sb.AppendLine("Các tham số thay đổi đáng kể:");
            int shown = 0;
            for (int i = 0; i < result.ParamDiffs.Count && shown < 14; i++)
            {
                var d = result.ParamDiffs[i];
                if (Mathf.Abs(d.BestValue - d.BaselineValue) > 0.004f)
                {
                    sb.AppendLine($"• {d.Key}: {d.BaselineValue:0.00} -> {d.BestValue:0.00}");
                    shown++;
                }
            }
            sb.AppendLine();
            sb.AppendLine("Tất cả file config sẽ được sao lưu tự động trước khi ghi. Xác nhận áp dụng?");

            if (!EditorUtility.DisplayDialog("Xác nhận Áp dụng Tham số Tuning", sb.ToString(), "Sao lưu & Áp dụng", "Hủy"))
                return;

            if (ApplyResultWithBackup(db, space, result, BackupsRootDir, out string backupDir, out string err))
            {
                EditorUtility.DisplayDialog(
                    "Đã áp dụng thành công",
                    $"Đã sao lưu bản cũ vào:\n{backupDir}\n\nVui lòng chạy lại toàn bộ bộ test EditMode để xác nhận 100% PASS!",
                    "OK");
            }
            else
            {
                EditorUtility.DisplayDialog("Áp dụng thất bại", err, "Đóng");
            }
        }

        [MenuItem("Tools/AI Arena/Tuning/4. Revert Last Apply")]
        public static void MenuRevertLastApply()
        {
            if (RevertLastBackup(BackupsRootDir, out string restoredFolder, out string err))
            {
                EditorUtility.DisplayDialog("Đã khôi phục thành công", $"Đã hoàn tác config từ bản sao lưu:\n{restoredFolder}", "OK");
            }
            else
            {
                EditorUtility.DisplayDialog("Hoàn tác thất bại", err, "Đóng");
            }
        }

        public static void EnsureDefaultTuningAssets(GameDatabaseConfig db, out TuningSpaceSO space, out TuningObjectiveSO objective)
        {
            if (!Directory.Exists(TuningConfigDir)) Directory.CreateDirectory(TuningConfigDir);

            space = AssetDatabase.LoadAssetAtPath<TuningSpaceSO>(SpaceAssetPath);
            if (space == null)
            {
                space = ScriptableObject.CreateInstance<TuningSpaceSO>();
                space.PopulateDefault30Params(db);
                AssetDatabase.CreateAsset(space, SpaceAssetPath);
                EditorUtility.SetDirty(space);
            }
            else if (space.Params == null || space.Params.Count == 0)
            {
                space.PopulateDefault30Params(db);
                EditorUtility.SetDirty(space);
            }

            objective = AssetDatabase.LoadAssetAtPath<TuningObjectiveSO>(ObjectiveAssetPath);
            if (objective == null)
            {
                objective = ScriptableObject.CreateInstance<TuningObjectiveSO>();
                AssetDatabase.CreateAsset(objective, ObjectiveAssetPath);
                EditorUtility.SetDirty(objective);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Full end-to-end Tuning Pipeline: Throughput ETA -> Baseline -> CEM on S_train -> Top-3 Validation on S_val -> JSON & Markdown Report.
        /// </summary>
        public static TuningResultData RunPipeline(
            GameDatabaseConfig db,
            TuningSpaceSO space,
            TuningObjectiveSO objective,
            TuningRunConfigJson runCfg,
            Func<float[], int[], (TuningMetrics metrics, FitnessBreakdown breakdown)> customEvalOverride = null)
        {
            if (!space.ValidateSpace(out string valErr))
                throw new InvalidOperationException(valErr);

            runCfg ??= new TuningRunConfigJson();
            if (!Directory.Exists(runCfg.OutputDirectory)) Directory.CreateDirectory(runCfg.OutputDirectory);

            var enabledParams = space.GetEnabledParams();
            float[] baselineGenome = space.ExtractCurrentNormalizedGenome(db);

            var evalCfg = new SelfPlayEvalConfig
            {
                SectionsPerSeedPerScenario = Mathf.Max(1, runCfg.SectionsPerSeedPerScenario),
                TrainSeeds = runCfg.TrainSeeds,
                ValSeeds = runCfg.ValSeeds
            };

            // Measure real throughput & print ETA before launching full CEM (SPEC 6.4)
            if (customEvalOverride == null)
            {
                double rps = SelfPlayEvaluator.MeasureThroughputRoundsPerSecond(db);
                double estRoundsPerEval = evalCfg.SectionsPerSeedPerScenario * 6.5 * 3.0 * evalCfg.TrainSeeds.Length;
                double totalEstRounds = estRoundsPerEval * runCfg.PopulationSize * runCfg.Generations;
                double etaSec = totalEstRounds / Math.Max(1.0, rps);
                Debug.Log($"[TuningRunner] Throughput={rps:0.0} rounds/s | Est total={totalEstRounds:0} rounds | ETA={etaSec:0.0}s ({etaSec / 60.0:0.0} min)");
            }

            (TuningMetrics m, FitnessBreakdown b) EvalOnSeeds(float[] g, int[] seeds)
            {
                if (customEvalOverride != null) return customEvalOverride(g, seeds);
                var m = SelfPlayEvaluator.EvaluateGenome(db, space, objective, g, seeds, evalCfg, out var b);
                return (m, b);
            }

            // 1. Run CEM on S_train (with Common Random Numbers per generation & checkpointing)
            var cemCfg = new CemConfig
            {
                Dimensions = enabledParams.Count,
                PopulationSize = Mathf.Max(4, runCfg.PopulationSize),
                Generations = Mathf.Max(1, runCfg.Generations),
                EliteRatio = runCfg.EliteRatio,
                MasterSeed = runCfg.MasterSeed
            };
            string ckptPath = Path.Combine(runCfg.OutputDirectory, "cem_checkpoint.json");
            var opt = (runCfg.ResumeFromCheckpoint && File.Exists(ckptPath))
                ? CemOptimizer.ResumeFromFile(cemCfg, ckptPath)
                : new CemOptimizer(cemCfg, baselineGenome);

            opt.Run((genome, genIdx, commonSeed) =>
            {
                // Shift train seeds deterministically per generation while keeping them 100% identical across all candidates in genIdx (CRN!)
                var genSeeds = new int[evalCfg.TrainSeeds.Length];
                for (int i = 0; i < genSeeds.Length; i++) genSeeds[i] = unchecked(evalCfg.TrainSeeds[i] ^ (genIdx * 1009));
                var (_, b) = EvalOnSeeds(genome, genSeeds);
                return b.Fitness;
            }, checkpointPath: ckptPath);

            // 2. Disjoint Validation on S_val: evaluate Baseline + Top-3 CEM candidates (SPEC 6.5)
            var (baseValM, baseValB) = EvalOnSeeds(baselineGenome, evalCfg.ValSeeds);

            var topPool = new List<float[]>(4);
            if (opt.State.TopCandidates != null)
            {
                for (int i = 0; i < opt.State.TopCandidates.Count && topPool.Count < 3; i++)
                    topPool.Add(opt.State.TopCandidates[i].Genome);
            }
            if (topPool.Count == 0) topPool.Add(opt.State.BestGenome);

            float[] bestValGenome = baselineGenome;
            TuningMetrics bestValM = baseValM;
            FitnessBreakdown bestValB = baseValB;
            float bestValFit = float.NegativeInfinity;

            for (int i = 0; i < topPool.Count; i++)
            {
                var (vm, vb) = EvalOnSeeds(topPool[i], evalCfg.ValSeeds);
                if (!vb.Rejected && vb.Fitness > bestValFit)
                {
                    bestValFit = vb.Fitness;
                    bestValGenome = topPool[i];
                    bestValM = vm;
                    bestValB = vb;
                }
            }

            float improvement = bestValFit - baseValB.Fitness;
            bool accepted = !bestValB.Rejected && bestValFit >= baseValB.Fitness + objective.AcceptMargin;
            string decisionMsg = accepted
                ? $"CHẤP NHẬN: Vượt baseline trên S_val +{improvement:0.000} (>= biên {objective.AcceptMargin:0.000}) và thỏa mọi ràng buộc cứng."
                : $"Không có cải thiện đáng tin cậy trên S_val (chênh lệch {(bestValFit > -900f ? improvement.ToString("+0.000;-0.000") : "Bị loại ràng buộc cứng")} < biên {objective.AcceptMargin:0.000}). Giữ nguyên cấu hình hiện tại.";

            var result = new TuningResultData
            {
                TimestampUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture),
                Accepted = accepted,
                DecisionMessage = decisionMsg,
                BaselineValFitness = baseValB.Fitness,
                BestValFitness = bestValFit > -900f ? bestValFit : baseValB.Fitness,
                ImprovementMargin = improvement,
                AcceptMarginRequired = objective.AcceptMargin,
                BaselineValMetrics = baseValM,
                BestValMetrics = bestValM,
                BaselineValBreakdown = baseValB,
                BestValBreakdown = bestValB,
                BaselineNormalizedGenome = baselineGenome,
                BestNormalizedGenome = accepted ? bestValGenome : baselineGenome,
                LearningCurve = opt.State.History ?? new List<CemGenerationSummary>()
            };

            float[] baseRaw = space.DenormalizeGenome(baselineGenome);
            float[] bestRaw = space.DenormalizeGenome(bestValGenome);
            for (int i = 0; i < enabledParams.Count; i++)
            {
                var p = enabledParams[i];
                result.ParamDiffs.Add(new TunedParamDiffEntry
                {
                    Key = p.Key, Group = p.Group.ToString(), AssetPath = p.AssetPath, FieldPath = p.FieldPath,
                    BaselineValue = baseRaw[i], BestValue = bestRaw[i]
                });
            }

            // 3. Write TuningResult.json & tuning_report.md (SPEC 6.7)
            File.WriteAllText(Path.Combine(runCfg.OutputDirectory, "TuningResult.json"), JsonUtility.ToJson(result, true));
            File.WriteAllText(Path.Combine(runCfg.OutputDirectory, "tuning_report.md"), BuildMarkdownReport(result));
            return result;
        }

        public static bool ApplyResultWithBackup(
            GameDatabaseConfig db,
            TuningSpaceSO space,
            TuningResultData result,
            string backupsRoot,
            out string backupDir,
            out string error)
        {
            backupDir = string.Empty;
            error = string.Empty;

            if (db == null || space == null || result == null)
            {
                error = "Missing db, space, or result.";
                return false;
            }
            if (!space.ValidateSpace(out error)) return false;

            var enabled = space.GetEnabledParams();
            var touchedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < enabled.Count; i++)
            {
                if (!string.IsNullOrEmpty(enabled[i].AssetPath)) touchedPaths.Add(enabled[i].AssetPath);
            }

            // 1. Backup ALL touched .asset files into Backups/yyyyMMdd_HHmm/ (SPEC 6.6)
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            backupDir = Path.Combine(backupsRoot, stamp);
            Directory.CreateDirectory(backupDir);

            var manifest = new BackupManifestData
            {
                BackupFolder = backupDir,
                CreatedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
            };

            int idx = 0;
            foreach (string assetPath in touchedPaths)
            {
                if (!File.Exists(assetPath)) continue;
                string safeFile = $"{idx++}_{Path.GetFileName(assetPath)}";
                File.Copy(assetPath, Path.Combine(backupDir, safeFile), overwrite: true);
                manifest.OriginalAssetPaths.Add(assetPath);
                manifest.BackupFileNames.Add(safeFile);
            }
            File.WriteAllText(Path.Combine(backupDir, "backup_manifest.json"), JsonUtility.ToJson(manifest, true));

            // 2. Write new parameter values (clamped & frozen-checked!)
            if (!space.ApplyNormalizedGenome(db, result.BestNormalizedGenome, out error))
                return false;

            // Mark assets dirty & persist
            foreach (string assetPath in touchedPaths)
            {
                var obj = AssetDatabase.LoadMainAssetAtPath(assetPath);
                if (obj != null) EditorUtility.SetDirty(obj);
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            return true;
        }

        public static bool RevertLastBackup(string backupsRoot, out string restoredFolder, out string error)
        {
            restoredFolder = string.Empty;
            error = string.Empty;
            if (!Directory.Exists(backupsRoot))
            {
                error = $"Không có thư mục sao lưu tại {backupsRoot}.";
                return false;
            }

            string[] dirs = Directory.GetDirectories(backupsRoot);
            if (dirs.Length == 0)
            {
                error = "Chưa có bản sao lưu nào để hoàn tác.";
                return false;
            }
            Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
            string latest = dirs[dirs.Length - 1];
            string manifestPath = Path.Combine(latest, "backup_manifest.json");
            if (!File.Exists(manifestPath))
            {
                error = $"Thiếu backup_manifest.json trong {latest}.";
                return false;
            }

            var manifest = JsonUtility.FromJson<BackupManifestData>(File.ReadAllText(manifestPath));
            for (int i = 0; i < manifest.OriginalAssetPaths.Count; i++)
            {
                string src = Path.Combine(latest, manifest.BackupFileNames[i]);
                string dst = manifest.OriginalAssetPaths[i];
                if (File.Exists(src)) File.Copy(src, dst, overwrite: true);
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            restoredFolder = latest;
            return true;
        }

        public static string BuildMarkdownReport(TuningResultData r)
        {
            var sb = new StringBuilder(2048);
            sb.AppendLine("# Báo Cáo Tinh Chỉnh Self-Play (Part 6)");
            sb.AppendLine();
            sb.AppendLine($"- **Thời gian:** {r.TimestampUtc}");
            sb.AppendLine($"- **Kết luận kiểm định (`S_val`):** **{r.DecisionMessage}**");
            sb.AppendLine($"- **Fitness (`S_val`):** Baseline `{r.BaselineValFitness:0.000}` (±`{r.BaselineValMetrics.FitnessStdError * 1.96f:0.000}` CI95) → Best `{r.BestValFitness:0.000}` (±`{r.BestValMetrics.FitnessStdError * 1.96f:0.000}` CI95)");
            sb.AppendLine();

            sb.AppendLine("## 1. So sánh Baseline vs. Ứng viên Tốt nhất trên `S_val`");
            sb.AppendLine("| Chỉ số | Baseline | Tốt nhất (Best) | Chênh lệch |");
            sb.AppendLine("|---|---:|---:|---:|");
            void Row(string lbl, float a, float b, string fmt = "0.0", string unit = "")
            {
                sb.AppendLine($"| {lbl} | {a.ToString(fmt, CultureInfo.InvariantCulture)}{unit} | {b.ToString(fmt, CultureInfo.InvariantCulture)}{unit} | {(b - a).ToString("+" + fmt + ";-" + fmt, CultureInfo.InvariantCulture)}{unit} |");
            }
            var bm = r.BaselineValMetrics; var tm = r.BestValMetrics;
            Row("Mean DramaScore", bm.MeanDramaScore, tm.MeanDramaScore, "0.0", "/100");
            Row("BoringHiepRate", bm.BoringHiepRate * 100f, tm.BoringHiepRate * 100f, "0.0", "%");
            Row("AllianceRoundRate", bm.AllianceRoundRate * 100f, tm.AllianceRoundRate * 100f, "0.0", "%");
            Row("Betrayal / Alliance", bm.BetrayalPerAllianceRate * 100f, tm.BetrayalPerAllianceRate * 100f, "0.0", "%");
            Row("Min AI Signature Dist", bm.MinAiSignatureDistance, tm.MinAiSignatureDistance, "0.000");
            Row("Chiến Binh WR", bm.ClassWinRates[0] * 100f, tm.ClassWinRates[0] * 100f, "0.0", "%");
            Row("Pháp Sư WR", bm.ClassWinRates[1] * 100f, tm.ClassWinRates[1] * 100f, "0.0", "%");
            Row("Xạ Thủ WR", bm.ClassWinRates[2] * 100f, tm.ClassWinRates[2] * 100f, "0.0", "%");
            Row("Hiệp Sĩ WR", bm.ClassWinRates[3] * 100f, tm.ClassWinRates[3] * 100f, "0.0", "%");
            Row("Bíp WR", bm.AiWinRates[0] * 100f, tm.AiWinRates[0] * 100f, "0.0", "%");
            Row("Cọc WR", bm.AiWinRates[1] * 100f, tm.AiWinRates[1] * 100f, "0.0", "%");
            Row("Mưu WR", bm.AiWinRates[2] * 100f, tm.AiWinRates[2] * 100f, "0.0", "%");
            Row("Keo WR", bm.AiWinRates[3] * 100f, tm.AiWinRates[3] * 100f, "0.0", "%");
            sb.AppendLine();

            sb.AppendLine("## 2. Khác biệt Tham số (Baseline → Best)");
            sb.AppendLine("| Tham số | Nhóm | Cũ | Mới |");
            sb.AppendLine("|---|---|---:|---:|");
            for (int i = 0; i < r.ParamDiffs.Count; i++)
            {
                var d = r.ParamDiffs[i];
                sb.AppendLine($"| `{d.Key}` | {d.Group} | {d.BaselineValue:0.000} | {d.BestValue:0.000} |");
            }
            sb.AppendLine();

            sb.AppendLine("## 3. Đường cong học (CEM Learning Curve)");
            sb.AppendLine("| Thế hệ | Best Fitness | Elite Mean | Pop Mean | Mean σ |");
            sb.AppendLine("|---:|---:|---:|---:|---:|");
            for (int i = 0; i < r.LearningCurve.Count; i++)
            {
                var g = r.LearningCurve[i];
                sb.AppendLine($"| {g.Generation} | {g.BestFitness:0.000} | {g.EliteMeanFitness:0.000} | {g.PopulationMeanFitness:0.000} | {g.MeanSigma:0.000} |");
            }

            return sb.ToString();
        }

        private static string GetCliArg(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            }
            return null;
        }
    }
}
