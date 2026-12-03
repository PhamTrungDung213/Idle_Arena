using System.Collections.Generic;
using AIArena.Core;
using AIArena.Data;

namespace AIArena.Economy
{
    /// <summary>
    /// Holds 1 equipped weapon, up to MaxReserveWeaponSlots (default 4) reserve weapons for trading,
    /// and pending consumable buffs for the next round.
    /// </summary>
    public sealed class HeroInventory
    {
        private readonly int _aiId;
        private readonly int _maxReserveSlots;
        private readonly List<WeaponConfig> _reserveWeapons = new();

        public WeaponConfig EquippedWeapon { get; private set; }
        public IReadOnlyList<WeaponConfig> ReserveWeapons => _reserveWeapons;
        public int MaxReserveSlots => _maxReserveSlots;

        public int PendingBonusHp { get; private set; }
        public float PendingDamageBuffPercent { get; private set; }
        public int PendingCooldownReduction { get; private set; }
        public int PendingBlockCharges { get; private set; }
        public int PendingEcoCoinPayout { get; private set; }

        public HeroInventory(int aiId, int maxReserveSlots = 4)
        {
            _aiId = aiId;
            _maxReserveSlots = maxReserveSlots < 1 ? 1 : maxReserveSlots;
        }

        public void AddWeapon(WeaponConfig weapon, HeroClassType currentClass)
        {
            if (weapon == null) return;

            if (EquippedWeapon == null)
            {
                Equip(weapon, currentClass);
                return;
            }

            float newScore = weapon.EstimatePowerScore(currentClass);
            float curScore = EquippedWeapon.EstimatePowerScore(currentClass);

            if (newScore > curScore)
            {
                WeaponConfig previous = EquippedWeapon;
                Equip(weapon, currentClass);
                AddToReserve(previous, currentClass);
            }
            else
            {
                AddToReserve(weapon, currentClass);
            }
        }

        public void Equip(WeaponConfig weapon, HeroClassType currentClass)
        {
            if (weapon == null) return;
            _reserveWeapons.Remove(weapon);
            EquippedWeapon = weapon;

            EventBus.Instance.Publish(new WeaponEquippedEvent
            {
                AiId = _aiId,
                WeaponName = weapon.DisplayName,
                Rarity = weapon.Rarity,
                MatchesClass = weapon.MatchesClass(currentClass)
            });
        }

        public void AutoEquipBest(HeroClassType currentClass)
        {
            WeaponConfig best = EquippedWeapon;
            float bestScore = best != null ? best.EstimatePowerScore(currentClass) : -1f;

            for (int i = 0; i < _reserveWeapons.Count; i++)
            {
                WeaponConfig candidate = _reserveWeapons[i];
                float score = candidate.EstimatePowerScore(currentClass);
                if (score > bestScore)
                {
                    best = candidate;
                    bestScore = score;
                }
            }

            if (best != null && best != EquippedWeapon)
            {
                WeaponConfig old = EquippedWeapon;
                _reserveWeapons.Remove(best);
                EquippedWeapon = best;
                if (old != null) AddToReserve(old, currentClass);

                EventBus.Instance.Publish(new WeaponEquippedEvent
                {
                    AiId = _aiId,
                    WeaponName = best.DisplayName,
                    Rarity = best.Rarity,
                    MatchesClass = best.MatchesClass(currentClass)
                });
            }
        }

        public bool ContainsWeapon(WeaponConfig weapon)
        {
            if (weapon == null) return false;
            return EquippedWeapon == weapon || _reserveWeapons.Contains(weapon);
        }

        public bool RemoveWeapon(WeaponConfig weapon, HeroClassType currentClass)
        {
            if (weapon == null) return false;
            if (_reserveWeapons.Remove(weapon))
            {
                return true;
            }

            if (EquippedWeapon == weapon)
            {
                EquippedWeapon = null;
                AutoEquipBest(currentClass);
                return true;
            }

            return false;
        }

        public List<WeaponConfig> GetAllWeapons()
        {
            var list = new List<WeaponConfig>(_reserveWeapons.Count + 1);
            if (EquippedWeapon != null) list.Add(EquippedWeapon);
            list.AddRange(_reserveWeapons);
            return list;
        }

