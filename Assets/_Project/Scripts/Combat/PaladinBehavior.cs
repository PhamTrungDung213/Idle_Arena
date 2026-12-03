using System;
using System.Collections.Generic;
using AIArena.Core;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Combat
{
    /// <summary>
    /// Paladin (Tactical Counter Tank):
    /// - Aegis Shield (3 rounds, CD 2): reduces incoming damage and detonates upon expiry using
    ///   PerTargetDamage = (TotalDamageTaken / DistinctAttackersOnShield) * Multiplier.
    ///   FFA Counterplay rule: enemies who HIT the shield take 100% detonation; enemies who smartly avoided it
    ///   only take 35% shockwave splash!
    /// - Shield Bash ('Đập Khiên', CD 2): scales with ATK + DEF, suppresses target's ATK & Crit (-20%, 1 turn),
    ///   and interrupts a channeling Mage combo.
    /// </summary>
    public sealed class PaladinBehavior : IClassBehavior
    {
        public HeroClassType ClassType => HeroClassType.Paladin;

        public bool OnTurnStart(HeroUnit actor, IReadOnlyList<HeroUnit> allUnits, CombatResolver resolver, System.Random rng)
        {
            if (actor.PaladinShieldBashCooldown > 0) actor.PaladinShieldBashCooldown--;

            if (actor.IsShieldActive)
            {
                actor.ShieldRemainingRounds--;
                if (actor.ShieldRemainingRounds <= 0)
                {
                    DetonateShield(actor, allUnits, resolver);
                }
                else
                {
                    EventBus.Instance.Publish(new ShieldStateChangedEvent
                    {
                        PaladinAiId = actor.AiId,
                        IsActive = true,
                        RemainingRounds = actor.ShieldRemainingRounds,
                        AbsorbedDamageTotal = actor.ShieldAbsorbedDamage,
                        DistinctAttackerCount = actor.ShieldAttackerIds.Count
                    });
                }
            }
            else if (actor.PaladinState.ShieldCooldown > 0)
            {
                actor.PaladinState.ShieldCooldown--;
            }

            return false;
        }

        public List<CombatActionCommand> GetAvailableActions(HeroUnit actor, IReadOnlyList<HeroUnit> aliveEnemies)
        {
            var actions = new List<CombatActionCommand>();

            // Basic attack (damage unchanged whether shielded or not)
            for (int i = 0; i < aliveEnemies.Count; i++)
            {
                actions.Add(CombatActionCommand.CreateBasicAttack(actor.AiId, aliveEnemies[i].AiId));
            }

            // Shield Bash ('Đập Khiên'): active disruptive attack (CD 2)
            if (actor.PaladinShieldBashCooldown <= 0 && !actor.IsSkillDisabled(CombatActionType.PaladinShieldBash))
            {
                for (int i = 0; i < aliveEnemies.Count; i++)
                {
                    actions.Add(new CombatActionCommand
                    {
                        ActorAiId = actor.AiId,
                        ActionType = CombatActionType.PaladinShieldBash,
                        TargetAiIds = new List<int> { aliveEnemies[i].AiId }
                    });
                }
            }

            // Aegis Shield (only if not currently shielded and not on post-detonation cooldown)
            if (!actor.IsShieldActive && actor.PaladinState.ShieldCooldown <= 0 && !actor.IsSkillDisabled(CombatActionType.PaladinRaiseShield))
            {
                actions.Add(new CombatActionCommand
                {
                    ActorAiId = actor.AiId,
                    ActionType = CombatActionType.PaladinRaiseShield
                });
            }

            return actions;
        }

        public string ExecuteAction(HeroUnit actor, CombatActionCommand command, IReadOnlyList<HeroUnit> allUnits, CombatResolver resolver, System.Random rng)
        {
            var cfg = actor.ClassConfig;
            switch (command.ActionType)
            {
                case CombatActionType.PaladinRaiseShield:
                    if (actor.PaladinState.IsActive || actor.PaladinState.ShieldCooldown > 0 || actor.IsSkillDisabled(CombatActionType.PaladinRaiseShield)) goto default;
                    actor.PaladinState.Activate(cfg.PaladinShieldDurationRounds);

                    EventBus.Instance.Publish(new ShieldStateChangedEvent
                    {
                        PaladinAiId = actor.AiId,
                        IsActive = true,
                        RemainingRounds = actor.PaladinState.RemainingRounds,
                        AbsorbedDamageTotal = 0,
                        DistinctAttackerCount = 0
                    });
                    return $"{actor.DisplayName} dựng Khiên Thánh ({actor.PaladinState.RemainingRounds} vòng)!";

                case CombatActionType.PaladinShieldBash:
                {
                    if (actor.PaladinShieldBashCooldown > 0 || actor.IsSkillDisabled(CombatActionType.PaladinShieldBash)) goto default;
                    HeroUnit bashTarget = ResolveTarget(actor, command, allUnits);
                    if (bashTarget == null) return $"{actor.DisplayName} không có mục tiêu.";

                    actor.PaladinShieldBashCooldown = actor.ApplyCooldownReduction(Mathf.Max(1, cfg.PaladinShieldBashCooldown), CombatActionType.PaladinShieldBash);
                    float rawBash = actor.EffectiveAttack * cfg.PaladinShieldBashAtkMultiplier
                                    + actor.EffectiveDefense * cfg.PaladinShieldBashDefMultiplier;
                    int bashDmg = resolver.DealDamage(actor, bashTarget, rawBash, rng, label: "Đập Khiên!", sourceAction: CombatActionType.PaladinShieldBash);

                    bool interrupted = false;
                    if (bashTarget.IsAlive)
                    {
                        bashTarget.Status.ApplyAttackDebuff(cfg.PaladinShieldBashDebuffPercent, 1);
                        bashTarget.Status.ApplyCritDebuff(cfg.PaladinShieldBashDebuffPercent, 1);
                        if (bashTarget.IsChannelingCombo)
                        {
                            bashTarget.MageState.ClearChannel();
                            interrupted = true;
                        }
                    }

                    string intNote = interrupted ? " · Ngắt Combo!" : " · Áp Chế -20% Công/Chí mạng";
                    return $"{actor.DisplayName} Đập Khiên vào {bashTarget.DisplayName} ({bashDmg} ST{intNote})";
                }

                default:
                    HeroUnit target = ResolveTarget(actor, command, allUnits);
                    if (target == null) return $"{actor.DisplayName} không có mục tiêu.";
                    // Basic attack damage is identical with or without shield!
                    int dealt = resolver.DealDamage(actor, target, actor.EffectiveAttack, rng);
                    return $"{actor.DisplayName} đánh thường {target.DisplayName} ({dealt} ST)";
            }
        }

        private static void DetonateShield(HeroUnit actor, IReadOnlyList<HeroUnit> allUnits, CombatResolver resolver)
        {
            var cfg = actor.ClassConfig;
            float mult = cfg != null ? cfg.PaladinShieldDetonationMultiplier : 0.65f;
            float nonAttackerRatio = cfg != null ? cfg.PaladinNonAttackerDetonationRatio : 0.35f;
            int cd = cfg != null ? cfg.PaladinShieldCooldown : 2;

            var directAttackers = new HashSet<int>(actor.PaladinState.AttackerIds);
            actor.PaladinState.ConsumeDetonation(out int totalTaken, out int attackerCount);
            actor.PaladinState.ShieldCooldown = actor.ApplyCooldownReduction(cd, CombatActionType.PaladinRaiseShield);

            EventBus.Instance.Publish(new ShieldStateChangedEvent
            {
                PaladinAiId = actor.AiId,
                IsActive = false,
                RemainingRounds = 0,
                AbsorbedDamageTotal = 0,
                DistinctAttackerCount = 0
            });

            if (totalTaken <= 0 || attackerCount <= 0)
            {
                return;
            }

            // Core formula: DamagePerTarget = (TotalDamageTaken / DistinctAttackersWhoHitShield) * Multiplier
            // Fair FFA rule: direct attackers take 100% reflection (100% pierce); non-attackers only take 35% shockwave (35% pierce)!
            float damagePerTarget = (totalTaken / (float)attackerCount) * mult;
            var hitIds = new List<int>(3);

            for (int i = 0; i < allUnits.Count; i++)
            {
                HeroUnit enemy = allUnits[i];
                if (enemy.AiId == actor.AiId || !enemy.IsAlive) continue;

                bool hitMyShield = directAttackers.Contains(enemy.AiId);
                float dmg = hitMyShield ? damagePerTarget : (damagePerTarget * nonAttackerRatio);
                float pierce = hitMyShield ? 1.0f : 0.35f;
                if (dmg < 1f) continue;

                resolver.DealDamage(
                    actor,
                    enemy,
                    dmg,
                    rng: null,
                    armorPierce: pierce,
                    canCrit: false,
                    isShieldDetonation: true,
                    label: hitMyShield ? "Nổ Khiên!" : "Dư Chấn!",
                    canTriggerThorns: false);
                hitIds.Add(enemy.AiId);
            }

            EventBus.Instance.Publish(new CombatActionExecutedEvent
            {
                ActorAiId = actor.AiId,
                TargetAiIds = hitIds.ToArray(),
                ActionType = CombatActionType.PaladinRaiseShield,
                Description = $"{actor.DisplayName} NỔ KHIÊN! ({totalTaken}/{attackerCount} = {Mathf.RoundToInt(damagePerTarget)} ST phản kẻ đánh)"
            });
        }

        private static HeroUnit ResolveTarget(HeroUnit actor, CombatActionCommand cmd, IReadOnlyList<HeroUnit> allUnits)
        {
            if (cmd.TargetAiIds != null && cmd.TargetAiIds.Count > 0)
            {
                HeroUnit t = CombatResolver.FindById(allUnits, cmd.TargetAiIds[0]);
                if (t != null && t.IsAlive) return t;
            }
            for (int i = 0; i < allUnits.Count; i++)
            {
                if (allUnits[i].AiId != actor.AiId && allUnits[i].IsAlive) return allUnits[i];
            }
            return null;
        }
    }
}
