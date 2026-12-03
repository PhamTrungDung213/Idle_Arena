using System;
using UnityEngine;

namespace AIArena.Tuning
{
    [Serializable]
    public sealed class TuningMetrics
    {
        public int TotalRounds;
        public int MaxTurnLimitHits;
        public int HardStallHits; // > 1.5 * MaxTurns
        public bool HasExceptionOrInvalidParam;

        public float[] ClassWinRates = new float[4]; // [War, Mage, Arc, Pal]
        public float[] AiWinRates = new float[4];    // [Bip, Coc, Muu, Keo]

        public float MeanDramaScore;                 // 0..100
        public float DramaScoreP10;                  // 0..100
        public float BoringHiepRate;                 // 0..1
        public float AllianceRoundRate;              // 0..1
        public float BetrayalPerAllianceRate;        // 0..1

        /// <summary>Flattened 4x8 Behavioral Signature matrix (4 AIs x 8 normalized features).</summary>
        public float[] BehaviorSignaturesFlat = new float[32];
        public float MinAiSignatureDistance;

        // Validation confidence interval across seeds
        public float MeanFitnessAcrossSeeds;
        public float FitnessStdError;
    }

    [Serializable]
    public struct FitnessBreakdown
    {
        public bool Rejected;
        public string RejectReason;
        public float Fitness;
        public float DramaTerm;
        public float BorePenalty;
        public float BalancePenalty;
        public float AiParityPenalty;
        public float HomogeneityPenalty;
        public float DiplomacyPenalty;
    }

    /// <summary>
    /// Editor-only multi-objective Fitness configuration (SPEC 6.3).
    /// Prioritizes: zero balance violation > high Drama & low BoringHiepRate > AI parity, distinctness & diplomacy band.
    /// </summary>
    [CreateAssetMenu(fileName = "TuningObjective", menuName = "AI Arena/Tuning/Tuning Objective (Editor Only)")]
    public sealed class TuningObjectiveSO : ScriptableObject
    {
        [Header("Fitness Weights (Priority: Balance > Drama > Rest)")]
        public float WeightDrama = 1.00f;
        public float WeightBore = 1.15f;
        public float WeightBalance = 4.50f;
        public float WeightAiParity = 1.50f;
        public float WeightIdentity = 1.60f;
        public float WeightDiplomacy = 1.25f;

        [Header("Soft Target Bands")]
        public float ClassBalanceTolerance = 0.03f;       // +/- 3pp around 25%
        public float AiParityTolerance = 0.05f;           // +/- 5pp around 25%
        public float MinAiSignatureDistance = 0.14f;      // Minimum L2 distance between any two AIs
        public float AllianceRateMin = 0.30f;
        public float AllianceRateMax = 0.80f;
        public float BetrayalRateMin = 0.15f;
        public float BetrayalRateMax = 0.50f;

        [Header("Hard Constraints (Immediate Rejection)")]
        public float HardClassMinWinRate = 0.12f;
        public float HardClassMaxWinRate = 0.40f;

        [Header("Overfitting Validation (SPEC 6.5)")]
        public float AcceptMargin = 0.015f;

