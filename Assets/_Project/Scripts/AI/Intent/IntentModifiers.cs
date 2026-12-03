using AIArena.Data;
using UnityEngine;

namespace AIArena.AI.Intent
{
    /// <summary>
    /// Zero-allocation value-type struct precomputed from StrategicIntent for hot-path Utility AI scoring.
    /// Guarantees every combined combat bias stays strictly clamped inside [-MaxInfluence, +MaxInfluence].
    /// </summary>
    public readonly struct IntentModifiers
    {
        public readonly bool IsActive;
        public readonly float MaxInfluence;
        public readonly float DecayFactor;
        public readonly float AggressionBias;
        public readonly float CautionBias;
        public readonly float GreedShopBias;

        private readonly float _targetBias0;
        private readonly float _targetBias1;
        private readonly float _targetBias2;
        private readonly float _targetBias3;

        private readonly float _trustDelta0;
        private readonly float _trustDelta1;
        private readonly float _trustDelta2;
        private readonly float _trustDelta3;

        public readonly int PrimaryTargetAiId;
        public readonly float PrimaryTargetPriority;

        public static readonly IntentModifiers None = default;

        private IntentModifiers(
            bool isActive, float maxInfluence, float decayFactor,
            float aggrBias, float cautBias, float greedBias,
            float tb0, float tb1, float tb2, float tb3,
            float td0, float td1, float td2, float td3,
            int primaryTargetAiId, float primaryTargetPriority)
        {
            IsActive = isActive;
            MaxInfluence = maxInfluence;
            DecayFactor = decayFactor;
            AggressionBias = aggrBias;
            CautionBias = cautBias;
            GreedShopBias = greedBias;
            _targetBias0 = tb0; _targetBias1 = tb1; _targetBias2 = tb2; _targetBias3 = tb3;
            _trustDelta0 = td0; _trustDelta1 = td1; _trustDelta2 = td2; _trustDelta3 = td3;
            PrimaryTargetAiId = primaryTargetAiId;
            PrimaryTargetPriority = primaryTargetPriority;
        }

        public static IntentModifiers FromIntent(StrategicIntent intent, IntentConfigSO config)
        {
            if (intent == null || intent.Source == IntentSource.None) return None;
            if (config != null && !config.EnableStrategicIntent) return None;

            float maxInf = config != null ? Mathf.Max(0.5f, config.MaxIntentInfluence) : 14f;
            float targetScale = config != null ? config.TargetBiasScale : 12f;
            float aggrScale = config != null ? config.AggressionBiasScale : 5.5f;
            float cautScale = config != null ? config.CautionBiasScale : 6.5f;
            float greedScale = config != null ? config.GreedShopScale : 9.0f;
            float decay = Mathf.Clamp(intent.DecayFactor <= 0f ? 1f : intent.DecayFactor, 0.1f, 1.0f);

            float tb0 = 0f, tb1 = 0f, tb2 = 0f, tb3 = 0f;
            int bestTarget = -1;
            float bestPrio = 0.05f;

            if (intent.targets != null)
            {
                for (int i = 0; i < intent.targets.Count; i++)
                {
                    var t = intent.targets[i];
                    if (t == null || t.targetAiId < 0 || t.targetAiId > 3) continue;
                    float prio = Mathf.Clamp(t.priority, -1f, 1f);
                    float bias = prio * targetScale;
                    switch (t.targetAiId)
                    {
                        case 0: tb0 = bias; break;
                        case 1: tb1 = bias; break;
                        case 2: tb2 = bias; break;
                        case 3: tb3 = bias; break;
                    }
                    if (prio > bestPrio)
                    {
                        bestPrio = prio;
                        bestTarget = t.targetAiId;
                    }
                }
            }

            float td0 = 0f, td1 = 0f, td2 = 0f, td3 = 0f;
            if (intent.trust != null)
            {
                for (int i = 0; i < intent.trust.Count; i++)
                {
                    var tr = intent.trust[i];
                    if (tr == null || tr.targetAiId < 0 || tr.targetAiId > 3) continue;
                    float delta = Mathf.Clamp(tr.delta, -0.5f, 0.5f);
                    switch (tr.targetAiId)
                    {
                        case 0: td0 = delta; break;
                        case 1: td1 = delta; break;
                        case 2: td2 = delta; break;
                        case 3: td3 = delta; break;
                    }
                }
            }

            float aggrBias = (Mathf.Clamp01(intent.aggression) - 0.5f) * 2f * aggrScale;
            float cautBias = (Mathf.Clamp01(intent.caution) - 0.5f) * 2f * cautScale;
            float greedBias = (Mathf.Clamp01(intent.greed) - 0.5f) * 2f * greedScale;

            return new IntentModifiers(
                true, maxInf, decay,
                aggrBias, cautBias, greedBias,
                tb0, tb1, tb2, tb3,
                td0, td1, td2, td3,
                bestTarget, bestTarget >= 0 ? bestPrio : 0f);
        }

        public IntentModifiers WithDecay(float newDecay)
        {
            if (!IsActive) return None;
            return new IntentModifiers(
                true, MaxInfluence, Mathf.Clamp(newDecay, 0.1f, 1.0f),
                AggressionBias, CautionBias, GreedShopBias,
                _targetBias0, _targetBias1, _targetBias2, _targetBias3,
                _trustDelta0, _trustDelta1, _trustDelta2, _trustDelta3,
                PrimaryTargetAiId, PrimaryTargetPriority);
        }

        public float GetRawTargetBias(int targetAiId) => targetAiId switch
        {
            0 => _targetBias0,
            1 => _targetBias1,
            2 => _targetBias2,
            3 => _targetBias3,
            _ => 0f
        };

        public float GetTrustDelta(int otherAiId) => !IsActive ? 0f : otherAiId switch
        {
            0 => _trustDelta0,
            1 => _trustDelta1,
            2 => _trustDelta2,
            3 => _trustDelta3,
            _ => 0f
        };

        /// <summary>
        /// Computes total bounded combat utility bias for an action against a target (strictly clamped to ±MaxInfluence).
        /// </summary>
        public float GetCombinedCombatBias(int actorAiId, int targetAiId, CombatActionType actionType)
        {
            if (!IsActive) return 0f;

            bool isDefensive = actionType == CombatActionType.PaladinRaiseShield
                               || (actionType == CombatActionType.MageHealTarget && targetAiId == actorAiId);
            bool isAllyHeal = actionType == CombatActionType.MageHealTarget && targetAiId >= 0 && targetAiId != actorAiId;

            float raw = 0f;
            if (isDefensive)
            {
                raw += CautionBias - AggressionBias * 0.45f;
            }
            else if (isAllyHeal)
            {
                // Negative target priority means "protect/avoid harming" -> favors healing that ally!
                float targetBias = GetRawTargetBias(targetAiId);
                raw += (-targetBias * 0.85f) + CautionBias * 0.4f;
            }
            else
            {
                if (targetAiId >= 0 && targetAiId != actorAiId)
                {
                    raw += GetRawTargetBias(targetAiId);
                }
                raw += AggressionBias - CautionBias * 0.35f;
            }

            float scaled = raw * DecayFactor;
            return Mathf.Clamp(scaled, -MaxInfluence, MaxInfluence);
        }
    }
}
