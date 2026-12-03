using UnityEngine;
using UnityEngine.Audio;

namespace AIArena.Data
{
    [CreateAssetMenu(fileName = "AudioLibraryConfig", menuName = "AI Arena/Config/Audio Library Config")]
    public sealed class AudioLibraryConfig : ScriptableObject
    {
        public AudioMixer MainMixer;

        [Header("BGM")]
        public AudioClip BgmIdleLobby;
        public AudioClip BgmCombatLoop;

        [Header("Voice Blips (4 AI)")]
        public AudioClip[] AiVoiceBlips = new AudioClip[4];

        [Header("Combat SFX")]
        public AudioClip SfxSlash;
        public AudioClip SfxBerserk;
        public AudioClip SfxArrowMulti;
        public AudioClip SfxArrowSnipe;
        public AudioClip SfxFire;
        public AudioClip SfxWater;
        public AudioClip SfxLightning;
        public AudioClip SfxComboNova;
        public AudioClip SfxShieldUp;
        public AudioClip SfxShieldDetonate;
        public AudioClip SfxHeal;
        public AudioClip SfxHit;
        public AudioClip SfxCrit;

        [Header("UI & Event SFX")]
        public AudioClip SfxUiClick;
        public AudioClip SfxTabSwitch;
        public AudioClip SfxChatNotify;
        public AudioClip SfxMessageRecall;
        public AudioClip SfxShopBuy;
        public AudioClip SfxTradeAccept;
        public AudioClip SfxTradeReject;
        public AudioClip SfxDiceRoll;
        public AudioClip SfxLegendaryDrop;
        public AudioClip SfxPhaseHorn;
        public AudioClip SfxSectionVictory;
    }
}
