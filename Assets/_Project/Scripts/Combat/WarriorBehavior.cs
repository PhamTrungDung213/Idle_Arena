using System;
using System.Collections.Generic;
using AIArena.Core;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Combat
{
    /// <summary>
    /// Warrior (Anti-Tank Bruiser / Duelist):
    /// - Basic lifesteal strike scaling with missing HP.
    /// - Shield Breaker ('Phá Giáp', CD 2): heavy 50% armor-piercing cleave that shreds 40% of active Paladin Shield
    ///   charge, reduces shield duration by 1 round, applies Armor Break (-35% DEF, 2 turns), and bypasses Thorns.
    /// - Berserk (<55% HP): gains 15% damage reduction and unlocks smart 2-target Cleave (AI selects best 2 targets).
    /// </summary>
    public sealed class WarriorBehavior : IClassBehavior
    {
        public HeroClassType ClassType => HeroClassType.Warrior;

        public bool OnTurnStart(HeroUnit actor, IReadOnlyList<HeroUnit> allUnits, CombatResolver resolver, System.Random rng)
        {
            if (actor.WarriorShieldBreakerCooldown > 0) actor.WarriorShieldBreakerCooldown--;
            return false;
        }

        public List<CombatActionCommand> GetAvailableActions(HeroUnit actor, IReadOnlyList<HeroUnit> aliveEnemies)
        {
            var actions = new List<CombatActionCommand>();
            for (int i = 0; i < aliveEnemies.Count; i++)
            {
                actions.Add(CombatActionCommand.CreateBasicAttack(actor.AiId, aliveEnemies[i].AiId));
            }

            // Active skill: Shield Breaker ('Phá Giáp') available above & below 55% HP!
            if (actor.WarriorShieldBreakerCooldown <= 0 && !actor.IsSkillDisabled(CombatActionType.WarriorShieldBreaker))
            {
                for (int i = 0; i < aliveEnemies.Count; i++)
                {
                    actions.Add(new CombatActionCommand
                    {
                        ActorAiId = actor.AiId,
                        ActionType = CombatActionType.WarriorShieldBreaker,
                        TargetAiIds = new List<int> { aliveEnemies[i].AiId }
                    });
                }
            }

            // Berserk smart 2-target Cleave (enumerates clean pairs so AI avoids allies & charged shields!)
            if (actor.IsBerserk && aliveEnemies.Count >= 2 && !actor.IsSkillDisabled(CombatActionType.WarriorSplitAttack))
            {
                for (int i = 0; i < aliveEnemies.Count; i++)
                {
                    for (int j = i + 1; j < aliveEnemies.Count; j++)
                    {
                        actions.Add(new CombatActionCommand
                        {
                            ActorAiId = actor.AiId,
                            ActionType = CombatActionType.WarriorSplitAttack,
                            TargetAiIds = new List<int> { aliveEnemies[i].AiId, aliveEnemies[j].AiId }
                        });
                    }
                }
            }

            return actions;
        }

        public string ExecuteAction(HeroUnit actor, CombatActionCommand command, IReadOnlyList<HeroUnit> allUnits, CombatResolver resolver, System.Random rng)
        {
            var cfg = actor.ClassConfig;
            float missingPct = actor.MissingHpRatio * 100f;
            float missingScale = 1f + missingPct * cfg.WarriorMissingHpDamagePerPercent;
            float baseRaw = actor.EffectiveAttack * missingScale;
            float lifesteal = cfg.WarriorLifestealRatio +
                              actor.GetMatchedWeaponSpecialValue(WeaponSpecialEffectType.BonusLifestealPercent) / 100f;

            if (command.ActionType == CombatActionType.WarriorShieldBreaker && actor.WarriorShieldBreakerCooldown <= 0 && !actor.IsSkillDisabled(CombatActionType.WarriorShieldBreaker))
            {
                HeroUnit breakerTarget = ResolveTarget(actor, command, allUnits);
                if (breakerTarget == null) return $"{actor.DisplayName} không có mục tiêu.";

                actor.WarriorShieldBreakerCooldown = actor.ApplyCooldownReduction(Mathf.Max(1, cfg.WarriorShieldBreakerCooldown), CombatActionType.WarriorShieldBreaker);
                bool shreddedShield = false;
                if (breakerTarget.IsShieldActive)
                {
                    breakerTarget.PaladinState.ShredShield(cfg.WarriorShieldBreakerShieldShred, turnReduction: 1);
                    shreddedShield = true;
                    EventBus.Instance.Publish(new ShieldStateChangedEvent
                    {
                        PaladinAiId = breakerTarget.AiId,
                        IsActive = breakerTarget.IsShieldActive,
                        RemainingRounds = breakerTarget.ShieldRemainingRounds,
                        AbsorbedDamageTotal = breakerTarget.ShieldAbsorbedDamage,
                        DistinctAttackerCount = breakerTarget.ShieldAttackerIds.Count
                    });
                }

                float breakerRaw = baseRaw * cfg.WarriorShieldBreakerMultiplier;
                int breakerDealt = resolver.DealDamage(
                    actor, breakerTarget, breakerRaw, rng,
                    armorPierce: cfg.WarriorShieldBreakerArmorPierce,
                    label: shreddedShield ? "Đập Vỡ Khiên!" : "Phá Giáp!",
                    canTriggerThorns: false,
                    sourceAction: CombatActionType.WarriorShieldBreaker);

                if (breakerTarget.IsAlive)
                {
                    breakerTarget.Status.ApplyArmorBreak(cfg.WarriorArmorBreakPercent, cfg.WarriorArmorBreakTurns);
                }

                int breakerHeal = Mathf.RoundToInt(breakerDealt * lifesteal);
                if (breakerHeal > 0) resolver.HealUnit(actor, actor, breakerHeal, isLifesteal: true);

                string shieldNote = shreddedShield ? " + phá 40% Khiên" : "";
                return $"{actor.DisplayName} tung Phá Giáp vào {breakerTarget.DisplayName} ({breakerDealt} ST, Vỡ Giáp{shieldNote}, hút {breakerHeal} HP)";
            }

            if (command.ActionType == CombatActionType.WarriorSplitAttack && actor.IsBerserk)
            {
                var chosenTargets = new List<HeroUnit>(2);
                if (command.TargetAiIds != null)
                {
                    for (int i = 0; i < command.TargetAiIds.Count && chosenTargets.Count < 2; i++)
                    {
                        var t = CombatResolver.FindById(allUnits, command.TargetAiIds[i]);
                        if (t != null && t.IsAlive && t.AiId != actor.AiId && !chosenTargets.Contains(t))
                            chosenTargets.Add(t);
                    }
                }
                if (chosenTargets.Count == 0)
                {
                    var aliveEnemies = CollectAliveEnemies(actor, allUnits);
                    Shuffle(aliveEnemies, rng);
                    for (int i = 0; i < Mathf.Min(2, aliveEnemies.Count); i++) chosenTargets.Add(aliveEnemies[i]);
                }

                float splitRaw = baseRaw * cfg.WarriorSplitAttackDamageRatio;
                int totalDealt = 0;
                var hitNames = new List<string>(2);

                for (int i = 0; i < chosenTargets.Count; i++)
                {
                    HeroUnit t = chosenTargets[i];
                    totalDealt += resolver.DealDamage(actor, t, splitRaw, rng, label: "Cuồng Loạn");
                    hitNames.Add(t.DisplayName);
                }

                int healAmt = Mathf.RoundToInt(totalDealt * lifesteal);
                if (healAmt > 0) resolver.HealUnit(actor, actor, healAmt, isLifesteal: true);
                return $"{actor.DisplayName} (Cuồng Loạn) Càn Quét {string.Join(" & ", hitNames)} ({totalDealt} ST, hút {healAmt} HP)";
            }

            HeroUnit target = ResolveTarget(actor, command, allUnits);
            if (target == null) return $"{actor.DisplayName} không có mục tiêu.";

            string tag = actor.IsBerserk ? "Cuồng Chém" : null;
            int dealt = resolver.DealDamage(actor, target, baseRaw, rng, label: tag);
            int heal = Mathf.RoundToInt(dealt * lifesteal);
            if (heal > 0) resolver.HealUnit(actor, actor, heal, isLifesteal: true);

            return $"{actor.DisplayName} chém {target.DisplayName} gây {dealt} ST (hút {heal} HP)";
        }

        private static List<HeroUnit> CollectAliveEnemies(HeroUnit actor, IReadOnlyList<HeroUnit> allUnits)
        {
            var list = new List<HeroUnit>(3);
            for (int i = 0; i < allUnits.Count; i++)
            {
                if (allUnits[i].AiId != actor.AiId && allUnits[i].IsAlive) list.Add(allUnits[i]);
            }
            return list;
        }

        private static HeroUnit ResolveTarget(HeroUnit actor, CombatActionCommand cmd, IReadOnlyList<HeroUnit> allUnits)
        {
            if (cmd.TargetAiIds != null && cmd.TargetAiIds.Count > 0)
            {
                HeroUnit t = CombatResolver.FindById(allUnits, cmd.TargetAiIds[0]);
                if (t != null && t.IsAlive) return t;
            }
            var enemies = CollectAliveEnemies(actor, allUnits);
            return enemies.Count > 0 ? enemies[0] : null;
        }

        private static void Shuffle<T>(List<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
