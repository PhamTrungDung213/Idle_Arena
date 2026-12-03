using System;
using System.Collections.Generic;
using AIArena.AI;
using AIArena.Core;
using AIArena.Data;
using AIArena.Economy;
using AIArena.StateMachine;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    [Serializable]
    public struct MarketStallCardRefs
    {
        public Image FrameImage;
        public Image AvatarImage;
        public TMP_Text HeaderText;
        public Image DropWeaponIcon;
        public TMP_Text DropText;
        public TMP_Text ShopText;
        public TMP_Text EquipStatusText;
        public Button StallButton;
    }

    /// <summary>
    /// GĐ2 Dedicated Interface: Dark Fantasy Night Bazaar & Random Loot Showcase.
    /// Shows all 4 AIs' live Random Weapon Chest Drops (Keep or Sell), Legendary Pity Gauge,
    /// interactive 5-Weapon + 4-Default-Item Private Shop Showcase, equipped loadout, and live Trade feed!
    /// </summary>
    public sealed class Phase2MarketStageView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _stageStepText;
        [SerializeField] private Image _pityFillImage;
        [SerializeField] private TMP_Text _pityLabelText;
        [SerializeField] private GameObject _stallsGridRoot;
        [SerializeField] private MarketStallCardRefs[] _stalls;
        [SerializeField] private ShopShowcaseView _shopShowcase;
        [SerializeField] private Button _toggleShopButton;
        [SerializeField] private TMP_Text _toggleShopButtonLabel;
        [SerializeField] private TMP_Text _tradeFeedText;

        private readonly string[] _lastDropSummary = new string[4];
        private readonly Sprite[] _lastDropIcon = new Sprite[4];
        private readonly bool[] _lastDropWasSold = new bool[4];
        private readonly string[] _lastShopSummary = new string[4];
        private readonly List<string> _feedLines = new(4);
        private int _dropsSeenThisRound;
        private int _shopsOpenedThisRound;
        private bool _isShowingShop;
        private bool _userPinnedView;
        private float _autoCloseShopTimer = -1f;
        private bool _buttonsBound;

        public void Wire(
            TMP_Text stepText,
            Image pityFill,
            TMP_Text pityLabel,
            GameObject stallsGridRoot,
            MarketStallCardRefs[] stalls,
            ShopShowcaseView shopShowcase,
            Button toggleShopBtn,
            TMP_Text toggleShopBtnLabel,
            TMP_Text tradeFeed)
        {
            _stageStepText = stepText;
            _pityFillImage = pityFill;
            _pityLabelText = pityLabel;
            _stallsGridRoot = stallsGridRoot;
            _stalls = stalls;
            _shopShowcase = shopShowcase;
            _toggleShopButton = toggleShopBtn;
            _toggleShopButtonLabel = toggleShopBtnLabel;
            _tradeFeedText = tradeFeed;
        }

        private void Awake()
        {
            BindButtons();
        }

        private void BindButtons()
        {
            if (_buttonsBound) return;
            _buttonsBound = true;

            if (_toggleShopButton != null)
            {
                _toggleShopButton.onClick.AddListener(() =>
                {
                    _userPinnedView = true;
                    _autoCloseShopTimer = -1f;
                    SetShopVisible(!_isShowingShop, _shopShowcase != null ? _shopShowcase.SelectedAiId : 0);
                });
            }

            if (_stalls != null)
            {
                for (int i = 0; i < _stalls.Length; i++)
                {
                    int aiId = i;
                    if (_stalls[i].StallButton != null)
                    {
                        _stalls[i].StallButton.onClick.AddListener(() =>
                        {
                            _userPinnedView = true;
                            _autoCloseShopTimer = -1f;
                            SetShopVisible(true, aiId);
                        });
                    }
                }
            }

            if (_shopShowcase != null)
            {
                _shopShowcase.OnManualTabSelected += _ =>
                {
                    _userPinnedView = true;
                    _autoCloseShopTimer = -1f;
                };
                _shopShowcase.OnCloseRequested += () =>
                {
                    _userPinnedView = true;
                    _autoCloseShopTimer = -1f;
                    SetShopVisible(false, 0);
                };
            }
        }

        private void OnEnable()
        {
            BindButtons();
            var bus = EventBus.Instance;
            bus.Subscribe<WeaponDroppedEvent>(OnWeaponDropped);
            bus.Subscribe<WeaponSoldEvent>(OnWeaponSold);
            bus.Subscribe<EcoCoinPayoutEvent>(OnEcoCoinPayout);
            bus.Subscribe<ShopOpenedForAiEvent>(OnShopOpenedForAi);
            bus.Subscribe<ShopPurchasedEvent>(OnShopPurchased);
            bus.Subscribe<TradeResolvedEvent>(OnTradeResolved);
            bus.Subscribe<HeroStatsUpdatedEvent>(OnHeroStatsUpdated);
            bus.Subscribe<WeaponEquippedEvent>(OnWeaponEquipped);
            RefreshAll();
        }

        private void OnDisable()
        {
            var bus = EventBus.Instance;
            bus.Unsubscribe<WeaponDroppedEvent>(OnWeaponDropped);
            bus.Unsubscribe<WeaponSoldEvent>(OnWeaponSold);
            bus.Unsubscribe<EcoCoinPayoutEvent>(OnEcoCoinPayout);
            bus.Unsubscribe<ShopOpenedForAiEvent>(OnShopOpenedForAi);
            bus.Unsubscribe<ShopPurchasedEvent>(OnShopPurchased);
            bus.Unsubscribe<TradeResolvedEvent>(OnTradeResolved);
            bus.Unsubscribe<HeroStatsUpdatedEvent>(OnHeroStatsUpdated);
            bus.Unsubscribe<WeaponEquippedEvent>(OnWeaponEquipped);
        }

        private void Update()
        {
            if (_autoCloseShopTimer > 0f)
            {
                _autoCloseShopTimer -= Time.unscaledDeltaTime;
                if (_autoCloseShopTimer <= 0f)
                {
                    _autoCloseShopTimer = -1f;
                    if (!_userPinnedView && _isShowingShop)
                    {
                        SetShopVisible(false, 0);
                    }
                }
            }
        }

        public void OnStageOpened()
        {
            _dropsSeenThisRound = 0;
            _shopsOpenedThisRound = 0;
            _userPinnedView = false;
            _autoCloseShopTimer = -1f;
            SetShopVisible(false, 0);

            _feedLines.Clear();
            for (int i = 0; i < 4; i++)
            {
                bool resumedShop = SectionController.HasInstance && SectionController.Instance.ShopService?.GetOffer(i) != null;
                _lastDropSummary[i] = resumedShop ? "<color=#B9A98C>Đã nhận rương đầu hiệp</color>" : "<color=#B9A98C>Đang mở rương…</color>";
                _lastDropIcon[i] = null;
                _lastDropWasSold[i] = false;
                _lastShopSummary[i] = "<color=#B9A98C>Chưa ghé cửa hàng</color>";
            }
            PushFeedLine("<color=#EBCC82><i>Rương vũ khí và cửa hàng 5+4 đã bày ra.</i></color>");
            RefreshAll();
        }

        public void OpenShopForAi(int aiId, bool userPinned = true)
        {
            if (userPinned)
            {
                _userPinnedView = true;
                _autoCloseShopTimer = -1f;
            }
            SetShopVisible(true, aiId);
        }

        private void SetShopVisible(bool visible, int aiId)
        {
            _isShowingShop = visible;
            if (_stallsGridRoot != null) _stallsGridRoot.SetActive(!visible);
            if (_shopShowcase != null)
            {
                if (visible) _shopShowcase.ShowForAi(aiId);
                else _shopShowcase.Hide();
            }
            if (_toggleShopButtonLabel != null)
            {
                _toggleShopButtonLabel.text = visible ? "Tổng quan" : "Cửa hàng";
            }
        }

        private void OnEcoCoinPayout(EcoCoinPayoutEvent e)
        {
            PushFeedLine($"<color=#F7D774>Túi Đầu Tư:</color> {GetAiName(e.AiId)} nhận <b>+{e.CoinGained}C</b>!");
            RefreshAll();
        }

        private void OnWeaponDropped(WeaponDroppedEvent e)
        {
            _dropsSeenThisRound++;
            int idx = Mathf.Clamp(e.AiId, 0, 3);
            FantasyThemeConfig theme = GetTheme();
            string rHex = theme != null ? theme.GetRarityHex(e.Rarity) : "F6ECD8";
            string match = e.MatchesClass ? "" : " <color=#FF8C66>(+HP)</color>";
            _lastDropSummary[idx] = $"<color=#{rHex}><b>{e.WeaponName}</b></color>{match}";

            WeaponConfig w = SectionController.HasInstance ? SectionController.Instance.Database?.GetWeaponById(e.WeaponId) : null;
            _lastDropIcon[idx] = w != null ? w.Icon : null;
            _lastDropWasSold[idx] = false;

            string aiName = GetAiName(e.AiId);
            string prefix = e.Rarity == ItemRarity.Legendary ? "<color=#FFCA3A>Huyền Thoại:</color> " : "";
            PushFeedLine($"{prefix}{aiName} giữ <color=#{rHex}>{e.WeaponName}</color> ({SectionController.GetRarityNameVi(e.Rarity)})");
            RefreshAll();
        }

        private void OnWeaponSold(WeaponSoldEvent e)
        {
            int idx = Mathf.Clamp(e.AiId, 0, 3);
            FantasyThemeConfig theme = GetTheme();
            string rHex = theme != null ? theme.GetRarityHex(e.Rarity) : "F6ECD8";

            if (e.WasDirectDrop)
            {
                _dropsSeenThisRound++;
                _lastDropSummary[idx] = $"<color=#F7D774>Bán thẳng</color> <color=#{rHex}>{e.WeaponName}</color> <color=#22C55E>(+{e.CoinGained}C)</color>";
                WeaponConfig soldWeapon = SectionController.HasInstance
                    ? SectionController.Instance.Database?.Weapons?.Find(w => w != null && w.DisplayName == e.WeaponName)
                    : null;
                _lastDropIcon[idx] = soldWeapon != null ? soldWeapon.Icon : null;
                _lastDropWasSold[idx] = true;
                PushFeedLine($"{GetAiName(e.AiId)} bán thẳng <color=#{rHex}>{e.WeaponName}</color> lấy <color=#22C55E>+{e.CoinGained}C</color>");
            }
            else
            {
                PushFeedLine($"{GetAiName(e.AiId)} bán đồ dự bị <color=#{rHex}>{e.WeaponName}</color> (+{e.CoinGained}C)");
            }
            RefreshAll();
        }

        private void OnShopOpenedForAi(ShopOpenedForAiEvent e)
        {
            _shopsOpenedThisRound++;
            if (!_userPinnedView)
            {
                SetShopVisible(true, e.AiId);
                if (SectionController.HasInstance && _shopsOpenedThisRound >= SectionController.Instance.Agents.Count)
                {
                    _autoCloseShopTimer = 1.65f;
                }
            }
            RefreshAll();
        }

        private void OnShopPurchased(ShopPurchasedEvent e)
        {
            int idx = Mathf.Clamp(e.AiId, 0, 3);
            string entry = $"<color=#F7D774>Mua</color> {e.ItemName} (-{e.Cost}C)";
            if (string.IsNullOrEmpty(_lastShopSummary[idx]) || _lastShopSummary[idx].Contains("Chưa ghé") || _lastShopSummary[idx].Contains("Chưa mua"))
                _lastShopSummary[idx] = entry;
            else
                _lastShopSummary[idx] += $" · {entry}";

            PushFeedLine($"{GetAiName(e.AiId)} mua <b>{e.ItemName}</b> (-{e.Cost}C)");
            RefreshAll();
        }

        private void OnTradeResolved(TradeResolvedEvent e)
        {
            if (!_userPinnedView && _isShowingShop)
            {
                _autoCloseShopTimer = -1f;
                SetShopVisible(false, 0);
            }
            string a = GetAiName(e.InitiatorAiId);
            string b = GetAiName(e.TargetAiId);
            string coinStr = e.CoinDelta > 0
                ? $" (+{e.CoinDelta}C)"
                : (e.CoinDelta < 0 ? $" (đòi +{-e.CoinDelta}C)" : "");
            string verdict = e.Accepted
                ? (e.WasDeception ? "<color=#FF5C6C>Đánh tráo:</color>" : "<color=#22C55E>Trao đổi:</color>")
                : "<color=#B9A98C>Từ chối:</color>";
            PushFeedLine($"{verdict} {a} ({e.OfferedItemName}{coinStr}) <-> {b} ({e.RequestedItemName})");
            RefreshAll();
        }

        private void OnHeroStatsUpdated(HeroStatsUpdatedEvent e) => RefreshAll();
        private void OnWeaponEquipped(WeaponEquippedEvent e) => RefreshAll();

        private void PushFeedLine(string line)
        {
            _feedLines.Add(line);
            if (_feedLines.Count > 3) _feedLines.RemoveAt(0);
            if (_tradeFeedText != null)
            {
                _tradeFeedText.text = string.Join("\n", _feedLines);
            }
        }

        public void RefreshAll()
        {
            if (_stalls == null || !SectionController.HasInstance || !SectionController.Instance.IsInitialized) return;
            var ctrl = SectionController.Instance;
            FantasyThemeConfig theme = GetTheme();

            // Pity Meter
            float pity = ctrl.DropService != null ? ctrl.DropService.PityTracker.CurrentLegendaryPercent : 1.0f;
            if (_pityFillImage != null) _pityFillImage.fillAmount = Mathf.Clamp01(pity / 25f);
            if (_pityLabelText != null) _pityLabelText.text = $"Tỉ lệ Huyền Thoại: <b>{pity:0.0}%</b>";

            // Stage Step Banner
            if (_stageStepText != null)
            {
                string step = _dropsSeenThisRound < ctrl.Agents.Count
                    ? "<color=#F7D774><b>Mở Rương / Bán</b></color>  →  Cửa Hàng 5+4  →  Trao Đổi"
                    : (_isShowingShop || _shopsOpenedThisRound < ctrl.Agents.Count
                        ? "Mở Rương  →  <color=#F7D774><b>Cửa Hàng 5+4</b></color>  →  Trao Đổi"
                        : "Mở Rương  →  Cửa Hàng 5+4  →  <color=#F7D774><b>Trao Đổi</b></color>");
                _stageStepText.text = step;
            }

            if (_isShowingShop && _shopShowcase != null)
            {
                _shopShowcase.Refresh();
            }

            for (int i = 0; i < _stalls.Length && i < ctrl.Agents.Count; i++)
            {
                AIAgent a = ctrl.Agents[i];
                MarketStallCardRefs stall = _stalls[i];

                if (stall.AvatarImage != null && a.Personality.AvatarSprite != null)
                    stall.AvatarImage.sprite = a.Personality.AvatarSprite;

                if (stall.HeaderText != null)
                {
                    string hex = ColorUtility.ToHtmlStringRGB(a.Personality.ThemeColor);
                    string readyTag = a.IsPhase2Ready ? " <color=#22C55E>· Xong</color>" : "";
                    stall.HeaderText.text = $"<color=#{hex}><b>{a.DisplayName}</b></color> · <color=#F7D774>{a.Hero.Wallet.Coin}C</color>{readyTag}";
                }

                // Chest Drop Row (show the actual dropped/sold weapon icon; never fall back to stale Equipped weapon!)
                if (stall.DropWeaponIcon != null)
                {
                    Sprite icon = _lastDropIcon[i];
                    stall.DropWeaponIcon.enabled = icon != null;
                    if (icon != null)
                    {
                        stall.DropWeaponIcon.sprite = icon;
                        stall.DropWeaponIcon.color = _lastDropWasSold[i]
                            ? new Color(0.75f, 0.72f, 0.70f, 0.65f)
                            : Color.white;
                    }
                }
                if (stall.DropText != null)
                {
                    if (a.StayedSilentAboutGoodLoot)
                        stall.DropText.text = _lastDropSummary[i] + " <color=#C066FF>(Giấu kín)</color>";
                    else
                        stall.DropText.text = _lastDropSummary[i];
                }

                // Private Shop Row
                if (stall.ShopText != null)
                {
                    PrivateShopOffer offer = ctrl.ShopService != null ? ctrl.ShopService.GetOffer(a.AiId) : null;
                    if (offer != null && _lastShopSummary[i].Contains("Chưa ghé"))
                    {
                        stall.ShopText.text = "<color=#B9A98C>Chưa mua gì ở chợ</color>";
                    }
                    else
                    {
                        stall.ShopText.text = _lastShopSummary[i];
                    }
                }

                // Current Equipped Loadout + Reserve count
                if (stall.EquipStatusText != null)
                {
                    WeaponConfig eq = a.Hero.Inventory.EquippedWeapon;
                    string eqStr = eq != null
                        ? $"<color=#{(theme != null ? theme.GetRarityHex(eq.Rarity) : "F6ECD8")}>{eq.DisplayName}</color>"
                        : "Trống";
                    int resCnt = a.Hero.Inventory.ReserveWeapons.Count;
                    string buff = a.Hero.Inventory.PendingBonusHp > 0 ? " +HP" : "";
                    if (a.Hero.Inventory.PendingDamageBuffPercent > 0f) buff += " +Dame";
                    if (a.Hero.Inventory.PendingBlockCharges > 0) buff += " ĐỡĐòn";
                    if (a.Hero.Inventory.PendingEcoCoinPayout > 0) buff += $" +{a.Hero.Inventory.PendingEcoCoinPayout}C";
                    if (a.Hero.Inventory.PendingCooldownReduction > 0) buff += " -CD";
                    stall.EquipStatusText.text = $"Đeo: {eqStr} · Dự bị {resCnt}/4<color=#22C55E>{buff}</color>";
                }
            }
        }

        private static string GetAiName(int aiId)
        {
            if (!SectionController.HasInstance) return $"AI#{aiId}";
            return SectionController.Instance.GetAgent(aiId)?.DisplayName ?? $"AI#{aiId}";
        }

        private static FantasyThemeConfig GetTheme()
        {
            return SectionController.HasInstance && SectionController.Instance.Database != null
                ? SectionController.Instance.Database.FantasyTheme
                : null;
        }
    }
}
