using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using AIArena.Combat;
using AIArena.Data;
using AIArena.Performance;
using UnityEngine;

namespace AIArena.AI
{
    /// <summary>
    /// GPU Compute Shader Monte-Carlo tactical evaluator using reusable ComputeBuffers and cached managed arrays.
    /// Dispatches to GPU only when candidate count justifies PCIe overhead (>= MinGpuCandidateCount),
    /// and seamlessly falls back to CpuUtilityEvaluator on Eco (iGPU) or devices without Compute Shader support.
    /// </summary>
    public sealed class GpuMonteCarloEvaluator : ITacticalEvaluator, IDisposable
    {
        public const int MinGpuCandidateCount = 6;

        [StructLayout(LayoutKind.Sequential)]
        private struct CandidateInputGpu
        {
            public float actorHpRatio;
            public float targetHp;
            public float expectedDamage;
            public float expectedSelfHeal;
            public float targetShieldActive;
            public float targetShieldAbsorbed;
            public float targetShieldAttackers;
            public float targetIsChanneling;
            public float targetRoundWins;
            public float actorAggression;
            public float shieldRespectWeight;
            public float antiComboWeight;
            public float leaderFocusWeight;
            public float riskWeight;
            public float isAoeAction;
            public float baseHeuristicBonus;
        }

        private readonly ComputeShader _computeShader;
        private readonly CpuUtilityEvaluator _cpuFallback = new();
        private readonly int _kernelIndex = -1;

        private ComputeBuffer _inputBuffer;
        private ComputeBuffer _scoreBuffer;
        private CandidateInputGpu[] _cachedInputs = Array.Empty<CandidateInputGpu>();
        private float[] _cachedScores = Array.Empty<float>();
        private int _allocatedCapacity;
        private uint _seedCounter = 1337u;

        public string BackendName => CanRunOnGpu() ? "GPU Compute Monte-Carlo" : "CPU Fallback Utility";

        public GpuMonteCarloEvaluator(ComputeShader computeShader)
        {
            _computeShader = computeShader;
            if (_computeShader != null && SystemInfo.supportsComputeShaders)
            {
                try
                {
                    _kernelIndex = _computeShader.FindKernel("CSMain");
                }
                catch
                {
                    _kernelIndex = -1;
                }
            }
        }

        public bool CanRunOnGpu()
        {
            if (_computeShader == null || _kernelIndex < 0 || !SystemInfo.supportsComputeShaders)
            {
                return false;
            }

            if (GraphicsQualityController.HasInstance)
            {
                return GraphicsQualityController.Instance.IsGpuComputeAllowed;
            }

            return true;
        }

        public float[] EvaluateActions(
            HeroUnit actor,
            IReadOnlyList<CombatActionCommand> candidates,
            IReadOnlyList<HeroUnit> allUnits,
            AiPersistentProfile memory,
            AIPersonalityConfig personality)
        {
            if (candidates == null || candidates.Count == 0)
            {
                return Array.Empty<float>();
            }

            // Skip GPU dispatch for tiny branch counts (< 6) where PCIe readback costs more than CPU
            if (!CanRunOnGpu() || candidates.Count < MinGpuCandidateCount)
            {
                return _cpuFallback.EvaluateActions(actor, candidates, allUnits, memory, personality);
            }

            try
            {
                int count = candidates.Count;
                EnsureBuffers(count);

                var cpuBaseline = _cpuFallback.EvaluateActions(actor, candidates, allUnits, memory, personality);
                var weights = memory != null ? memory.Weights : new LearnedActionWeights();
                float aggr = personality != null ? personality.Aggressiveness : 0.5f;

                for (int i = 0; i < count; i++)
                {
                    float dmg = CpuUtilityEvaluator.EstimateActionDamage(actor, candidates[i], allUnits, out HeroUnit target, out float selfHeal, out bool isAoe);
                    bool nonDamageSkill = candidates[i].ActionType == CombatActionType.PaladinRaiseShield ||
                                          candidates[i].ActionType == CombatActionType.MageHealTarget ||
                                          candidates[i].ActionType == CombatActionType.PaladinHealTarget;

                    _cachedInputs[i] = new CandidateInputGpu
                    {
                        actorHpRatio = actor.HpRatio,
                        targetHp = target != null ? target.CurrentHp : 0f,
                        expectedDamage = dmg,
                        expectedSelfHeal = selfHeal,
                        targetShieldActive = (target != null && target.IsShieldActive) ? 1f : 0f,
                        targetShieldAbsorbed = target != null ? target.ShieldAbsorbedDamage : 0f,
                        targetShieldAttackers = target != null ? target.ShieldAttackerIds.Count : 0f,
                        targetIsChanneling = (target != null && target.IsChannelingCombo) ? 1f : 0f,
                        targetRoundWins = target != null ? target.RoundWins : 0f,
                        actorAggression = aggr,
                        shieldRespectWeight = weights.ShieldRespectWeight,
                        antiComboWeight = weights.AntiComboWeight,
                        leaderFocusWeight = weights.LeaderFocusWeight,
                        riskWeight = weights.RiskTakingWeight,
                        isAoeAction = isAoe ? 1f : 0f,
                        baseHeuristicBonus = nonDamageSkill ? cpuBaseline[i] : cpuBaseline[i] * 0.25f
                    };
                }

                int rollouts = GraphicsQualityController.HasInstance
                    ? Mathf.Max(32, GraphicsQualityController.Instance.ActivePreset.GpuRolloutCount)
                    : 128;

                _inputBuffer.SetData(_cachedInputs, 0, 0, count);
                _computeShader.SetBuffer(_kernelIndex, "_Candidates", _inputBuffer);
                _computeShader.SetBuffer(_kernelIndex, "_Scores", _scoreBuffer);
                _computeShader.SetInt("_CandidateCount", count);
                _computeShader.SetInt("_RolloutsPerCandidate", rollouts);
                _computeShader.SetInt("_Seed", unchecked((int)(++_seedCounter * 2654435761u)));

                int groups = Mathf.CeilToInt(count / 64f);
                _computeShader.Dispatch(_kernelIndex, Mathf.Max(1, groups), 1, 1);

                _scoreBuffer.GetData(_cachedScores, 0, 0, count);
                return _cachedScores;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GpuMonteCarloEvaluator] Compute fallback to CPU: {ex.Message}");
                return _cpuFallback.EvaluateActions(actor, candidates, allUnits, memory, personality);
            }
        }

        private void EnsureBuffers(int requiredCount)
        {
            if (_allocatedCapacity >= requiredCount && _inputBuffer != null && _scoreBuffer != null)
            {
                return;
            }

            ReleaseBuffers();
            _allocatedCapacity = Mathf.NextPowerOfTwo(Mathf.Max(16, requiredCount));
            _cachedInputs = new CandidateInputGpu[_allocatedCapacity];
            _cachedScores = new float[_allocatedCapacity];
            _inputBuffer = new ComputeBuffer(_allocatedCapacity, Marshal.SizeOf<CandidateInputGpu>());
            _scoreBuffer = new ComputeBuffer(_allocatedCapacity, sizeof(float));
        }

        private void ReleaseBuffers()
        {
            _inputBuffer?.Release();
            _scoreBuffer?.Release();
            _inputBuffer = null;
            _scoreBuffer = null;
            _allocatedCapacity = 0;
        }

        public void Dispose()
        {
            ReleaseBuffers();
        }
    }
}
