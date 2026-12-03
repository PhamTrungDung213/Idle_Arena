using System.Collections.Generic;
using AIArena.Data;
using AIArena.Economy;
using UnityEngine;

namespace AIArena.Combat
{
    /// <summary>
    /// Pure OOP runtime model for a combatant AI hero. Decoupled from MonoBehaviour visuals
    /// so combat rules can be verified deterministically in EditMode unit tests.
    /// </summary>
    public sealed class HeroUnit : IHeroReadOnlyView
    {
        public int AiId { get; }
        public string DisplayName { get; }
        public HeroClassConfig ClassConfig { get; private set; }
        public IClassBehavior Behavior { get; private set; }
        public CurrencyWallet Wallet { get; }
        public HeroInventory Inventory { get; }
        public StatusEffectController Status { get; } = new();
        public MageSpellState MageState { get; } = new();
        public PaladinShieldState PaladinState { get; } = new();
        public AIArena.Seasons.RuleModifierService RuleModifiers { get; private set; }

        public void AttachRuleModifiers(AIArena.Seasons.RuleModifierService rules)
        {
            RuleModifiers = rules;
        }

        public bool IsSkillDisabled(CombatActionType skill)
        {
            return RuleModifiers != null && RuleModifiers.IsSkillDisabled(skill);
        }

        public HeroClassType ClassType => ClassConfig != null ? ClassConfig.ClassType : HeroClassType.None;
        public bool IsWeaponClassMatched => Inventory.EquippedWeapon != null && Inventory.EquippedWeapon.MatchesClass(ClassType);

        // Combat runtime state
        public int MaxHp { get; private set; }
        public int CurrentHp { get; private set; }
        public int MaxMana { get; private set; }
        public int CurrentMana { get; private set; }
        public bool IsEliminatedThisRound { get; set; }
        public bool IsAlive => !IsEliminatedThisRound && CurrentHp > 0;
        public float HpRatio => MaxHp > 0 ? (float)CurrentHp / MaxHp : 0f;
        public float MissingHpRatio => 1f - HpRatio;

        // Score & stats
        public int RoundWins { get; set; }
        public int SectionDamageDealt { get; set; }
        public int SectionKills { get; set; }

        // Warrior Berserk state
        public bool IsBerserk =>
            ClassType == HeroClassType.Warrior &&
            ClassConfig != null &&
            IsAlive &&
            HpRatio < ClassConfig.WarriorBerserkHpThreshold;

        // Compact forwarding views into MageState & PaladinState for read-only / legacy callers
        public int FireCooldown { get => MageState.FireCooldown; set => MageState.FireCooldown = value; }
        public int WaterCooldown { get => MageState.WaterCooldown; set => MageState.WaterCooldown = value; }
        public int LightningCooldown { get => MageState.LightningCooldown; set => MageState.LightningCooldown = value; }
        public int MageHealCooldown { get => MageState.HealCooldown; set => MageState.HealCooldown = value; }
        public bool IsChannelingCombo { get => MageState.IsChannelingCombo; set => MageState.IsChannelingCombo = value; }
        public List<MageElement> ChanneledElements => MageState.ChanneledElements;
        public IReadOnlyList<MageElement> ChanneledElementsView => MageState.ChanneledElements;
        public int ChanneledTargetAiId { get => MageState.ChanneledTargetAiId; set => MageState.ChanneledTargetAiId = value; }

