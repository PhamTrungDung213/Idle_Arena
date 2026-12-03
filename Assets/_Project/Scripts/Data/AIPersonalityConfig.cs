using UnityEngine;

namespace AIArena.Data
{
    [CreateAssetMenu(fileName = "AIPersonalityConfig", menuName = "AI Arena/Config/AI Personality Config")]
    public sealed class AIPersonalityConfig : ScriptableObject
    {
        [Header("Identity")]
        public int AiId;
        public string DisplayName;
        public string ArchetypeLabel;
        public AIPersonalityType PersonalityType;
        public Sprite AvatarSprite;
        public Color ThemeColor = Color.white;
        [Range(0.6f, 1.6f)] public float VoicePitch = 1.0f;

        [Header("Mask & Personality Evolution")]
        [Range(0.5f, 1f)] public float InitialCivilityMask = 0.92f;
        [Tooltip("How fast this AI reveals its true self when stressed, betrayed, or over rounds")]
        [Range(0.02f, 0.35f)] public float MaskDecaySpeed = 0.12f;

        [Header("Core Behavioral Traits (0..1)")]
        [Range(0f, 1f)] public float Stubbornness = 0.5f;
        [Range(0f, 1f)] public float Greediness = 0.5f;
        [Range(0f, 1f)] public float Aggressiveness = 0.5f;
        [Range(0f, 1f)] public float DeceptionTendency = 0.3f;
        [Range(0f, 1f)] public float PrivateChatTendency = 0.4f;
        [Range(0f, 1f)] public float RecallMessageTendency = 0.25f;
        [Range(0f, 1f)] public float DeleteMessageTendency = 0.15f;
        [Range(0f, 1f)] public float SilenceOnGoodLootTendency = 0.4f;
        [Range(0f, 1f)] public float VCoinSpendWillingness = 0.5f;

        [Header("Class Preferences (ordered highest -> lowest)")]
        public HeroClassType[] PreferredClasses =
        {
            HeroClassType.Warrior,
            HeroClassType.Mage,
            HeroClassType.Archer,
            HeroClassType.Paladin
        };
    }
}
