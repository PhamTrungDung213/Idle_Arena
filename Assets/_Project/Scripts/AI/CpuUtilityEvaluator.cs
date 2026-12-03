using System.Collections.Generic;
using AIArena.Combat;
using AIArena.Data;
using UnityEngine;

namespace AIArena.AI
{
    /// <summary>
    /// Fast, zero-GPU-overhead tactical utility evaluator used on Eco (iGPU) devices and as fallback.
    /// </summary>
    public sealed class CpuUtilityEvaluator : ITacticalEvaluator
    {
        public string BackendName => "CPU Adaptive Utility";

        public float[] EvaluateActions(
            HeroUnit actor,
            IReadOnlyList<CombatActionCommand> candidates,
            IReadOnlyList<HeroUnit> allUnits,
            AiPersistentProfile memory,
            AIPersonalityConfig personality)
        {
            var scores = new float[candidates.Count];
            var w = memory != null ? memory.Weights : new LearnedActionWeights();
            float aggr = personality != null ? personality.Aggressiveness : 0.5f;

            for (int i = 0; i < candidates.Count; i++)
            {
                scores[i] = ScoreSingleAction(actor, candidates[i], allUnits, memory, w, aggr);
            }

            return scores;
        }

        public static float EstimateActionDamage(HeroUnit actor, CombatActionCommand cmd, IReadOnlyList<HeroUnit> allUnits, out HeroUnit primaryTarget, out float selfHeal, out bool isAoe)
        {
            primaryTarget = cmd.TargetAiIds.Count > 0 ? CombatResolver.FindById(allUnits, cmd.TargetAiIds[0]) : null;
            selfHeal = 0f;
            isAoe = false;

            float atk = actor.EffectiveAttack;
            var rules = actor.RuleModifiers;
            bool hasRules = rules != null && rules.HasActiveModifiers;
            float lsMult = hasRules ? rules.GetLifestealMult() : 1f;
            float healMult = hasRules ? rules.GetHealingMult() : 1f;
            float shieldMult = hasRules ? rules.GetShieldGainMult() : 1f;

            float rawDmg;
            DamageSourceFilter srcFilter = actor.ClassType == HeroClassType.Archer
                ? DamageSourceFilter.Ranged
                : ((actor.ClassType == HeroClassType.Warrior || actor.ClassType == HeroClassType.Paladin)
                    ? DamageSourceFilter.Melee
                    : DamageSourceFilter.Any);

            switch (cmd.ActionType)
            {
                case CombatActionType.BasicAttack:
                    if (actor.ClassType == HeroClassType.Warrior)
                    {
                        float missScale = 1f + actor.MissingHpRatio * 100f * actor.ClassConfig.WarriorMissingHpDamagePerPercent;
                        rawDmg = atk * missScale;
                        selfHeal = rawDmg * actor.ClassConfig.WarriorLifestealRatio * lsMult;
                    }
                    else
                    {
                        rawDmg = atk;
                    }
                    break;

                case CombatActionType.WarriorSplitAttack:
                {
                    isAoe = true;
                    float wScale = 1f + actor.MissingHpRatio * 100f * actor.ClassConfig.WarriorMissingHpDamagePerPercent;
                    int cnt = Mathf.Max(2, cmd.TargetAiIds != null ? cmd.TargetAiIds.Count : 2);
                    rawDmg = atk * wScale * actor.ClassConfig.WarriorSplitAttackDamageRatio * cnt;
                    selfHeal = rawDmg * actor.ClassConfig.WarriorLifestealRatio * lsMult;
                    break;
                }

                case CombatActionType.WarriorShieldBreaker:
                {
                    float wScale = 1f + actor.MissingHpRatio * 100f * actor.ClassConfig.WarriorMissingHpDamagePerPercent;
                    rawDmg = atk * wScale * actor.ClassConfig.WarriorShieldBreakerMultiplier * 1.12f;
                    selfHeal = rawDmg * actor.ClassConfig.WarriorLifestealRatio * lsMult;
                    break;
                }

                case CombatActionType.MageCastFire:
                {
                    float sp = 1f + actor.GetMatchedWeaponSpecialValue(WeaponSpecialEffectType.BonusSpellPowerPercent) / 100f;
                    float burnPerTurn = (actor.ClassConfig.FireBurnDamagePerTurn + atk * actor.ClassConfig.FireBurnAtkScaling) * sp;
                    bool isVap = primaryTarget != null && primaryTarget.Status.IsWetOrDebuffed;
                    if (isVap) srcFilter = DamageSourceFilter.ElementalReaction;
                    float vapBonus = isVap ? 10f : 0f;
                    rawDmg = atk * actor.ClassConfig.FireDamageMultiplier * sp + burnPerTurn * actor.ClassConfig.FireBurnTurns + vapBonus;
                    break;
                }

                case CombatActionType.MageCastWater:
                {
                    float sp = 1f + actor.GetMatchedWeaponSpecialValue(WeaponSpecialEffectType.BonusSpellPowerPercent) / 100f;
                    bool isVap = primaryTarget != null && primaryTarget.Status.IsBurning;
                    if (isVap) srcFilter = DamageSourceFilter.ElementalReaction;
                    float synBonus = isVap ? 12f
                        : ((primaryTarget != null && primaryTarget.IsShieldActive) ? 5f : 0f);
                    rawDmg = atk * actor.ClassConfig.WaterDamageMultiplier * sp + 8f + synBonus;
                    break;
                }

                case CombatActionType.MageCastLightning:
                {
                    float sp = 1f + actor.GetMatchedWeaponSpecialValue(WeaponSpecialEffectType.BonusSpellPowerPercent) / 100f;
                    float vsShield = (primaryTarget != null && (primaryTarget.IsShieldActive || primaryTarget.FirstHitBlockCharges > 0))
                        ? (1f + actor.ClassConfig.LightningVsShieldBonus)
                        : 1f;
                    float reactBonus = 0f;
                    if (primaryTarget != null)
                    {
                        if (primaryTarget.Status.IsBurning) { reactBonus += 11f; srcFilter = DamageSourceFilter.ElementalReaction; }
                        if (primaryTarget.Status.IsWetOrDebuffed) { reactBonus += 10f; srcFilter = DamageSourceFilter.ElementalReaction; }
                    }
                    rawDmg = atk * actor.ClassConfig.LightningDamageMultiplier * sp * vsShield * 1.18f + reactBonus;
                    break;
                }

                case CombatActionType.MageChannelCombo:
                    isAoe = cmd.ComboElements.Count >= 3;
                    srcFilter = DamageSourceFilter.ElementalReaction;
                    float mult = cmd.ComboElements.Count >= 3 ? actor.ClassConfig.Combo3SpellDamageBonus : actor.ClassConfig.Combo2SpellDamageBonus;
                    rawDmg = atk * 1.9f * mult * (actor.HpRatio > 0.45f ? 0.95f : 0.45f);
                    break;

                case CombatActionType.ArcherMultiShot:
                {
                    isAoe = true;
                    int cnt = Mathf.Max(1, cmd.TargetAiIds.Count);
                    float arrowMult = cnt == 2 ? (actor.ClassConfig.ArcherMultiShotDamageMultiplier + 0.08f) : actor.ClassConfig.ArcherMultiShotDamageMultiplier;
                    rawDmg = atk * arrowMult * cnt;
                    break;
                }

                case CombatActionType.ArcherSnipeShot:
                    rawDmg = atk * actor.ClassConfig.ArcherSnipeDamageMultiplier * 1.24f;
                    break;

                case CombatActionType.ArcherMarkedShot:
                {
                    float markBonus = (primaryTarget != null && !primaryTarget.Status.IsMarked && primaryTarget.HpRatio >= 0.40f) ? 14f : 3f;
                    rawDmg = atk * actor.ClassConfig.ArcherMarkedShotMultiplier + markBonus;
                    break;
                }

                case CombatActionType.PaladinRaiseShield:
                    selfHeal = actor.MaxHp * 0.22f * shieldMult;
                    return 0f;

                case CombatActionType.PaladinShieldBash:
                {
                    float baseDmg = atk * actor.ClassConfig.PaladinShieldBashAtkMultiplier
                                    + actor.EffectiveDefense * actor.ClassConfig.PaladinShieldBashDefMultiplier;
                    float disrupt = (primaryTarget != null && primaryTarget.IsChannelingCombo) ? 28f : 9f;
                    rawDmg = baseDmg + disrupt;
                    break;
                }

                case CombatActionType.MageHealTarget:
                {
                    float sp = 1f + actor.GetMatchedWeaponSpecialValue(WeaponSpecialEffectType.BonusSpellPowerPercent) / 100f;
                    int targetMax = primaryTarget != null ? primaryTarget.MaxHp : actor.MaxHp;
                    float expectedHeal = (actor.ClassConfig.MageHealAmount + targetMax * actor.ClassConfig.MageHealMaxHpPercent) * sp * healMult;
                    selfHeal = (primaryTarget != null && primaryTarget.AiId == actor.AiId)
                        ? Mathf.Min(actor.MaxHp - actor.CurrentHp, expectedHeal)
                        : 0f;
                    return 0f;
                }

                case CombatActionType.PaladinHealTarget:
                    return 0f;

                default:
                    rawDmg = atk;
                    break;
            }

            if (hasRules && rawDmg > 0f)
            {
                rawDmg *= rules.GetDamageDealtMult(actor.ClassType, srcFilter, cmd.ActionType);
                if (primaryTarget != null) rawDmg *= rules.GetDamageTakenMult(primaryTarget.ClassType);
            }
            return rawDmg;
        }