        public bool IsShieldActive { get => PaladinState.IsActive; set => PaladinState.IsActive = value; }
        public int ShieldRemainingRounds { get => PaladinState.RemainingRounds; set => PaladinState.RemainingRounds = value; }
        public int ShieldAbsorbedDamage { get => PaladinState.AbsorbedDamage; set => PaladinState.AbsorbedDamage = value; }
        public int PaladinShieldCooldown => PaladinState.ShieldCooldown;
        public HashSet<int> ShieldAttackerIds => PaladinState.AttackerIds;
        public int FirstHitBlockCharges => Status.FirstHitBlockCharges;
        public bool IsBurning => Status.IsBurning;
        public bool IsArmorBroken => Status.IsArmorBroken;
        public bool IsMarked => Status.IsMarked;
        public bool IsAttackDebuffed => Status.AttackDebuffTurns > 0;
        public bool IsCritDebuffed => Status.CritDebuffTurns > 0;
        public int PaladinHealCooldown { get => PaladinState.HealCooldown; set => PaladinState.HealCooldown = value; }
        public int PaladinShieldBashCooldown { get => PaladinState.ShieldBashCooldown; set => PaladinState.ShieldBashCooldown = value; }
        public int WarriorShieldBreakerCooldown { get; set; }
        public int ArcherSnipeCooldown { get; set; }
        public int ArcherMarkedShotCooldown { get; set; }

        public HeroUnit(int aiId, string displayName, CurrencyWallet wallet, HeroInventory inventory)
        {
            AiId = aiId;
            DisplayName = displayName;
            Wallet = wallet;
            Inventory = inventory;
        }

        public void AssignClass(HeroClassConfig classConfig, IClassBehavior behavior)
        {
            ClassConfig = classConfig;
            Behavior = behavior;
            Inventory.AutoEquipBest(ClassType);
            RecalculateMaxVitals(resetCurrent: true);
        }

        public void RecalculateMaxVitals(bool resetCurrent)
        {
            if (ClassConfig == null) return;
            WeaponConfig weapon = Inventory.EquippedWeapon;

            // Rule: wrong class STILL receives HP bonus, but ONLY HP!
            int weaponHp = weapon != null ? weapon.HpBonus : 0;
            int weaponMana = (weapon != null && weapon.MatchesClass(ClassType)) ? weapon.ManaBonus : 0;
            float hpMult = RuleModifiers != null ? RuleModifiers.GetStatMult(ClassType, RuleStatTarget.MaxHp) : 1f;

            MaxHp = Mathf.Max(1, Mathf.RoundToInt((ClassConfig.MaxHp + weaponHp) * hpMult));
            MaxMana = Mathf.Max(0, ClassConfig.MaxMana + weaponMana);

            if (resetCurrent)
            {
                CurrentHp = MaxHp;
                CurrentMana = MaxMana;
            }
            else
            {
                CurrentHp = Mathf.Clamp(CurrentHp, 0, MaxHp);
                CurrentMana = Mathf.Clamp(CurrentMana, 0, MaxMana);
            }
        }

        public int EffectiveAttack
        {
            get
            {
                if (ClassConfig == null) return 10;
                WeaponConfig w = Inventory.EquippedWeapon;
                int weaponAtk = (w != null && w.MatchesClass(ClassType)) ? w.AttackBonus : 0;
                float raw = ClassConfig.BaseAttack + weaponAtk;
                if (RuleModifiers != null) raw *= RuleModifiers.GetStatMult(ClassType, RuleStatTarget.Attack);
                raw *= (1f + Status.RoundDamageBuffPercent);
                raw *= (1f - Status.AttackDebuffPercent);
                return Mathf.Max(1, Mathf.RoundToInt(raw));
            }
        }

        public int EffectiveDefense
        {
            get
            {
                if (ClassConfig == null) return 0;
                WeaponConfig w = Inventory.EquippedWeapon;
                int weaponDef = (w != null && w.MatchesClass(ClassType)) ? w.DefenseBonus : 0;
                float rawDef = ClassConfig.BaseDefense + weaponDef;
                if (RuleModifiers != null) rawDef *= RuleModifiers.GetStatMult(ClassType, RuleStatTarget.Defense);
                rawDef *= (1f - Mathf.Clamp(Status.ArmorBreakPercent, 0f, 0.75f));
                return Mathf.Max(0, Mathf.RoundToInt(rawDef));
            }
        }