        public float EvaluateFitness(TuningMetrics m, out FitnessBreakdown b)
        {
            b = default;
            if (m == null)
            {
                b.Rejected = true;
                b.RejectReason = "Null metrics";
                b.Fitness = -1000f;
                return b.Fitness;
            }

            // 1. Hard constraints (SPEC 6.3)
            if (m.HasExceptionOrInvalidParam)
            {
                b.Rejected = true; b.RejectReason = "Exception or NaN/out-of-bounds parameter"; b.Fitness = -1000f; return b.Fitness;
            }
            if (m.HardStallHits > 0)
            {
                b.Rejected = true; b.RejectReason = $"Hard stall (> 1.5x MaxTurns): {m.HardStallHits}"; b.Fitness = -1000f; return b.Fitness;
            }
            if (m.TotalRounds <= 0)
            {
                b.Rejected = true; b.RejectReason = "Zero rounds simulated"; b.Fitness = -1000f; return b.Fitness;
            }
            for (int c = 0; c < 4; c++)
            {
                float wr = m.ClassWinRates != null && c < m.ClassWinRates.Length ? m.ClassWinRates[c] : 0f;
                if (float.IsNaN(wr) || wr < HardClassMinWinRate || wr > HardClassMaxWinRate)
                {
                    b.Rejected = true;
                    b.RejectReason = $"Hard class balance violated (class[{c}]={wr * 100f:0.1}% outside [{HardClassMinWinRate * 100f:0}%, {HardClassMaxWinRate * 100f:0}%])";
                    b.Fitness = -1000f;
                    return b.Fitness;
                }
            }

            // 2. Soft terms
            b.DramaTerm = WeightDrama * Mathf.Clamp01(m.MeanDramaScore / 100f);
            b.BorePenalty = WeightBore * Mathf.Clamp01(m.BoringHiepRate);

            // Balance penalty (excess deviation beyond +/- ClassBalanceTolerance from 0.25)
            float balPen = 0f;
            for (int c = 0; c < 4; c++)
            {
                float dev = Mathf.Abs(m.ClassWinRates[c] - 0.25f);
                if (dev > ClassBalanceTolerance) balPen += (dev - ClassBalanceTolerance);
            }
            b.BalancePenalty = WeightBalance * balPen;

            // AI parity penalty (excess deviation beyond +/- AiParityTolerance from 0.25)
            float aiPen = 0f;
            for (int a = 0; a < 4; a++)
            {
                float dev = Mathf.Abs(m.AiWinRates[a] - 0.25f);
                if (dev > AiParityTolerance) aiPen += (dev - AiParityTolerance);
            }
            b.AiParityPenalty = WeightAiParity * aiPen;

            // Behavioral homogeneity penalty (keeps all 4 AIs distinct!)
            float homPen = m.MinAiSignatureDistance < MinAiSignatureDistance
                ? (MinAiSignatureDistance - m.MinAiSignatureDistance) / Mathf.Max(0.05f, MinAiSignatureDistance)
                : 0f;
            b.HomogeneityPenalty = WeightIdentity * homPen;

            // Diplomacy band penalty (Alliance 30-80%, Betrayal 15-50%)
            float dipPen = 0f;
            if (m.AllianceRoundRate < AllianceRateMin) dipPen += (AllianceRateMin - m.AllianceRoundRate);
            else if (m.AllianceRoundRate > AllianceRateMax) dipPen += (m.AllianceRoundRate - AllianceRateMax);

            if (m.BetrayalPerAllianceRate < BetrayalRateMin) dipPen += (BetrayalRateMin - m.BetrayalPerAllianceRate) * 0.75f;
            else if (m.BetrayalPerAllianceRate > BetrayalRateMax) dipPen += (m.BetrayalPerAllianceRate - BetrayalRateMax) * 0.75f;
            b.DiplomacyPenalty = WeightDiplomacy * dipPen;

            b.Fitness = b.DramaTerm - b.BorePenalty - b.BalancePenalty - b.AiParityPenalty - b.HomogeneityPenalty - b.DiplomacyPenalty;
            return b.Fitness;
        }

        public static float ComputeMinPairwiseSignatureDistance(float[] flatSignatures4x8)
        {
            if (flatSignatures4x8 == null || flatSignatures4x8.Length < 32) return 0f;
            float minDist = float.MaxValue;
            for (int a = 0; a < 4; a++)
            {
                for (int b = a + 1; b < 4; b++)
                {
                    float sumSq = 0f;
                    for (int k = 0; k < 8; k++)
                    {
                        float d = flatSignatures4x8[a * 8 + k] - flatSignatures4x8[b * 8 + k];
                        sumSq += d * d;
                    }
                    float dist = Mathf.Sqrt(sumSq / 8f);
                    if (dist < minDist) minDist = dist;
                }
            }
            return minDist == float.MaxValue ? 0f : minDist;
        }
    }
}