        private static float ScoreSingleAction(
            HeroUnit actor,
            CombatActionCommand cmd,
            IReadOnlyList<HeroUnit> allUnits,
            AiPersistentProfile memory,
            LearnedActionWeights w,
            float aggr)
        {
            float dmg = EstimateActionDamage(actor, cmd, allUnits, out HeroUnit target, out float selfHeal, out bool isAoe);
            float score = dmg * w.AggressionWeight + selfHeal * 1.35f * w.HealSelfWeight;

            if (cmd.ActionType == CombatActionType.PaladinRaiseShield)
            {
                // High value when multiple enemies are alive, slightly moderated in 1v1 so Paladin finishes fights
                int aliveEnemies = 0;
                for (int i = 0; i < allUnits.Count; i++)
                {
                    if (allUnits[i].AiId != actor.AiId && allUnits[i].IsAlive) aliveEnemies++;
                }
                score += 14f + aliveEnemies * 7f + (1f - actor.HpRatio) * 14f;
                return score;
            }

            if ((cmd.ActionType == CombatActionType.MageHealTarget || cmd.ActionType == CombatActionType.PaladinHealTarget) && target != null)
            {
                float healRuleMult = actor.RuleModifiers != null && actor.RuleModifiers.HasActiveModifiers
                    ? actor.RuleModifiers.GetHealingMult()
                    : 1f;
                if (healRuleMult <= 0.001f) return -50f;

                if (target.AiId == actor.AiId)
                {
                    float missing = actor.MaxHp - actor.CurrentHp;
                    if (missing < 20f && actor.HpRatio > 0.72f) return -18f;
                    return (missing * 1.55f * w.HealSelfWeight + (actor.HpRatio < 0.45f ? 28f : 8f)) * healRuleMult;
                }

                // Healing another AI makes sense if we trust them OR a 3rd AI is near winning (2/3 wins) and this ally needs to survive!
                var rec = memory?.GetOrCreateOpponent(target.AiId);
                float trust = rec != null ? rec.TrustScore : 0f;
                bool dangerousThirdLeader = false;
                for (int i = 0; i < allUnits.Count; i++)
                {
                    HeroUnit u = allUnits[i];
                    if (u.AiId != actor.AiId && u.AiId != target.AiId && u.IsAlive && u.RoundWins >= 2)
                    {
                        dangerousThirdLeader = true;
                        break;
                    }
                }

                if (target.HpRatio < 0.48f && (trust > 0.25f || dangerousThirdLeader))
                {
                    return (20f + Mathf.Max(0f, trust) * 18f + (dangerousThirdLeader ? 14f : 0f)) * healRuleMult;
                }
                return -30f;
            }

            if (cmd.ActionType == CombatActionType.MageChannelCombo)
            {
                // Channeling skips a turn (very risky in 4-player FFA now that Mage can multi-cast 2 instant skills!)
                if (actor.HpRatio < 0.55f) score -= 42f;
                else score -= 12f;
            }
            else if (actor.ClassType == HeroClassType.Mage &&
                     (cmd.ActionType == CombatActionType.MageCastFire ||
                      cmd.ActionType == CombatActionType.MageCastWater ||
                      cmd.ActionType == CombatActionType.MageCastLightning))
            {
                // Slight bonus when Mage has mana ready for a 2-skill burst this turn
                if (actor.MageState.SkillsCastThisTurn == 0 && actor.CurrentMana >= 65)
                {
                    score += 8f;
                }
            }

            if (target != null && target.AiId != actor.AiId)
            {
                // Lethal bonus
                if (dmg >= target.CurrentHp)
                {
                    score += 46f + target.RoundWins * 16f * w.LeaderFocusWeight;
                }

                // Focus leader close to 3 wins
                score += target.RoundWins * 10f * w.LeaderFocusWeight;

                // Focus grudges / low trust targets
                var rec = memory?.GetOrCreateOpponent(target.AiId);
                if (rec != null)
                {
                    score += Mathf.Max(0f, -rec.TrustScore) * 12f;
                    score += rec.EstimatedThreat * 8f;
                }

                // Interrupt Mage channeling combo
                if (target.IsChannelingCombo)
                {
                    score += 24f * w.AntiComboWeight;
                }

                // Focus Marked ('Điểm Yếu') targets (+20% damage from all sources!)
                if (target.Status.IsMarked && dmg > 0f)
                {
                    score += 10f * w.AggressionWeight;
                }

                // Shield-counter skills LOVE hitting an active Paladin Shield!
                if (cmd.ActionType == CombatActionType.WarriorShieldBreaker)
                {
                    if (target.IsShieldActive) score += 26f;
                    else if (!target.Status.IsArmorBroken && target.EffectiveDefense >= 8) score += 10f;
                }
                else if (cmd.ActionType == CombatActionType.MageCastLightning && target.IsShieldActive)
                {
                    score += 14f;
                }

                // Respect Paladin Shield: exact formula = absorbed / distinctAttackers!
                // ShieldBreaker & Lightning partially counter Shield so they don't get heavily penalized.
                if (target.IsShieldActive && dmg > 0f &&
                    cmd.ActionType != CombatActionType.WarriorShieldBreaker &&
                    cmd.ActionType != CombatActionType.MageCastLightning)
                {
                    float predictedAbsorbed = target.ShieldAbsorbedDamage + dmg * 0.55f;
                    float attackers = Mathf.Max(1f, target.ShieldAttackerIds.Count + (target.ShieldAttackerIds.Contains(actor.AiId) ? 0f : 1f));
                    float predictedDetonation = predictedAbsorbed / attackers;
                    float chargeFactor = target.ShieldAbsorbedDamage > 0 ? 0.85f : 0.42f;
                    score -= predictedDetonation * chargeFactor * (0.65f + w.ShieldRespectWeight * 0.55f) * (1.15f - aggr * 0.30f);
                }
            }

            if (isAoe)
            {
                score += 6f * w.AggressionWeight;
            }

            return score;
        }
    }
}
