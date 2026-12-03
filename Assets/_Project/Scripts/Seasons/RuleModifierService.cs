using System;
using System.Collections.Generic;
using System.Text;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Seasons
{
    /// <summary>
    /// Single O(1), zero-allocation lookup engine for ALL active Season Modifiers + Round Event (SPEC 4.3).
    /// Rebuilds flat cached tables ONCE when rules change; enforces [MultCapMin, MultCapMax] safety clamp.
    /// Every existing system (CombatResolver, CpuUtilityEvaluator, HeroUnit, Shop/Drop/Trade, Diplomacy, Intent)
    /// queries this service rather than branching on season IDs!
    /// </summary>
    public sealed class RuleModifierService
    {
        private const int ClassSlots = 5; // 0=All/None, 1=War, 2=Mage, 3=Arc, 4=Pal
        private const int SkillSlots = 16;

        private readonly SeasonConfigSO _config;
        private readonly List<RuleModifierSO> _activeModifiers = new(4);

        // Precomputed O(1) flat tables (zero alloc on query!)
        private float _globalDmgDealt = 1f;
        private readonly float[] _classDmgDealt = new float[ClassSlots];
        private readonly float[] _sourceDmgDealt = new float[5]; // DamageSourceFilter
        private readonly float[] _skillDmgDealt = new float[SkillSlots];
        private readonly float[] _classDmgTaken = new float[ClassSlots];

        private float _healingMult = 1f;
        private float _shieldGainMult = 1f;
        private float _lifestealMult = 1f;
        private bool _lifestealDisabled;
        private bool _noTurn1Heal;

        private readonly float[] _hpMult = new float[ClassSlots];
        private readonly float[] _atkMult = new float[ClassSlots];
        private readonly float[] _defMult = new float[ClassSlots];
        private readonly float[] _critChanceAdd = new float[ClassSlots];
        private readonly float[] _critDmgMult = new float[ClassSlots];

        private int _globalCdDelta;
        private readonly int[] _skillCdDelta = new int[SkillSlots];
        private readonly bool[] _skillDisabled = new bool[SkillSlots];

        private float _coinGainMult = 1f;
        private float _shopPriceMult = 1f;
        private float _sellValueMult = 1f;
        private float _rarityWeightShift;
        private int _tradeRarityFloorDelta;

        private float _backstabMult = 1f;
        private float _focusFireMult = 1f;
        private float _ceasefireMult = 1f;
        private float _wantedRewardMult = 1f;
        private bool _allianceEnabled = true;
        private bool _noTurn1Pact;
        private bool _blocksRoundEvents;

        public CombatActionType RolledRandomDisabledSkill { get; private set; } = CombatActionType.BasicAttack;
        public IReadOnlyList<RuleModifierSO> ActiveModifiers => _activeModifiers;
        public bool IsEnabled => _config != null && _config.EnableSeasons;
        public bool HasActiveModifiers => IsEnabled && _activeModifiers.Count > 0;
        public bool BlocksRoundEvents => _blocksRoundEvents;

        public RuleModifierService(SeasonConfigSO config)
        {
            _config = config;
            ResetTablesToIdentity();
        }

        private float ClampMult(float v)
        {
            float min = _config != null ? _config.MultCapMin : 0.50f;
            float max = _config != null ? _config.MultCapMax : 2.00f;
            return Mathf.Clamp(v, min, max);
        }

        public void ClearAllModifiers()
        {
            _activeModifiers.Clear();
            RolledRandomDisabledSkill = CombatActionType.BasicAttack;
            ResetTablesToIdentity();
        }

        public void SetActiveModifiers(
            IReadOnlyList<RuleModifierSO> seasonModifiers,
            RuleModifierSO roundEvent = null,
            System.Random seededRng = null,
            CombatActionType? restoredRandomDisabledSkill = null)
        {
            _activeModifiers.Clear();
            RolledRandomDisabledSkill = CombatActionType.BasicAttack;
            ResetTablesToIdentity();

            if (!IsEnabled) return;

            if (seasonModifiers != null)
            {
                for (int i = 0; i < seasonModifiers.Count; i++)
                {
                    if (seasonModifiers[i] != null) _activeModifiers.Add(seasonModifiers[i]);
                }
            }

            // Respect blocksEvents flag
            for (int i = 0; i < _activeModifiers.Count; i++)
            {
                if (_activeModifiers[i].BlocksEvents) _blocksRoundEvents = true;
            }

            if (roundEvent != null && !_blocksRoundEvents)
            {
                _activeModifiers.Add(roundEvent);
            }

            RebuildCachedTables(seededRng, restoredRandomDisabledSkill);
        }

        private void ResetTablesToIdentity()
        {
            _globalDmgDealt = 1f;
            for (int i = 0; i < ClassSlots; i++)
            {
                _classDmgDealt[i] = 1f;
                _classDmgTaken[i] = 1f;
                _hpMult[i] = 1f;
                _atkMult[i] = 1f;
                _defMult[i] = 1f;
                _critChanceAdd[i] = 0f;
                _critDmgMult[i] = 1f;
            }
            for (int i = 0; i < _sourceDmgDealt.Length; i++) _sourceDmgDealt[i] = 1f;
            for (int i = 0; i < SkillSlots; i++)
            {
                _skillDmgDealt[i] = 1f;
                _skillCdDelta[i] = 0;
                _skillDisabled[i] = false;
            }
            _healingMult = 1f;
            _shieldGainMult = 1f;
            _lifestealMult = 1f;
            _lifestealDisabled = false;
            _noTurn1Heal = false;
            _globalCdDelta = 0;
            _coinGainMult = 1f;
            _shopPriceMult = 1f;
            _sellValueMult = 1f;
            _rarityWeightShift = 0f;
            _tradeRarityFloorDelta = 0;
            _backstabMult = 1f;
            _focusFireMult = 1f;
            _ceasefireMult = 1f;
            _wantedRewardMult = 1f;
            _allianceEnabled = true;
            _noTurn1Pact = false;
            _blocksRoundEvents = false;
        }

        private void RebuildCachedTables(System.Random rng, CombatActionType? restoredRandomSkill)
        {
            for (int m = 0; m < _activeModifiers.Count; m++)
            {
                var mod = _activeModifiers[m];
                if (mod == null || mod.Effects == null) continue;
                if (mod.BlocksEvents) _blocksRoundEvents = true;

                for (int e = 0; e < mod.Effects.Length; e++)
                {
                    ApplyEffectToTables(mod.Effects[e], rng, restoredRandomSkill);
                }
            }

            // Enforce safety bounds [MultCapMin, MultCapMax] on all combined multipliers!
            _globalDmgDealt = ClampMult(_globalDmgDealt);
            for (int i = 0; i < ClassSlots; i++)
            {
                _classDmgDealt[i] = ClampMult(_classDmgDealt[i]);
                _classDmgTaken[i] = ClampMult(_classDmgTaken[i]);
                _hpMult[i] = ClampMult(_hpMult[i]);
                _atkMult[i] = ClampMult(_atkMult[i]);
                _defMult[i] = ClampMult(_defMult[i]);
                _critDmgMult[i] = ClampMult(_critDmgMult[i]);
                _critChanceAdd[i] = Mathf.Clamp(_critChanceAdd[i], -0.35f, 0.35f);
            }
            for (int i = 0; i < _sourceDmgDealt.Length; i++) _sourceDmgDealt[i] = ClampMult(_sourceDmgDealt[i]);
            for (int i = 0; i < SkillSlots; i++) _skillDmgDealt[i] = ClampMult(_skillDmgDealt[i]);

            _healingMult = ClampMult(_healingMult);
            _shieldGainMult = ClampMult(_shieldGainMult);
            _lifestealMult = _lifestealDisabled ? 0f : ClampMult(_lifestealMult);
            _coinGainMult = ClampMult(_coinGainMult);
            _shopPriceMult = ClampMult(_shopPriceMult);
            _sellValueMult = ClampMult(_sellValueMult);
            _backstabMult = ClampMult(_backstabMult);
            _focusFireMult = ClampMult(_focusFireMult);
            _ceasefireMult = ClampMult(_ceasefireMult);
            _wantedRewardMult = ClampMult(_wantedRewardMult);
        }

        private void ApplyEffectToTables(RuleEffect ef, System.Random rng, CombatActionType? restoredRandomSkill)
        {
            int clsIdx = (int)ef.ClassFilter;
            int skIdx = (int)ef.SkillFilter;

            switch (ef.EffectType)
            {
                case RuleEffectType.DamageDealtMult:
                    if (ef.SourceFilter == DamageSourceFilter.SpecificSkill && skIdx >= 0 && skIdx < SkillSlots)
                        _skillDmgDealt[skIdx] *= ef.Value;
                    else if (ef.SourceFilter != DamageSourceFilter.Any)
                        _sourceDmgDealt[(int)ef.SourceFilter] *= ef.Value;
                    else if (clsIdx > 0 && clsIdx < ClassSlots)
                        _classDmgDealt[clsIdx] *= ef.Value;
                    else
                        _globalDmgDealt *= ef.Value;
                    break;

                case RuleEffectType.DamageTakenMult:
                    if (clsIdx > 0 && clsIdx < ClassSlots) _classDmgTaken[clsIdx] *= ef.Value;
                    else for (int i = 0; i < ClassSlots; i++) _classDmgTaken[i] *= ef.Value;
                    break;

                case RuleEffectType.HealingMult:
                    _healingMult *= ef.Value;
                    break;

                case RuleEffectType.ShieldGainMult:
                    _shieldGainMult *= ef.Value;
                    break;

                case RuleEffectType.LifestealMult:
                    if (ef.Value <= 0.001f) _lifestealDisabled = true;
                    else _lifestealMult *= ef.Value;
                    break;

                case RuleEffectType.StatMult:
                    float[] arr = ef.StatTarget switch
                    {
                        RuleStatTarget.MaxHp => _hpMult,
                        RuleStatTarget.Attack => _atkMult,
                        RuleStatTarget.Defense => _defMult,
                        _ => _hpMult
                    };
                    if (clsIdx > 0 && clsIdx < ClassSlots) arr[clsIdx] *= ef.Value;
                    else for (int i = 0; i < ClassSlots; i++) arr[i] *= ef.Value;
                    break;

                case RuleEffectType.CritChanceAdd:
                    if (clsIdx > 0 && clsIdx < ClassSlots) _critChanceAdd[clsIdx] += ef.Value;
                    else for (int i = 0; i < ClassSlots; i++) _critChanceAdd[i] += ef.Value;
                    break;

                case RuleEffectType.CritDamageMult:
                    if (clsIdx > 0 && clsIdx < ClassSlots) _critDmgMult[clsIdx] *= ef.Value;
                    else for (int i = 0; i < ClassSlots; i++) _critDmgMult[i] *= ef.Value;
                    break;

                case RuleEffectType.CooldownDelta:
                    if (ef.ApplyToAllSkills) _globalCdDelta += Mathf.RoundToInt(ef.Value);
                    else if (skIdx >= 0 && skIdx < SkillSlots) _skillCdDelta[skIdx] += Mathf.RoundToInt(ef.Value);
                    break;

                case RuleEffectType.SkillDisabled:
                    if (skIdx > 0 && skIdx < SkillSlots) _skillDisabled[skIdx] = true; // Never disable BasicAttack!
                    break;

                case RuleEffectType.SkillRandomDisabled:
                    CombatActionType picked = CombatActionType.BasicAttack;
                    if (restoredRandomSkill.HasValue && restoredRandomSkill.Value != CombatActionType.BasicAttack)
                    {
                        picked = restoredRandomSkill.Value;
                    }
                    else if (ef.RandomSkillPool != null && ef.RandomSkillPool.Length > 0)
                    {
                        int idx = rng != null ? rng.Next(ef.RandomSkillPool.Length) : 0;
                        picked = ef.RandomSkillPool[idx];
                    }
                    if (picked != CombatActionType.BasicAttack && (int)picked < SkillSlots)
                    {
                        RolledRandomDisabledSkill = picked;
                        _skillDisabled[(int)picked] = true;
                    }
                    break;

                case RuleEffectType.CoinGainMult:
                    _coinGainMult *= ef.Value;
                    break;

                case RuleEffectType.ShopPriceMult:
                    _shopPriceMult *= ef.Value;
                    break;

                case RuleEffectType.SellValueMult:
                    _sellValueMult *= ef.Value;
                    break;

                case RuleEffectType.RarityWeightShift:
                    _rarityWeightShift += ef.Value;
                    break;

                case RuleEffectType.TradeRarityFloorDelta:
                    _tradeRarityFloorDelta += Mathf.RoundToInt(ef.Value);
                    break;

                case RuleEffectType.DiplomacyParam:
                    switch (ef.DiplomacyTarget)
                    {
                        case DiplomacyParamTarget.BackstabBonus: _backstabMult *= ef.Value; break;
                        case DiplomacyParamTarget.FocusFireBonus: _focusFireMult *= ef.Value; break;
                        case DiplomacyParamTarget.CeasefireTurns: _ceasefireMult *= ef.Value; break;
                        case DiplomacyParamTarget.WantedKillReward: _wantedRewardMult *= ef.Value; break;
                        case DiplomacyParamTarget.AllianceEnabled: _allianceEnabled = ef.BoolValue; break;
                        case DiplomacyParamTarget.NoTurn1Pact: _noTurn1Pact = ef.BoolValue; break;
                    }
                    break;

                case RuleEffectType.NoTurn1Heal:
                    _noTurn1Heal = true;
                    break;
            }
        }

        // =====================================================================
        // ZERO-ALLOC O(1) QUERIES
        // =====================================================================

        public float GetDamageDealtMult(HeroClassType cls, DamageSourceFilter src = DamageSourceFilter.Any, CombatActionType skill = CombatActionType.BasicAttack)
        {
            if (!HasActiveModifiers) return 1f;
            int c = (int)cls;
            float m = _globalDmgDealt;
            if (c > 0 && c < ClassSlots) m *= _classDmgDealt[c];
            if (src != DamageSourceFilter.Any && (int)src < _sourceDmgDealt.Length) m *= _sourceDmgDealt[(int)src];
            int s = (int)skill;
            if (s >= 0 && s < SkillSlots) m *= _skillDmgDealt[s];
            return ClampMult(m);
        }

        public float GetDamageTakenMult(HeroClassType cls)
        {
            if (!HasActiveModifiers) return 1f;
            int c = (int)cls;
            return (c > 0 && c < ClassSlots) ? _classDmgTaken[c] : _classDmgTaken[0];
        }

        public float GetHealingMult(int currentTurn = 1)
        {
            if (!HasActiveModifiers) return 1f;
            if (_noTurn1Heal && currentTurn <= 1) return 0f;
            return _healingMult;
        }

        public float GetShieldGainMult() => HasActiveModifiers ? _shieldGainMult : 1f;
        public float GetLifestealMult() => HasActiveModifiers ? _lifestealMult : 1f;

        public float GetStatMult(HeroClassType cls, RuleStatTarget stat)
        {
            if (!HasActiveModifiers) return 1f;
            int c = (int)cls;
            int idx = (c > 0 && c < ClassSlots) ? c : 0;
            return stat switch
            {
                RuleStatTarget.MaxHp => _hpMult[idx],
                RuleStatTarget.Attack => _atkMult[idx],
                RuleStatTarget.Defense => _defMult[idx],
                _ => 1f
            };
        }

        public float GetCritChanceAdd(HeroClassType cls)
        {
            if (!HasActiveModifiers) return 0f;
            int c = (int)cls;
            return (c > 0 && c < ClassSlots) ? _critChanceAdd[c] : _critChanceAdd[0];
        }

        public float GetCritDamageMult(HeroClassType cls)
        {
            if (!HasActiveModifiers) return 1f;
            int c = (int)cls;
            return (c > 0 && c < ClassSlots) ? _critDmgMult[c] : _critDmgMult[0];
        }

        public int AdjustCooldown(CombatActionType skill, int baseCooldown)
        {
            if (!HasActiveModifiers || baseCooldown <= 0) return baseCooldown;
            int s = (int)skill;
            int delta = _globalCdDelta + (s >= 0 && s < SkillSlots ? _skillCdDelta[s] : 0);
            return Mathf.Max(0, baseCooldown + delta);
        }

        public bool IsSkillDisabled(CombatActionType skill)
        {
            if (!HasActiveModifiers || skill == CombatActionType.BasicAttack) return false;
            int s = (int)skill;
            return s > 0 && s < SkillSlots && _skillDisabled[s];
        }

        public float GetCoinGainMult() => HasActiveModifiers ? _coinGainMult : 1f;
        public float GetShopPriceMult() => HasActiveModifiers ? _shopPriceMult : 1f;
        public float GetSellValueMult() => HasActiveModifiers ? _sellValueMult : 1f;
        public float GetRarityWeightShift() => HasActiveModifiers ? _rarityWeightShift : 0f;
        public int GetTradeRarityFloorDelta() => HasActiveModifiers ? _tradeRarityFloorDelta : 0;

        public float GetBackstabBonus(float baseBonus) => HasActiveModifiers ? baseBonus * _backstabMult : baseBonus;
        public float GetFocusFireBonus(float baseBonus) => HasActiveModifiers ? baseBonus * _focusFireMult : baseBonus;
        public int GetCeasefireTurns(int baseTurns) => HasActiveModifiers ? Mathf.Max(1, Mathf.RoundToInt(baseTurns * _ceasefireMult)) : baseTurns;
        public int GetWantedKillReward(int baseReward) => HasActiveModifiers ? Mathf.Max(1, Mathf.RoundToInt(baseReward * _wantedRewardMult)) : baseReward;
        public bool IsAllianceEnabled() => !HasActiveModifiers || _allianceEnabled;
        public bool IsTurn1PactBlocked() => HasActiveModifiers && _noTurn1Pact;

        public bool HasActiveTag(RuleModifierTags tag)
        {
            for (int i = 0; i < _activeModifiers.Count; i++)
                if ((_activeModifiers[i].Tags & tag) != 0) return true;
            return false;
        }

        public string BuildCompactLlmRulesBlock(string seasonName)
        {
            if (!HasActiveModifiers) return string.Empty;
            var sb = new StringBuilder(180);
            sb.AppendLine($"[LUẬT MÙA: {seasonName}]");
            for (int i = 0; i < _activeModifiers.Count; i++)
            {
                var m = _activeModifiers[i];
                sb.Append("- ").Append(m.DisplayName).Append(": ").AppendLine(m.Description);
            }
            if (RolledRandomDisabledSkill != CombatActionType.BasicAttack)
            {
                sb.AppendLine($"- Kỹ năng bị CẤM mùa này: {RolledRandomDisabledSkill}");
            }
            return sb.ToString();
        }
    }
}
