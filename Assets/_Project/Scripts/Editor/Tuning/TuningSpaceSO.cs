using System;
using System.Collections.Generic;
using AIArena.Data;
using UnityEditor;
using UnityEngine;

namespace AIArena.Tuning
{
    public enum TunableGroup
    {
        Intent = 0,
        Diplomacy = 1,
        OpponentModel = 2,
        Personality = 3,
        SeasonModifier = 4
    }

    public enum TunableTargetKind
    {
        IntentConfig = 0,
        DiplomacyConfig = 1,
        OpponentModelConfig = 2,
        PersonalityAi0 = 3,
        PersonalityAi1 = 4,
        PersonalityAi2 = 5,
        PersonalityAi3 = 6,
        SeasonModifierEffect = 7
    }

    [Serializable]
    public sealed class TunableParamSpec
    {
        public string Key = string.Empty;
        public TunableGroup Group;
        public TunableTargetKind TargetKind;
        public string AssetPath = string.Empty;
        public string FieldPath = string.Empty;
        public string ModifierId = string.Empty;
        public int EffectIndex;
        public float Min;
        public float Max;
        public float DefaultValue;
        public bool IsInteger;
        public bool Enabled = true;

        public float Denormalize(float norm01)
        {
            float clamped = Mathf.Clamp01(float.IsNaN(norm01) || float.IsInfinity(norm01) ? 0.5f : norm01);
            float val = Mathf.Lerp(Min, Max, clamped);
            return IsInteger ? Mathf.Round(val) : val;
        }

        public float Normalize(float rawValue)
        {
            if (Mathf.Approximately(Max, Min)) return 0.5f;
            return Mathf.Clamp01((rawValue - Min) / (Max - Min));
        }

        public float ClampRaw(float rawValue)
        {
            if (float.IsNaN(rawValue) || float.IsInfinity(rawValue)) return DefaultValue;
            float clamped = Mathf.Clamp(rawValue, Min, Max);
            return IsInteger ? Mathf.Round(clamped) : clamped;
        }
    }

    /// <summary>
    /// Transient in-memory clone of ONLY tunable configs so Self-Play Tuning NEVER mutates project assets during search.
    /// </summary>
    public sealed class TunableDatabaseClone : IDisposable
    {
        public GameDatabaseConfig ClonedDb { get; }
        private readonly List<UnityEngine.Object> _ownedClones = new();

        public TunableDatabaseClone(GameDatabaseConfig source)
        {
            ClonedDb = UnityEngine.Object.Instantiate(source);
            _ownedClones.Add(ClonedDb);

            if (source.IntentConfig != null) { ClonedDb.IntentConfig = CloneObj(source.IntentConfig); }
            if (source.DiplomacyConfig != null) { ClonedDb.DiplomacyConfig = CloneObj(source.DiplomacyConfig); }
            if (source.OpponentModelConfig != null) { ClonedDb.OpponentModelConfig = CloneObj(source.OpponentModelConfig); }

            ClonedDb.Personalities = new List<AIPersonalityConfig>(source.Personalities.Count);
            for (int i = 0; i < source.Personalities.Count; i++)
            {
                ClonedDb.Personalities.Add(source.Personalities[i] != null ? CloneObj(source.Personalities[i]) : null);
            }

            if (source.SeasonConfig != null)
            {
                var sc = CloneObj(source.SeasonConfig);
                sc.SeasonModifiers = new List<RuleModifierSO>(source.SeasonConfig.SeasonModifiers.Count);
                for (int i = 0; i < source.SeasonConfig.SeasonModifiers.Count; i++)
                {
                    var m = source.SeasonConfig.SeasonModifiers[i];
                    if (m != null)
                    {
                        var mc = CloneObj(m);
                        if (m.Effects != null)
                        {
                            mc.Effects = new RuleEffect[m.Effects.Length];
                            Array.Copy(m.Effects, mc.Effects, m.Effects.Length);
                        }
                        sc.SeasonModifiers.Add(mc);
                    }
                }
                ClonedDb.SeasonConfig = sc;
            }
        }

        private T CloneObj<T>(T src) where T : UnityEngine.Object
        {
            var c = UnityEngine.Object.Instantiate(src);
            _ownedClones.Add(c);
            return c;
        }

