using UnityEngine;

namespace AIArena.Data
{
    [CreateAssetMenu(fileName = "EconomyConfig", menuName = "AI Arena/Config/Economy Config")]
    public sealed class EconomyConfig : ScriptableObject
    {
        [Header("Coins & VCoin")]
        public int StartingCoinPerSection = 10;
        public int RoundWinnerCoinReward = 7;
        public int RoundLoserCoinReward = 10;
        public int Round1EliminatedCoinReward = 0;
        public int SectionWinnerVCoinReward = 10;
        [Min(1)] public int VCoinToCoinExchangeRate = 10;

        [Header("Inventory & Shop")]
        [Min(1)] public int MaxReserveWeaponSlots = 4;
        [Min(1)] public int ShopWeaponOfferCount = 5;
        public int CommonWeaponPrice = 6;
        public int RareWeaponPrice = 11;
        public int EpicWeaponPrice = 18;
        public int LegendaryWeaponPrice = 28;

        [Header("Direct Weapon Sell Prices (~50% of Buy Price)")]
        public int CommonWeaponSellPrice = 3;
        public int RareWeaponSellPrice = 6;
        public int EpicWeaponSellPrice = 10;
        public int LegendaryWeaponSellPrice = 16;

        [Header("Weapon Drop Rates (%) & Legendary Pity")]
        [Range(0f, 100f)] public float BaseCommonPercent = 65f;
        [Range(0f, 100f)] public float BaseRarePercent = 25f;
        [Range(0f, 100f)] public float BaseEpicPercent = 9f;
        [Range(0.1f, 100f)] public float BaseLegendaryPercent = 1.0f;
        [Range(0.1f, 10f)] public float LegendaryPityIncrementPercent = 0.5f;
        [Range(1f, 100f)] public float MaxLegendaryPercent = 50f;

        public int GetBasePriceForRarity(ItemRarity rarity)
        {
            return rarity switch
            {
                ItemRarity.Common => CommonWeaponPrice,
                ItemRarity.Rare => RareWeaponPrice,
                ItemRarity.Epic => EpicWeaponPrice,
                ItemRarity.Legendary => LegendaryWeaponPrice,
                _ => CommonWeaponPrice
            };
        }

        public int GetSellPriceForRarity(ItemRarity rarity)
        {
            return rarity switch
            {
                ItemRarity.Common => CommonWeaponSellPrice,
                ItemRarity.Rare => RareWeaponSellPrice,
                ItemRarity.Epic => EpicWeaponSellPrice,
                ItemRarity.Legendary => LegendaryWeaponSellPrice,
                _ => CommonWeaponSellPrice
            };
        }
    }
}
