using System;
using AIArena.AI;
using AIArena.Data;
using AIArena.Economy;
using AIArena.StateMachine;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    [Serializable]
    public struct ShopWeaponCardRefs
    {
        public Image FrameImage;
        public Image IconImage;
        public TMP_Text NameText;
        public TMP_Text StatsText;
        public TMP_Text PriceText;
        public GameObject BoughtBadge;
    }

    [Serializable]
    public struct ShopItemCardRefs
    {
        public Image FrameImage;
        public Image IconImage;
        public TMP_Text NameText;
        public TMP_Text DescText;
        public TMP_Text PriceText;
        public GameObject BoughtBadge;
    }

    /// <summary>
    /// Visual 5+4 Private Shop showcase inside Phase 2 Market Stage:
    /// Top row: 5 random weapons rolled with the exact loot drop table + Legendary Pity.
    /// Bottom row: 4 default shop items (Heal, +Damage 1 round, Block 1st Hit next round, Eco +Coin next shop).
    /// Supports AI tabs (Bip / Coc / Muu / Keo) and highlights exact purchased slots live.
    /// </summary>
    public sealed class ShopShowcaseView : MonoBehaviour
    {
        [SerializeField] private Image _avatarImage;
        [SerializeField] private TMP_Text _headerText;
        [SerializeField] private Button[] _aiTabButtons;
        [SerializeField] private Image[] _aiTabImages;
        [SerializeField] private Button _closeButton;
        [SerializeField] private ShopWeaponCardRefs[] _weaponCards;
        [SerializeField] private ShopItemCardRefs[] _itemCards;

        private int _selectedAiId;
        private bool _listenersBound;

        public int SelectedAiId => _selectedAiId;
        public event Action<int> OnManualTabSelected;
        public event Action OnCloseRequested;

        public void Wire(
            Image avatar,
            TMP_Text header,
            Button[] aiTabs,
            Image[] aiTabImgs,
            Button closeBtn,
            ShopWeaponCardRefs[] weaponCards,
            ShopItemCardRefs[] itemCards)
        {
            _avatarImage = avatar;
            _headerText = header;
            _aiTabButtons = aiTabs;
            _aiTabImages = aiTabImgs;
            _closeButton = closeBtn;
            _weaponCards = weaponCards;
            _itemCards = itemCards;
        }

        private void Awake()
        {
            BindListeners();
        }

        private void OnEnable()
        {
            BindListeners();
            Refresh();
        }

        private void BindListeners()
        {
            if (_listenersBound) return;
            _listenersBound = true;

            if (_aiTabButtons != null)
            {
                for (int i = 0; i < _aiTabButtons.Length; i++)
                {
                    int aiId = i;
                    if (_aiTabButtons[i] != null)
                    {
                        _aiTabButtons[i].onClick.AddListener(() =>
                        {
                            _selectedAiId = aiId;
                            Refresh();
                            OnManualTabSelected?.Invoke(aiId);
                        });
                    }
                }
            }

            if (_closeButton != null)
            {
                _closeButton.onClick.AddListener(() => OnCloseRequested?.Invoke());
            }
        }

        public void ShowForAi(int aiId)
        {
            _selectedAiId = Mathf.Clamp(aiId, 0, 3);
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            Refresh();
        }

        public void Hide()
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        public void Refresh()
        {
            if (!SectionController.HasInstance || !SectionController.Instance.IsInitialized) return;
            var ctrl = SectionController.Instance;
            FantasyThemeConfig theme = ctrl.Database != null ? ctrl.Database.FantasyTheme : null;

            AIAgent agent = ctrl.GetAgent(_selectedAiId);
            if (agent == null && ctrl.Agents.Count > 0)
            {
                agent = ctrl.Agents[0];
                _selectedAiId = agent.AiId;
            }
            if (agent == null) return;

            if (_avatarImage != null && agent.Personality.AvatarSprite != null)
            {
                _avatarImage.sprite = agent.Personality.AvatarSprite;
            }

            if (_headerText != null)
            {
                string hex = ColorUtility.ToHtmlStringRGB(agent.Personality.ThemeColor);
                string cls = SectionController.GetClassNameVi(agent.Hero.ClassType);
                _headerText.text = $"<color=#{hex}><b>{agent.DisplayName}</b></color> · {cls} · <color=#F7D774><b>{agent.Hero.Wallet.Coin}C</b></color>";
            }

            // Highlight selected AI tab
            if (_aiTabImages != null)
            {
                Color activeCol = new Color(1.00f, 0.90f, 0.52f, 1f);
                Color idleCol = new Color(0.76f, 0.74f, 0.84f, 0.92f);
                for (int i = 0; i < _aiTabImages.Length; i++)
                {
                    if (_aiTabImages[i] != null)
                    {
                        _aiTabImages[i].color = i == _selectedAiId ? activeCol : idleCol;
                    }
                }
            }

            PrivateShopOffer offer = ctrl.ShopService != null ? ctrl.ShopService.GetOffer(agent.AiId) : null;
            Color boughtFrameTint = new Color(1.00f, 0.91f, 0.50f, 1f);
            Color normalFrameTint = new Color(0.88f, 0.86f, 0.94f, 0.98f);

            // Top row: 5 Random Weapons
            if (_weaponCards != null)
            {
                for (int i = 0; i < _weaponCards.Length; i++)
                {
                    ShopWeaponCardRefs card = _weaponCards[i];
                    WeaponConfig w = (offer != null && i < offer.Weapons.Count) ? offer.Weapons[i] : null;
                    bool bought = offer != null && offer.PurchasedWeaponIndex == i;

                    if (card.FrameImage != null)
                    {
                        card.FrameImage.color = bought ? boughtFrameTint : normalFrameTint;
                    }
                    if (card.BoughtBadge != null)
                    {
                        card.BoughtBadge.SetActive(bought);
                    }

                    if (w == null)
                    {
                        if (card.IconImage != null) card.IconImage.enabled = false;
                        if (card.NameText != null) card.NameText.text = "<color=#B9A98C>Đang bày…</color>";
                        if (card.StatsText != null) card.StatsText.text = "";
                        if (card.PriceText != null) card.PriceText.text = "—";
                        continue;
                    }

                    if (card.IconImage != null)
                    {
                        card.IconImage.enabled = w.Icon != null;
                        if (w.Icon != null) card.IconImage.sprite = w.Icon;
                    }

                    string rHex = theme != null ? theme.GetRarityHex(w.Rarity) : GetFallbackRarityHex(w.Rarity);
                    if (card.NameText != null)
                    {
                        card.NameText.text = $"<color=#{rHex}><b>{w.DisplayName}</b></color>";
                    }

                    if (card.StatsText != null)
                    {
                        bool match = w.MatchesClass(agent.Hero.ClassType);
                        string matchStr = match ? "<color=#66EE88>Khớp hệ</color>" : "<color=#FF9966>Lệch (+HP)</color>";
                        string statLine = BuildWeaponStatLine(w, match);
                        card.StatsText.text = $"{matchStr}\n{statLine}";
                    }

                    if (card.PriceText != null)
                    {
                        int price = ctrl.ShopService != null ? ctrl.ShopService.GetWeaponPrice(w) : 6;
                        card.PriceText.text = bought
                            ? "<color=#22C55E><b>ĐÃ MUA</b></color>"
                            : $"<color=#F7D774><b>{price} Coin</b></color>";
                    }
                }
            }

            // Bottom row: 4 Default Shop Items
            if (_itemCards != null)
            {
                var fallbackList = ctrl.Database != null ? ctrl.Database.Consumables : null;
                for (int i = 0; i < _itemCards.Length; i++)
                {
                    ShopItemCardRefs card = _itemCards[i];
                    ConsumableConfig item = (offer != null && i < offer.Consumables.Count)
                        ? offer.Consumables[i]
                        : (fallbackList != null && i < fallbackList.Count ? fallbackList[i] : null);
                    bool bought = offer != null && offer.PurchasedConsumableIndex == i;

                    if (card.FrameImage != null)
                    {
                        card.FrameImage.color = bought ? boughtFrameTint : normalFrameTint;
                    }
                    if (card.BoughtBadge != null)
                    {
                        card.BoughtBadge.SetActive(bought);
                    }

                    if (item == null)
                    {
                        if (card.IconImage != null) card.IconImage.enabled = false;
                        if (card.NameText != null) card.NameText.text = "—";
                        if (card.DescText != null) card.DescText.text = "";
                        if (card.PriceText != null) card.PriceText.text = "";
                        continue;
                    }

                    if (card.IconImage != null)
                    {
                        card.IconImage.enabled = item.Icon != null;
                        if (item.Icon != null) card.IconImage.sprite = item.Icon;
                    }

                    if (card.NameText != null)
                    {
                        card.NameText.text = $"<b>{item.DisplayName}</b>";
                    }

                    if (card.DescText != null)
                    {
                        card.DescText.text = GetShortItemDescVi(item);
                    }

                    if (card.PriceText != null)
                    {
                        card.PriceText.text = bought
                            ? "<color=#22C55E><b>ĐÃ MUA</b></color>"
                            : $"<color=#F7D774><b>{item.Price} Coin</b></color>";
                    }
                }
            }
        }

        private static string BuildWeaponStatLine(WeaponConfig w, bool matched)
        {
            if (!matched)
            {
                return w.HpBonus > 0 ? $"+{w.HpBonus} HP" : "+0 HP";
            }

            string s = "";
            if (w.AttackBonus > 0) s += $"+{w.AttackBonus} Công";
            if (w.HpBonus > 0) s += (s.Length > 0 ? " · " : "") + $"+{w.HpBonus} HP";
            if (w.DefenseBonus > 0 && s.Length < 16) s += (s.Length > 0 ? " · " : "") + $"+{w.DefenseBonus} Thủ";
            return string.IsNullOrEmpty(s) ? "Cơ bản" : s;
        }

        private static string GetShortItemDescVi(ConsumableConfig item)
        {
            return item.Type switch
            {
                ConsumableType.HealPotion => $"+{Mathf.RoundToInt(item.EffectValue)} HP tối đa hiệp sau",
                ConsumableType.NextRoundDamageBuff => $"+{Mathf.RoundToInt(item.EffectValue * 100f)}% sát thương 1 hiệp",
                ConsumableType.NextRoundBlockFirstHit => "Đỡ 100% đòn đầu hiệp sau",
                ConsumableType.EcoCoinBonus => $"Nhận +{Mathf.RoundToInt(item.EffectValue)}C lượt chợ sau",
                ConsumableType.NextRoundCooldownReduction => $"-{Mathf.RoundToInt(item.EffectValue)} hồi chiêu 1 hiệp",
                _ => item.Description ?? ""
            };
        }

        private static string GetFallbackRarityHex(ItemRarity r) => r switch
        {
            ItemRarity.Rare => "4DA6FF",
            ItemRarity.Epic => "C066FF",
            ItemRarity.Legendary => "FFCA3A",
            _ => "E6DEC8"
        };
    }
}
