using System;
using UnityEngine;

namespace AIArena.AI.OpponentModel
{
    /// <summary>
    /// Fixed-size enum of public behavioral features observed about an opponent.
    /// Zero allocations when indexed into OpponentBehaviorModel.Slots[].
    /// </summary>
    public enum OpponentFeature
    {
        // Target selection (combat attacks)
        HitLowestHp = 0,
        HitLeader = 1,
        Revenge = 2,
        HitMe = 3,
        FocusFire = 4,

        // Combat action style
        UseSkill = 5,
        Defend = 6,
        SkillWhenLowHp = 7,

        // Economy & Trade (strictly public / revealed only)
        OfferTrade = 8,
        AcceptTrade = 9,
        SellItem = 10,
        Deceive = 11,

        // Diplomacy (Part 2 public events)
        ProposePact = 12,
        AcceptPact = 13,
        HonorPact = 14,
        Betray = 15,

        // Contextual timing buckets (fallback to Betray when samples < MinSamplesForContext)
        BetrayWhen3Alive = 16,
        BetrayWhenEnemyLow = 17,

        Count = 18
    }

    [Serializable]
    public struct BetaEstimate
    {
        public float Alpha;
        public float Beta;

        public float EffectiveSamples => Mathf.Max(0f, Alpha) + Mathf.Max(0f, Beta);

        public float Mean
        {
            get
            {
                float n = EffectiveSamples;
                return n > 0.0001f ? Mathf.Clamp01(Alpha / n) : 0.5f;
            }
        }

        public float Confidence(float k)
        {
            float n = EffectiveSamples;
            if (n <= 0.0001f) return 0f;
            return Mathf.Clamp01(n / (n + Mathf.Max(0.5f, k)));
        }

        public void Observe(bool positive, float weight, float maxEffectiveSamples)
        {
            if (weight <= 0f) return;
            if (positive) Alpha += weight;
            else Beta += weight;

            float total = Alpha + Beta;
            if (maxEffectiveSamples > 1f && total > maxEffectiveSamples)
            {
                float scale = maxEffectiveSamples / total;
                Alpha *= scale;
                Beta *= scale;
            }
        }

        public void Decay(float factor)
        {
            float f = Mathf.Clamp01(factor);
            Alpha *= f;
            Beta *= f;
        }
    }

    /// <summary>
    /// Persisted decaying-Beta behavioral model of one opponent inside AIMemoryStore.OpponentRecord.
    /// Uses a fixed-size array (18 slots) so hot-path updates allocate 0 bytes.
    /// </summary>
    [Serializable]
    public sealed class OpponentBehaviorModel
    {
        public const int SlotCount = (int)OpponentFeature.Count;

        public BetaEstimate[] Slots = new BetaEstimate[SlotCount];

        // Self-calibration stats (Brier skill score vs uniform random baseline)
        public float BrierSkillEma;
        public float AccuracyPercentEma = 0.333f;
        public int PredictionsEvaluated;

        // UI & Milestone bookkeeping (prevents spam in InnerThought & CoreMilestones)
        public int LastInsightThoughtRound = -99;
        public int LastHeadlineFeature = -1;
        public float LastHeadlineMean = 0.5f;
        public bool HasNominatedCoreMilestone;

        public void EnsureInitialized()
        {
            if (Slots == null || Slots.Length != SlotCount)
            {
                var next = new BetaEstimate[SlotCount];
                if (Slots != null)
                {
                    int copy = Mathf.Min(Slots.Length, SlotCount);
                    for (int i = 0; i < copy; i++) next[i] = Slots[i];
                }
                Slots = next;
            }
        }

        public void Observe(OpponentFeature feature, bool positive, float maxSamples, float weight = 1f)
        {
            EnsureInitialized();
            int idx = (int)feature;
            if (idx >= 0 && idx < Slots.Length)
            {
                Slots[idx].Observe(positive, weight, maxSamples);
            }
        }

        public float GetMean(OpponentFeature feature, float prior = 0.5f)
        {
            EnsureInitialized();
            int idx = (int)feature;
            if (idx < 0 || idx >= Slots.Length) return prior;
            return Slots[idx].EffectiveSamples > 0.0001f ? Slots[idx].Mean : prior;
        }

        public float GetConfidence(OpponentFeature feature, float k)
        {
            EnsureInitialized();
            int idx = (int)feature;
            if (idx < 0 || idx >= Slots.Length) return 0f;
            return Slots[idx].Confidence(k);
        }

        public float GetSamples(OpponentFeature feature)
        {
            EnsureInitialized();
            int idx = (int)feature;
            if (idx < 0 || idx >= Slots.Length) return 0f;
            return Slots[idx].EffectiveSamples;
        }

        /// <summary>
        /// Contextual estimate with automatic fallback to unconditional feature when samples &lt; minContextSamples.
        /// </summary>
        public float GetContextualMean(OpponentFeature contextFeature, OpponentFeature fallbackFeature, float minContextSamples, float prior = 0.5f)
        {
            EnsureInitialized();
            int cIdx = (int)contextFeature;
            if (cIdx >= 0 && cIdx < Slots.Length && Slots[cIdx].EffectiveSamples >= minContextSamples)
            {
                return Slots[cIdx].Mean;
            }
            return GetMean(fallbackFeature, prior);
        }

