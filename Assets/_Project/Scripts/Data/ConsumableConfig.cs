using UnityEngine;

namespace AIArena.Data
{
    [CreateAssetMenu(fileName = "ConsumableConfig", menuName = "AI Arena/Config/Consumable Config")]
    public sealed class ConsumableConfig : ScriptableObject
    {
        public string ItemId;
        public string DisplayName;
        [TextArea(2, 3)] public string Description;
        public ConsumableType Type;
        public float EffectValue;
        public int Price = 5;
        public Sprite Icon;
    }
}
