using UnityEngine;

namespace AIArena.Data
{
    /// <summary>
    /// Centralized Dark Fantasy Pixel RPG design tokens (Obsidian Stone, Burnished Gold, Warm Parchment, RPG Semantics).
    /// Eliminates scattered hardcoded UI hex colors so the entire game's palette can be tuned from one asset.
    /// </summary>
    [CreateAssetMenu(fileName = "FantasyThemeConfig", menuName = "AI Arena/Config/Fantasy Theme Config")]
    public sealed class FantasyThemeConfig : ScriptableObject
    {
        [Header("Core Dark Fantasy Surfaces (2.5D Dungeon Teal-Slate & Warm Candlelight)")]
        public Color ObsidianBg = new Color(0.078f, 0.098f, 0.137f, 0.96f);       // #141923
        public Color DeepPlumSlate = new Color(0.110f, 0.133f, 0.208f, 0.96f);    // #1C2235
        public Color ModalBackdrop = new Color(0.059f, 0.071f, 0.114f, 0.98f);    // #0F121D
        public Color ChatRowBg = new Color(0.095f, 0.118f, 0.180f, 0.68f);
        public Color InnerThoughtBg = new Color(0.125f, 0.110f, 0.220f, 0.74f);
        public Color TradeCardBg = new Color(0.290f, 0.175f, 0.095f, 0.94f);
        public Color ModalScrim = new Color(0.030f, 0.038f, 0.065f, 0.70f);

        [Header("Metallic Gold & Bronze Trim")]
        public Color BurnishedGold = new Color(0.710f, 0.431f, 0.251f, 1f);       // #B56E40 Hammered Bronze
        public Color GoldHighlight = new Color(0.980f, 0.722f, 0.286f, 1f);       // #FAB849 Candle Gold
        public Color DarkGoldShadow = new Color(0.290f, 0.153f, 0.125f, 1f);      // #4A2720 Warm Wood Shadow
        public Color ActiveCardTint = new Color(1.000f, 0.950f, 0.780f, 1f);
        public Color InactiveCardTint = new Color(0.940f, 0.940f, 0.970f, 0.99f);

        [Header("Typography (High Contrast >= 6.5:1)")]
        public Color ParchmentText = new Color(0.984f, 0.953f, 0.706f, 1f);       // #FBF3B4 Warm Cream
        public Color MutedParchment = new Color(0.760f, 0.720f, 0.620f, 1f);      // #C2B89E
        public Color InnerThoughtText = new Color(0.820f, 0.780f, 0.940f, 1f);    // #D1C7F0
        public Color NarratorText = new Color(0.960f, 0.780f, 0.460f, 1f);        // #F5C775
        public Color InkOnParchment = new Color(0.059f, 0.071f, 0.114f, 1f);      // #0F121D

        [Header("RPG Semantic Bars")]
        public Color HpFill = new Color(0.851f, 0.220f, 0.282f, 1f);              // #D93848 Ruby
        public Color HpBerserkFill = new Color(1.000f, 0.300f, 0.160f, 1f);
        public Color HpGhostTrail = new Color(0.969f, 0.843f, 0.455f, 0.92f);     // #F7D774
        public Color ManaFill = new Color(0.231f, 0.510f, 0.965f, 1f);            // #3B82F6 Arcane Blue
        public Color ShieldFill = new Color(0.361f, 0.882f, 0.902f, 1f);          // #5CE1E6 Aegis Cyan
        public Color HealGreen = new Color(0.133f, 0.773f, 0.369f, 1f);           // #22C55E Emerald
        public Color BarTrackBg = new Color(0.060f, 0.050f, 0.095f, 1f);

        [Header("Tab & Button States")]
        public Color TabSelectedTint = new Color(1.000f, 0.900f, 0.580f, 1f);
        public Color TabIdleTint = new Color(0.700f, 0.650f, 0.780f, 0.95f);

        [Header("Item Rarity Colors")]
        public Color RarityCommon = new Color(0.784f, 0.761f, 0.722f, 1f);        // #C8C2B8
        public Color RarityRare = new Color(0.302f, 0.651f, 1.000f, 1f);          // #4DA6FF
        public Color RarityEpic = new Color(0.753f, 0.400f, 1.000f, 1f);          // #C066FF
        public Color RarityLegendary = new Color(1.000f, 0.792f, 0.227f, 1f);     // #FFCA3A

        public Color GetRarityColor(ItemRarity rarity) => rarity switch
        {
            ItemRarity.Rare => RarityRare,
            ItemRarity.Epic => RarityEpic,
            ItemRarity.Legendary => RarityLegendary,
            _ => RarityCommon
        };

        public string GetRarityHex(ItemRarity rarity) => ColorUtility.ToHtmlStringRGB(GetRarityColor(rarity));
    }
}