        public void Dispose()
        {
            for (int i = 0; i < _ownedClones.Count; i++)
            {
                if (_ownedClones[i] != null) UnityEngine.Object.DestroyImmediate(_ownedClones[i]);
            }
            _ownedClones.Clear();
        }
    }

    /// <summary>
    /// Editor-only explicit allowlist (<= 40 params, zero reflection auto-discovery) + strict Frozen-List Validator (SPEC 6.2 & 6.6).
    /// Blocks base class stats, skills, weapons, drop rates, base economy prices, and test thresholds even if typed manually!
    /// </summary>
    [CreateAssetMenu(fileName = "TuningSpace", menuName = "AI Arena/Tuning/Tuning Space (Editor Only)")]
    public sealed class TuningSpaceSO : ScriptableObject
    {
        public const int MaxAllowedParams = 40;

        // Frozen path/field tokens that MUST NEVER be modified by tuning!
        private static readonly string[] FrozenAssetPathTokens =
        {
            "/Classes/", "Class_", "HeroClassConfig",
            "/Weapons/", "WeaponConfig",
            "/Items/", "ConsumableConfig",
            "EconomyConfig", "GameRulesConfig",
            "HighlightAndCommentaryConfig"
        };

        private static readonly string[] FrozenFieldTokens =
        {
            "MaxHp", "BaseAttack", "BaseDefense", "MaxMana", "ManaRegen",
            "Warrior", "Mage", "Archer", "Paladin",
            "HpBonus", "AttackBonus", "DefenseBonus", "SpecialValue",
            "BaseLegendaryPercent", "BaseEpicPercent", "BaseRarePercent",
            "BuyPrice", "SellPrice", "StartingCoin", "CoinReward", "VCoin",
            "MaxTurnsPerRound", "RoundsToWinSection", "BoringThreshold", "DefenseScale", "BaseCrit"
        };

        public List<TunableParamSpec> Params = new();

        public List<TunableParamSpec> GetEnabledParams()
        {
            var list = new List<TunableParamSpec>(Params.Count);
            for (int i = 0; i < Params.Count; i++)
            {
                if (Params[i] != null && Params[i].Enabled) list.Add(Params[i]);
            }
            return list;
        }

