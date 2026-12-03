using UnityEngine;

namespace AIArena.Data
{
    [CreateAssetMenu(fileName = "HeroClassConfig", menuName = "AI Arena/Config/Hero Class Config")]
    public sealed class HeroClassConfig : ScriptableObject
    {
        [Header("Identity")]
        public HeroClassType ClassType;
        public string DisplayName;
        [TextArea(2, 4)] public string Description;
        public WeaponType PreferredWeaponType;
        public Color ClassAccentColor = Color.white;
        public Sprite HeroSprite;
        public Sprite PortraitSprite;
        public Sprite ClassIcon;
        public HeroAnimationSetSO AnimationSet;
        public GameObject HeroPrefab;

        [Header("Base Stats")]
        public int MaxHp = 120;
        public int BaseAttack = 15;
        public int BaseDefense = 6;
        public int MaxMana = 0;
        public int ManaRegenPerTurn = 0;
        public int BasicAttackManaGain = 0;

        [Header("Warrior Settings")]
        [Range(0f, 1f)] public float WarriorLifestealRatio = 0.24f;
        [Tooltip("Extra damage multiplier per 1% missing HP (e.g., 0.0085 = +0.85% per 1% missing HP)")]
        public float WarriorMissingHpDamagePerPercent = 0.0085f;
        [Range(0.1f, 0.9f)] public float WarriorBerserkHpThreshold = 0.55f;
        [Range(0f, 0.5f)] public float WarriorBerserkDamageReduction = 0.15f;
        [Range(0.2f, 1f)] public float WarriorSplitAttackDamageRatio = 0.78f;
        public int WarriorShieldBreakerCooldown = 2;
        public float WarriorShieldBreakerMultiplier = 1.45f;
        [Range(0f, 1f)] public float WarriorShieldBreakerArmorPierce = 0.50f;
        [Range(0f, 0.8f)] public float WarriorShieldBreakerShieldShred = 0.40f;
        [Range(0f, 0.6f)] public float WarriorArmorBreakPercent = 0.35f;
        public int WarriorArmorBreakTurns = 2;

        [Header("Mage Settings")]
        public int FireManaCost = 35;
        public int FireCooldown = 1;
        public float FireDamageMultiplier = 1.42f;
        public int FireBurnDamagePerTurn = 4;
        public float FireBurnAtkScaling = 0.22f;
        public int FireBurnTurns = 2;

        public int WaterManaCost = 30;
        public int WaterCooldown = 1;
        public float WaterDamageMultiplier = 1.24f;
        [Range(0f, 0.6f)] public float WaterAttackDebuffPercent = 0.20f;
        public int WaterDebuffTurns = 2;
        public int WaterSynergyManaGain = 12;

        public int LightningManaCost = 40;
        public int LightningCooldown = 1;
        public float LightningDamageMultiplier = 1.58f;
        [Range(0f, 1f)] public float LightningArmorPierce = 0.65f;
        [Range(0f, 0.6f)] public float LightningVsShieldBonus = 0.25f;

        public int MageHealManaCost = 35;
        public int MageHealCooldown = 1;
        public int MageHealAmount = 12;
        [Range(0f, 0.35f)] public float MageHealMaxHpPercent = 0.12f;
        [Min(1)] public int MageMaxSkillsPerTurn = 2;
        [Range(0.2f, 2.5f)] public float MageMultiCastDelaySeconds = 1.0f;

        [Header("Mage Elemental Reactions & Staff Scaling")]
        [Range(0f, 0.4f)] public float MageVaporizeBonusPercent = 0.15f;
        [Range(0f, 0.6f)] public float MageElectroChargeSplashRatio = 0.30f;
        [Range(0.5f, 2.0f)] public float MageOverloadBurnDetonateMult = 1.15f;
        [Range(0f, 0.35f)] public float MageArcaneWardDrPercent = 0.10f;
        [Range(0f, 0.8f)] public float MageArcaneWardManaThreshold = 0.35f;
        public int[] StaffTierManaRegenBonus = { 1, 2, 4, 5 };

        public float Combo2SpellDamageBonus = 1.45f;
        public float Combo3SpellDamageBonus = 2.15f;

        [Header("Archer Settings")]
        public int ArcherMultiShotTargets = 3;
        public float ArcherMultiShotDamageMultiplier = 0.74f;
        public float ArcherSnipeDamageMultiplier = 1.72f;
        public int ArcherSnipeCooldown = 1;
        [Range(0f, 1f)] public float ArcherBonusCritChance = 0.20f;
        public int ArcherMarkedShotCooldown = 2;
        public float ArcherMarkedShotMultiplier = 1.25f;
        [Range(0f, 0.5f)] public float ArcherMarkBonusDamagePercent = 0.20f;
        public int ArcherMarkTurns = 2;

        [Header("Paladin Settings")]
        public int PaladinShieldDurationRounds = 3;
        public int PaladinShieldCooldown = 2;
        [Range(0f, 0.9f)] public float PaladinShieldDamageReduction = 0.25f;
        [Tooltip("Detonation per target = (TotalDamageTakenDuringShield / DistinctAttackersOnShield) * Multiplier")]
        public float PaladinShieldDetonationMultiplier = 0.65f;
        [Range(0f, 1f)] public float PaladinNonAttackerDetonationRatio = 0.35f;
        public int PaladinShieldBashCooldown = 2;
        public float PaladinShieldBashAtkMultiplier = 1.10f;
        public float PaladinShieldBashDefMultiplier = 0.45f;
        [Range(0f, 0.5f)] public float PaladinShieldBashDebuffPercent = 0.20f;
        public int PaladinHealAmount = 0;
        public int PaladinHealCooldown = 0;
    }
}
