using System;
using System.Collections.Generic;
using AIArena.Core;
using AIArena.Data;

namespace AIArena.Economy
{
    public sealed class PrivateShopOffer
    {
        public int AiId;
        public List<WeaponConfig> Weapons = new();
        public List<ConsumableConfig> Consumables = new();
        public bool HasBoughtWeapon;
        public bool HasBoughtConsumable;
        public int PurchasedWeaponIndex = -1;
        public int PurchasedConsumableIndex = -1;
    }

    /// <summary>
    /// Generates an independent shop per AI after each round (5 random weapons with loot drop rates
    /// + 4 default items: Heal, Damage Buff, Block Ward, Eco Coin Pouch),
    /// enforcing at most 1 weapon purchase and 1 default item purchase per round, plus weapon direct-selling.
    /// </summary>
    public sealed class ShopService
    {
        private readonly EconomyConfig _economyConfig;
        private readonly WeaponDropService _dropService;
        private readonly IReadOnlyList<ConsumableConfig> _consumables;
        private readonly Dictionary<int, PrivateShopOffer> _activeOffers = new();
        private AIArena.Seasons.RuleModifierService _ruleModifiers;

        public void AttachRuleModifiers(AIArena.Seasons.RuleModifierService rules)
        {
            _ruleModifiers = rules;
        }

        public ShopService(
            EconomyConfig economyConfig,
            WeaponDropService dropService,
            IReadOnlyList<ConsumableConfig> consumables)
        {
            _economyConfig = economyConfig;
            _dropService = dropService;
            _consumables = consumables;
        }

        public PrivateShopOffer GenerateShopForAI(int aiId, System.Random rng)
        {
            int count = _economyConfig != null ? _economyConfig.ShopWeaponOfferCount : 5;
            var offer = new PrivateShopOffer { AiId = aiId };

            for (int i = 0; i < count; i++)
            {
                WeaponConfig w = _dropService.RollRandomWeapon(rng);
                if (w != null) offer.Weapons.Add(w);
            }

            if (_consumables != null)
            {
                for (int i = 0; i < _consumables.Count; i++)
                {
                    if (_consumables[i] != null) offer.Consumables.Add(_consumables[i]);
                }
            }

            _activeOffers[aiId] = offer;
            return offer;
        }

        public PrivateShopOffer GetOffer(int aiId)
        {
            return _activeOffers.TryGetValue(aiId, out var offer) ? offer : null;
        }

        public int GetWeaponPrice(WeaponConfig weapon)
        {
            if (weapon == null) return 0;
            int basePrice = weapon.CustomBuyPrice > 0
                ? weapon.CustomBuyPrice
                : (_economyConfig != null ? _economyConfig.GetBasePriceForRarity(weapon.Rarity) : 6);
            if (_ruleModifiers != null && _ruleModifiers.HasActiveModifiers)
                return UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(basePrice * _ruleModifiers.GetShopPriceMult()));
            return basePrice;
        }

        public int GetConsumablePrice(ConsumableConfig item)
        {
            if (item == null) return 0;
            if (_ruleModifiers != null && _ruleModifiers.HasActiveModifiers)
                return UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(item.Price * _ruleModifiers.GetShopPriceMult()));
            return item.Price;
        }

        public int GetWeaponSellPrice(WeaponConfig weapon)
        {
            if (weapon == null) return 0;
            int baseSell = _economyConfig != null ? _economyConfig.GetSellPriceForRarity(weapon.Rarity) : 3;
            if (_ruleModifiers != null && _ruleModifiers.HasActiveModifiers)
                return UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(baseSell * _ruleModifiers.GetSellValueMult()));
            return baseSell;
        }

        /// <summary>
        /// Sells a post-round loot drop directly for Coin instead of adding it to inventory.
        /// </summary>
        public int SellDirectDropWeapon(int aiId, WeaponConfig dropped, CurrencyWallet wallet)
        {
            if (dropped == null || wallet == null) return 0;
            int sellPrice = GetWeaponSellPrice(dropped);
            wallet.AddCoin(sellPrice);

            EventBus.Instance.Publish(new WeaponSoldEvent
            {
                AiId = aiId,
                WeaponName = dropped.DisplayName,
                Rarity = dropped.Rarity,
                CoinGained = sellPrice,
                WasDirectDrop = true
            });
            return sellPrice;
        }

        /// <summary>
        /// Sells a spare reserve weapon from inventory for Coin (never sells the currently equipped weapon).
        /// </summary>
        public int SellReserveWeapon(int aiId, WeaponConfig reserve, HeroClassType currentClass, CurrencyWallet wallet, HeroInventory inventory)
        {
            if (reserve == null || wallet == null || inventory == null) return 0;
            if (inventory.EquippedWeapon == reserve || !inventory.ContainsWeapon(reserve)) return 0;
            if (!inventory.RemoveWeapon(reserve, currentClass)) return 0;

            int sellPrice = GetWeaponSellPrice(reserve);
            wallet.AddCoin(sellPrice);

            EventBus.Instance.Publish(new WeaponSoldEvent
            {
                AiId = aiId,
                WeaponName = reserve.DisplayName,
                Rarity = reserve.Rarity,
                CoinGained = sellPrice,
                WasDirectDrop = false
            });
            return sellPrice;
        }

        public bool TryBuyWeapon(int aiId, int weaponIndex, HeroClassType currentClass, CurrencyWallet wallet, HeroInventory inventory)
        {
            if (!_activeOffers.TryGetValue(aiId, out var offer) || offer.HasBoughtWeapon) return false;
            if (weaponIndex < 0 || weaponIndex >= offer.Weapons.Count) return false;

            WeaponConfig weapon = offer.Weapons[weaponIndex];
            int price = GetWeaponPrice(weapon);
            if (!wallet.TrySpendCoin(price)) return false;

            offer.HasBoughtWeapon = true;
            offer.PurchasedWeaponIndex = weaponIndex;
            inventory.AddWeapon(weapon, currentClass);

            EventBus.Instance.Publish(new ShopPurchasedEvent
            {
                AiId = aiId,
                ItemName = weapon.DisplayName,
                Cost = price,
                IsWeapon = true
            });
            return true;
        }

        public bool TryBuyConsumable(int aiId, int consumableIndex, CurrencyWallet wallet, HeroInventory inventory)
        {
            if (!_activeOffers.TryGetValue(aiId, out var offer) || offer.HasBoughtConsumable) return false;
            if (consumableIndex < 0 || consumableIndex >= offer.Consumables.Count) return false;

            ConsumableConfig item = offer.Consumables[consumableIndex];
            int price = GetConsumablePrice(item);
            if (!wallet.TrySpendCoin(price)) return false;

            offer.HasBoughtConsumable = true;
            offer.PurchasedConsumableIndex = consumableIndex;
            inventory.ApplyConsumablePurchase(item);

            EventBus.Instance.Publish(new ShopPurchasedEvent
            {
                AiId = aiId,
                ItemName = item.DisplayName,
                Cost = price,
                IsWeapon = false
            });
            return true;
        }
    }
}
