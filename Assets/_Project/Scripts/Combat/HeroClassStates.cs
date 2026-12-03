using System.Collections.Generic;
using AIArena.Data;
using AIArena.Economy;

namespace AIArena.Combat
{
    /// <summary>
    /// Read-only view exposed to UI and visual layers so presentation never mutates combat state.
    /// </summary>
    public interface IHeroReadOnlyView
    {
        int AiId { get; }
        string DisplayName { get; }
        HeroClassConfig ClassConfig { get; }
        HeroClassType ClassType { get; }
        CurrencyWallet Wallet { get; }
        HeroInventory Inventory { get; }
        bool IsWeaponClassMatched { get; }
        int MaxHp { get; }
        int CurrentHp { get; }
        int MaxMana { get; }
        int CurrentMana { get; }
        bool IsEliminatedThisRound { get; }
        bool IsAlive { get; }
        float HpRatio { get; }
        int RoundWins { get; }
        int SectionDamageDealt { get; }
        int SectionKills { get; }
        bool IsBerserk { get; }
        bool IsChannelingCombo { get; }
        bool IsShieldActive { get; }
        int ShieldRemainingRounds { get; }
        int ShieldAbsorbedDamage { get; }
        int FirstHitBlockCharges { get; }
        int EffectiveAttack { get; }
        int EffectiveDefense { get; }

        // Skill cooldowns & active status flags (read-only for minimalist Combat HUD)
        int WarriorShieldBreakerCooldown { get; }
        int PaladinShieldCooldown { get; }
        int PaladinShieldBashCooldown { get; }
        int ArcherSnipeCooldown { get; }
        int ArcherMarkedShotCooldown { get; }
        int FireCooldown { get; }
        int WaterCooldown { get; }
        int LightningCooldown { get; }
        int MageHealCooldown { get; }
        IReadOnlyList<MageElement> ChanneledElementsView { get; }
        bool IsBurning { get; }
        bool IsArmorBroken { get; }
        bool IsMarked { get; }
        bool IsAttackDebuffed { get; }
        bool IsCritDebuffed { get; }
    }

    /// <summary>
    /// Encapsulated Mage spell cooldowns (Fire/Water/Lightning/Heal), per-turn multi-cast tracking,
    /// and multi-element combo channeling state.
    /// </summary>
    public sealed class MageSpellState
    {
        public int FireCooldown { get; set; }
        public int WaterCooldown { get; set; }
        public int LightningCooldown { get; set; }
        public int HealCooldown { get; set; }
        public int SkillsCastThisTurn { get; set; }
        public HashSet<CombatActionType> SkillsUsedThisTurn { get; } = new();
        public bool IsChannelingCombo { get; set; }
        public List<MageElement> ChanneledElements { get; } = new(3);
        public int ChanneledTargetAiId { get; set; } = -1;

        public void Reset()
        {
            FireCooldown = 0;
            WaterCooldown = 0;
            LightningCooldown = 0;
            HealCooldown = 0;
            BeginTurn();
            ClearChannel();
        }

        public void BeginTurn()
        {
            SkillsCastThisTurn = 0;
            SkillsUsedThisTurn.Clear();
        }

        public void TickCooldowns()
        {
            if (FireCooldown > 0) FireCooldown--;
            if (WaterCooldown > 0) WaterCooldown--;
            if (LightningCooldown > 0) LightningCooldown--;
            if (HealCooldown > 0) HealCooldown--;
        }

        public void RecordTurnSkillUse(CombatActionType skillAction)
        {
            SkillsCastThisTurn++;
            SkillsUsedThisTurn.Add(skillAction);
        }

        public void BeginChannel(IReadOnlyList<MageElement> elements, int targetAiId)
        {
            IsChannelingCombo = true;
            ChanneledElements.Clear();
            for (int i = 0; i < elements.Count; i++) ChanneledElements.Add(elements[i]);
            ChanneledTargetAiId = targetAiId;
        }

        public void ClearChannel()
        {
            IsChannelingCombo = false;
            ChanneledElements.Clear();
            ChanneledTargetAiId = -1;
        }
    }

    /// <summary>
    /// Encapsulated Paladin Aegis Shield absorption & detonation tracking plus heal cooldown.
    /// </summary>
    public sealed class PaladinShieldState
    {
        public bool IsActive { get; set; }
        public int RemainingRounds { get; set; }
        public int ShieldCooldown { get; set; }
        public int AbsorbedDamage { get; set; }
        public HashSet<int> AttackerIds { get; } = new();
        public int HealCooldown { get; set; }
        public int ShieldBashCooldown { get; set; }

        public void Reset()
        {
            IsActive = false;
            RemainingRounds = 0;
            ShieldCooldown = 0;
            AbsorbedDamage = 0;
            AttackerIds.Clear();
            HealCooldown = 0;
            ShieldBashCooldown = 0;
        }

        public void ShredShield(float ratio, int turnReduction = 1)
        {
            if (!IsActive) return;
            AbsorbedDamage = UnityEngine.Mathf.Max(0, UnityEngine.Mathf.RoundToInt(AbsorbedDamage * (1f - UnityEngine.Mathf.Clamp01(ratio))));
            if (turnReduction > 0 && RemainingRounds > 1)
            {
                RemainingRounds = UnityEngine.Mathf.Max(1, RemainingRounds - turnReduction);
            }
        }

        public void Activate(int durationRounds)
        {
            IsActive = true;
            RemainingRounds = durationRounds;
            AbsorbedDamage = 0;
            AttackerIds.Clear();
        }

        public void RecordHit(int damage, int attackerAiId, int selfAiId)
        {
            if (!IsActive || damage <= 0) return;
            AbsorbedDamage += damage;
            if (attackerAiId >= 0 && attackerAiId != selfAiId)
            {
                AttackerIds.Add(attackerAiId);
            }
        }

        public void ConsumeDetonation(out int totalTaken, out int distinctAttackers)
        {
            totalTaken = AbsorbedDamage;
            distinctAttackers = AttackerIds.Count;
            IsActive = false;
            RemainingRounds = 0;
            AbsorbedDamage = 0;
            AttackerIds.Clear();
        }
    }
}
