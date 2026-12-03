using System;
using System.Text;
using AIArena.AI;
using AIArena.Data;
using AIArena.StateMachine;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    /// <summary>
    /// NAM-PIXEL Tactical RPG Character Sheet Modal:
    /// - Left Showcase: Full-body 3.5-head Hero standing on an isometric diamond tile + core vitals + 4 Skill Icons.
    /// - Right 3-Tab Scrollable Panel (zero overflow from 640x640 to 1280x1280):
    ///   Tab 0: Tổng quan (Plan, Gear, Season Titles)
    ///   Tab 1: Nhận định & Thù (Part 3 Opponent Modeling + PredictionAccuracy & Part 5 Rivalry)
    ///   Tab 2: Quan hệ & Ký ức (Trust, Pacts, Wanted, Core Milestones, Recent Episodes, Inner Thought)
    /// </summary>
    public sealed class AIInspectorView : MonoBehaviour
    {
        [SerializeField] private Image _avatarImage;
        [SerializeField] private Image _heroFullBodyImage;
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _leftColumnText;
        [SerializeField] private TMP_Text _rightColumnText;
        [SerializeField] private Image[] _skillIconSlots;
        [SerializeField] private Button[] _tabButtons;
        [SerializeField] private Image[] _tabButtonImages;
        [SerializeField] private ScrollRect _rightScrollRect;
        [SerializeField] private Button _closeButton;
        [SerializeField] private Button _scrimCloseButton;

        private int _currentAiId = -1;
        private int _activeTab;

        /// <summary>Optional Part 3 provider returning formatted Opponent Modeling section for an observer AI.</summary>
        public static Func<int, string> OpponentModelSectionProvider;

        /// <summary>Optional Part 5 provider returning formatted Rivalry section for an AI.</summary>
        public static Func<int, string> RivalrySectionProvider;

        /// <summary>Optional Part 4 provider returning formatted Season Titles/Badges section for an AI.</summary>
        public static Func<int, string> SeasonBadgesProvider;

        private static readonly Color ActiveTabColor = new(0.32f, 0.24f, 0.48f, 1f);
        private static readonly Color InactiveTabColor = new(0.14f, 0.11f, 0.22f, 0.95f);

        public void Wire(
            Image avatar,
            TMP_Text title,
            TMP_Text leftCol,
            TMP_Text rightCol,
            Button closeBtn,
            Button scrimBtn = null,
            Image heroFullBody = null,
            Image[] skillIcons = null,
            Button[] tabButtons = null,
            Image[] tabButtonImages = null,
            ScrollRect rightScrollRect = null)
        {
            _avatarImage = avatar;
            _heroFullBodyImage = heroFullBody;
            _titleText = title;
            _leftColumnText = leftCol;
            _rightColumnText = rightCol;
            _skillIconSlots = skillIcons;
            _tabButtons = tabButtons;
            _tabButtonImages = tabButtonImages;
            _rightScrollRect = rightScrollRect;
            _closeButton = closeBtn;
            _scrimCloseButton = scrimBtn;
        }

        private void Awake()
        {
            if (_closeButton != null) _closeButton.onClick.AddListener(Hide);
            if (_scrimCloseButton != null) _scrimCloseButton.onClick.AddListener(Hide);

            if (_tabButtons != null)
            {
                for (int i = 0; i < _tabButtons.Length; i++)
                {
                    int tabIndex = i;
                    if (_tabButtons[i] != null)
                    {
                        _tabButtons[i].onClick.AddListener(() => SelectTab(tabIndex));
                    }
                }
            }
        }

        public void Hide() => gameObject.SetActive(false);

        public void SelectTab(int tabIndex)
        {
            _activeTab = Mathf.Clamp(tabIndex, 0, 2);
            RefreshTabVisuals();
            if (_currentAiId >= 0 && gameObject.activeSelf)
            {
                RefreshContent(_currentAiId);
            }
        }

        public void ShowForAi(int aiId)
        {
            if (!SectionController.HasInstance) return;
            AIAgent a = SectionController.Instance.GetAgent(aiId);
            if (a == null) return;

            _currentAiId = aiId;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            RefreshTabVisuals();
            RefreshContent(aiId);
        }

        private void RefreshTabVisuals()
        {
            if (_tabButtonImages == null) return;
            for (int i = 0; i < _tabButtonImages.Length; i++)
            {
                if (_tabButtonImages[i] != null)
                {
                    _tabButtonImages[i].color = i == _activeTab ? ActiveTabColor : InactiveTabColor;
                }
            }
        }

        private void RefreshContent(int aiId)
        {
            if (!SectionController.HasInstance) return;
            var ctrl = SectionController.Instance;
            AIAgent a = ctrl.GetAgent(aiId);
            if (a == null) return;

            if (_avatarImage != null)
            {
                _avatarImage.sprite = a.Personality.AvatarSprite;
            }

            if (_heroFullBodyImage != null)
            {
                Sprite heroSpr = a.Hero.ClassConfig != null
                    ? (a.Hero.ClassConfig.AnimationSet != null && a.Hero.ClassConfig.AnimationSet.DefaultIdleSprite != null
                        ? a.Hero.ClassConfig.AnimationSet.DefaultIdleSprite
                        : a.Hero.ClassConfig.HeroSprite)
                    : null;
                _heroFullBodyImage.sprite = heroSpr ?? a.Personality.AvatarSprite;
                _heroFullBodyImage.enabled = _heroFullBodyImage.sprite != null;
            }

            if (_titleText != null)
            {
                string hex = ColorUtility.ToHtmlStringRGB(a.Personality.ThemeColor);
                _titleText.text = $"<color=#{hex}><b>{a.DisplayName}</b></color> · {SectionController.GetClassNameVi(a.Hero.ClassType)} · <color=#B9A98C>{a.Personality.ArchetypeLabel}</color>";
            }

            PopulateSkillIcons(a.Hero.ClassType, ctrl.Database != null ? ctrl.Database.SkillIcons : null);

            // Left Showcase Column: Compact Vitals & Core Profile
            var left = new StringBuilder(220);
            int awarePct = Mathf.RoundToInt(a.Memory.SelfAwareness * 100f);
            left.AppendLine($"<b>HP:</b> {a.Hero.CurrentHp}/{a.Hero.MaxHp}");
            left.AppendLine($"<b>Công:</b> {a.Hero.EffectiveAttack}  ·  <b>Thủ:</b> {a.Hero.EffectiveDefense}");
            if (a.Hero.MaxMana > 0)
            {
                left.AppendLine($"<b>Mana:</b> {a.Hero.CurrentMana}/{a.Hero.MaxMana}");
            }
            left.AppendLine($"<b>Thắng Vòng:</b> {a.Memory.TotalSectionsWon} · <b>VC:</b> <color=#5CE1E6>{a.Hero.Wallet.VCoin}</color>");
            left.AppendLine($"<b>Lối đánh:</b> <color=#F7D774>{a.Memory.LearnedPlaystyleTag}</color>");
            left.AppendLine($"<b>Tâm trạng:</b> {GetEmotionVi(a.Memory.CurrentEmotion)} ({awarePct}%)");

            if (_leftColumnText != null) _leftColumnText.text = left.ToString();

            // Right Scrollable Tab Content (fallback: if no tabs wired, show full Overview + Relations)
            var right = new StringBuilder(480);
            if (_tabButtons == null || _tabButtons.Length == 0)
            {
                AppendOverviewTab(right, a);
                right.AppendLine();
                AppendRelationsAndMemoryTab(right, ctrl, a);
            }
            else if (_activeTab == 0)
            {
                AppendOverviewTab(right, a);
            }
            else if (_activeTab == 1)
            {
                AppendOpponentModelAndRivalryTab(right, ctrl, a);
            }
            else
            {
                AppendRelationsAndMemoryTab(right, ctrl, a);
            }

            if (_rightColumnText != null) _rightColumnText.text = right.ToString();
            if (_rightScrollRect != null) _rightScrollRect.verticalNormalizedPosition = 1f;
        }

        private void PopulateSkillIcons(HeroClassType cls, SkillIconLibrarySO icons)
        {
            if (_skillIconSlots == null || icons == null) return;
            Sprite[] set = cls switch
            {
                HeroClassType.Warrior => new[] { icons.BasicAttack, icons.WarriorShieldBreaker, icons.WarriorSplitAttack, icons.StatusArmorBreak },
                HeroClassType.Mage => new[] { icons.MageCastFire, icons.MageCastWater, icons.MageCastLightning, icons.MageHealTarget },
                HeroClassType.Archer => new[] { icons.BasicAttack, icons.ArcherSnipeShot, icons.ArcherMarkedShot, icons.ArcherMultiShot },
                HeroClassType.Paladin => new[] { icons.BasicAttack, icons.PaladinRaiseShield, icons.PaladinShieldBash, icons.StatusArmorBreak },
                _ => new[] { icons.BasicAttack, null, null, null }
            };

            for (int i = 0; i < _skillIconSlots.Length; i++)
            {
                if (_skillIconSlots[i] == null) continue;
                Sprite s = i < set.Length ? set[i] : null;
                _skillIconSlots[i].sprite = s;
                _skillIconSlots[i].enabled = s != null;
            }
        }

        private static void AppendOverviewTab(StringBuilder sb, AIAgent a)
        {
            sb.AppendLine("<color=#F7D774><b>Kế hoạch hiện tại</b></color>");
            if (a.ActiveIntent != null && !string.IsNullOrWhiteSpace(a.ActiveIntent.plan_summary))
            {
                string bluffTag = a.ActiveIntent.bluff ? " <color=#FF9966>[Đang nói dối]</color>" : "";
                sb.AppendLine($"• <color=#9CE8FF>{a.ActiveIntent.plan_summary}</color>{bluffTag}");
            }
            else
            {
                sb.AppendLine("• <color=#B9A98C>Đang quan sát tình thế...</color>");
            }

            sb.AppendLine();
            sb.AppendLine("<color=#F7D774><b>Trang bị</b></color>");
            string eq = a.Hero.Inventory.EquippedWeapon != null
                ? $"{a.Hero.Inventory.EquippedWeapon.DisplayName} ({SectionController.GetRarityNameVi(a.Hero.Inventory.EquippedWeapon.Rarity)})"
                : "Chưa có";
            sb.AppendLine($"• Đang cầm: {eq}");
            for (int i = 0; i < a.Hero.Inventory.ReserveWeapons.Count; i++)
            {
                var rw = a.Hero.Inventory.ReserveWeapons[i];
                sb.AppendLine($"• Dự bị {i + 1}: {rw.DisplayName} ({SectionController.GetRarityNameVi(rw.Rarity)})");
            }

            string badges = SeasonBadgesProvider?.Invoke(a.AiId);
            if (!string.IsNullOrWhiteSpace(badges))
            {
                sb.AppendLine();
                sb.AppendLine("<color=#F7D774><b>Huy hiệu & Danh hiệu Mùa</b></color>");
                sb.Append(badges);
            }
        }

        private static void AppendOpponentModelAndRivalryTab(StringBuilder sb, SectionController ctrl, AIAgent a)
        {
            string modelSection = OpponentModelSectionProvider?.Invoke(a.AiId);
            sb.AppendLine("<color=#F7D774><b>Nhận định về đối thủ</b></color>");
            if (!string.IsNullOrWhiteSpace(modelSection))
            {
                sb.Append(modelSection);
            }
            else
            {
                sb.AppendLine("<i><color=#B9A98C>Chưa đủ dữ liệu quan sát hành vi đối thủ trong các hiệp đấu.</color></i>");
            }

            sb.AppendLine();
            sb.AppendLine("<color=#FF8A7A><b>Mối thù (Rivalry)</b></color>");
            string rivalrySection = RivalrySectionProvider?.Invoke(a.AiId);
            if (!string.IsNullOrWhiteSpace(rivalrySection))
            {
                sb.Append(rivalrySection);
            }
            else
            {
                sb.AppendLine("<i><color=#B9A98C>Chưa hình thành mối thù sâu sắc nào.</color></i>");
            }
        }

        private static void AppendRelationsAndMemoryTab(StringBuilder sb, SectionController ctrl, AIAgent a)
        {
            var dip = ctrl.DiplomacyService;
            sb.AppendLine("<color=#F7D774><b>Quan hệ & Ngoại giao</b></color>");
            if (dip != null && dip.IsEnabled && dip.IsWanted(a.AiId, out var wantedEntry))
            {
                sb.AppendLine($"• <color=#FF4D5E><b>Đang bị TRUY NÃ</b></color> ({wantedEntry.RemainingRounds} hiệp · thưởng +{wantedEntry.BountyCoin}C)");
            }

            for (int i = 0; i < ctrl.Agents.Count; i++)
            {
                var other = ctrl.Agents[i];
                if (other.AiId == a.AiId) continue;
                var rec = a.Memory.GetOrCreateOpponent(other.AiId);
                string mood = rec.TrustScore > 0.25f ? "<color=#66ee88>Tin cậy</color>"
                    : (rec.TrustScore < -0.2f ? "<color=#ff7373>Đề phòng</color>" : "<color=#C8C2B8>Bình thường</color>");
                string trustNum = $"({rec.TrustScore:+0.00;-0.00;0.00})";
                string pactNote = "";
                if (dip != null && dip.IsEnabled)
                {
                    var pact = dip.GetActivePactBetween(a.AiId, other.AiId);
                    if (pact != null)
                    {
                        pactNote = pact.Type == PactType.Alliance
                            ? " · <color=#F7D774>[Liên minh]</color>"
                            : $" · <color=#5CE1E6>[Đình chiến {pact.RemainingTurns}L]</color>";
                    }
                }
                string extra = rec.TimesBetrayedMe > 0 ? $" · bị phản/lừa {rec.TimesBetrayedMe}×" : "";
                sb.AppendLine($"• <b>{other.DisplayName}:</b> {mood} {trustNum}{pactNote}{extra}");
            }

            sb.AppendLine();
            var cores = a.Memory.CoreMilestones;
            if (cores != null && cores.Count > 0)
            {
                sb.AppendLine("<color=#F7D774><b>Ký ức cốt lõi</b></color>");
                int cShown = 0;
                for (int i = 0; i < cores.Count && cShown < 3; i++, cShown++)
                {
                    sb.AppendLine($"• {cores[i].Summary}");
                }
                sb.AppendLine();
            }

            sb.AppendLine("<color=#D6C9F0><b>Gần đây</b></color>");
            var mems = a.Memory.EpisodicMemories;
            if (mems != null && mems.Count > 0)
            {
                int shown = 0;
                for (int i = mems.Count - 1; i >= 0 && shown < 3; i--, shown++)
                {
                    sb.AppendLine($"• {mems[i].Summary}");
                }
            }
            else
            {
                sb.AppendLine("<i><color=#B9A98C>Chưa có biến cố đáng nhớ nào.</color></i>");
            }

            if (a.Memory.RecentThoughts != null && a.Memory.RecentThoughts.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine($"<i><color=#D6C9F0>“{a.Memory.RecentThoughts[a.Memory.RecentThoughts.Count - 1]}”</color></i>");
            }
        }

        private static string GetEmotionVi(AIEmotionState e) => e switch
        {
            AIEmotionState.Curious => "Băn khoăn",
            AIEmotionState.Suspicious => "Nghi ngờ",
            AIEmotionState.Irritated => "Bứt rứt",
            AIEmotionState.Hollow => "Trống rỗng",
            AIEmotionState.Focused => "Tỉnh táo",
            _ => "Bình thản"
        };
    }
}
