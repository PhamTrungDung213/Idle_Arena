using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AIArena.Tuning
{
    [Serializable]
    public sealed class CemConfig
    {
        public int Dimensions = 8;
        public int PopulationSize = 24;
        public int Generations = 30;
        public float EliteRatio = 0.25f;
        public float SmoothingAlpha = 0.70f;
        public float InitialSigma = 0.22f;
        public float MinSigma = 0.04f;
        public int StallRestartGenerations = 6;
        public int MasterSeed = 202606;
    }

    [Serializable]
    public sealed class CemCandidateRecord
    {
        public float[] Genome;
        public float Fitness;
    }

    [Serializable]
    public sealed class CemGenerationSummary
    {
        public int Generation;
        public float BestFitness;
        public float EliteMeanFitness;
        public float PopulationMeanFitness;
        public float MeanSigma;
    }

    /// <summary>
    /// Full serializable checkpoint state for exact bit-identical resume (SPEC 6.4 & 6.8 #2).
    /// </summary>
    [Serializable]
    public sealed class CemCheckpointData
    {
        public int CompletedGenerations;
        public int Dimensions;
        public ulong RngState;
        public float[] Mean;
        public float[] Sigma;
        public float[] BestGenome;
        public float BestFitness = float.NegativeInfinity;
        public int StallCounter;
        public List<CemCandidateRecord> TopCandidates = new();
        public List<CemGenerationSummary> History = new();
    }

    /// <summary>
    /// Deterministic Cross-Entropy Method (CEM) on [0, 1]^d (SPEC 6.4):
    /// - Diagonal Gaussian sampling with exact xorshift64* state serialization (100% bit-identical checkpoint resume!)
    /// - Elite selection (25%), smoothed mean/sigma updates, sigma_min floor, stall restart
    /// - Common Random Numbers: generation index + MasterSeed passed to evaluator so all candidates in a gen share seeds.
    /// </summary>
    public sealed class CemOptimizer
    {
        public CemConfig Config { get; }
        public CemCheckpointData State { get; private set; }

        public CemOptimizer(CemConfig config, float[] initialMean = null)
        {
            Config = config ?? new CemConfig();
            int d = Mathf.Max(1, Config.Dimensions);
            State = new CemCheckpointData
            {
                CompletedGenerations = 0,
                Dimensions = d,
                RngState = SplitMix64((ulong)(uint)Config.MasterSeed + 0x9E3779B97F4A7C15UL),
                Mean = new float[d],
                Sigma = new float[d],
                BestGenome = new float[d],
                BestFitness = float.NegativeInfinity,
                StallCounter = 0
            };

            for (int i = 0; i < d; i++)
            {
                State.Mean[i] = (initialMean != null && i < initialMean.Length) ? Mathf.Clamp01(initialMean[i]) : 0.5f;
                State.Sigma[i] = Mathf.Max(Config.MinSigma, Config.InitialSigma);
                State.BestGenome[i] = State.Mean[i];
            }
        }

        public static CemOptimizer ResumeFromJson(CemConfig config, string json)
        {
            var loaded = JsonUtility.FromJson<CemCheckpointData>(json);
            var opt = new CemOptimizer(config);
            if (loaded != null && loaded.Dimensions == config.Dimensions && loaded.Mean != null && loaded.Mean.Length == config.Dimensions)
            {
                opt.State = loaded;
                if (opt.State.TopCandidates == null) opt.State.TopCandidates = new List<CemCandidateRecord>();
                if (opt.State.History == null) opt.State.History = new List<CemGenerationSummary>();
            }
            return opt;
        }

        public static CemOptimizer ResumeFromFile(CemConfig config, string checkpointPath)
        {
            return File.Exists(checkpointPath)
                ? ResumeFromJson(config, File.ReadAllText(checkpointPath))
                : new CemOptimizer(config);
        }

        public string SaveToJson() => JsonUtility.ToJson(State, prettyPrint: true);

        public void SaveToFile(string checkpointPath)
        {
            if (string.IsNullOrEmpty(checkpointPath)) return;
            string dir = Path.GetDirectoryName(checkpointPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(checkpointPath, SaveToJson());
        }

        /// <summary>
        /// Runs from State.CompletedGenerations up to maxGenerations (or Config.Generations).
        /// Evaluator receives (genome01, generationIndex, commonGenerationSeed).
        /// </summary>
        public CemCheckpointData Run(
            Func<float[], int, int, float> evaluator,
            string checkpointPath = null,
            int maxGenerationsOverride = -1,
            Action<CemGenerationSummary> onGenerationDone = null)
        {
            if (evaluator == null) throw new ArgumentNullException(nameof(evaluator));
            int targetGens = maxGenerationsOverride > 0 ? Mathf.Min(maxGenerationsOverride, Config.Generations) : Config.Generations;
            int popSize = Mathf.Max(4, Config.PopulationSize);
            int eliteCount = Mathf.Clamp(Mathf.RoundToInt(popSize * Config.EliteRatio), 2, popSize);
            int d = State.Dimensions;

            while (State.CompletedGenerations < targetGens)
            {
                int gen = State.CompletedGenerations;
                // Common Random Numbers seed shared across EVERY candidate in this generation!
                int commonGenSeed = unchecked(Config.MasterSeed * 397 ^ (gen * 7919 + 17));

                var pop = new List<CemCandidateRecord>(popSize);
                float sumFit = 0f;

                for (int i = 0; i < popSize; i++)
                {
                    var g = new float[d];
                    for (int j = 0; j < d; j++)
                    {
                        float z = NextGaussian();
                        g[j] = Mathf.Clamp01(State.Mean[j] + State.Sigma[j] * z);
                    }
                    float fit = evaluator(g, gen, commonGenSeed);
                    if (float.IsNaN(fit) || float.IsInfinity(fit)) fit = -1000f;
                    pop.Add(new CemCandidateRecord { Genome = g, Fitness = fit });
                    sumFit += fit;
                }

                // Sort descending by Fitness (deterministic tiebreak by index via stable loop)
                pop.Sort((a, b) => b.Fitness.CompareTo(a.Fitness));

                float eliteSum = 0f;
                var newMean = new float[d];
                for (int e = 0; e < eliteCount; e++)
                {
                    eliteSum += pop[e].Fitness;
                    for (int j = 0; j < d; j++) newMean[j] += pop[e].Genome[j];
                }
                for (int j = 0; j < d; j++) newMean[j] /= eliteCount;

                var newSigma = new float[d];
                for (int e = 0; e < eliteCount; e++)
                {
                    for (int j = 0; j < d; j++)
                    {
                        float diff = pop[e].Genome[j] - newMean[j];
                        newSigma[j] += diff * diff;
                    }
                }
                for (int j = 0; j < d; j++) newSigma[j] = Mathf.Sqrt(newSigma[j] / eliteCount);

                // Smooth update + sigma_min floor
                float alpha = Mathf.Clamp(Config.SmoothingAlpha, 0.1f, 1.0f);
                float sigmaSum = 0f;
                for (int j = 0; j < d; j++)
                {
                    State.Mean[j] = Mathf.Clamp01(alpha * newMean[j] + (1f - alpha) * State.Mean[j]);
                    State.Sigma[j] = Mathf.Max(Config.MinSigma, alpha * newSigma[j] + (1f - alpha) * State.Sigma[j]);
                    sigmaSum += State.Sigma[j];
                }

                // Track best + top-5 distinct archive
                if (pop[0].Fitness > State.BestFitness + 1e-6f)
                {
                    State.BestFitness = pop[0].Fitness;
                    Array.Copy(pop[0].Genome, State.BestGenome, d);
                    State.StallCounter = 0;
                }
                else
                {
                    State.StallCounter++;
                }

                MergeTopCandidates(pop[0]);
                if (pop.Count > 1) MergeTopCandidates(pop[1]);

                // Stall restart: re-expand sigma gently around BestGenome so search escapes local traps!
                if (Config.StallRestartGenerations > 0 && State.StallCounter >= Config.StallRestartGenerations)
                {
                    State.StallCounter = 0;
                    for (int j = 0; j < d; j++)
                    {
                        State.Mean[j] = State.BestGenome[j];
                        State.Sigma[j] = Mathf.Max(Config.InitialSigma * 0.75f, Config.MinSigma * 2f);
                    }
                }

                var summary = new CemGenerationSummary
                {
                    Generation = gen + 1,
                    BestFitness = State.BestFitness,
                    EliteMeanFitness = eliteSum / eliteCount,
                    PopulationMeanFitness = sumFit / popSize,
                    MeanSigma = sigmaSum / d
                };
                State.History.Add(summary);
                State.CompletedGenerations++;

                if (!string.IsNullOrEmpty(checkpointPath)) SaveToFile(checkpointPath);
                onGenerationDone?.Invoke(summary);
            }

            return State;
        }

        private void MergeTopCandidates(CemCandidateRecord cand)
        {
            if (cand?.Genome == null) return;
            // Avoid near-identical duplicates in top archive
            for (int i = 0; i < State.TopCandidates.Count; i++)
            {
                if (GenomeDistance(State.TopCandidates[i].Genome, cand.Genome) < 0.025f)
                {
                    if (cand.Fitness > State.TopCandidates[i].Fitness)
                    {
                        State.TopCandidates[i] = CloneRecord(cand);
                    }
                    State.TopCandidates.Sort((a, b) => b.Fitness.CompareTo(a.Fitness));
                    return;
                }
            }
            State.TopCandidates.Add(CloneRecord(cand));
            State.TopCandidates.Sort((a, b) => b.Fitness.CompareTo(a.Fitness));
            while (State.TopCandidates.Count > 5) State.TopCandidates.RemoveAt(State.TopCandidates.Count - 1);
        }

        private static CemCandidateRecord CloneRecord(CemCandidateRecord r)
        {
            var copy = new float[r.Genome.Length];
            Array.Copy(r.Genome, copy, copy.Length);
            return new CemCandidateRecord { Genome = copy, Fitness = r.Fitness };
        }

        private static float GenomeDistance(float[] a, float[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return 1f;
            float sum = 0f;
            for (int i = 0; i < a.Length; i++) { float d = a[i] - b[i]; sum += d * d; }
            return Mathf.Sqrt(sum / a.Length);
        }

        // Exact serializable xorshift64* + Box-Muller Gaussian (100% deterministic & bit-identical across checkpoint resumes!)
        private double NextUniform01()
        {
            ulong x = State.RngState;
            if (x == 0) x = 0x9E3779B97F4A7C15UL;
            x ^= x >> 12;
            x ^= x << 25;
            x ^= x >> 27;
            State.RngState = x;
            ulong val = x * 2685821657736338717UL;
            return ((val >> 11) * (1.0 / (1UL << 53)));
        }

        private float NextGaussian()
        {
            double u1 = Math.Max(1e-12, NextUniform01());
            double u2 = NextUniform01();
            double mag = Math.Sqrt(-2.0 * Math.Log(u1));
            return (float)(mag * Math.Cos(2.0 * Math.PI * u2));
        }

        private static ulong SplitMix64(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
}
