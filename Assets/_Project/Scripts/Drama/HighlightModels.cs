using System;
using System.Collections.Generic;
using AIArena.Combat;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Drama
{
    [Serializable]
    public sealed class HighlightEvent
    {
        public HighlightType Type;
        public int Section;
        public int Round;
        public int Turn;
        public int ActorAiId = -1;
        public string ActorName = string.Empty;
        public int TargetAiId = -1;
        public string TargetName = string.Empty;
        public string ClassName = string.Empty;
        public int NumericValue;
        public int RepeatCount = 1;
        public float RawScore;
        public float FinalScore;
        public string TemplateCode = string.Empty;
        public string CommentaryText = string.Empty;

        public int StarRating => FinalScore >= 82f ? 5
            : (FinalScore >= 66f ? 4
            : (FinalScore >= 48f ? 3
            : (FinalScore >= 30f ? 2 : 1)));
    }

    public struct HighlightTriggeredEvent
    {
        public HighlightEvent Highlight;
        public bool IsStinger;
    }

    public struct CommentaryBroadcastEvent
    {
        public HighlightType HighlightType;
        public float Score;
        public string Text;
        public bool IsInterrupt;
    }

    [Serializable]
    public sealed class RivalryPairRecord
    {
        public int AiA;
        public int AiB;
        public int KillsAOnB;
        public int KillsBOnA;
        public int Betrayals;
        public int Revenges;
        public int HeadToHeadFinishes;

        public int TotalIntensityScore => KillsAOnB + KillsBOnA + Betrayals * 3 + Revenges * 2 + HeadToHeadFinishes;

        public int GetTier(HighlightAndCommentaryConfigSO cfg)
        {
            int s = TotalIntensityScore;
            int t1 = cfg != null ? cfg.RivalryTier1Score : 2;
            int t2 = cfg != null ? cfg.RivalryTier2Score : 5;
            int t3 = cfg != null ? cfg.RivalryTier3Score : 9;
            if (s >= t3) return 3;
            if (s >= t2) return 2;
            if (s >= t1) return 1;
            return 0;
        }
    }

    /// <summary>
    /// Pure headless per-round drama telemetry (SPEC 5.7) consumed by Part 4 (SeasonDirector) and Part 6 (Self-Play Tuning).
    /// </summary>
    [Serializable]
    public struct RoundDramaMetrics
    {
        public int Section;
        public int Round;
        public int HighlightCount;
        public float MaxHighlightScore;
        public float SumTop3Score;
        public int LeadChanges;
        public int TimeToFirstBlood;
        public bool ComebackFlag;
        public int BetrayalCount;
        public int AllianceCount;
        public int ProposalCount;
        public int StallTurns;
        public int TotalTurns;
        public float DominanceIndex; // fraction of turns winner held top HP > 80%
        public float DramaScore;     // 0..100
        public bool IsBoring;
    }

    [Serializable]
    public struct DramaStats
    {
        public int Rounds;
        public float MeanDramaScore;
        public float P10DramaScore;
        public float BoringHiepRate;
        public float AvgHighlightsPerRound;
        public float AllianceRoundRate;
        public float BetrayalPerAllianceRate;
        public float MeanDominanceIndex;
    }

    /// <summary>
    /// Lightweight pre-round strength estimator (HP, ATK/DEF, matched weapon power, round pressure)
    /// used to detect Upset victories without duplicating combat formulas.
    /// </summary>
    public static class StrengthEstimator
    {
        public static float EstimateHeroStrength(HeroUnit h)
        {
            if (h == null || h.IsEliminatedThisRound) return 0f;
            float basePower = h.MaxHp * 0.45f + h.EffectiveAttack * 3.2f + h.EffectiveDefense * 2.4f;
            float weaponPower = h.Inventory.EquippedWeapon != null
                ? h.Inventory.EquippedWeapon.EstimatePowerScore(h.ClassType) * 0.55f
                : 0f;
            float buffPower = h.Inventory.PendingBonusHp * 0.35f + h.Inventory.PendingBlockCharges * 14f;
            return basePower + weaponPower + buffPower;
        }

        public static int FindUnderdogAiId(IReadOnlyList<HeroUnit> units, out float minStrength)
        {
            int underdogId = -1;
            minStrength = float.MaxValue;
            if (units == null) return -1;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u == null || !u.IsAlive || u.IsEliminatedThisRound) continue;
                float s = EstimateHeroStrength(u);
                if (s < minStrength)
                {
                    minStrength = s;
                    underdogId = u.AiId;
                }
            }
            return underdogId;
        }
    }
}
