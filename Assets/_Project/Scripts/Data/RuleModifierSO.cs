using System;
using UnityEngine;

namespace AIArena.Data
{
    public enum RuleModifierCategory
    {
        Combat = 0,
        Economy = 1,
        Diplomacy = 2,
        Class = 3
    }

    [Flags]
    public enum RuleModifierTags
    {
        None = 0,
        Drama = 1 << 0,
        Defensive = 1 << 1,
        Aggressive = 1 << 2,
        Diplomacy = 1 << 3,
        Economy = 1 << 4
    }

    public enum RuleEffectType
    {
        DamageDealtMult = 0,
        DamageTakenMult = 1,
        HealingMult = 2,
        ShieldGainMult = 3,
        LifestealMult = 4,
        StatMult = 5,
        CritChanceAdd = 6,
        CritDamageMult = 7,
        CooldownDelta = 8,
        SkillDisabled = 9,
        SkillRandomDisabled = 10,
        CoinGainMult = 11,
        ShopPriceMult = 12,
        SellValueMult = 13,
        RarityWeightShift = 14,
        TradeRarityFloorDelta = 15,
        DiplomacyParam = 16,
        NoTurn1Heal = 17
    }

    public enum DamageSourceFilter
    {
        Any = 0,
        Melee = 1,
        Ranged = 2,
        ElementalReaction = 3,
        SpecificSkill = 4
    }

    public enum RuleStatTarget
    {
        MaxHp = 0,
        Attack = 1,
        Defense = 2
    }

    public enum DiplomacyParamTarget
    {
        BackstabBonus = 0,
        FocusFireBonus = 1,
        CeasefireTurns = 2,
        WantedKillReward = 3,
        AllianceEnabled = 4,
        NoTurn1Pact = 5
    }

    public enum RuleApplyOp
    {
        Multiply = 0,
        Add = 1,
        SetBool = 2
    }

    [Serializable]
    public struct RuleEffect
    {
        public RuleEffectType EffectType;
        public HeroClassType ClassFilter;          // HeroClassType.None = All classes
        public DamageSourceFilter SourceFilter;
        public CombatActionType SkillFilter;       // BasicAttack = wildcard when AllSkills=true
        public bool ApplyToAllSkills;
        public RuleStatTarget StatTarget;
        public DiplomacyParamTarget DiplomacyTarget;
        public RuleApplyOp Op;
        public float Value;
        public bool BoolValue;
        public CombatActionType[] RandomSkillPool;
    }

    /// <summary>
    /// Data-driven Season Rule or Round Event modifier (SPEC 4.3).
    /// Zero hardcoded 'if (season == X)' branches anywhere in gameplay code!
    /// </summary>
    [CreateAssetMenu(fileName = "RuleModifier", menuName = "AI Arena/Config/Rule Modifier")]
    public sealed class RuleModifierSO : ScriptableObject
    {
        public string Id = string.Empty;
        public string DisplayName = string.Empty;
        [TextArea(2, 4)] public string Description = string.Empty;
        public Sprite Icon;
        public RuleModifierCategory Category = RuleModifierCategory.Combat;
        public RuleModifierTags Tags = RuleModifierTags.None;
        public bool IsRoundEvent;
        public bool BlocksEvents;
        public bool Enabled = true;

        [Tooltip("Estimated power delta [-1..1] for [Warrior, Mage, Archer, Paladin]. Verified by 100-round per-rule sims.")]
        public float[] ClassPowerDelta = new float[4];

        public string[] ExclusiveWith = Array.Empty<string>();
        public RuleEffect[] Effects = Array.Empty<RuleEffect>();

        public float GetClassDelta(HeroClassType cls)
        {
            int idx = (int)cls - 1;
            if (ClassPowerDelta == null || idx < 0 || idx >= ClassPowerDelta.Length) return 0f;
            return ClassPowerDelta[idx];
        }

        public bool IsExclusiveWith(string otherId)
        {
            if (string.IsNullOrEmpty(otherId) || ExclusiveWith == null) return false;
            for (int i = 0; i < ExclusiveWith.Length; i++)
            {
                if (string.Equals(ExclusiveWith[i], otherId, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }
}
