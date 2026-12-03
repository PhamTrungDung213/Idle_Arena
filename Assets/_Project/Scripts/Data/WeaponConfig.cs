using UnityEngine;

namespace AIArena.Data
{
    [CreateAssetMenu(fileName = "WeaponConfig", menuName = "AI Arena/Config/Weapon Config")]
    public sealed class WeaponConfig : ScriptableObject
    {
        [Header("Identity")]
        public string WeaponId;
        public string DisplayName;
        [TextArea(2, 3)] public string Description;
        public WeaponType WeaponType;
        public HeroClassType RequiredClass;
        public ItemRarity Rarity;
        public Sprite Icon;

        [Header("Stats (Wrong class only receives HpBonus)")]
        public int HpBonus;
        public int AttackBonus;
        public int DefenseBonus;
        public int ManaBonus;
        [Range(0f, 0.5f)] public float CritChanceBonus;

        [Header("Special Effect (Active only when class matches)")]
        public WeaponSpecialEffectType SpecialEffect = WeaponSpecialEffectType.None;
        public float SpecialValue;

        [Header("Economy")]
        public int CustomBuyPrice;

        public bool MatchesClass(HeroClassType heroClass)
        {
            return heroClass != HeroClassType.None && heroClass == RequiredClass;
        }

        public float EstimatePowerScore(HeroClassType forClass)
        {
            if (!MatchesClass(forClass))
            {
                // Wrong class only gets HP — keep strictly below any matched-class weapon so AIs never drop class gear!
                return HpBonus * 0.24f;
            }

            float score = 14f
                        + HpBonus * 0.45f
                        + AttackBonus * 3.2f
                        + DefenseBonus * 2.2f
                        + ManaBonus * 0.5f
                        + CritChanceBonus * 80f
                        + (SpecialEffect != WeaponSpecialEffectType.None ? SpecialValue * 2.0f + 8f : 0f);

            score += (int)Rarity * 6f;
            return score;
        }

        /// <summary>
        /// Market/rarity valuation floor so AIs recognize high-rarity items' coin & trade worth even if wrong-class.
        /// </summary>
        public static float GetRarityTradeFloor(ItemRarity rarity) => rarity switch
        {
            ItemRarity.Legendary => 54f,
            ItemRarity.Epic => 32f,
            ItemRarity.Rare => 16f,
            _ => 6f
        };
    }
}
