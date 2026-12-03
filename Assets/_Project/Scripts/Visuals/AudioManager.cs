using AIArena.Core;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Visuals
{
    /// <summary>
    /// Decoupled AudioManager Singleton reacting to EventBus gameplay/UI/chat events.
    /// Drives separate BGM, SFX, and AI Voice Blip AudioSources with configurable volume levels.
    /// </summary>
    public sealed class AudioManager : MonoSingleton<AudioManager>
    {
        [SerializeField] private AudioLibraryConfig _library;
        [SerializeField] private AudioSource _bgmSource;
        [SerializeField] private AudioSource _sfxSource;
        [SerializeField] private AudioSource _voiceSource;

        private float _masterVolume = 0.8f;
        private float _bgmVolume = 0.45f;
        private float _sfxVolume = 0.75f;
        private float _voiceVolume = 0.65f;
        private float _lastVoiceTime;

        public void SetLibrary(AudioLibraryConfig library)
        {
            _library = library;
            EnsureSources();
            PlayBgm(isCombat: false);
        }

        public void ApplyVolumes(float master, float bgm, float sfx, float voice)
        {
            _masterVolume = Mathf.Clamp01(master);
            _bgmVolume = Mathf.Clamp01(bgm);
            _sfxVolume = Mathf.Clamp01(sfx);
            _voiceVolume = Mathf.Clamp01(voice);
            EnsureSources();
            _bgmSource.volume = _masterVolume * _bgmVolume;
        }

        protected override void OnSingletonAwake()
        {
            EnsureSources();
            SubscribeEvents();
        }

        protected override void OnDestroy()
        {
            UnsubscribeEvents();
            base.OnDestroy();
        }

        private void EnsureSources()
        {
            if (_bgmSource == null)
            {
                _bgmSource = gameObject.AddComponent<AudioSource>();
                _bgmSource.loop = true;
                _bgmSource.playOnAwake = false;
            }
            if (_sfxSource == null)
            {
                _sfxSource = gameObject.AddComponent<AudioSource>();
                _sfxSource.playOnAwake = false;
            }
            if (_voiceSource == null)
            {
                _voiceSource = gameObject.AddComponent<AudioSource>();
                _voiceSource.playOnAwake = false;
            }
        }

        private void SubscribeEvents()
        {
            var bus = EventBus.Instance;
            bus.Subscribe<PhaseChangedEvent>(OnPhaseChanged);
            bus.Subscribe<CombatActionExecutedEvent>(OnCombatAction);
            bus.Subscribe<DamageDealtEvent>(OnDamageDealt);
            bus.Subscribe<HealAppliedEvent>(OnHealApplied);
            bus.Subscribe<DiceRolledEvent>(OnDiceRolled);
            bus.Subscribe<WeaponDroppedEvent>(OnWeaponDropped);
            bus.Subscribe<WeaponSoldEvent>(OnWeaponSold);
            bus.Subscribe<EcoCoinPayoutEvent>(OnEcoCoinPayout);
            bus.Subscribe<ShopPurchasedEvent>(OnShopPurchased);
            bus.Subscribe<TradeResolvedEvent>(OnTradeResolved);
            bus.Subscribe<ChatMessagePostedEvent>(OnChatPosted);
            bus.Subscribe<ChatMessageUpdatedEvent>(OnChatUpdated);
            bus.Subscribe<SectionVictoryEvent>(OnSectionVictory);
            bus.Subscribe<AIArena.Drama.HighlightTriggeredEvent>(OnHighlightTriggered);
        }

        private void UnsubscribeEvents()
        {
            var bus = EventBus.Instance;
            bus.Unsubscribe<PhaseChangedEvent>(OnPhaseChanged);
            bus.Unsubscribe<CombatActionExecutedEvent>(OnCombatAction);
            bus.Unsubscribe<DamageDealtEvent>(OnDamageDealt);
            bus.Unsubscribe<HealAppliedEvent>(OnHealApplied);
            bus.Unsubscribe<DiceRolledEvent>(OnDiceRolled);
            bus.Unsubscribe<WeaponDroppedEvent>(OnWeaponDropped);
            bus.Unsubscribe<WeaponSoldEvent>(OnWeaponSold);
            bus.Unsubscribe<EcoCoinPayoutEvent>(OnEcoCoinPayout);
            bus.Unsubscribe<ShopPurchasedEvent>(OnShopPurchased);
            bus.Unsubscribe<TradeResolvedEvent>(OnTradeResolved);
            bus.Unsubscribe<ChatMessagePostedEvent>(OnChatPosted);
            bus.Unsubscribe<ChatMessageUpdatedEvent>(OnChatUpdated);
            bus.Unsubscribe<SectionVictoryEvent>(OnSectionVictory);
            bus.Unsubscribe<AIArena.Drama.HighlightTriggeredEvent>(OnHighlightTriggered);
        }

        private void OnHighlightTriggered(AIArena.Drama.HighlightTriggeredEvent e)
        {
            if (_library == null || !e.IsStinger) return;
            PlaySfx(_library.SfxCrit ?? _library.SfxPhaseHorn, 0.88f, 0.03f);
        }

        public void PlayUiClick() => PlaySfx(_library != null ? _library.SfxUiClick : null, 0.7f);
        public void PlayTabSwitch() => PlaySfx(_library != null ? _library.SfxTabSwitch : null, 0.75f);

        private void PlayBgm(bool isCombat)
        {
            if (_library == null) return;
            AudioClip target = isCombat ? _library.BgmCombatLoop : _library.BgmIdleLobby;
            if (target == null || _bgmSource.clip == target) return;

            _bgmSource.clip = target;
            _bgmSource.volume = _masterVolume * _bgmVolume;
            _bgmSource.Play();
        }

        private void PlaySfx(AudioClip clip, float scale = 1f, float pitchJitter = 0.05f)
        {
            if (clip == null || _sfxSource == null) return;
            _sfxSource.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            _sfxSource.PlayOneShot(clip, _masterVolume * _sfxVolume * scale);
        }

        private void OnPhaseChanged(PhaseChangedEvent e)
        {
            PlayBgm(e.CurrentPhase == GamePhaseType.Combat);
            PlaySfx(_library?.SfxPhaseHorn, 0.65f, 0.02f);
        }

        private void OnCombatAction(CombatActionExecutedEvent e)
        {
            if (_library == null) return;
            AudioClip clip = e.ActionType switch
            {
                CombatActionType.WarriorSplitAttack => _library.SfxBerserk,
                CombatActionType.WarriorShieldBreaker => _library.SfxBerserk,
                CombatActionType.MageCastFire => _library.SfxFire,
                CombatActionType.MageCastWater => _library.SfxWater,
                CombatActionType.MageCastLightning => _library.SfxLightning,
                CombatActionType.MageChannelCombo => _library.SfxComboNova,
                CombatActionType.ArcherMultiShot => _library.SfxArrowMulti,
                CombatActionType.ArcherSnipeShot => _library.SfxArrowSnipe,
                CombatActionType.ArcherMarkedShot => _library.SfxArrowSnipe,
                CombatActionType.PaladinRaiseShield => _library.SfxShieldUp,
                CombatActionType.PaladinShieldBash => _library.SfxShieldDetonate,
                CombatActionType.MageHealTarget => _library.SfxHeal,
                CombatActionType.PaladinHealTarget => _library.SfxHeal,
                _ => _library.SfxSlash
            };
            PlaySfx(clip, 0.85f);
        }

        private void OnDamageDealt(DamageDealtEvent e)
        {
            if (_library == null) return;
            if (e.Amount == 0 && e.HitShield) PlaySfx(_library.SfxShieldUp, 0.9f, 0.03f);
            else if (e.IsShieldDetonation) PlaySfx(_library.SfxShieldDetonate, 1.0f, 0.02f);
            else if (e.IsCritical) PlaySfx(_library.SfxCrit, 0.9f);
            else PlaySfx(_library.SfxHit, 0.55f);
        }

        private void OnHealApplied(HealAppliedEvent e) => PlaySfx(_library?.SfxHeal, 0.65f);
        private void OnDiceRolled(DiceRolledEvent e) => PlaySfx(_library?.SfxDiceRoll, 0.8f);

        private void OnWeaponDropped(WeaponDroppedEvent e)
        {
            if (e.Rarity == ItemRarity.Legendary) PlaySfx(_library?.SfxLegendaryDrop, 1.0f, 0.0f);
        }

        private void OnShopPurchased(ShopPurchasedEvent e) => PlaySfx(_library?.SfxShopBuy, 0.7f);
        private void OnWeaponSold(WeaponSoldEvent e) => PlaySfx(_library?.SfxShopBuy, 0.58f, 0.08f);
        private void OnEcoCoinPayout(EcoCoinPayoutEvent e) => PlaySfx(_library?.SfxShopBuy, 0.62f, 0.06f);

        private void OnTradeResolved(TradeResolvedEvent e)
        {
            PlaySfx(e.Accepted ? _library?.SfxTradeAccept : _library?.SfxTradeReject, 0.75f);
        }

        private void OnChatPosted(ChatMessagePostedEvent e)
        {
            if (_library == null || e.IsRestoredHistory) return;
            if (Time.unscaledTime - _lastVoiceTime < 0.14f) return;
            _lastVoiceTime = Time.unscaledTime;

            if (e.SenderAiId >= 0 && _library.AiVoiceBlips != null && e.SenderAiId < _library.AiVoiceBlips.Length)
            {
                AudioClip blip = _library.AiVoiceBlips[e.SenderAiId];
                if (blip != null)
                {
                    _voiceSource.pitch = 1f + Random.Range(-0.07f, 0.07f);
                    _voiceSource.PlayOneShot(blip, _masterVolume * _voiceVolume * 0.6f);
                    return;
                }
            }
            PlaySfx(_library.SfxChatNotify, 0.45f);
        }

        private void OnChatUpdated(ChatMessageUpdatedEvent e)
        {
            if (e.NewStatus == ChatMessageStatus.Recalled || e.NewStatus == ChatMessageStatus.Deleted)
            {
                PlaySfx(_library?.SfxMessageRecall, 0.55f);
            }
        }

        private void OnSectionVictory(SectionVictoryEvent e) => PlaySfx(_library?.SfxSectionVictory, 1.0f, 0f);
    }
}
