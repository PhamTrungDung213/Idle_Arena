namespace AIArena.Combat
{
    /// <summary>
    /// Tracks temporary combat buffs/debuffs (Fire burn, Water ATK debuff, round shop buffs).
    /// </summary>
    public sealed class StatusEffectController
    {
        public int BurnTurns { get; private set; }
        public int BurnDamagePerTurn { get; private set; }
        public int BurnSourceAiId { get; private set; } = -1;

        public int AttackDebuffTurns { get; private set; }
        public float AttackDebuffPercent { get; private set; }

        public int ArmorBreakTurns { get; private set; }
        public float ArmorBreakPercent { get; private set; }

        public int MarkedTurns { get; private set; }
        public float MarkedBonusDamagePercent { get; private set; }

        public int CritDebuffTurns { get; private set; }
        public float CritDebuffPercent { get; private set; }

        public float RoundDamageBuffPercent { get; private set; }
        public int RoundCooldownReduction { get; private set; }
        public int FirstHitBlockCharges { get; private set; }

        public bool IsBurning => BurnTurns > 0;
        public bool IsWetOrDebuffed => AttackDebuffTurns > 0;
        public bool IsArmorBroken => ArmorBreakTurns > 0;
        public bool IsMarked => MarkedTurns > 0;

        public int ConsumeRemainingBurnDamage()
        {
            if (BurnTurns <= 0 || BurnDamagePerTurn <= 0) return 0;
            int total = BurnTurns * BurnDamagePerTurn;
            BurnTurns = 0;
            BurnDamagePerTurn = 0;
            BurnSourceAiId = -1;
            return total;
        }

        public void ResetForRound(float damageBuffPercent, int cooldownReduction, int firstHitBlockCharges = 0)
        {
            BurnTurns = 0;
            BurnDamagePerTurn = 0;
            BurnSourceAiId = -1;
            AttackDebuffTurns = 0;
            AttackDebuffPercent = 0f;
            ArmorBreakTurns = 0;
            ArmorBreakPercent = 0f;
            MarkedTurns = 0;
            MarkedBonusDamagePercent = 0f;
            CritDebuffTurns = 0;
            CritDebuffPercent = 0f;
            RoundDamageBuffPercent = damageBuffPercent;
            RoundCooldownReduction = cooldownReduction;
            FirstHitBlockCharges = firstHitBlockCharges > 0 ? firstHitBlockCharges : 0;
        }

        public bool TryConsumeFirstHitBlock()
        {
            if (FirstHitBlockCharges <= 0) return false;
            FirstHitBlockCharges--;
            return true;
        }

        public void ApplyBurn(int sourceAiId, int damagePerTurn, int turns)
        {
            BurnSourceAiId = sourceAiId;
            BurnDamagePerTurn = damagePerTurn > BurnDamagePerTurn ? damagePerTurn : BurnDamagePerTurn;
            BurnTurns = turns > BurnTurns ? turns : BurnTurns;
        }

        public void ApplyAttackDebuff(float percent, int turns)
        {
            AttackDebuffPercent = percent > AttackDebuffPercent ? percent : AttackDebuffPercent;
            AttackDebuffTurns = turns > AttackDebuffTurns ? turns : AttackDebuffTurns;
        }

        public void ApplyArmorBreak(float percent, int turns)
        {
            ArmorBreakPercent = percent > ArmorBreakPercent ? percent : ArmorBreakPercent;
            ArmorBreakTurns = turns > ArmorBreakTurns ? turns : ArmorBreakTurns;
        }

        public void ApplyMarked(float bonusDamagePercent, int turns)
        {
            MarkedBonusDamagePercent = bonusDamagePercent > MarkedBonusDamagePercent ? bonusDamagePercent : MarkedBonusDamagePercent;
            MarkedTurns = turns > MarkedTurns ? turns : MarkedTurns;
        }

        public void ApplyCritDebuff(float percent, int turns)
        {
            CritDebuffPercent = percent > CritDebuffPercent ? percent : CritDebuffPercent;
            CritDebuffTurns = turns > CritDebuffTurns ? turns : CritDebuffTurns;
        }

        public int TickStartOfTurn(out int burnSourceAiId)
        {
            int burnDamage = 0;
            burnSourceAiId = BurnSourceAiId;

            if (BurnTurns > 0)
            {
                burnDamage = BurnDamagePerTurn;
                BurnTurns--;
                if (BurnTurns <= 0)
                {
                    BurnDamagePerTurn = 0;
                    BurnSourceAiId = -1;
                }
            }

            if (AttackDebuffTurns > 0)
            {
                AttackDebuffTurns--;
                if (AttackDebuffTurns <= 0) AttackDebuffPercent = 0f;
            }

            if (ArmorBreakTurns > 0)
            {
                ArmorBreakTurns--;
                if (ArmorBreakTurns <= 0) ArmorBreakPercent = 0f;
            }

            if (MarkedTurns > 0)
            {
                MarkedTurns--;
                if (MarkedTurns <= 0) MarkedBonusDamagePercent = 0f;
            }

            if (CritDebuffTurns > 0)
            {
                CritDebuffTurns--;
                if (CritDebuffTurns <= 0) CritDebuffPercent = 0f;
            }

            return burnDamage;
        }
    }
}
