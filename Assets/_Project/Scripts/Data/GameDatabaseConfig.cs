using System.Collections.Generic;
using UnityEngine;

namespace AIArena.Data
{
    [CreateAssetMenu(fileName = "GameDatabaseConfig", menuName = "AI Arena/Config/Game Database (Master)")]
    public sealed class GameDatabaseConfig : ScriptableObject
    {
        [Header("Core Configs")]
        public GameRulesConfig Rules;
        public EconomyConfig Economy;
        public GraphicsTierConfig GraphicsTiers;
        public WindowPresetsConfig WindowPresets;
        public AudioLibraryConfig AudioLibrary;
        public VFXLibraryConfig VFXLibrary;
        public SkillIconLibrarySO SkillIcons;
        public OllamaConfig Ollama;
        public DialogueBankSO DialogueBank;
        public FantasyThemeConfig FantasyTheme;
        public IntentConfigSO IntentConfig;
        public DiplomacyConfigSO DiplomacyConfig;
        public OpponentModelConfigSO OpponentModelConfig;
        public HighlightAndCommentaryConfigSO HighlightConfig;
        public SeasonConfigSO SeasonConfig;

        [Header("Gameplay Catalogs")]
        public List<HeroClassConfig> HeroClasses = new();
        public List<WeaponConfig> Weapons = new();
        public List<ConsumableConfig> Consumables = new();
        public List<AIPersonalityConfig> Personalities = new();

        public HeroClassConfig GetClassConfig(HeroClassType classType)
        {
            for (int i = 0; i < HeroClasses.Count; i++)
            {
                if (HeroClasses[i] != null && HeroClasses[i].ClassType == classType)
                {
                    return HeroClasses[i];
                }
            }
            return null;
        }

        public AIPersonalityConfig GetPersonality(int aiId)
        {
            for (int i = 0; i < Personalities.Count; i++)
            {
                if (Personalities[i] != null && Personalities[i].AiId == aiId)
                {
                    return Personalities[i];
                }
            }
            return Personalities.Count > 0 ? Personalities[0] : null;
        }

        public WeaponConfig GetWeaponById(string weaponId)
        {
            if (string.IsNullOrEmpty(weaponId)) return null;
            for (int i = 0; i < Weapons.Count; i++)
            {
                if (Weapons[i] != null && Weapons[i].WeaponId == weaponId)
                {
                    return Weapons[i];
                }
            }
            return null;
        }
    }
}