        public float EffectiveCritChance(GameRulesConfig rules)
        {
            float crit = rules != null ? rules.BaseCritChance : 0.10f;
            if (ClassType == HeroClassType.Archer && ClassConfig != null)
            {
                crit += ClassConfig.ArcherBonusCritChance;
            }

            WeaponConfig w = Inventory.EquippedWeapon;
            if (w != null && w.MatchesClass(ClassType))
            {
                crit += w.CritChanceBonus;
            }

            if (RuleModifiers != null) crit += RuleModifiers.GetCritChanceAdd(ClassType);
            crit -= Status.CritDebuffPercent;
            return Mathf.Clamp01(crit);
        }

        public float GetMatchedWeaponSpecialValue(WeaponSpecialEffectType effectType)
        {
            WeaponConfig w = Inventory.EquippedWeapon;
            if (w != null && w.MatchesClass(ClassType) && w.SpecialEffect == effectType)
            {
                return w.SpecialValue;
            }
            return 0f;
        }

        /// <summary>
        /// Restores clean full HP/Mana and clears stale combat Shield/Status effects between rounds
        /// during Phase 2 Market without consuming pending shop consumables (which activate in Phase 3).
        /// </summary>
        public void RefreshReadyForPhase2()
        {
            Inventory.AutoEquipBest(ClassType);
            Status.ResetForRound(0f, 0, 0);
            MageState.Reset();
            PaladinState.Reset();
            WarriorShieldBreakerCooldown = 0;
            ArcherSnipeCooldown = 0;
            ArcherMarkedShotCooldown = 0;
            RecalculateMaxVitals(resetCurrent: true);
        }

        public void PrepareForRound()
        {
            Inventory.AutoEquipBest(ClassType);
            Inventory.ConsumePendingRoundBuffs(out int bonusHp, out float dmgBuff, out int cdReduce, out int blockCharges);
            Status.ResetForRound(dmgBuff, cdReduce, blockCharges);

            RecalculateMaxVitals(resetCurrent: true);
            if (bonusHp > 0)
            {
                MaxHp += bonusHp;
                CurrentHp = MaxHp;
            }

            int startShieldHp = Mathf.RoundToInt(GetMatchedWeaponSpecialValue(WeaponSpecialEffectType.StartShieldHp));
            if (startShieldHp > 0)
            {
                MaxHp += startShieldHp;
                CurrentHp = MaxHp;
            }

            MageState.Reset();
            PaladinState.Reset();
            WarriorShieldBreakerCooldown = 0;
            ArcherSnipeCooldown = 0;
            ArcherMarkedShotCooldown = 0;
        }

        public int ApplyRawHpDamage(int amount)
        {
            if (!IsAlive || amount <= 0) return 0;
            int actual = Mathf.Min(CurrentHp, amount);
            CurrentHp -= actual;
            return actual;
        }

        public int ApplyHeal(int amount)
        {
            if (!IsAlive || amount <= 0) return 0;
            int before = CurrentHp;
            CurrentHp = Mathf.Min(MaxHp, CurrentHp + amount);
            return CurrentHp - before;
        }

        public void AddMana(int amount)
        {
            if (MaxMana <= 0 || amount <= 0) return;
            CurrentMana = Mathf.Min(MaxMana, CurrentMana + amount);
        }

        public bool TrySpendMana(int cost)
        {
            if (cost <= 0) return true;
            if (CurrentMana < cost) return false;
            CurrentMana -= cost;
            return true;
        }

        public int ApplyCooldownReduction(int baseCooldown, CombatActionType skill = CombatActionType.BasicAttack)
        {
            int cd = Mathf.Max(1, baseCooldown - Status.RoundCooldownReduction);
            if (RuleModifiers != null && RuleModifiers.HasActiveModifiers)
            {
                cd = RuleModifiers.AdjustCooldown(skill, cd);
            }
            return Mathf.Max(0, cd);
        }

        public void ResetForNewSection(int startingCoin)
        {
            RoundWins = 0;
            SectionDamageDealt = 0;
            SectionKills = 0;
            IsEliminatedThisRound = false;
            Inventory.ClearForNewSection();
            Wallet.ResetSectionCoin(startingCoin);
        }
    }
}