        public static bool IsFrozenPath(string assetPath, string fieldPath)
        {
            if (!string.IsNullOrEmpty(assetPath))
            {
                for (int i = 0; i < FrozenAssetPathTokens.Length; i++)
                {
                    if (assetPath.IndexOf(FrozenAssetPathTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            if (!string.IsNullOrEmpty(fieldPath))
            {
                for (int i = 0; i < FrozenFieldTokens.Length; i++)
                {
                    if (fieldPath.IndexOf(FrozenFieldTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            return false;
        }

        public bool ValidateSpace(out string error)
        {
            var enabled = GetEnabledParams();
            if (enabled.Count == 0) { error = "TuningSpace has 0 enabled parameters."; return false; }
            if (enabled.Count > MaxAllowedParams) { error = $"TuningSpace exceeds max {MaxAllowedParams} parameters ({enabled.Count})."; return false; }

            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < enabled.Count; i++)
            {
                var p = enabled[i];
                if (string.IsNullOrWhiteSpace(p.Key)) { error = $"Param[{i}] has empty Key."; return false; }
                if (!keys.Add(p.Key)) { error = $"Duplicate param key '{p.Key}'."; return false; }
                if (p.Max < p.Min || float.IsNaN(p.Min) || float.IsNaN(p.Max)) { error = $"Param '{p.Key}' has invalid bounds [{p.Min}, {p.Max}]."; return false; }
                if (IsFrozenPath(p.AssetPath, p.FieldPath))
                {
                    error = $"FROZEN PARAMETER BLOCKED: '{p.Key}' ({p.AssetPath}::{p.FieldPath}) is in the frozen list and MUST NOT be tuned!";
                    return false;
                }
            }

            error = string.Empty;
            return true;
        }

        public float[] ExtractCurrentNormalizedGenome(GameDatabaseConfig db)
        {
            var enabled = GetEnabledParams();
            var norm = new float[enabled.Count];
            for (int i = 0; i < enabled.Count; i++)
            {
                float raw = ReadParamValue(db, enabled[i]);
                norm[i] = enabled[i].Normalize(raw);
            }
            return norm;
        }

        public float[] DenormalizeGenome(float[] normalized)
        {
            var enabled = GetEnabledParams();
            var raw = new float[enabled.Count];
            for (int i = 0; i < enabled.Count; i++)
            {
                float nv = (normalized != null && i < normalized.Length) ? normalized[i] : enabled[i].Normalize(enabled[i].DefaultValue);
                raw[i] = enabled[i].Denormalize(nv);
            }
            return raw;
        }

        public bool ApplyNormalizedGenome(GameDatabaseConfig db, float[] normalized, out string error)
        {
            if (!ValidateSpace(out error)) return false;
            var enabled = GetEnabledParams();
            if (normalized == null || normalized.Length != enabled.Count)
            {
                error = $"Genome length mismatch: expected {enabled.Count}, got {normalized?.Length ?? 0}.";
                return false;
            }

            for (int i = 0; i < enabled.Count; i++)
            {
                if (float.IsNaN(normalized[i]) || float.IsInfinity(normalized[i]))
                {
                    error = $"Genome contains NaN/Infinity at index {i} ({enabled[i].Key}).";
                    return false;
                }
                float rawVal = enabled[i].Denormalize(normalized[i]);
                if (!WriteParamValue(db, enabled[i], rawVal, out error)) return false;
            }
            return true;
        }

        /// <summary>Explicit, zero-reflection parameter reader.</summary>
        public static float ReadParamValue(GameDatabaseConfig db, TunableParamSpec p)
        {
            if (db == null || p == null) return p?.DefaultValue ?? 0f;

            switch (p.TargetKind)
            {
                case TunableTargetKind.IntentConfig:
                {
                    var c = db.IntentConfig; if (c == null) return p.DefaultValue;
                    return p.FieldPath switch
                    {
                        nameof(IntentConfigSO.TargetBiasScale) => c.TargetBiasScale,
                        nameof(IntentConfigSO.MaxIntentInfluence) => c.MaxIntentInfluence,
                        nameof(IntentConfigSO.IntentDecayPerTurn) => c.IntentDecayPerTurn,
                        nameof(IntentConfigSO.AggressionBiasScale) => c.AggressionBiasScale,
                        nameof(IntentConfigSO.CautionBiasScale) => c.CautionBiasScale,
                        _ => p.DefaultValue
                    };
                }
                case TunableTargetKind.DiplomacyConfig:
                {
                    var c = db.DiplomacyConfig; if (c == null) return p.DefaultValue;
                    return p.FieldPath switch
                    {
                        nameof(DiplomacyConfigSO.AcceptThreshold) => c.AcceptThreshold,
                        nameof(DiplomacyConfigSO.BackstabBonusPercent) => c.BackstabBonusPercent,
                        nameof(DiplomacyConfigSO.FocusFireBonusPercent) => c.FocusFireBonusPercent,
                        nameof(DiplomacyConfigSO.PactTargetPenalty) => c.PactTargetPenalty,
                        nameof(DiplomacyConfigSO.WantedTargetBonus) => c.WantedTargetBonus,
                        nameof(DiplomacyConfigSO.BetrayalThresholdBias) => c.BetrayalThresholdBias,
                        nameof(DiplomacyConfigSO.TrustBetrayalVictimDelta) => c.TrustBetrayalVictimDelta,
                        nameof(DiplomacyConfigSO.TrustBetrayalWitnessDelta) => c.TrustBetrayalWitnessDelta,
                        nameof(DiplomacyConfigSO.TrustHonoredDelta) => c.TrustHonoredDelta,
                        nameof(DiplomacyConfigSO.WantedKillRewardCoin) => c.WantedKillRewardCoin,
                        _ => p.DefaultValue
                    };
                }
                case TunableTargetKind.OpponentModelConfig:
                {
                    var c = db.OpponentModelConfig; if (c == null) return p.DefaultValue;
                    return p.FieldPath switch
                    {
                        nameof(OpponentModelConfigSO.MaxModelInfluence) => c.MaxModelInfluence,
                        nameof(OpponentModelConfigSO.ModelDecayPerHiep) => c.ModelDecayPerHiep,
                        nameof(OpponentModelConfigSO.ConfidenceK) => c.ConfidenceK,
                        nameof(OpponentModelConfigSO.MinConfidenceToAct) => c.MinConfidenceToAct,
                        nameof(OpponentModelConfigSO.AvoidGrudgerWeight) => c.AvoidGrudgerWeight,
                        _ => p.DefaultValue
                    };
                }
                case TunableTargetKind.PersonalityAi0:
                case TunableTargetKind.PersonalityAi1:
                case TunableTargetKind.PersonalityAi2:
                case TunableTargetKind.PersonalityAi3:
                {
                    int aiIdx = (int)p.TargetKind - (int)TunableTargetKind.PersonalityAi0;
                    var c = db.GetPersonality(aiIdx); if (c == null) return p.DefaultValue;
                    return p.FieldPath switch
                    {
                        nameof(AIPersonalityConfig.Aggressiveness) => c.Aggressiveness,
                        nameof(AIPersonalityConfig.DeceptionTendency) => c.DeceptionTendency,
                        nameof(AIPersonalityConfig.Greediness) => c.Greediness,
                        nameof(AIPersonalityConfig.Stubbornness) => c.Stubbornness,
                        _ => p.DefaultValue
                    };
                }
                case TunableTargetKind.SeasonModifierEffect:
                {
                    var m = db.SeasonConfig?.FindModifierById(p.ModifierId);
                    if (m != null && m.Effects != null && p.EffectIndex >= 0 && p.EffectIndex < m.Effects.Length)
                        return m.Effects[p.EffectIndex].Value;
                    return p.DefaultValue;
                }
                default: return p.DefaultValue;
            }
        }

        /// <summary>Explicit, zero-reflection, frozen-guarded, bounds-clamped parameter writer.</summary>
        public static bool WriteParamValue(GameDatabaseConfig db, TunableParamSpec p, float value, out string error)
        {
            error = string.Empty;
            if (db == null || p == null) { error = "Null db or param spec."; return false; }
            if (IsFrozenPath(p.AssetPath, p.FieldPath))
            {
                error = $"FROZEN PARAMETER BLOCKED: '{p.Key}' ({p.AssetPath}::{p.FieldPath}).";
                return false;
            }

            float v = p.ClampRaw(value);
            switch (p.TargetKind)
            {
                case TunableTargetKind.IntentConfig:
                {
                    var c = db.IntentConfig; if (c == null) { error = "Missing IntentConfig"; return false; }
                    switch (p.FieldPath)
                    {
                        case nameof(IntentConfigSO.TargetBiasScale): c.TargetBiasScale = v; return true;
                        case nameof(IntentConfigSO.MaxIntentInfluence): c.MaxIntentInfluence = v; return true;
                        case nameof(IntentConfigSO.IntentDecayPerTurn): c.IntentDecayPerTurn = v; return true;
                        case nameof(IntentConfigSO.AggressionBiasScale): c.AggressionBiasScale = v; return true;
                        case nameof(IntentConfigSO.CautionBiasScale): c.CautionBiasScale = v; return true;
                    }
                    break;
                }
                case TunableTargetKind.DiplomacyConfig:
                {
                    var c = db.DiplomacyConfig; if (c == null) { error = "Missing DiplomacyConfig"; return false; }
                    switch (p.FieldPath)
                    {
                        case nameof(DiplomacyConfigSO.AcceptThreshold): c.AcceptThreshold = v; return true;
                        case nameof(DiplomacyConfigSO.BackstabBonusPercent): c.BackstabBonusPercent = v; return true;
                        case nameof(DiplomacyConfigSO.FocusFireBonusPercent): c.FocusFireBonusPercent = v; return true;
                        case nameof(DiplomacyConfigSO.PactTargetPenalty): c.PactTargetPenalty = v; return true;
                        case nameof(DiplomacyConfigSO.WantedTargetBonus): c.WantedTargetBonus = v; return true;
                        case nameof(DiplomacyConfigSO.BetrayalThresholdBias): c.BetrayalThresholdBias = v; return true;
                        case nameof(DiplomacyConfigSO.TrustBetrayalVictimDelta): c.TrustBetrayalVictimDelta = v; return true;
                        case nameof(DiplomacyConfigSO.TrustBetrayalWitnessDelta): c.TrustBetrayalWitnessDelta = v; return true;
                        case nameof(DiplomacyConfigSO.TrustHonoredDelta): c.TrustHonoredDelta = v; return true;
                        case nameof(DiplomacyConfigSO.WantedKillRewardCoin): c.WantedKillRewardCoin = Mathf.RoundToInt(v); return true;
                    }
                    break;
                }
                case TunableTargetKind.OpponentModelConfig:
                {
                    var c = db.OpponentModelConfig; if (c == null) { error = "Missing OpponentModelConfig"; return false; }
                    switch (p.FieldPath)
                    {
                        case nameof(OpponentModelConfigSO.MaxModelInfluence): c.MaxModelInfluence = v; return true;
                        case nameof(OpponentModelConfigSO.ModelDecayPerHiep): c.ModelDecayPerHiep = v; return true;
                        case nameof(OpponentModelConfigSO.ConfidenceK): c.ConfidenceK = v; return true;
                        case nameof(OpponentModelConfigSO.MinConfidenceToAct): c.MinConfidenceToAct = v; return true;
                        case nameof(OpponentModelConfigSO.AvoidGrudgerWeight): c.AvoidGrudgerWeight = v; return true;
                    }
                    break;
                }
                case TunableTargetKind.PersonalityAi0:
                case TunableTargetKind.PersonalityAi1:
                case TunableTargetKind.PersonalityAi2:
                case TunableTargetKind.PersonalityAi3:
                {
                    int aiIdx = (int)p.TargetKind - (int)TunableTargetKind.PersonalityAi0;
                    var c = db.GetPersonality(aiIdx); if (c == null) { error = $"Missing Personality {aiIdx}"; return false; }
                    switch (p.FieldPath)
                    {
                        case nameof(AIPersonalityConfig.Aggressiveness): c.Aggressiveness = v; return true;
                        case nameof(AIPersonalityConfig.DeceptionTendency): c.DeceptionTendency = v; return true;
                        case nameof(AIPersonalityConfig.Greediness): c.Greediness = v; return true;
                        case nameof(AIPersonalityConfig.Stubbornness): c.Stubbornness = v; return true;
                    }
                    break;
                }
                case TunableTargetKind.SeasonModifierEffect:
                {
                    var m = db.SeasonConfig?.FindModifierById(p.ModifierId);
                    if (m != null && m.Effects != null && p.EffectIndex >= 0 && p.EffectIndex < m.Effects.Length)
                    {
                        var ef = m.Effects[p.EffectIndex];
                        ef.Value = v;
                        m.Effects[p.EffectIndex] = ef;
                        return true;
                    }
                    break;
                }
            }
            error = $"Unknown/unallowed tunable target '{p.Key}' ({p.TargetKind}::{p.FieldPath}).";
            return false;
        }

        public void PopulateDefault30Params(GameDatabaseConfig db)
        {
            Params.Clear();

            void Add(string key, TunableGroup grp, TunableTargetKind kind, string assetPath, string field, float min, float max, float def, bool isInt = false, string modId = "", int efIdx = 0)
            {
                Params.Add(new TunableParamSpec
                {
                    Key = key, Group = grp, TargetKind = kind, AssetPath = assetPath, FieldPath = field,
                    ModifierId = modId, EffectIndex = efIdx, Min = min, Max = max, DefaultValue = def, IsInteger = isInt, Enabled = true
                });
            }

            const string pInt = "Assets/_Project/Configs/AI/IntentConfig.asset";
            const string pDip = "Assets/_Project/Configs/AI/DiplomacyConfig.asset";
            const string pOm  = "Assets/_Project/Configs/AI/OpponentModelConfig.asset";
            const string pAi0 = "Assets/_Project/Configs/AI/Personalities/AI_0_Bip.asset";
            const string pAi1 = "Assets/_Project/Configs/AI/Personalities/AI_1_Coc.asset";
            const string pAi2 = "Assets/_Project/Configs/AI/Personalities/AI_2_Muu.asset";
            const string pAi3 = "Assets/_Project/Configs/AI/Personalities/AI_3_Keo.asset";

            // 1. Intent (5)
            Add("Intent.TargetBiasScale", TunableGroup.Intent, TunableTargetKind.IntentConfig, pInt, nameof(IntentConfigSO.TargetBiasScale), 6f, 18f, 12f);
            Add("Intent.MaxIntentInfluence", TunableGroup.Intent, TunableTargetKind.IntentConfig, pInt, nameof(IntentConfigSO.MaxIntentInfluence), 8f, 20f, 14f);
            Add("Intent.IntentDecayPerTurn", TunableGroup.Intent, TunableTargetKind.IntentConfig, pInt, nameof(IntentConfigSO.IntentDecayPerTurn), 0.03f, 0.16f, 0.08f);
            Add("Intent.AggressionBiasScale", TunableGroup.Intent, TunableTargetKind.IntentConfig, pInt, nameof(IntentConfigSO.AggressionBiasScale), 2f, 10f, 5.5f);
            Add("Intent.CautionBiasScale", TunableGroup.Intent, TunableTargetKind.IntentConfig, pInt, nameof(IntentConfigSO.CautionBiasScale), 2f, 10f, 6.5f);

            // 2. Diplomacy (10)
            Add("Diplomacy.AcceptThreshold", TunableGroup.Diplomacy, TunableTargetKind.DiplomacyConfig, pDip, nameof(DiplomacyConfigSO.AcceptThreshold), 0.12f, 0.85f, 0.78f);
            Add("Diplomacy.BackstabBonusPercent", TunableGroup.Diplomacy, TunableTargetKind.DiplomacyConfig, pDip, nameof(DiplomacyConfigSO.BackstabBonusPercent), 0.12f, 0.40f, 0.25f);
            Add("Diplomacy.FocusFireBonusPercent", TunableGroup.Diplomacy, TunableTargetKind.DiplomacyConfig, pDip, nameof(DiplomacyConfigSO.FocusFireBonusPercent), 0.04f, 0.18f, 0.08f);
            Add("Diplomacy.PactTargetPenalty", TunableGroup.Diplomacy, TunableTargetKind.DiplomacyConfig, pDip, nameof(DiplomacyConfigSO.PactTargetPenalty), 6f, 22f, 11f);
            Add("Diplomacy.WantedTargetBonus", TunableGroup.Diplomacy, TunableTargetKind.DiplomacyConfig, pDip, nameof(DiplomacyConfigSO.WantedTargetBonus), 4f, 18f, 8f);
            Add("Diplomacy.BetrayalThresholdBias", TunableGroup.Diplomacy, TunableTargetKind.DiplomacyConfig, pDip, nameof(DiplomacyConfigSO.BetrayalThresholdBias), -8f, 10f, 0.5f);
            Add("Diplomacy.TrustBetrayalVictimDelta", TunableGroup.Diplomacy, TunableTargetKind.DiplomacyConfig, pDip, nameof(DiplomacyConfigSO.TrustBetrayalVictimDelta), -1.2f, -0.45f, -1.0f);
            Add("Diplomacy.TrustBetrayalWitnessDelta", TunableGroup.Diplomacy, TunableTargetKind.DiplomacyConfig, pDip, nameof(DiplomacyConfigSO.TrustBetrayalWitnessDelta), -0.6f, -0.1f, -0.4f);
            Add("Diplomacy.TrustHonoredDelta", TunableGroup.Diplomacy, TunableTargetKind.DiplomacyConfig, pDip, nameof(DiplomacyConfigSO.TrustHonoredDelta), 0.08f, 0.35f, 0.15f);
            Add("Diplomacy.WantedKillRewardCoin", TunableGroup.Diplomacy, TunableTargetKind.DiplomacyConfig, pDip, nameof(DiplomacyConfigSO.WantedKillRewardCoin), 4f, 14f, 8f, isInt: true);

            // 3. OpponentModel (5)
            Add("OpponentModel.MaxModelInfluence", TunableGroup.OpponentModel, TunableTargetKind.OpponentModelConfig, pOm, nameof(OpponentModelConfigSO.MaxModelInfluence), 0.10f, 0.30f, 0.20f);
            Add("OpponentModel.ModelDecayPerHiep", TunableGroup.OpponentModel, TunableTargetKind.OpponentModelConfig, pOm, nameof(OpponentModelConfigSO.ModelDecayPerHiep), 0.90f, 0.99f, 0.97f);
            Add("OpponentModel.ConfidenceK", TunableGroup.OpponentModel, TunableTargetKind.OpponentModelConfig, pOm, nameof(OpponentModelConfigSO.ConfidenceK), 3f, 14f, 6f);
            Add("OpponentModel.MinConfidenceToAct", TunableGroup.OpponentModel, TunableTargetKind.OpponentModelConfig, pOm, nameof(OpponentModelConfigSO.MinConfidenceToAct), 0.12f, 0.45f, 0.22f);
            Add("OpponentModel.AvoidGrudgerWeight", TunableGroup.OpponentModel, TunableTargetKind.OpponentModelConfig, pOm, nameof(OpponentModelConfigSO.AvoidGrudgerWeight), 0.6f, 2.0f, 1.45f);

            // 4. Personality (8 — tight archetype-preserving ranges so Bíp/Cọc/Mưu/Keo keep distinct identities!)
            Add("Personality.Bip.Aggressiveness", TunableGroup.Personality, TunableTargetKind.PersonalityAi0, pAi0, nameof(AIPersonalityConfig.Aggressiveness), 0.20f, 0.50f, 0.35f);
            Add("Personality.Bip.Deception", TunableGroup.Personality, TunableTargetKind.PersonalityAi0, pAi0, nameof(AIPersonalityConfig.DeceptionTendency), 0.10f, 0.35f, 0.18f);
            Add("Personality.Coc.Aggressiveness", TunableGroup.Personality, TunableTargetKind.PersonalityAi1, pAi1, nameof(AIPersonalityConfig.Aggressiveness), 0.72f, 0.98f, 0.92f);
            Add("Personality.Coc.Deception", TunableGroup.Personality, TunableTargetKind.PersonalityAi1, pAi1, nameof(AIPersonalityConfig.DeceptionTendency), 0.15f, 0.48f, 0.30f);
            Add("Personality.Muu.Aggressiveness", TunableGroup.Personality, TunableTargetKind.PersonalityAi2, pAi2, nameof(AIPersonalityConfig.Aggressiveness), 0.45f, 0.75f, 0.60f);
            Add("Personality.Muu.Deception", TunableGroup.Personality, TunableTargetKind.PersonalityAi2, pAi2, nameof(AIPersonalityConfig.DeceptionTendency), 0.68f, 0.96f, 0.86f);
            Add("Personality.Keo.Aggressiveness", TunableGroup.Personality, TunableTargetKind.PersonalityAi3, pAi3, nameof(AIPersonalityConfig.Aggressiveness), 0.38f, 0.68f, 0.52f);
            Add("Personality.Keo.Deception", TunableGroup.Personality, TunableTargetKind.PersonalityAi3, pAi3, nameof(AIPersonalityConfig.DeceptionTendency), 0.50f, 0.82f, 0.68f);

            // 5. Season Modifier magnitudes (2)
            Add("Season.Extreme.CritDamageMult", TunableGroup.SeasonModifier, TunableTargetKind.SeasonModifierEffect, "Assets/_Project/Configs/Seasons/season_extreme.asset", "Effects[1].Value", 1.12f, 1.40f, 1.25f, modId: "season_extreme", efIdx: 1);
            Add("Season.Treachery.BackstabMult", TunableGroup.SeasonModifier, TunableTargetKind.SeasonModifierEffect, "Assets/_Project/Configs/Seasons/season_treachery.asset", "Effects[0].Value", 1.20f, 1.80f, 1.50f, modId: "season_treachery", efIdx: 0);

            if (db != null)
            {
                for (int i = 0; i < Params.Count; i++)
                {
                    Params[i].DefaultValue = ReadParamValue(db, Params[i]);
                }
            }
        }
    }
}
