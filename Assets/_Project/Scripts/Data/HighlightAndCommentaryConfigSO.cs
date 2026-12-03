using System;
using UnityEngine;

namespace AIArena.Data
{
    public enum HighlightType
    {
        Betrayal = 0,
        Comeback = 1,
        Revenge = 2,
        WantedDown = 3,
        AllianceEndsInBlood = 4,
        Upset = 5,
        ScamRevealed = 6,
        FinalDuel = 7,
        KillSteal = 8,
        ClutchDefense = 9,
        Streak = 10,
        BigHit = 11,
        LegendaryDrop = 12,
        FirstBlood = 13
    }

    /// <summary>
    /// ScriptableObject configuration for Part 5:
    /// Highlight scoring, novelty decay, Commentator profile & pacing, Rivalry tiers,
    /// DramaMetrics weights, BoringThreshold, and zero-emoji pixel sprite icons.
    /// </summary>
    [CreateAssetMenu(fileName = "HighlightAndCommentaryConfig", menuName = "AI Arena/Config/Highlight & Commentary Config")]
    public sealed class HighlightAndCommentaryConfigSO : ScriptableObject
    {
        [Header("Master Toggle (OFF = exact pre-Part-5 behavior)")]
        public bool EnableHighlightsAndCommentary = true;

        [Header("Commentator Profile")]
        public string CommentatorName = "Bình Luận Viên";
        public string CommentatorStyle = "Hào hứng, sắc sảo, đậm chất đấu trường chiến thuật";
        public Color CommentatorColor = new(0.98f, 0.84f, 0.36f, 1f);
        [Range(0.5f, 8f)] public float CommentaryMinGapSeconds = 2.6f;
        [Range(50, 100)] public int InterruptScoreThreshold = 80;
        [Range(40, 100)] public int StingerScoreThreshold = 70;
        [Range(1, 8)] public int AntiRepeatWindow = 3;
        public bool EnableLlmEndOfRoundRewrite = false;
        [Range(1f, 12f)] public float LlmRewriteTimeoutSeconds = 4.5f;
        [Range(60, 140)] public int MaxCommentaryChars = 110;

        [Header("Highlight Base Scores (0–100)")]
        public int ScoreBetrayal = 85;
        public int ScoreComeback = 80;
        public int ScoreRevenge = 75;
        public int ScoreWantedDown = 70;
        public int ScoreAllianceEndsInBlood = 60;
        public int ScoreUpset = 55;
        public int ScoreScamRevealed = 50;
        public int ScoreFinalDuel = 50;
        public int ScoreKillSteal = 45;
        public int ScoreClutchDefense = 40;
        public int ScoreStreak = 40;
        public int ScoreBigHit = 35;
        public int ScoreLegendaryDrop = 30;
        public int ScoreFirstBlood = 15;

        [Header("Detection Thresholds & Anti-Repetition")]
        [Range(0.05f, 0.35f)] public float ComebackHpThreshold = 0.15f;
        [Range(0.20f, 0.60f)] public float FinalDuelHpThreshold = 0.40f;
        [Range(0.05f, 0.25f)] public float KillStealPriorHpThreshold = 0.10f;
        [Range(0.20f, 0.60f)] public float ClutchDefenseHpRatio = 0.40f;
        [Range(0.20f, 0.55f)] public float BigHitHpRatio = 0.35f;
        [Range(2, 6)] public int StreakRoundsRequired = 3;
        [Range(2, 12)] public int NoveltyWindowRounds = 5;
        [Range(0.3f, 1.0f)] public float NoveltyPenalty = 0.72f;
        public int MaxHighlightsPerRound = 3;
        public int MaxHistoryHighlights = 50;

        [Header("Rivalry Tier Thresholds (Display-Only)")]
        public int RivalryTier1Score = 2;
        public int RivalryTier2Score = 5;
        public int RivalryTier3Score = 9;

        [Header("DramaMetrics Weights & BoringHiepRate Threshold")]
        [Range(0f, 50f)] public float DramaWeightHighlights = 34f;
        [Range(0f, 30f)] public float DramaWeightLeadChanges = 18f;
        [Range(0f, 25f)] public float DramaWeightComeback = 14f;
        [Range(0f, 25f)] public float DramaWeightDiplomacy = 14f;
        [Range(0f, 20f)] public float DramaWeightActionPace = 10f;
        [Range(0f, 20f)] public float DramaWeightCloseFight = 10f;
        [Range(0f, 30f)] public float DramaPenaltyStall = 14f;
        [Range(0f, 30f)] public float DramaPenaltyDominance = 18f;
        [Range(15f, 65f)] public float BoringDramaThreshold = 34f;

        [Header("Zero-Emoji Pixel Sprite Icons (Auto-populated by PixelsmithAssetPipeline)")]
        public Sprite IconBetrayal;
        public Sprite IconComeback;
        public Sprite IconRevenge;
        public Sprite IconWanted;
        public Sprite IconUpset;
        public Sprite IconBigHit;
        public Sprite IconClutch;
        public Sprite IconLoot;
        public Sprite IconStarFilled;
        public Sprite IconStarEmpty;
        public Sprite IconRivalrySkull;

        public int GetBaseScore(HighlightType type) => type switch
        {
            HighlightType.Betrayal => ScoreBetrayal,
            HighlightType.Comeback => ScoreComeback,
            HighlightType.Revenge => ScoreRevenge,
            HighlightType.WantedDown => ScoreWantedDown,
            HighlightType.AllianceEndsInBlood => ScoreAllianceEndsInBlood,
            HighlightType.Upset => ScoreUpset,
            HighlightType.ScamRevealed => ScoreScamRevealed,
            HighlightType.FinalDuel => ScoreFinalDuel,
            HighlightType.KillSteal => ScoreKillSteal,
            HighlightType.ClutchDefense => ScoreClutchDefense,
            HighlightType.Streak => ScoreStreak,
            HighlightType.BigHit => ScoreBigHit,
            HighlightType.LegendaryDrop => ScoreLegendaryDrop,
            HighlightType.FirstBlood => ScoreFirstBlood,
            _ => 20
        };

        public Sprite GetSpriteForHighlight(HighlightType type) => type switch
        {
            HighlightType.Betrayal => IconBetrayal,
            HighlightType.AllianceEndsInBlood => IconBetrayal,
            HighlightType.Comeback => IconComeback,
            HighlightType.Revenge => IconRevenge,
            HighlightType.WantedDown => IconWanted,
            HighlightType.Upset => IconUpset,
            HighlightType.Streak => IconUpset,
            HighlightType.ScamRevealed => IconLoot,
            HighlightType.LegendaryDrop => IconLoot,
            HighlightType.ClutchDefense => IconClutch,
            HighlightType.FinalDuel => IconRevenge,
            HighlightType.KillSteal => IconBigHit,
            HighlightType.BigHit => IconBigHit,
            HighlightType.FirstBlood => IconBigHit,
            _ => IconBigHit
        };
    }
}