        public void ApplyConsumablePurchase(ConsumableConfig consumable)
        {
            if (consumable == null) return;
            switch (consumable.Type)
            {
                case ConsumableType.HealPotion:
                    PendingBonusHp += UnityEngine.Mathf.RoundToInt(consumable.EffectValue);
                    break;
                case ConsumableType.NextRoundDamageBuff:
                    PendingDamageBuffPercent += consumable.EffectValue;
                    break;
                case ConsumableType.NextRoundCooldownReduction:
                    PendingCooldownReduction += UnityEngine.Mathf.RoundToInt(consumable.EffectValue);
                    break;
                case ConsumableType.NextRoundBlockFirstHit:
                    PendingBlockCharges += UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(consumable.EffectValue));
                    break;
                case ConsumableType.EcoCoinBonus:
                    PendingEcoCoinPayout += UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(consumable.EffectValue));
                    break;
            }
        }

        public int ConsumePendingEcoCoinPayout()
        {
            int payout = PendingEcoCoinPayout;
            PendingEcoCoinPayout = 0;
            return payout;
        }

        public void ConsumePendingRoundBuffs(out int bonusHp, out float damageBuffPercent, out int cdReduction)
        {
            ConsumePendingRoundBuffs(out bonusHp, out damageBuffPercent, out cdReduction, out _);
        }

        public void ConsumePendingRoundBuffs(out int bonusHp, out float damageBuffPercent, out int cdReduction, out int blockCharges)
        {
            bonusHp = PendingBonusHp;
            damageBuffPercent = PendingDamageBuffPercent;
            cdReduction = PendingCooldownReduction;
            blockCharges = PendingBlockCharges;
            PendingBonusHp = 0;
            PendingDamageBuffPercent = 0f;
            PendingCooldownReduction = 0;
            PendingBlockCharges = 0;
        }

        public void RestoreSnapshot(
            WeaponConfig equipped,
            IReadOnlyList<WeaponConfig> reserves,
            int pendingHp,
            float pendingDmgBuff,
            int pendingCdReduce,
            int pendingBlockCharges = 0,
            int pendingEcoPayout = 0)
        {
            EquippedWeapon = equipped;
            _reserveWeapons.Clear();
            if (reserves != null)
            {
                for (int i = 0; i < reserves.Count && _reserveWeapons.Count < _maxReserveSlots; i++)
                {
                    if (reserves[i] != null) _reserveWeapons.Add(reserves[i]);
                }
            }
            PendingBonusHp = pendingHp;
            PendingDamageBuffPercent = pendingDmgBuff;
            PendingCooldownReduction = pendingCdReduce;
            PendingBlockCharges = pendingBlockCharges;
            PendingEcoCoinPayout = pendingEcoPayout;
        }

        public void ClearForNewSection()
        {
            EquippedWeapon = null;
            _reserveWeapons.Clear();
            PendingBonusHp = 0;
            PendingDamageBuffPercent = 0f;
            PendingCooldownReduction = 0;
            PendingBlockCharges = 0;
            PendingEcoCoinPayout = 0;
        }

        private void AddToReserve(WeaponConfig weapon, HeroClassType currentClass)
        {
            if (weapon == null) return;
            if (_reserveWeapons.Count < _maxReserveSlots)
            {
                _reserveWeapons.Add(weapon);
                return;
            }

            // Replace lowest-rarity/value reserve weapon so high-rarity trade fodder is preserved
            int worstIdx = 0;
            float worstVal = EvaluateReserveKeepValue(_reserveWeapons[0], currentClass);
            for (int i = 1; i < _reserveWeapons.Count; i++)
            {
                float val = EvaluateReserveKeepValue(_reserveWeapons[i], currentClass);
                if (val < worstVal)
                {
                    worstVal = val;
                    worstIdx = i;
                }
            }

            if (EvaluateReserveKeepValue(weapon, currentClass) >= worstVal)
            {
                _reserveWeapons[worstIdx] = weapon;
            }
        }

        private static float EvaluateReserveKeepValue(WeaponConfig w, HeroClassType ownClass)
        {
            // Keep high-rarity weapons even if wrong class because they are great trade bait!
            return (int)w.Rarity * 30f + w.EstimatePowerScore(ownClass);
        }
    }
}
