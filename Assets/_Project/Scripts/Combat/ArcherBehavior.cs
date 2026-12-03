using System;
using System.Collections.Generic;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Combat
{
    /// <summary>
    /// Archer (Marksman / Executioner — all attacks are ranged and bypass melee Thorns):
    /// - Quick Shot (Basic, 1.05x ATK)
    /// - Snipe Shot ('Bắn Tỉa', CD 1): 1.72x ATK with 25% armor pierce
    /// - Marked Shot ('Tên Đánh Dấu', CD 2): 1.25x ATK + Marks target (+20% incoming damage from ALL sources for 2 turns!)
    /// - Multi-Shot ('Liên Tiễn'): AI can fire at all 3 OR choose 2 enemies (avoids allies & charged shields!)
    /// </summary>
    public sealed class ArcherBehavior : IClassBehavior
    {
        public HeroClassType ClassType => HeroClassType.Archer;

        public bool OnTurnStart(HeroUnit actor, IReadOnlyList<HeroUnit> allUnits, CombatResolver resolver, System.Random rng)
        {
            if (actor.ArcherSnipeCooldown > 0) actor.ArcherSnipeCooldown--;
            if (actor.ArcherMarkedShotCooldown > 0) actor.ArcherMarkedShotCooldown--;
            return false;
        }

        public List<CombatActionCommand> GetAvailableActions(HeroUnit actor, IReadOnlyList<HeroUnit> aliveEnemies)
        {
            var actions = new List<CombatActionCommand>();
            if (aliveEnemies.Count == 0) return actions;

            // Reliable Quick Shot (always available)
            for (int i = 0; i < aliveEnemies.Count; i++)
            {
                actions.Add(CombatActionCommand.CreateBasicAttack(actor.AiId, aliveEnemies[i].AiId));
            }

            // Single-target Snipe Shot (CD 1)
            if (actor.ArcherSnipeCooldown <= 0 && !actor.IsSkillDisabled(CombatActionType.ArcherSnipeShot))
            {
                for (int i = 0; i < aliveEnemies.Count; i++)
                {
                    actions.Add(new CombatActionCommand
                    {
                        ActorAiId = actor.AiId,
                        ActionType = CombatActionType.ArcherSnipeShot,
                        TargetAiIds = new List<int> { aliveEnemies[i].AiId }
                    });
                }
            }

            // Marked Shot ('Tên Đánh Dấu', CD 2) -> amplifies ALL incoming damage on target by +20%!
            if (actor.ArcherMarkedShotCooldown <= 0 && !actor.IsSkillDisabled(CombatActionType.ArcherMarkedShot))
            {
                for (int i = 0; i < aliveEnemies.Count; i++)
                {
                    actions.Add(new CombatActionCommand
                    {
                        ActorAiId = actor.AiId,
                        ActionType = CombatActionType.ArcherMarkedShot,
                        TargetAiIds = new List<int> { aliveEnemies[i].AiId }
                    });
                }
            }

            // Multi-shot: full 3-target volley AND selective 2-target pairs (lets Archer avoid allies & charged shields!)
            if (aliveEnemies.Count >= 2 && !actor.IsSkillDisabled(CombatActionType.ArcherMultiShot))
            {
                var allTargets = new List<int>(3);
                int maxTargets = Mathf.Min(actor.ClassConfig.ArcherMultiShotTargets, aliveEnemies.Count);
                for (int i = 0; i < maxTargets; i++) allTargets.Add(aliveEnemies[i].AiId);

                actions.Add(new CombatActionCommand
                {
                    ActorAiId = actor.AiId,
                    ActionType = CombatActionType.ArcherMultiShot,
                    TargetAiIds = allTargets
                });

                if (aliveEnemies.Count >= 3)
                {
                    for (int i = 0; i < aliveEnemies.Count; i++)
                    {
                        for (int j = i + 1; j < aliveEnemies.Count; j++)
                        {
                            actions.Add(new CombatActionCommand
                            {
                                ActorAiId = actor.AiId,
                                ActionType = CombatActionType.ArcherMultiShot,
                                TargetAiIds = new List<int> { aliveEnemies[i].AiId, aliveEnemies[j].AiId }
                            });
                        }
                    }
                }
            }

            return actions;
        }

        public string ExecuteAction(HeroUnit actor, CombatActionCommand command, IReadOnlyList<HeroUnit> allUnits, CombatResolver resolver, System.Random rng)
        {
            var cfg = actor.ClassConfig;

            if (command.ActionType == CombatActionType.ArcherMultiShot)
            {
                var targets = new List<HeroUnit>(3);
                for (int i = 0; i < command.TargetAiIds.Count && targets.Count < cfg.ArcherMultiShotTargets; i++)
                {
                    HeroUnit t = CombatResolver.FindById(allUnits, command.TargetAiIds[i]);
                    if (t != null && t.IsAlive && t.AiId != actor.AiId && !targets.Contains(t))
                    {
                        targets.Add(t);
                    }
                }

                if (targets.Count == 0)
                {
                    for (int i = 0; i < allUnits.Count && targets.Count < cfg.ArcherMultiShotTargets; i++)
                    {
                        if (allUnits[i].AiId != actor.AiId && allUnits[i].IsAlive) targets.Add(allUnits[i]);
                    }
                }

                // Selective 2-arrow volley gets a slight focus bonus over 3-arrow spread
                float perArrowMult = targets.Count == 2 ? (cfg.ArcherMultiShotDamageMultiplier + 0.08f) : cfg.ArcherMultiShotDamageMultiplier;
                float perArrowRaw = actor.EffectiveAttack * perArrowMult;
                int total = 0;
                var names = new List<string>(targets.Count);
                for (int i = 0; i < targets.Count; i++)
                {
                    total += resolver.DealDamage(actor, targets[i], perArrowRaw, rng, label: "Liên Tiễn", canTriggerThorns: false);
                    names.Add(targets[i].DisplayName);
                }

                return $"{actor.DisplayName} bắn Liên Tiễn vào {string.Join(", ", names)} (tổng {total} ST)";
            }

            HeroUnit single = ResolveSingleTarget(actor, command, allUnits);
            if (single == null) return $"{actor.DisplayName} không có mục tiêu.";

            if (command.ActionType == CombatActionType.ArcherMarkedShot && actor.ArcherMarkedShotCooldown <= 0 && !actor.IsSkillDisabled(CombatActionType.ArcherMarkedShot))
            {
                actor.ArcherMarkedShotCooldown = actor.ApplyCooldownReduction(Mathf.Max(1, cfg.ArcherMarkedShotCooldown), CombatActionType.ArcherMarkedShot);
                float markRaw = actor.EffectiveAttack * cfg.ArcherMarkedShotMultiplier;
                int dealt = resolver.DealDamage(actor, single, markRaw, rng, label: "Đánh Dấu!", canTriggerThorns: false, sourceAction: CombatActionType.ArcherMarkedShot);
                if (single.IsAlive)
                {
                    single.Status.ApplyMarked(cfg.ArcherMarkBonusDamagePercent, cfg.ArcherMarkTurns);
                }
                return $"{actor.DisplayName} bắn Tên Đánh Dấu vào {single.DisplayName} ({dealt} ST, +20% ST nhận)";
            }

            if (command.ActionType == CombatActionType.ArcherSnipeShot && actor.ArcherSnipeCooldown <= 0 && !actor.IsSkillDisabled(CombatActionType.ArcherSnipeShot))
            {
                actor.ArcherSnipeCooldown = actor.ApplyCooldownReduction(Mathf.Max(1, cfg.ArcherSnipeCooldown), CombatActionType.ArcherSnipeShot);
                float snipeRaw = actor.EffectiveAttack * cfg.ArcherSnipeDamageMultiplier;
                int dealt = resolver.DealDamage(actor, single, snipeRaw, rng, armorPierce: 0.25f, label: "Bắn Tỉa", canTriggerThorns: false, sourceAction: CombatActionType.ArcherSnipeShot);
                return $"{actor.DisplayName} Bắn Tỉa xuyên giáp vào {single.DisplayName} ({dealt} ST)";
            }

            int basic = resolver.DealDamage(actor, single, actor.EffectiveAttack * 1.05f, rng, canTriggerThorns: false);
            return $"{actor.DisplayName} bắn nhanh vào {single.DisplayName} ({basic} ST)";
        }

        private static HeroUnit ResolveSingleTarget(HeroUnit actor, CombatActionCommand cmd, IReadOnlyList<HeroUnit> allUnits)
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
