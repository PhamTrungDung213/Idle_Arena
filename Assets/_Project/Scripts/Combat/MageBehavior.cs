using System;
using System.Collections.Generic;
using AIArena.Core;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Combat
{
    /// <summary>
    /// Mage: Fire/Water/Lightning + Targeted Heal (self or chosen other hero) with 1-turn cooldowns,
    /// multi-cast up to 2 distinct skills per turn (gated tightly by Mana + 1s internal cast delay),
    /// plus option to channel an amplified Elemental Combo.
    /// </summary>
    public sealed class MageBehavior : IClassBehavior
    {
        public HeroClassType ClassType => HeroClassType.Mage;

        public bool OnTurnStart(HeroUnit actor, IReadOnlyList<HeroUnit> allUnits, CombatResolver resolver, System.Random rng)
        {
            actor.MageState.BeginTurn();
            actor.MageState.TickCooldowns();

            int bonusMana = Mathf.RoundToInt(actor.GetMatchedWeaponSpecialValue(WeaponSpecialEffectType.ManaRegenPerTurn))
                            + GetMatchedStaffTierManaRegen(actor);
            actor.AddMana(actor.ClassConfig.ManaRegenPerTurn + bonusMana);
            EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = actor.AiId });

            // If Mage spent the previous turn channeling a 2- or 3-spell combo, unleash it now!
            if (actor.MageState.IsChannelingCombo && actor.MageState.ChanneledElements.Count >= 2)
            {
                UnleashChanneledCombo(actor, allUnits, resolver, rng);
                return true; // Turn consumed by combo release
            }

            return false;
        }

        public List<CombatActionCommand> GetAvailableActions(HeroUnit actor, IReadOnlyList<HeroUnit> aliveEnemies)
        {
            var actions = new List<CombatActionCommand>();
            if (aliveEnemies.Count == 0 || actor.ClassConfig == null) return actions;

            int maxPerTurn = Mathf.Max(1, actor.ClassConfig.MageMaxSkillsPerTurn);
            if (actor.MageState.SkillsCastThisTurn >= maxPerTurn) return actions;

            bool isFollowUp = actor.MageState.SkillsCastThisTurn > 0;
            bool fireReady = CanCast(actor, MageElement.Fire);
            bool waterReady = CanCast(actor, MageElement.Water);
            bool boltReady = CanCast(actor, MageElement.Lightning);
            bool healReady = CanCastHeal(actor);

            for (int i = 0; i < aliveEnemies.Count; i++)
            {
                int tid = aliveEnemies[i].AiId;
                if (!isFollowUp)
                {
                    actions.Add(CombatActionCommand.CreateBasicAttack(actor.AiId, tid));
                }

                if (fireReady)
                {
                    actions.Add(new CombatActionCommand { ActorAiId = actor.AiId, ActionType = CombatActionType.MageCastFire, TargetAiIds = new List<int> { tid } });
                }
                if (waterReady)
                {
                    actions.Add(new CombatActionCommand { ActorAiId = actor.AiId, ActionType = CombatActionType.MageCastWater, TargetAiIds = new List<int> { tid } });
                }
                if (boltReady)
                {
                    actions.Add(new CombatActionCommand { ActorAiId = actor.AiId, ActionType = CombatActionType.MageCastLightning, TargetAiIds = new List<int> { tid } });
                }
            }

            // Targeted Heal: self OR any other alive unit (supports alliances/saving underdogs!)
            if (healReady)
            {
                actions.Add(new CombatActionCommand
                {
                    ActorAiId = actor.AiId,
                    ActionType = CombatActionType.MageHealTarget,
                    TargetAiIds = new List<int> { actor.AiId }
                });

                for (int i = 0; i < aliveEnemies.Count; i++)
                {
                    actions.Add(new CombatActionCommand
                    {
                        ActorAiId = actor.AiId,
                        ActionType = CombatActionType.MageHealTarget,
                        TargetAiIds = new List<int> { aliveEnemies[i].AiId }
                    });
                }
            }

            // Channeling 2- or 3-spell combos only on first action of turn
            if (!isFollowUp && !actor.IsSkillDisabled(CombatActionType.MageChannelCombo))
            {
                var readyElems = new List<MageElement>(3);
                if (actor.FireCooldown <= 0 && !actor.IsSkillDisabled(CombatActionType.MageCastFire)) readyElems.Add(MageElement.Fire);
                if (actor.WaterCooldown <= 0 && !actor.IsSkillDisabled(CombatActionType.MageCastWater)) readyElems.Add(MageElement.Water);
                if (actor.LightningCooldown <= 0 && !actor.IsSkillDisabled(CombatActionType.MageCastLightning)) readyElems.Add(MageElement.Lightning);

                if (readyElems.Count >= 2)
                {
                    for (int t = 0; t < aliveEnemies.Count; t++)
                    {
                        int tid = aliveEnemies[t].AiId;
                        if (readyElems.Count == 3 && actor.CurrentMana >= GetComboCost(actor, readyElems))
                        {
                            actions.Add(new CombatActionCommand
                            {
                                ActorAiId = actor.AiId,
                                ActionType = CombatActionType.MageChannelCombo,
                                TargetAiIds = new List<int> { tid },
                                ComboElements = new List<MageElement>(readyElems)
                            });
                        }

                        for (int a = 0; a < readyElems.Count; a++)
                        {
                            for (int b = a + 1; b < readyElems.Count; b++)
                            {
                                var pair = new List<MageElement> { readyElems[a], readyElems[b] };
                                if (actor.CurrentMana >= GetComboCost(actor, pair))
                                {
                                    actions.Add(new CombatActionCommand
                                    {
                                        ActorAiId = actor.AiId,
                                        ActionType = CombatActionType.MageChannelCombo,
                                        TargetAiIds = new List<int> { tid },
                                        ComboElements = pair
                                    });
                                }
                            }
                        }
                    }
                }
            }

            return actions;
        }

        public string ExecuteAction(HeroUnit actor, CombatActionCommand command, IReadOnlyList<HeroUnit> allUnits, CombatResolver resolver, System.Random rng)
        {
            float spellPower = 1f + actor.GetMatchedWeaponSpecialValue(WeaponSpecialEffectType.BonusSpellPowerPercent) / 100f;

            if (command.ActionType == CombatActionType.MageHealTarget)
            {
                if (!CanCastHeal(actor) || !actor.TrySpendMana(actor.ClassConfig.MageHealManaCost))
                {
                    if (actor.MageState.SkillsCastThisTurn > 0) return $"{actor.DisplayName} không đủ mana tung tiếp.";
                    goto FallbackBasic;
                }

                actor.MageHealCooldown = actor.ApplyCooldownReduction(actor.ClassConfig.MageHealCooldown, CombatActionType.MageHealTarget);
                actor.MageState.RecordTurnSkillUse(CombatActionType.MageHealTarget);

                HeroUnit healTarget = command.TargetAiIds.Count > 0
                    ? CombatResolver.FindById(allUnits, command.TargetAiIds[0])
                    : actor;
                if (healTarget == null || !healTarget.IsAlive) healTarget = actor;

                int healAmt = Mathf.RoundToInt((actor.ClassConfig.MageHealAmount + healTarget.MaxHp * actor.ClassConfig.MageHealMaxHpPercent) * spellPower);
                int healed = resolver.HealUnit(actor, healTarget, healAmt);
                EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = actor.AiId });
                string who = healTarget.AiId == actor.AiId ? "bản thân" : healTarget.DisplayName;
                return $"{actor.DisplayName} Hồi Máu cho {who} (+{healed} HP)";
            }

            HeroUnit target = ResolveTarget(actor, command, allUnits);
            if (target == null) return $"{actor.DisplayName} không có mục tiêu.";

            switch (command.ActionType)
            {
                case CombatActionType.MageCastFire:
                {
                    if (!TrySpendAndCooldown(actor, MageElement.Fire)) goto FallbackBasic;
                    actor.MageState.RecordTurnSkillUse(CombatActionType.MageCastFire);
                    bool vaporize = target.Status.IsWetOrDebuffed;
                    float fireRaw = actor.EffectiveAttack * actor.ClassConfig.FireDamageMultiplier * spellPower
                                    * (vaporize ? (1f + actor.ClassConfig.MageVaporizeBonusPercent) : 1f);
                    int fireDmg = resolver.DealDamage(actor, target, fireRaw, rng, label: vaporize ? "BỐC HƠI!" : "Lửa", canTriggerThorns: false);
                    if (vaporize && actor.ClassConfig.WaterSynergyManaGain > 0)
                    {
                        actor.AddMana(actor.ClassConfig.WaterSynergyManaGain);
                    }
                    if (target.IsAlive)
                    {
                        int scaledBurn = Mathf.Max(
                            actor.ClassConfig.FireBurnDamagePerTurn,
                            Mathf.RoundToInt((actor.ClassConfig.FireBurnDamagePerTurn + actor.EffectiveAttack * actor.ClassConfig.FireBurnAtkScaling) * spellPower));
                        target.Status.ApplyBurn(actor.AiId, scaledBurn, actor.ClassConfig.FireBurnTurns);
                    }
                    EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = actor.AiId });
                    return vaporize
                        ? $"{actor.DisplayName} kích nổ BỐC HƠI lên {target.DisplayName} ({fireDmg} ST, +{actor.ClassConfig.WaterSynergyManaGain} MP)"
                        : $"{actor.DisplayName} tung Cầu Lửa vào {target.DisplayName} ({fireDmg} ST + Thiêu đốt)";
                }

                case CombatActionType.MageCastWater:
                {
                    if (!TrySpendAndCooldown(actor, MageElement.Water)) goto FallbackBasic;
                    actor.MageState.RecordTurnSkillUse(CombatActionType.MageCastWater);
                    bool vaporize = target.Status.IsBurning;
                    bool shieldSynergy = !vaporize && target.IsShieldActive;
                    float waterRaw = actor.EffectiveAttack * actor.ClassConfig.WaterDamageMultiplier * spellPower
                                     * (vaporize ? (1f + actor.ClassConfig.MageVaporizeBonusPercent) : 1f);
                    int waterDmg = resolver.DealDamage(actor, target, waterRaw, rng, label: vaporize ? "BỐC HƠI!" : "Nước", canTriggerThorns: false);
                    if (target.IsAlive) target.Status.ApplyAttackDebuff(actor.ClassConfig.WaterAttackDebuffPercent, actor.ClassConfig.WaterDebuffTurns);
                    int mpGain = vaporize ? actor.ClassConfig.WaterSynergyManaGain : (shieldSynergy ? Mathf.Max(4, actor.ClassConfig.WaterSynergyManaGain / 2) : 0);
                    if (mpGain > 0) actor.AddMana(mpGain);
                    EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = actor.AiId });
                    return vaporize
                        ? $"{actor.DisplayName} kích nổ BỐC HƠI lên {target.DisplayName} ({waterDmg} ST, +{mpGain} MP)"
                        : $"{actor.DisplayName} tung Sóng Nước vào {target.DisplayName} ({waterDmg} ST + Giảm ATK{(mpGain > 0 ? $", +{mpGain} MP" : "")})";
                }

                case CombatActionType.MageCastLightning:
                {
                    if (!TrySpendAndCooldown(actor, MageElement.Lightning)) goto FallbackBasic;
                    actor.MageState.RecordTurnSkillUse(CombatActionType.MageCastLightning);
                    bool vsShield = target.IsShieldActive || target.FirstHitBlockCharges > 0;
                    bool wasBurning = target.Status.IsBurning;
                    bool wasWet = target.Status.IsWetOrDebuffed;
                    float boltMult = actor.ClassConfig.LightningDamageMultiplier * (vsShield ? (1f + actor.ClassConfig.LightningVsShieldBonus) : 1f);
                    float boltRaw = actor.EffectiveAttack * boltMult * spellPower;
                    string boltLabel = wasBurning ? "QUÁ TẢI!" : (wasWet ? "ĐIỆN CẢM!" : (vsShield ? "Sét Phá Khiên!" : "Sét"));
                    int boltDmg = resolver.DealDamage(
                        actor, target, boltRaw, rng,
                        armorPierce: actor.ClassConfig.LightningArmorPierce,
                        label: boltLabel,
                        canTriggerThorns: false);

                    // Elemental Reaction: Overload ('Quá Tải' = Fire + Lightning) detonates remaining Burn immediately!
                    int overloadBonus = 0;
                    if (wasBurning && target.IsAlive && actor.ClassConfig.MageOverloadBurnDetonateMult > 0f)
                    {
                        int remBurn = target.Status.ConsumeRemainingBurnDamage();
                        if (remBurn > 0)
                        {
                            overloadBonus = resolver.DealDamage(
                                actor, target, remBurn * actor.ClassConfig.MageOverloadBurnDetonateMult, rng,
                                armorPierce: 0.75f, canCrit: false, label: "QUÁ TẢI!", canTriggerThorns: false, canTriggerDiplomacy: false);
                        }
                    }

                    // Elemental Reaction: Electro-Charge ('Điện Cảm' = Water + Lightning) chains 30% splash to 1 other enemy!
                    int chainDmg = 0;
                    if (wasWet && actor.ClassConfig.MageElectroChargeSplashRatio > 0f)
                    {
                        HeroUnit chainTarget = FindElectroChargeTarget(actor, target, allUnits);
                        if (chainTarget != null)
                        {
                            chainDmg = resolver.DealDamage(
                                actor, chainTarget, boltRaw * actor.ClassConfig.MageElectroChargeSplashRatio, rng,
                                armorPierce: 0.50f, canCrit: false, label: "ĐIỆN CẢM!", canTriggerThorns: false, canTriggerDiplomacy: false);
                        }
                    }

                    EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = actor.AiId });
                    string extra = overloadBonus > 0 ? $" + QUÁ TẢI {overloadBonus} ST" : (chainDmg > 0 ? $" + ĐIỆN CẢM lan {chainDmg} ST" : "");
                    return $"{actor.DisplayName} giáng Thiên Lôi vào {target.DisplayName} ({boltDmg} ST{extra})";
                }

                case CombatActionType.MageChannelCombo:
                    if (command.ComboElements == null || command.ComboElements.Count < 2) goto FallbackBasic;
                    int totalCost = GetComboCost(actor, command.ComboElements);
                    if (!actor.TrySpendMana(totalCost)) goto FallbackBasic;

                    actor.MageState.BeginChannel(command.ComboElements, target.AiId);
                    foreach (MageElement el in command.ComboElements)
                    {
                        SetCooldown(actor, el);
                    }
                    EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = actor.AiId });
                    var elemNames = new List<string>(command.ComboElements.Count);
                    for (int i = 0; i < command.ComboElements.Count; i++)
                    {
                        elemNames.Add(command.ComboElements[i] switch
                        {
                            MageElement.Fire => "Lửa",
                            MageElement.Water => "Nước",
                            MageElement.Lightning => "Sét",
                            _ => command.ComboElements[i].ToString()
                        });
                    }
                    return $"{actor.DisplayName} bỏ lượt tích tụ Combo [{string.Join("+", elemNames)}]!";

                default:
                    goto FallbackBasic;
            }

            FallbackBasic:
            HeroUnit basicTarget = ResolveTarget(actor, command, allUnits);
            if (basicTarget == null) return $"{actor.DisplayName} không có mục tiêu.";
            int basic = resolver.DealDamage(actor, basicTarget, actor.EffectiveAttack, rng, canTriggerThorns: false);
            actor.AddMana(actor.ClassConfig.BasicAttackManaGain);
            EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = actor.AiId });
            return $"{actor.DisplayName} đánh thường {basicTarget.DisplayName} ({basic} ST, +{actor.ClassConfig.BasicAttackManaGain} MP)";
        }

        private void UnleashChanneledCombo(HeroUnit actor, IReadOnlyList<HeroUnit> allUnits, CombatResolver resolver, System.Random rng)
        {
            var elems = new List<MageElement>(actor.MageState.ChanneledElements);
            int targetId = actor.MageState.ChanneledTargetAiId;
            actor.MageState.ClearChannel();

            HeroUnit primary = CombatResolver.FindById(allUnits, targetId);
            if (primary == null || !primary.IsAlive)
            {
                for (int i = 0; i < allUnits.Count; i++)
                {
                    if (allUnits[i].AiId != actor.AiId && allUnits[i].IsAlive)
                    {
                        primary = allUnits[i];
                        break;
                    }
                }
            }
            if (primary == null) return;

            bool hasFire = elems.Contains(MageElement.Fire);
            bool hasWater = elems.Contains(MageElement.Water);
            bool hasBolt = elems.Contains(MageElement.Lightning);

            float spellPower = 1f + actor.GetMatchedWeaponSpecialValue(WeaponSpecialEffectType.BonusSpellPowerPercent) / 100f;
            float baseSum = 0f;
            if (hasFire) baseSum += actor.ClassConfig.FireDamageMultiplier;
            if (hasWater) baseSum += actor.ClassConfig.WaterDamageMultiplier;
            if (hasBolt) baseSum += actor.ClassConfig.LightningDamageMultiplier;

            float comboMult = elems.Count >= 3 ? actor.ClassConfig.Combo3SpellDamageBonus : actor.ClassConfig.Combo2SpellDamageBonus;
            float rawDamage = actor.EffectiveAttack * (baseSum * 0.65f) * comboMult * spellPower;
            float pierce = hasBolt ? actor.ClassConfig.LightningArmorPierce : 0f;

            string comboName = (hasFire, hasWater, hasBolt) switch
            {
                (true, true, true) => "Bão Nguyên Tố",
                (true, true, false) => "Hơi Nước Nổ",
                (true, false, true) => "Quá Tải Plasma",
                _ => "Điện Giật Lan"
            };

            var hitIds = new List<int>();
            if (elems.Count >= 3 || (hasWater && hasBolt))
            {
                // AoE splash on 3-element storm or Water+Lightning conduction
                for (int i = 0; i < allUnits.Count; i++)
                {
                    HeroUnit u = allUnits[i];
                    if (u.AiId == actor.AiId || !u.IsAlive) continue;
                    float ratio = u.AiId == primary.AiId ? 1.0f : 0.7f;
                    resolver.DealDamage(actor, u, rawDamage * ratio, rng, armorPierce: pierce, isCombo: true, label: comboName, canTriggerThorns: false);
                    ApplyComboDebuffs(actor, u, hasFire, hasWater);
                    hitIds.Add(u.AiId);
                }
            }
            else
            {
                resolver.DealDamage(actor, primary, rawDamage, rng, armorPierce: pierce, isCombo: true, label: comboName, canTriggerThorns: false);
                ApplyComboDebuffs(actor, primary, hasFire, hasWater);
                hitIds.Add(primary.AiId);
            }

            EventBus.Instance.Publish(new CombatActionExecutedEvent
            {
                ActorAiId = actor.AiId,
                TargetAiIds = hitIds.ToArray(),
                ActionType = CombatActionType.MageChannelCombo,
                Description = $"{actor.DisplayName} giải phóng SIÊU COMBO {comboName}!"
            });
        }

        private static void ApplyComboDebuffs(HeroUnit actor, HeroUnit target, bool hasFire, bool hasWater)
        {
            if (!target.IsAlive) return;
            if (hasFire) target.Status.ApplyBurn(actor.AiId, actor.ClassConfig.FireBurnDamagePerTurn + 3, actor.ClassConfig.FireBurnTurns + 1);
            if (hasWater) target.Status.ApplyAttackDebuff(actor.ClassConfig.WaterAttackDebuffPercent + 0.08f, actor.ClassConfig.WaterDebuffTurns);
        }

        public static bool CanCast(HeroUnit actor, MageElement el)
        {
            if (actor == null || actor.ClassConfig == null) return false;
            CombatActionType actionType = ToActionType(el);
            if (actor.IsSkillDisabled(actionType)) return false;
            if (actor.MageState.SkillsUsedThisTurn.Contains(actionType)) return false;

            return el switch
            {
                MageElement.Fire => actor.FireCooldown <= 0 && actor.CurrentMana >= actor.ClassConfig.FireManaCost,
                MageElement.Water => actor.WaterCooldown <= 0 && actor.CurrentMana >= actor.ClassConfig.WaterManaCost,
                MageElement.Lightning => actor.LightningCooldown <= 0 && actor.CurrentMana >= actor.ClassConfig.LightningManaCost,
                _ => false
            };
        }

        public static bool CanCastHeal(HeroUnit actor)
        {
            if (actor == null || actor.ClassConfig == null) return false;
            if (actor.IsSkillDisabled(CombatActionType.MageHealTarget)) return false;
            if (actor.MageState.SkillsUsedThisTurn.Contains(CombatActionType.MageHealTarget)) return false;
            return actor.MageHealCooldown <= 0 && actor.CurrentMana >= actor.ClassConfig.MageHealManaCost;
        }

        public static bool CanCastFollowUpSkill(HeroUnit actor)
        {
            if (actor == null || actor.ClassConfig == null || actor.ClassType != HeroClassType.Mage || !actor.IsAlive)
            {
                return false;
            }
            int maxSkills = Mathf.Max(1, actor.ClassConfig.MageMaxSkillsPerTurn);
            if (actor.MageState.SkillsCastThisTurn <= 0 || actor.MageState.SkillsCastThisTurn >= maxSkills)
            {
                return false;
            }
            return CanCast(actor, MageElement.Fire)
                   || CanCast(actor, MageElement.Water)
                   || CanCast(actor, MageElement.Lightning)
                   || CanCastHeal(actor);
        }

        private static CombatActionType ToActionType(MageElement el) => el switch
        {
            MageElement.Fire => CombatActionType.MageCastFire,
            MageElement.Water => CombatActionType.MageCastWater,
            MageElement.Lightning => CombatActionType.MageCastLightning,
            _ => CombatActionType.BasicAttack
        };

        public static int GetComboCost(HeroUnit actor, IReadOnlyList<MageElement> elements)
        {
            int cost = 0;
            for (int i = 0; i < elements.Count; i++)
            {
                cost += elements[i] switch
                {
                    MageElement.Fire => actor.ClassConfig.FireManaCost,
                    MageElement.Water => actor.ClassConfig.WaterManaCost,
                    MageElement.Lightning => actor.ClassConfig.LightningManaCost,
                    _ => 0
                };
            }
            // Slight 15% synergy discount when channeling combo
            return Mathf.RoundToInt(cost * 0.85f);
        }

        private static bool TrySpendAndCooldown(HeroUnit actor, MageElement el)
        {
            if (!CanCast(actor, el)) return false;
            int cost = el switch
            {
                MageElement.Fire => actor.ClassConfig.FireManaCost,
                MageElement.Water => actor.ClassConfig.WaterManaCost,
                MageElement.Lightning => actor.ClassConfig.LightningManaCost,
                _ => 0
            };
            if (!actor.TrySpendMana(cost)) return false;
            SetCooldown(actor, el);
            return true;
        }

        private static void SetCooldown(HeroUnit actor, MageElement el)
        {
            switch (el)
            {
                case MageElement.Fire: actor.FireCooldown = actor.ApplyCooldownReduction(actor.ClassConfig.FireCooldown, CombatActionType.MageCastFire); break;
                case MageElement.Water: actor.WaterCooldown = actor.ApplyCooldownReduction(actor.ClassConfig.WaterCooldown, CombatActionType.MageCastWater); break;
                case MageElement.Lightning: actor.LightningCooldown = actor.ApplyCooldownReduction(actor.ClassConfig.LightningCooldown, CombatActionType.MageCastLightning); break;
            }
        }

        public static int GetMatchedStaffTierManaRegen(HeroUnit actor)
        {
            if (actor == null || actor.ClassConfig == null || !actor.IsWeaponClassMatched) return 0;
            var w = actor.Inventory.EquippedWeapon;
            if (w == null || w.WeaponType != WeaponType.Staff) return 0;
            var table = actor.ClassConfig.StaffTierManaRegenBonus;
            if (table == null || table.Length == 0) return 0;
            int idx = Mathf.Clamp((int)w.Rarity, 0, table.Length - 1);
            return Mathf.Max(0, table[idx]);
        }

        private static HeroUnit FindElectroChargeTarget(HeroUnit actor, HeroUnit primaryTarget, IReadOnlyList<HeroUnit> allUnits)
        {
            if (allUnits == null) return null;
            HeroUnit best = null;
            for (int i = 0; i < allUnits.Count; i++)
            {
                HeroUnit u = allUnits[i];
                if (u == null || !u.IsAlive || u.AiId == actor.AiId || u.AiId == primaryTarget.AiId) continue;
                // Prefer non-shielded enemy so Electro-Charge doesn't feed Paladin Shield unnecessarily
                if (best == null || (best.IsShieldActive && !u.IsShieldActive))
                {
                    best = u;
                }
            }
            return best;
        }

        private static HeroUnit ResolveTarget(HeroUnit actor, CombatActionCommand cmd, IReadOnlyList<HeroUnit> allUnits)
        {
            if (cmd.TargetAiIds.Count > 0)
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
