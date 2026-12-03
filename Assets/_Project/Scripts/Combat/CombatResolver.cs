using System;
using System.Collections.Generic;
using AIArena.Core;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Combat
{
    /// <summary>
    /// Strategy contract for each hero class's unique turn start, valid actions, and action execution.
    /// </summary>
    public interface IClassBehavior
    {
        HeroClassType ClassType { get; }
        bool OnTurnStart(HeroUnit actor, IReadOnlyList<HeroUnit> allUnits, CombatResolver resolver, System.Random rng);
        List<CombatActionCommand> GetAvailableActions(HeroUnit actor, IReadOnlyList<HeroUnit> aliveEnemies);
        string ExecuteAction(HeroUnit actor, CombatActionCommand command, IReadOnlyList<HeroUnit> allUnits, CombatResolver resolver, System.Random rng);
    }

    /// <summary>
    /// Deterministic combat math engine shared by live gameplay and EditMode unit tests.
    /// </summary>
    public sealed class CombatResolver
    {
        private readonly GameRulesConfig _rules;
        private AIArena.Diplomacy.DiplomacyService _diplomacy;
        private AIArena.Seasons.RuleModifierService _ruleModifiers;
        private Func<IReadOnlyList<HeroUnit>> _unitsProvider;
        private Func<int> _sectionProvider;
        private Func<int> _roundProvider;

        public int CurrentRoundTurnCount { get; set; }
        public AIArena.Seasons.RuleModifierService RuleModifiers => _ruleModifiers;

        public CombatResolver(GameRulesConfig rules)
        {
            _rules = rules;
        }

        public void AttachRuleModifiers(AIArena.Seasons.RuleModifierService ruleModifiers)
        {
            _ruleModifiers = ruleModifiers;
        }

        public int GetSuddenDeathSteps()
        {
            if (_rules == null || !_rules.EnableSuddenDeathFrenzy) return 0;
            if (CurrentRoundTurnCount < _rules.SuddenDeathStartTurn) return 0;
            return 1 + (CurrentRoundTurnCount - _rules.SuddenDeathStartTurn) / Mathf.Max(1, _rules.SuddenDeathStepTurns);
        }

        public void AttachDiplomacy(
            AIArena.Diplomacy.DiplomacyService diplomacy,
            Func<IReadOnlyList<HeroUnit>> unitsProvider,
            Func<int> sectionProvider = null,
            Func<int> roundProvider = null)
        {
            _diplomacy = diplomacy;
            _unitsProvider = unitsProvider;
            _sectionProvider = sectionProvider;
            _roundProvider = roundProvider;
        }

        public int DealDamage(
            HeroUnit attacker,
            HeroUnit target,
            float rawDamage,
            System.Random rng,
            float armorPierce = 0f,
            bool canCrit = true,
            bool isShieldDetonation = false,
            bool isCombo = false,
            string label = null,
            bool canTriggerThorns = true,
            bool canTriggerDiplomacy = true,
            DamageSourceFilter damageSource = DamageSourceFilter.Any,
            CombatActionType sourceAction = CombatActionType.BasicAttack)
        {
            if (target == null || !target.IsAlive) return 0;

            // Bùa Hộ Mệnh (First-Hit Block Ward): blocks 100% damage of the 1st direct enemy hit of the round
            bool isBurnTick = string.Equals(label, "Thiêu Đốt", StringComparison.Ordinal);

            // Part 2 Diplomacy combat hook (Betrayal BackstabBonus / Alliance FocusFireBonus) — direct attacks only!
            if (canTriggerDiplomacy && !isBurnTick && !isShieldDetonation && _diplomacy != null && _diplomacy.IsEnabled &&
                attacker != null && attacker.AiId != target.AiId)
            {
                IReadOnlyList<HeroUnit> units = _unitsProvider != null ? _unitsProvider() : null;
                int sec = _sectionProvider != null ? _sectionProvider() : 1;
                int rnd = _roundProvider != null ? _roundProvider() : 1;
                _diplomacy.OnAttackBeforeDamage(attacker, target, units, sec, rnd, out float dipMult, out bool isBackstab, out bool isFocusFire);
                rawDamage *= dipMult;
                if (isBackstab)
                {
                    label = string.IsNullOrEmpty(label) ? "Phản Bội!" : $"{label} · Phản Bội!";
                }
                else if (isFocusFire)
                {
                    label = string.IsNullOrEmpty(label) ? "Phối Hợp" : $"{label} · Phối Hợp";
                }
            }

            if (!isBurnTick && attacker != null && attacker.AiId != target.AiId && target.Status.TryConsumeFirstHitBlock())
            {
                EventBus.Instance.Publish(new DamageDealtEvent
                {
                    AttackerAiId = attacker.AiId,
                    TargetAiId = target.AiId,
                    Amount = 0,
                    IsCritical = false,
                    HitShield = true,
                    IsShieldDetonation = isShieldDetonation,
                    IsCombo = isCombo,
                    Label = "Đỡ Đòn!"
                });
                EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = target.AiId });
                return 0;
            }

            bool isCrit = false;
            if (canCrit && attacker != null && rng != null)
            {
                float critChance = attacker.EffectiveCritChance(_rules);
                if (rng.NextDouble() < critChance)
                {
                    isCrit = true;
                    float critMult = _rules != null ? _rules.BaseCritMultiplier : 1.55f;
                    critMult += attacker.GetMatchedWeaponSpecialValue(WeaponSpecialEffectType.BonusCritDamagePercent) / 100f;
                    if (_ruleModifiers != null && _ruleModifiers.HasActiveModifiers)
                    {
                        critMult *= _ruleModifiers.GetCritDamageMult(attacker.ClassType);
                    }
                    rawDamage *= critMult;
                }
            }

            // Part 4 Season Rule Modifiers: DamageDealtMult (Global / Class / Melee-Ranged-ElementalReaction / Skill)
            if (_ruleModifiers != null && _ruleModifiers.HasActiveModifiers && attacker != null)
            {
                DamageSourceFilter src = damageSource;
                if (src == DamageSourceFilter.Any)
                {
                    if (isCombo || label == "BỐC HƠI!" || label == "QUÁ TẢI!" || label == "ĐIỆN CẢM!")
                        src = DamageSourceFilter.ElementalReaction;
                    else if (attacker.ClassType == HeroClassType.Archer)
                        src = DamageSourceFilter.Ranged;
                    else if ((attacker.ClassType == HeroClassType.Warrior || attacker.ClassType == HeroClassType.Paladin) && !isShieldDetonation && !isBurnTick)
                        src = DamageSourceFilter.Melee;
                }
                rawDamage *= _ruleModifiers.GetDamageDealtMult(attacker.ClassType, src, sourceAction);
            }

            // Execute low-HP weapon special effect
            if (attacker != null && target.HpRatio < 0.35f)
            {
                float execBonus = attacker.GetMatchedWeaponSpecialValue(WeaponSpecialEffectType.ExecuteLowHpPercent) / 100f;
                if (execBonus > 0f) rawDamage *= (1f + execBonus);
            }

            // Marked ('Điểm Yếu' from Archer) increases incoming damage from ALL sources!
            if (target.Status.MarkedBonusDamagePercent > 0f)
            {
                rawDamage *= (1f + Mathf.Clamp(target.Status.MarkedBonusDamagePercent, 0f, 0.5f));
            }

            // Anti-Stall Arena Frenzy ("Huyết Khí Sục Sôi")
            int frenzySteps = GetSuddenDeathSteps();
            if (frenzySteps > 0 && _rules != null)
            {
                rawDamage *= (1f + frenzySteps * _rules.SuddenDeathDamagePerStep);
            }

            // Defense mitigation
            float defScale = _rules != null ? _rules.DefenseScale : 50f;
            float effectiveDef = target.EffectiveDefense * (1f - Mathf.Clamp01(armorPierce));
            float mitigated = rawDamage * (defScale / (defScale + Mathf.Max(0f, effectiveDef)));

            // Weapon bonus damage reduction
            float weaponDr = target.GetMatchedWeaponSpecialValue(WeaponSpecialEffectType.BonusDamageReductionPercent) / 100f;
            if (weaponDr > 0f) mitigated *= (1f - Mathf.Clamp(weaponDr, 0f, 0.5f));

            // Warrior Berserk grit: reduces incoming burst when below Berserk HP threshold
            if (target.IsBerserk && target.ClassConfig != null && target.ClassConfig.WarriorBerserkDamageReduction > 0f)
            {
                mitigated *= (1f - Mathf.Clamp(target.ClassConfig.WarriorBerserkDamageReduction, 0f, 0.45f));
            }

            // Mage Arcane Ward ('Lá Chắn Pháp Lực'): mild DR when channeling a matched Staff with >= 35% Mana reserves
            if (target.ClassType == HeroClassType.Mage && target.IsWeaponClassMatched && target.ClassConfig != null &&
                target.MaxMana > 0 && target.ClassConfig.MageArcaneWardDrPercent > 0f &&
                (float)target.CurrentMana / target.MaxMana >= target.ClassConfig.MageArcaneWardManaThreshold)
            {
                mitigated *= (1f - Mathf.Clamp(target.ClassConfig.MageArcaneWardDrPercent, 0f, 0.35f));
            }

            // Paladin active shield reduction + damage absorption tracking
            bool hitShield = false;
            if (target.IsShieldActive && !isShieldDetonation)
            {
                hitShield = true;
                float shieldDr = target.ClassConfig != null ? target.ClassConfig.PaladinShieldDamageReduction : 0.45f;
                mitigated *= (1f - Mathf.Clamp(shieldDr, 0f, 0.85f));
            }

            // Part 4 Season Rule Modifiers: DamageTakenMult
            if (_ruleModifiers != null && _ruleModifiers.HasActiveModifiers)
            {
                mitigated *= _ruleModifiers.GetDamageTakenMult(target.ClassType);
            }

            int minDmg = _rules != null ? _rules.MinimumDamageDealt : 1;
            int finalDamage = Mathf.Max(minDmg, Mathf.RoundToInt(mitigated));
            int actualDealt = target.ApplyRawHpDamage(finalDamage);

            if (hitShield && actualDealt > 0)
            {
                int absorbedCharge = _ruleModifiers != null && _ruleModifiers.HasActiveModifiers
                    ? Mathf.Max(1, Mathf.RoundToInt(actualDealt * _ruleModifiers.GetShieldGainMult()))
                    : actualDealt;
                target.PaladinState.RecordHit(absorbedCharge, attacker != null ? attacker.AiId : -1, target.AiId);

                EventBus.Instance.Publish(new ShieldStateChangedEvent
                {
                    PaladinAiId = target.AiId,
                    IsActive = true,
                    RemainingRounds = target.PaladinState.RemainingRounds,
                    AbsorbedDamageTotal = target.PaladinState.AbsorbedDamage,
                    DistinctAttackerCount = target.PaladinState.AttackerIds.Count
                });
            }

            if (attacker != null)
            {
                attacker.SectionDamageDealt += actualDealt;
                if (!target.IsAlive)
                {
                    attacker.SectionKills++;
                }
            }

            if (!target.IsAlive && _diplomacy != null && _diplomacy.IsEnabled)
            {
                _diplomacy.OnUnitKilled(attacker, target, _unitsProvider != null ? _unitsProvider() : null);
            }

            EventBus.Instance.Publish(new DamageDealtEvent
            {
                AttackerAiId = attacker != null ? attacker.AiId : -1,
                TargetAiId = target.AiId,
                Amount = actualDealt,
                IsCritical = isCrit,
                HitShield = hitShield,
                IsShieldDetonation = isShieldDetonation,
                IsCombo = isCombo,
                Label = label
            });

            // Thorns special effect (melee direct hits only; mitigated by attacker's Defense, never triggers on ranged/DoT/ShieldBreaker)
            if (canTriggerThorns && !isBurnTick && !isShieldDetonation && attacker != null && attacker.IsAlive && attacker.AiId != target.AiId)
            {
                float rawThorns = target.GetMatchedWeaponSpecialValue(WeaponSpecialEffectType.ThornsFlatDamage);
                if (rawThorns > 0f)
                {
                    int thorns = Mathf.Max(1, Mathf.RoundToInt(rawThorns * (defScale / (defScale + Mathf.Max(0f, attacker.EffectiveDefense)))));
                    int actualThorns = attacker.ApplyRawHpDamage(thorns);
                    target.SectionDamageDealt += actualThorns;
                    if (!attacker.IsAlive)
                    {
                        target.SectionKills++;
                        if (_diplomacy != null && _diplomacy.IsEnabled)
                        {
                            _diplomacy.OnUnitKilled(target, attacker, _unitsProvider != null ? _unitsProvider() : null);
                        }
                    }
                    EventBus.Instance.Publish(new DamageDealtEvent
                    {
                        AttackerAiId = target.AiId,
                        TargetAiId = attacker.AiId,
                        Amount = actualThorns,
                        Label = "Phản Đòn"
                    });
                }
            }

            EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = target.AiId });
            if (attacker != null) EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = attacker.AiId });

            return actualDealt;
        }

        public int HealUnit(HeroUnit healer, HeroUnit target, int amount, bool isLifesteal = false)
        {
            if (target == null || !target.IsAlive || amount <= 0) return 0;

            if (_ruleModifiers != null && _ruleModifiers.HasActiveModifiers)
            {
                float ruleHealMult = isLifesteal
                    ? _ruleModifiers.GetLifestealMult()
                    : _ruleModifiers.GetHealingMult(CurrentRoundTurnCount);
                if (ruleHealMult <= 0.001f) return 0;
                amount = Mathf.Max(1, Mathf.RoundToInt(amount * ruleHealMult));
            }

            int frenzySteps = GetSuddenDeathSteps();
            if (frenzySteps > 0 && _rules != null)
            {
                float healMult = Mathf.Max(0.25f, 1f - frenzySteps * _rules.SuddenDeathHealReductionPerStep);
                amount = Mathf.Max(1, Mathf.RoundToInt(amount * healMult));
            }
            int healed = target.ApplyHeal(amount);
            if (healed > 0)
            {
                EventBus.Instance.Publish(new HealAppliedEvent
                {
                    HealerAiId = healer != null ? healer.AiId : target.AiId,
                    TargetAiId = target.AiId,
                    Amount = healed,
                    IsLifesteal = isLifesteal
                });
                EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = target.AiId });
            }
            return healed;
        }

        public void TickStartOfTurnStatus(HeroUnit unit, IReadOnlyList<HeroUnit> allUnits)
        {
            int burn = unit.Status.TickStartOfTurn(out int sourceId);
            if (burn > 0 && unit.IsAlive)
            {
                HeroUnit source = FindById(allUnits, sourceId);
                DealDamage(source, unit, burn, rng: null, armorPierce: 1f, canCrit: false, label: "Thiêu Đốt");
            }
        }

        public static HeroUnit FindById(IReadOnlyList<HeroUnit> units, int aiId)
        {
            if (units == null) return null;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].AiId == aiId) return units[i];
            }
            return null;
        }
    }
}
