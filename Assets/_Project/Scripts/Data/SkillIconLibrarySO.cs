using UnityEngine;

namespace AIArena.Data
{
    /// <summary>
    /// Central catalog of all 16 native 128x128 dark-fantasy RPG Skill & Status Icons.
    /// Used by UnderFootSkillBadge, CornerHUD skill cooldown slots, Phase 1 Draft cards, and AI Inspector.
    /// </summary>
    [CreateAssetMenu(fileName = "SkillIconLibrary", menuName = "AI Arena/Visuals/Skill Icon Library")]
    public sealed class SkillIconLibrarySO : ScriptableObject
    {
        [Header("Shared & Warrior Skills")]
        public Sprite BasicAttack;
        public Sprite WarriorSplitAttack;
        public Sprite WarriorShieldBreaker;

        [Header("Mage Skills")]
        public Sprite MageCastFire;
        public Sprite MageCastWater;
        public Sprite MageCastLightning;
        public Sprite MageHealTarget;
        public Sprite MageChannelCombo;

        [Header("Archer Skills")]
        public Sprite ArcherMultiShot;
        public Sprite ArcherSnipeShot;
        public Sprite ArcherMarkedShot;

        [Header("Paladin Skills")]
        public Sprite PaladinRaiseShield;
        public Sprite PaladinShieldBash;

        [Header("Status / Debuff Icons")]
        public Sprite StatusBurn;
        public Sprite StatusArmorBreak;
        public Sprite StatusMarked;

        public Sprite GetActionIcon(CombatActionType actionType) => actionType switch
        {
            CombatActionType.BasicAttack => BasicAttack,
            CombatActionType.WarriorSplitAttack => WarriorSplitAttack,
            CombatActionType.WarriorShieldBreaker => WarriorShieldBreaker,
            CombatActionType.MageCastFire => MageCastFire,
            CombatActionType.MageCastWater => MageCastWater,
            CombatActionType.MageCastLightning => MageCastLightning,
            CombatActionType.MageHealTarget => MageHealTarget,
            CombatActionType.PaladinHealTarget => MageHealTarget,
            CombatActionType.MageChannelCombo => MageChannelCombo,
            CombatActionType.ArcherMultiShot => ArcherMultiShot,
            CombatActionType.ArcherSnipeShot => ArcherSnipeShot,
            CombatActionType.ArcherMarkedShot => ArcherMarkedShot,
            CombatActionType.PaladinRaiseShield => PaladinRaiseShield,
            CombatActionType.PaladinShieldBash => PaladinShieldBash,
            _ => BasicAttack
        };

        public Sprite GetStatusIcon(StatusEffectIconType statusType) => statusType switch
        {
            StatusEffectIconType.Burn => StatusBurn,
            StatusEffectIconType.ArmorBreak => StatusArmorBreak,
            StatusEffectIconType.Marked => StatusMarked,
            _ => null
        };
    }
}
