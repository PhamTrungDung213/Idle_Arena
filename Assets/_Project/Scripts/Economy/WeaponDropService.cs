using System;
using System.Collections.Generic;
using AIArena.Core;
using AIArena.Data;

namespace AIArena.Economy
{
    /// <summary>
    /// Truly random weapon factory/dropper across all 4 weapon families (Sword, Staff, Bow, Shield)
    /// and 4 rarities (5 Common, 4 Rare, 3 Epic, 2 Legendary each), powered by LegendaryPityTracker.
    /// </summary>
    public sealed class WeaponDropService
    {
        private readonly IReadOnlyList<WeaponConfig> _catalog;
        private readonly LegendaryPityTracker _pityTracker;

        public LegendaryPityTracker PityTracker => _pityTracker;

        public void AttachRuleModifiers(AIArena.Seasons.RuleModifierService rules)
        {
            _pityTracker.RuleModifiers = rules;
        }

        public WeaponDropService(IReadOnlyList<WeaponConfig> catalog, EconomyConfig economyConfig)
        {
            _catalog = catalog;
            _pityTracker = new LegendaryPityTracker(economyConfig);
        }

        public WeaponConfig RollRandomWeapon(System.Random rng)
        {
            if (_catalog == null || _catalog.Count == 0) return null;

            WeaponType chosenType = (WeaponType)rng.Next(0, 4);
            ItemRarity chosenRarity = _pityTracker.RollRarity(rng);

            var candidates = new List<WeaponConfig>(8);
            for (int i = 0; i < _catalog.Count; i++)
            {
                WeaponConfig w = _catalog[i];
                if (w != null && w.WeaponType == chosenType && w.Rarity == chosenRarity)
                {
                    candidates.Add(w);
                }
            }

            // Fallback to any weapon of same rarity, or entire catalog
            if (candidates.Count == 0)
            {
                for (int i = 0; i < _catalog.Count; i++)
                {
                    if (_catalog[i] != null && _catalog[i].Rarity == chosenRarity)
                    {
                        candidates.Add(_catalog[i]);
                    }
                }
            }

            if (candidates.Count == 0)
            {
                return _catalog[rng.Next(_catalog.Count)];
            }

            return candidates[rng.Next(candidates.Count)];
        }

        public WeaponConfig RollDropCandidate(System.Random rng)
        {
            return RollRandomWeapon(rng);
        }

        public void KeepDroppedWeapon(int aiId, WeaponConfig dropped, HeroClassType currentClass, HeroInventory inventory)
        {
            if (dropped == null || inventory == null) return;

            inventory.AddWeapon(dropped, currentClass);

            EventBus.Instance.Publish(new WeaponDroppedEvent
            {
                AiId = aiId,
                WeaponId = dropped.WeaponId,
                WeaponName = dropped.DisplayName,
                Rarity = dropped.Rarity,
                MatchesClass = dropped.MatchesClass(currentClass),
                CurrentLegendaryChance = _pityTracker.CurrentLegendaryPercent
            });
        }

        public WeaponConfig GrantRandomDropToAI(int aiId, HeroClassType currentClass, HeroInventory inventory, System.Random rng)
        {
            WeaponConfig dropped = RollRandomWeapon(rng);
            if (dropped == null) return null;

            KeepDroppedWeapon(aiId, dropped, currentClass, inventory);
            return dropped;
        }
    }
}