        public float GetOverallCombatConfidence(float k)
        {
            EnsureInitialized();
            float n = Slots[(int)OpponentFeature.HitLowestHp].EffectiveSamples
                      + Slots[(int)OpponentFeature.HitLeader].EffectiveSamples
                      + Slots[(int)OpponentFeature.Revenge].EffectiveSamples
                      + Slots[(int)OpponentFeature.UseSkill].EffectiveSamples;
            float avgN = n * 0.25f;
            return avgN > 0.0001f ? Mathf.Clamp01(avgN / (avgN + Mathf.Max(0.5f, k))) : 0f;
        }

        public void DecayAll(float factor)
        {
            EnsureInitialized();
            for (int i = 0; i < Slots.Length; i++)
            {
                Slots[i].Decay(factor);
            }
        }

        public void ApplyRuleChange(float confidenceDecay)
        {
            float retain = Mathf.Clamp(1f - Mathf.Clamp01(confidenceDecay), 0.10f, 1.0f);
            DecayAll(retain);
            // Relax calibration trust smoothly so AI re-verifies accuracy under new season rules
            BrierSkillEma *= retain;
            PredictionsEvaluated = Mathf.Max(0, Mathf.RoundToInt(PredictionsEvaluated * retain));
        }

        public void RecordPredictionEvaluation(float brierSkill, bool hitTopPick, float emaAlpha)
        {
            float a = Mathf.Clamp(emaAlpha, 0.02f, 0.50f);
            if (PredictionsEvaluated <= 0)
            {
                BrierSkillEma = brierSkill;
                AccuracyPercentEma = hitTopPick ? 1f : 0f;
            }
            else
            {
                BrierSkillEma = Mathf.Lerp(BrierSkillEma, brierSkill, a);
                AccuracyPercentEma = Mathf.Lerp(AccuracyPercentEma, hitTopPick ? 1f : 0f, a);
            }
            PredictionsEvaluated++;
        }

        public float ComputeModelTrust(int minPredictions, float saturationSkill)
        {
            if (PredictionsEvaluated < Mathf.Max(1, minPredictions))
            {
                // Ramp up gently while gathering initial verification predictions (avoids dead-start lock)
                float warmup = (float)PredictionsEvaluated / Mathf.Max(1, minPredictions);
                return BrierSkillEma > 0.01f ? Mathf.Clamp01(BrierSkillEma / Mathf.Max(0.05f, saturationSkill)) * (0.4f + 0.6f * warmup) : 0.35f * warmup;
            }

            if (BrierSkillEma <= 0.005f) return 0f; // Worse than or equal to uniform random -> shut off!
            return Mathf.Clamp01(BrierSkillEma / Mathf.Max(0.05f, saturationSkill));
        }
    }

    /// <summary>
    /// Zero-allocation value-type prediction of one opponent's next turn behavior.
    /// </summary>
    public readonly struct PredictedBehavior
    {
        public readonly bool IsValid;
        public readonly int ObserverAiId;
        public readonly int OpponentAiId;
        public readonly float TargetProb0;
        public readonly float TargetProb1;
        public readonly float TargetProb2;
        public readonly float TargetProb3;
        public readonly float PAttackMe;
        public readonly float PBetray;
        public readonly float PHonestTrade;
        public readonly float Confidence;
        public readonly float ModelTrust;

        public PredictedBehavior(
            bool isValid, int observerAiId, int opponentAiId,
            float p0, float p1, float p2, float p3,
            float pAttackMe, float pBetray, float pHonestTrade,
            float confidence, float modelTrust)
        {
            IsValid = isValid;
            ObserverAiId = observerAiId;
            OpponentAiId = opponentAiId;
            TargetProb0 = p0;
            TargetProb1 = p1;
            TargetProb2 = p2;
            TargetProb3 = p3;
            PAttackMe = pAttackMe;
            PBetray = pBetray;
            PHonestTrade = pHonestTrade;
            Confidence = confidence;
            ModelTrust = modelTrust;
        }

        public float GetTargetProb(int targetAiId) => targetAiId switch
        {
            0 => TargetProb0,
            1 => TargetProb1,
            2 => TargetProb2,
            3 => TargetProb3,
            _ => 0f
        };

        public int GetMostLikelyTargetAiId()
        {
            int best = 0;
            float bestP = TargetProb0;
            if (TargetProb1 > bestP) { bestP = TargetProb1; best = 1; }
            if (TargetProb2 > bestP) { bestP = TargetProb2; best = 2; }
            if (TargetProb3 > bestP) { best = 3; }
            return best;
        }

        public static PredictedBehavior Neutral(int observerId, int opponentId, float p0, float p1, float p2, float p3)
        {
            float pMe = observerId switch { 0 => p0, 1 => p1, 2 => p2, 3 => p3, _ => 0f };
            return new PredictedBehavior(true, observerId, opponentId, p0, p1, p2, p3, pMe, 0.25f, 0.75f, 0f, 0f);
        }
    }
}
