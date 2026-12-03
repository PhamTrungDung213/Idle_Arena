using UnityEngine;

namespace AIArena.Data
{
    /// <summary>
    /// Holds all 5 Pixelsmith 128x128/cell animations (Idle, Attack, Skill, Hurt, Death)
    /// and the crisp 128x128 pixel portrait for one Hero class.
    /// </summary>
    [CreateAssetMenu(fileName = "AnimSet_Hero", menuName = "AI Arena/Visuals/Hero Animation Set (Pixelsmith)")]
    public sealed class HeroAnimationSetSO : ScriptableObject
    {
        public HeroClassType ClassType;
        public Sprite PortraitSprite;
        public PixelsmithAnimClip Idle = new();
        public PixelsmithAnimClip Attack = new();
        public PixelsmithAnimClip Skill = new();
        public PixelsmithAnimClip Hurt = new();
        public PixelsmithAnimClip Death = new();

        public Sprite DefaultIdleSprite => Idle != null && Idle.IsValid ? Idle.Frames[0] : null;
    }
}
