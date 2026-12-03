using System;
using AIArena.AI;
using AIArena.Combat;
using AIArena.Core;
using AIArena.Data;
using AIArena.StateMachine;
using AIArena.Visuals;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    [Serializable]
    public struct CornerSkillSlotRefs
    {
        public GameObject SlotRoot;
        public Image IconImage;
        public Image DimOverlay;
        public TMP_Text CooldownText;
    }

    /// <summary>
    /// Handcrafted RPG Corner HUD card for one AI:
    /// - Crisp 128x128 Hero Portrait (after Draft) / AI Avatar (during Draft)
    /// - Winged-Heart Smooth HP bar with ghost trail, Mana/Shield bar, Weapon + Class-Match badge
    /// - Real 20x20 RPG Skill Icon Cooldown Slots + Mini Status Debuff Icons during GĐ3 Combat!
    /// Reads combat state strictly through IHeroReadOnlyView.
    /// </summary>
    public sealed class CornerHUDView : MonoBehaviour
    {
        [SerializeField] private int _aiId;
        [SerializeField] private Image _avatarImage;
        [SerializeField] private Button _inspectButton;
        [SerializeField] private TMP_Text _nameClassText;
        [SerializeField] private Image _hpFill;
        [SerializeField] private SmoothBarView _hpSmoothBar;
        [SerializeField] private TMP_Text _hpText;
        [SerializeField] private Image _secondaryFill;
        [SerializeField] private Image _weaponIcon;
        [SerializeField] private TMP_Text _weaponText;
        [SerializeField] private TMP_Text _currencyWinsText;
        [SerializeField] private Image _borderHighlight;
        [SerializeField] private Image _warningIcon;
        [SerializeField] private GameObject _combatSkillStripRoot;
        [SerializeField] private TMP_Text _combatSkillStripText;
        [SerializeField] private CornerSkillSlotRefs[] _skillIconSlots;
        [SerializeField] private Image[] _debuffIconSlots;
        [SerializeField] private AIInspectorView _inspector;

        private bool _firstBindDone;
        private bool _stripPositioned;

        public void Wire(
            int aiId, Image avatar, Button inspectBtn, TMP_Text nameClass,
            Image hpFill, TMP_Text hpTxt, Image secFill, Image weapIcon,
            TMP_Text weapTxt, TMP_Text currWins, Image border, AIInspectorView inspector,
            SmoothBarView hpSmoothBar = null, Image warningIcon = null,
            GameObject combatSkillStripRoot = null, TMP_Text combatSkillStripText = null,
            CornerSkillSlotRefs[] skillIconSlots = null, Image[] debuffIconSlots = null)
        {
            _aiId = aiId;
            _avatarImage = avatar;
            _inspectButton = inspectBtn;
            _nameClassText = nameClass;
            _hpFill = hpFill;
            _hpSmoothBar = hpSmoothBar;
            _hpText = hpTxt;
            _secondaryFill = secFill;
            _weaponIcon = weapIcon;
            _weaponText = weapTxt;
            _currencyWinsText = currWins;
            _borderHighlight = border;
            _warningIcon = warningIcon;
            _combatSkillStripRoot = combatSkillStripRoot;
            _combatSkillStripText = combatSkillStripText;
            _skillIconSlots = skillIconSlots;
            _debuffIconSlots = debuffIconSlots;
            _inspector = inspector;
        }

        private void OnEnable()
        {
            var bus = EventBus.Instance;
            bus.Subscribe<HeroStatsUpdatedEvent>(OnStatsUpdated);
            bus.Subscribe<HeroDraftUpdatedEvent>(OnDraftUpdated);
            bus.Subscribe<CurrencyChangedEvent>(OnCurrencyChanged);
            bus.Subscribe<WeaponEquippedEvent>(OnWeaponEquipped);
            bus.Subscribe<TurnStartedEvent>(OnTurnStarted);
            bus.Subscribe<SectionChangedEvent>(OnSectionChanged);
            bus.Subscribe<PhaseChangedEvent>(OnPhaseChanged);
            bus.Subscribe<DiplomacyPactChangedEvent>(OnDiplomacyPactChanged);
            bus.Subscribe<DiplomacyBetrayalEvent>(OnDiplomacyBetrayal);
            bus.Subscribe<WantedStatusChangedEvent>(OnWantedChanged);

            if (_inspectButton != null) _inspectButton.onClick.AddListener(OnInspectClicked);
            _firstBindDone = false;
            PositionSkillStripForCorner();
            Refresh();
        }

        private void OnDisable()
        {
            var bus = EventBus.Instance;
            bus.Unsubscribe<HeroStatsUpdatedEvent>(OnStatsUpdated);
            bus.Unsubscribe<HeroDraftUpdatedEvent>(OnDraftUpdated);
            bus.Unsubscribe<CurrencyChangedEvent>(OnCurrencyChanged);
            bus.Unsubscribe<WeaponEquippedEvent>(OnWeaponEquipped);
            bus.Unsubscribe<TurnStartedEvent>(OnTurnStarted);
            bus.Unsubscribe<SectionChangedEvent>(OnSectionChanged);
            bus.Unsubscribe<PhaseChangedEvent>(OnPhaseChanged);
            bus.Unsubscribe<DiplomacyPactChangedEvent>(OnDiplomacyPactChanged);
            bus.Unsubscribe<DiplomacyBetrayalEvent>(OnDiplomacyBetrayal);
            bus.Unsubscribe<WantedStatusChangedEvent>(OnWantedChanged);

            if (_inspectButton != null) _inspectButton.onClick.RemoveListener(OnInspectClicked);
        }

        private void OnStatsUpdated(HeroStatsUpdatedEvent e) { if (e.AiId == _aiId) Refresh(); }
        private void OnDraftUpdated(HeroDraftUpdatedEvent e) { if (e.AiId == _aiId) Refresh(e.IsConflicting); }
        private void OnCurrencyChanged(CurrencyChangedEvent e) { if (e.AiId == _aiId) Refresh(); }
        private void OnWeaponEquipped(WeaponEquippedEvent e) { if (e.AiId == _aiId) Refresh(); }
        private void OnSectionChanged(SectionChangedEvent e) { _firstBindDone = false; Refresh(); }
        private void OnPhaseChanged(PhaseChangedEvent e) => Refresh();
        private void OnDiplomacyPactChanged(DiplomacyPactChangedEvent e) { if (e.AiA == _aiId || e.AiB == _aiId) Refresh(); }
        private void OnDiplomacyBetrayal(DiplomacyBetrayalEvent e) { if (e.BetrayerAiId == _aiId || e.VictimAiId == _aiId) Refresh(); }
        private void OnWantedChanged(WantedStatusChangedEvent e) { if (e.AiId == _aiId || e.ClaimedByAiId == _aiId) Refresh(); }

        private void PositionSkillStripForCorner()
        {
            if (_combatSkillStripRoot == null || _stripPositioned) return;
            _stripPositioned = true;
            if (_combatSkillStripRoot.transform is RectTransform srt)
            {
                bool isTopCorner = _aiId < 2;
                float stripH = HasIconSlots() ? 24f : 16f;
                if (isTopCorner)
                {
                    srt.anchorMin = new Vector2(0f, 0f);
                    srt.anchorMax = new Vector2(1f, 0f);
                    srt.pivot = new Vector2(0.5f, 1f);
                    srt.anchoredPosition = new Vector2(0f, -2f);
                    srt.sizeDelta = new Vector2(0f, stripH);
                }
                else
                {
                    srt.anchorMin = new Vector2(0f, 1f);
                    srt.anchorMax = new Vector2(1f, 1f);
                    srt.pivot = new Vector2(0.5f, 0f);
                    srt.anchoredPosition = new Vector2(0f, 2f);
                    srt.sizeDelta = new Vector2(0f, stripH);
                }
            }
        }

        private bool HasIconSlots() => _skillIconSlots != null && _skillIconSlots.Length > 0;

        private void OnTurnStarted(TurnStartedEvent e)
        {
            if (_borderHighlight == null) return;
            FantasyThemeConfig theme = GetTheme();
            Color activeCol = theme != null ? theme.ActiveCardTint : new Color(1f, 0.95f, 0.78f, 1f);
            Color idleCol = theme != null ? theme.InactiveCardTint : new Color(0.94f, 0.94f, 0.97f, 0.99f);
            _borderHighlight.color = e.ActiveAiId == _aiId ? activeCol : idleCol;
        }

        private void OnInspectClicked()
        {
            AudioManager.Instance?.PlayUiClick();
            if (_inspector != null) _inspector.ShowForAi(_aiId);
        }

        public void Refresh(bool draftConflict = false)
        {
            if (!SectionController.HasInstance || !SectionController.Instance.IsInitialized) return;
            AIAgent agent = SectionController.Instance.GetAgent(_aiId);
            if (agent == null) return;

            IHeroReadOnlyView h = agent.Hero;
            FantasyThemeConfig theme = GetTheme();

            if (_avatarImage != null)
            {
                // Show the new crisp 128x128 Pixelsmith Hero Portrait once class is assigned (fallback to AI avatar in early Draft)!
                Sprite portrait = (SectionController.Instance.CurrentPhase != GamePhaseType.HeroSelection && h.ClassConfig != null && h.ClassConfig.PortraitSprite != null)
                    ? h.ClassConfig.PortraitSprite
                    : (h.ClassConfig != null && h.ClassConfig.PortraitSprite != null ? h.ClassConfig.PortraitSprite : agent.Personality.AvatarSprite);
                if (portrait != null)
                {
                    _avatarImage.sprite = portrait;
                }
            }

            if (_warningIcon != null)
            {
                _warningIcon.enabled = draftConflict || h.IsEliminatedThisRound;
            }

            if (_nameClassText != null)
            {
                string cls = SectionController.GetClassNameVi(h.ClassType);
                string hex = ColorUtility.ToHtmlStringRGB(agent.Personality.ThemeColor);
                string warn = draftConflict
                    ? " <color=#FF5C6C>· Trùng</color>"
                    : (h.IsEliminatedThisRound ? " <color=#FF5C6C>· Nghỉ H1</color>" : "");

                string dipTag = BuildCompactDiplomacyTag(_aiId);
                _nameClassText.text = $"<color=#{hex}><b>{agent.DisplayName}</b></color> · {cls}{warn}{dipTag}";
            }

            float hpNorm = h.MaxHp > 0 ? Mathf.Clamp01((float)h.CurrentHp / h.MaxHp) : 0f;
            Color hpMainCol = h.IsBerserk
                ? (theme != null ? theme.HpBerserkFill : new Color(1f, 0.30f, 0.16f))
                : (theme != null ? theme.HpFill : new Color(0.851f, 0.220f, 0.282f));
            Color hpGhostCol = theme != null ? theme.HpGhostTrail : new Color(0.969f, 0.843f, 0.455f, 0.92f);

            if (_hpSmoothBar != null)
            {
                _hpSmoothBar.SetValue(hpNorm, hpMainCol, hpGhostCol, instant: !_firstBindDone);
            }
            else if (_hpFill != null)
            {
                _hpFill.fillAmount = hpNorm;
                _hpFill.color = hpMainCol;
            }
            _firstBindDone = true;

            if (_hpText != null)
            {
                string tag = "";
                if (h.IsShieldActive) tag += $" [Khiên {h.ShieldAbsorbedDamage}]";
                if (h.FirstHitBlockCharges > 0) tag += " [Đỡ 1]";
                _hpText.text = $"{h.CurrentHp}/{h.MaxHp}{tag}";
            }

            if (_secondaryFill != null)
            {
                if (h.ClassType == HeroClassType.Mage && h.MaxMana > 0)
                {
                    _secondaryFill.fillAmount = Mathf.Clamp01((float)h.CurrentMana / h.MaxMana);
                    _secondaryFill.color = theme != null ? theme.ManaFill : new Color(0.231f, 0.510f, 0.965f);
                }
                else if (h.ClassType == HeroClassType.Paladin && h.IsShieldActive)
                {
                    _secondaryFill.fillAmount = Mathf.Clamp01(h.ShieldRemainingRounds / 3f);
                    _secondaryFill.color = theme != null ? theme.ShieldFill : new Color(0.361f, 0.882f, 0.902f);
                }
                else
                {
                    _secondaryFill.fillAmount = 0f;
                }
            }

            WeaponConfig w = h.Inventory.EquippedWeapon;
            if (_weaponIcon != null)
            {
                _weaponIcon.enabled = w != null && w.Icon != null;
                if (w != null && w.Icon != null) _weaponIcon.sprite = w.Icon;
            }

            if (_weaponText != null)
            {
                if (w == null)
                {
                    _weaponText.text = "<color=#C2B89E>Chưa có vũ khí</color>";
                }
                else
                {
                    string rCol = theme != null ? theme.GetRarityHex(w.Rarity) : GetFallbackRarityHex(w.Rarity);
                    string matchTag = h.IsWeaponClassMatched ? "" : " <color=#FF8C66>(+HP)</color>";
                    _weaponText.text = $"<color=#{rCol}>{w.DisplayName}</color>{matchTag}";
                }
            }

            if (_currencyWinsText != null)
            {
                int targetWins = SectionController.Instance.Database.Rules.RoundsToWinSection;
                _currencyWinsText.text = $"<color=#FAB849>{h.Wallet.Coin}C</color> · <color=#75FDE9>{h.Wallet.VCoin} VC</color> · <color=#FBF3B4>Thắng {h.RoundWins}/{targetWins}</color>";
            }

            RefreshCombatSkillBar(h);
        }

        private void RefreshCombatSkillBar(IHeroReadOnlyView h)
        {
            if (_combatSkillStripRoot == null) return;
            PositionSkillStripForCorner();
            bool showCombatStrip = SectionController.Instance.CurrentPhase == GamePhaseType.Combat;
            if (_combatSkillStripRoot.activeSelf != showCombatStrip)
            {
                _combatSkillStripRoot.SetActive(showCombatStrip);
            }
            if (!showCombatStrip) return;

            SkillIconLibrarySO iconLib = SectionController.Instance.Database?.SkillIcons;
            if (HasIconSlots() && iconLib != null && h.IsAlive && !h.IsEliminatedThisRound)
            {
                if (_combatSkillStripText != null) _combatSkillStripText.gameObject.SetActive(false);
                PopulateSkillIconSlots(h, iconLib);
                PopulateDebuffIconSlots(h, iconLib);
            }
            else
            {
                // Fallback / KO / Eliminated compact label
                HideAllIconSlots();
                if (_combatSkillStripText != null)
                {
                    _combatSkillStripText.gameObject.SetActive(true);
                    _combatSkillStripText.text = CombatSkillDisplayFormatter.FormatCompactSkillAndStatusStrip(h);
                }
            }
        }

        private void PopulateSkillIconSlots(IHeroReadOnlyView h, SkillIconLibrarySO lib)
        {
            int idx = 0;
            switch (h.ClassType)
            {
                case HeroClassType.Warrior:
                    SetSkillSlot(idx++, lib.WarriorShieldBreaker, h.WarriorShieldBreakerCooldown, null, highlight: h.WarriorShieldBreakerCooldown <= 0);
                    SetSkillSlot(idx++, lib.WarriorSplitAttack, h.IsBerserk ? 0 : -1, h.IsBerserk ? "!" : "", highlight: h.IsBerserk, dimmedWhenInactive: !h.IsBerserk);
                    break;

                case HeroClassType.Mage:
                    if (h.IsChannelingCombo)
                    {
                        SetSkillSlot(idx++, lib.MageChannelCombo, 0, "CB", highlight: true);
                    }
                    else
                    {
                        SetSkillSlot(idx++, lib.MageCastFire, h.FireCooldown, null, highlight: h.FireCooldown <= 0);
                        SetSkillSlot(idx++, lib.MageCastWater, h.WaterCooldown, null, highlight: h.WaterCooldown <= 0);
                        SetSkillSlot(idx++, lib.MageCastLightning, h.LightningCooldown, null, highlight: h.LightningCooldown <= 0);
                        SetSkillSlot(idx++, lib.MageHealTarget, h.MageHealCooldown, null, highlight: h.MageHealCooldown <= 0);
                    }
                    break;

                case HeroClassType.Archer:
                    SetSkillSlot(idx++, lib.ArcherMarkedShot, h.ArcherMarkedShotCooldown, null, highlight: h.ArcherMarkedShotCooldown <= 0);
                    SetSkillSlot(idx++, lib.ArcherSnipeShot, h.ArcherSnipeCooldown, null, highlight: h.ArcherSnipeCooldown <= 0);
                    SetSkillSlot(idx++, lib.ArcherMultiShot, 0, null, highlight: true);
                    break;

                case HeroClassType.Paladin:
                    SetSkillSlot(idx++, lib.PaladinRaiseShield,
                        h.IsShieldActive ? 0 : h.PaladinShieldCooldown,
                        h.IsShieldActive ? $"{h.ShieldRemainingRounds}" : null,
                        highlight: h.IsShieldActive || h.PaladinShieldCooldown <= 0);
                    SetSkillSlot(idx++, lib.PaladinShieldBash, h.PaladinShieldBashCooldown, null, highlight: h.PaladinShieldBashCooldown <= 0);
                    break;
            }

            for (; idx < _skillIconSlots.Length; idx++)
            {
                if (_skillIconSlots[idx].SlotRoot != null) _skillIconSlots[idx].SlotRoot.SetActive(false);
            }
        }

        private void SetSkillSlot(int slotIdx, Sprite icon, int cooldownTurns, string customBadge, bool highlight, bool dimmedWhenInactive = false)
        {
            if (_skillIconSlots == null || slotIdx >= _skillIconSlots.Length) return;
            var s = _skillIconSlots[slotIdx];
            if (s.SlotRoot != null) s.SlotRoot.SetActive(true);
            if (s.IconImage != null)
            {
                s.IconImage.sprite = icon;
                s.IconImage.color = (cooldownTurns > 0 || dimmedWhenInactive)
                    ? new Color(0.42f, 0.42f, 0.48f, 1f)
                    : (highlight ? Color.white : new Color(0.85f, 0.85f, 0.90f, 1f));
            }
            if (s.DimOverlay != null)
            {
                bool hasBadge = !string.IsNullOrEmpty(customBadge);
                bool showDim = cooldownTurns > 0 || dimmedWhenInactive || hasBadge;
                s.DimOverlay.enabled = showDim;
                if (showDim)
                {
                    s.DimOverlay.color = hasBadge && cooldownTurns <= 0
                        ? new Color(0.05f, 0.07f, 0.12f, 0.52f)
                        : new Color(0.05f, 0.06f, 0.10f, 0.68f);
                }
            }
            if (s.CooldownText != null)
            {
                if (!string.IsNullOrEmpty(customBadge))
                {
                    s.CooldownText.enabled = true;
                    s.CooldownText.text = $"<color=#75FDE9><b>{customBadge}</b></color>";
                }
                else if (cooldownTurns > 0)
                {
                    s.CooldownText.enabled = true;
                    s.CooldownText.text = $"<b>{cooldownTurns}</b>";
                }
                else
                {
                    s.CooldownText.enabled = false;
                }
            }
        }

        private void PopulateDebuffIconSlots(IHeroReadOnlyView h, SkillIconLibrarySO lib)
        {
            if (_debuffIconSlots == null) return;
            int idx = 0;
            if (h.IsBurning && idx < _debuffIconSlots.Length) SetDebuffSlot(idx++, lib.StatusBurn);
            if (h.IsArmorBroken && idx < _debuffIconSlots.Length) SetDebuffSlot(idx++, lib.StatusArmorBreak);
            if (h.IsMarked && idx < _debuffIconSlots.Length) SetDebuffSlot(idx++, lib.StatusMarked);
            for (; idx < _debuffIconSlots.Length; idx++)
            {
                if (_debuffIconSlots[idx] != null) _debuffIconSlots[idx].gameObject.SetActive(false);
            }
        }

        private void SetDebuffSlot(int idx, Sprite icon)
        {
            var img = _debuffIconSlots[idx];
            if (img == null) return;
            img.gameObject.SetActive(icon != null);
            if (icon != null) img.sprite = icon;
        }

        private void HideAllIconSlots()
        {
            if (_skillIconSlots != null)
            {
                for (int i = 0; i < _skillIconSlots.Length; i++)
                {
                    if (_skillIconSlots[i].SlotRoot != null) _skillIconSlots[i].SlotRoot.SetActive(false);
                }
            }
            if (_debuffIconSlots != null)
            {
                for (int i = 0; i < _debuffIconSlots.Length; i++)
                {
                    if (_debuffIconSlots[i] != null) _debuffIconSlots[i].gameObject.SetActive(false);
                }
            }
        }

        private static string BuildCompactDiplomacyTag(int aiId)
        {
            if (!SectionController.HasInstance) return string.Empty;
            var dip = SectionController.Instance.DiplomacyService;
            if (dip == null || !dip.IsEnabled) return string.Empty;

            string tag = string.Empty;
            if (dip.IsWanted(aiId, out _))
            {
                tag += " <color=#FF4D5E><b>[TRUY NÃ]</b></color>";
            }

            var pacts = dip.State.ActivePacts;
            for (int i = 0; i < pacts.Count; i++)
            {
                var p = pacts[i];
                if (p.Status != PactStatus.Active || !p.Involves(aiId)) continue;
                string partner = p.GetPartnerName(aiId);
                tag += p.Type == PactType.Alliance
                    ? $" <color=#FAB849>[LM:{partner}]</color>"
                    : $" <color=#75FDE9>[ĐC:{partner}]</color>";
                break;
            }
            return tag;
        }

        private static FantasyThemeConfig GetTheme()
        {
            return SectionController.HasInstance && SectionController.Instance.Database != null
                ? SectionController.Instance.Database.FantasyTheme
                : null;
        }

        private static string GetFallbackRarityHex(ItemRarity r) => r switch
        {
            ItemRarity.Rare => "4DA6FF",
            ItemRarity.Epic => "C066FF",
            ItemRarity.Legendary => "FFCA3A",
            _ => "C8C2B8"
        };
    }
}
