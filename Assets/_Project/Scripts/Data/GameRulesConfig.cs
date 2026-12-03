using UnityEngine;

namespace AIArena.Data
{
    [CreateAssetMenu(fileName = "GameRulesConfig", menuName = "AI Arena/Config/Game Rules Config")]
    public sealed class GameRulesConfig : ScriptableObject
    {
        [Header("Section & Round Rules")]
        [Min(1)] public int RoundsToWinSection = 3;
        [Min(1)] public int MaxTurnsPerRound = 60;

        [Header("Phase Timers (Seconds)")]
        [Tooltip("GĐ1: Chọn tướng (mặc định 1 phút 15 giây = 75s)")]
        [Min(5f)] public float Phase1DraftDuration = 75f;

        [Tooltip("GĐ2: Chọn trang bị & trao đổi (mặc định 5 phút = 300s)")]
        [Min(10f)] public float Phase2EquipTradeDuration = 300f;

        [Tooltip("GĐ3: Giới hạn mỗi lượt đánh của 1 AI (mặc định 40s)")]
        [Min(5f)] public float Phase3TurnTimeout = 40f;

        [Tooltip("GĐ4: Vinh danh & chat hậu trận (mặc định 2 phút = 120s)")]
        [Min(5f)] public float Phase4SectionEndDuration = 120f;

        [Header("Idle Pacing & Speed")]
        public bool AutoShortenPhase2WhenAllReady = true;
        [Min(2f)] public float Phase2ReadyCountdown = 5f;
        [Min(0.5f)] public float MinAiThinkSeconds = 1.6f;
        [Min(1.0f)] public float MaxAiThinkSeconds = 4.2f;
        [Min(0.2f)] public float PostActionDelaySeconds = 0.85f;
        [Min(0.5f)] public float DiceRollDisplaySeconds = 2.0f;
        public float[] SpeedMultipliers = { 1f, 2f, 5f };

        [Header("Combat Math")]
        [Range(0f, 1f)] public float BaseCritChance = 0.10f;
        [Min(1f)] public float BaseCritMultiplier = 1.55f;
        [Min(1)] public int MinimumDamageDealt = 1;
        [Tooltip("Defense mitigation formula: dmg * (DefenseScale / (DefenseScale + def))")]
        [Min(10f)] public float DefenseScale = 50f;

        [Header("Anti-Stall Arena Frenzy (Huyết Khí Sục Sôi)")]
        public bool EnableSuddenDeathFrenzy = true;
        [Min(8)] public int SuddenDeathStartTurn = 18;
        [Min(1)] public int SuddenDeathStepTurns = 4;
        [Range(0f, 0.35f)] public float SuddenDeathDamagePerStep = 0.10f;
        [Range(0f, 0.35f)] public float SuddenDeathHealReductionPerStep = 0.15f;
    }
}
