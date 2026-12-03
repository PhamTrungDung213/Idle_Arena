using System;
using System.Collections.Generic;
using AIArena.AI;
using AIArena.Core;
using AIArena.Data;
using AIArena.StateMachine;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    [Serializable]
    public struct DraftClassCardRefs
    {
        public HeroClassType ClassType;
        public Image FrameImage;
        public Image HeroIcon;
        public Image WarningIcon;
        public TMP_Text TitleText;
        public TMP_Text RoleText;
        public TMP_Text StatusText;
        public Image[] ClaimantAvatars;
        public Image[] SkillPreviewIcons;
    }

    /// <summary>
    /// GĐ1 Dedicated Interface: Dark Fantasy Draft Hall displaying all 4 Class Pedestal Cards,
    /// live AI portrait tokens on each claimed class, crimson conflict warnings, and live persuasion feed.
    /// </summary>
    public sealed class Phase1DraftStageView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _headerText;
        [SerializeField] private TMP_Text _liveTickerText;
        [SerializeField] private DraftClassCardRefs[] _cards;

        private readonly List<AIAgent> _claimantsBuffer = new(4);

        public void Wire(TMP_Text header, TMP_Text liveTicker, DraftClassCardRefs[] cards)
        {
            _headerText = header;
            _liveTickerText = liveTicker;
            _cards = cards;
        }

        private void OnEnable()
        {
            var bus = EventBus.Instance;
            bus.Subscribe<HeroDraftUpdatedEvent>(OnDraftUpdated);
            bus.Subscribe<DraftResolvedEvent>(OnDraftResolved);
            bus.Subscribe<ChatMessagePostedEvent>(OnChatPosted);
            RefreshAll();
        }

        private void OnDisable()
        {
            var bus = EventBus.Instance;
            bus.Unsubscribe<HeroDraftUpdatedEvent>(OnDraftUpdated);
            bus.Unsubscribe<DraftResolvedEvent>(OnDraftResolved);
            bus.Unsubscribe<ChatMessagePostedEvent>(OnChatPosted);
        }

        private void OnDraftUpdated(HeroDraftUpdatedEvent e) => RefreshAll();

        private void OnDraftResolved(DraftResolvedEvent e)
        {
            RefreshAll();
            if (_liveTickerText != null)
            {
                _liveTickerText.text = e.EliminatedRound1AiIds != null && e.EliminatedRound1AiIds.Length > 0
                    ? $"<color=#FF5C6C>Trùng tướng: {e.EliminatedRound1AiIds.Length} người tạm nghỉ Hiệp 1.</color>"
                    : "<color=#22C55E>Cả bốn đã chọn xong tướng.</color>";
            }
        }

        private void OnChatPosted(ChatMessagePostedEvent e)
        {
            if (_liveTickerText == null || string.IsNullOrEmpty(e.Text)) return;
            // Strict epistemic boundary: private inner thoughts never appear on the public Draft ticker!
            if (e.ChannelType == ChatChannelType.InnerThought || e.SenderAiId < 0) return;
            if (SectionController.HasInstance && SectionController.Instance.CurrentPhase != GamePhaseType.HeroSelection) return;

            string sender = SectionController.HasInstance
                ? SectionController.Instance.GetAgent(e.SenderAiId)?.DisplayName ?? ""
                : "";
            string chTag = e.ChannelType == ChatChannelType.Private ? "<color=#C066FF>[Thì thầm]</color> " : "";
            _liveTickerText.text = $"{chTag}<color=#F7D774><b>{sender}:</b></color> {e.Text}";
        }

        public void RefreshAll()
        {
            if (_cards == null || !SectionController.HasInstance || !SectionController.Instance.IsInitialized) return;
            var agents = SectionController.Instance.Agents;
            var db = SectionController.Instance.Database;

            int conflictCount = 0;

            for (int c = 0; c < _cards.Length; c++)
            {
                DraftClassCardRefs card = _cards[c];
                _claimantsBuffer.Clear();
                for (int i = 0; i < agents.Count; i++)
                {
                    if (agents[i].DraftedClass == card.ClassType)
                    {
                        _claimantsBuffer.Add(agents[i]);
                    }
                }

                HeroClassConfig cfg = db != null ? db.GetClassConfig(card.ClassType) : null;
                if (card.HeroIcon != null && cfg != null && cfg.HeroSprite != null)
                {
                    card.HeroIcon.sprite = cfg.HeroSprite;
                }

                if (card.SkillPreviewIcons != null && db?.SkillIcons != null)
                {
                    PopulateClassSkillPreviews(card.ClassType, card.SkillPreviewIcons, db.SkillIcons);
                }

                if (card.TitleText != null)
                {
                    card.TitleText.text = $"<b>{SectionController.GetClassNameVi(card.ClassType)}</b>";
                }

                bool isConflict = _claimantsBuffer.Count > 1;
                if (isConflict) conflictCount++;

                if (card.WarningIcon != null) card.WarningIcon.enabled = isConflict;

                if (card.FrameImage != null)
                {
                    card.FrameImage.color = isConflict
                        ? new Color(1.00f, 0.52f, 0.52f, 1f)
                        : (_claimantsBuffer.Count == 1
                            ? new Color(1.00f, 0.93f, 0.68f, 1f)
                            : new Color(0.76f, 0.74f, 0.84f, 0.96f));
                }

                if (card.ClaimantAvatars != null)
                {
                    for (int a = 0; a < card.ClaimantAvatars.Length; a++)
                    {
                        if (card.ClaimantAvatars[a] == null) continue;
                        bool has = a < _claimantsBuffer.Count;
                        card.ClaimantAvatars[a].gameObject.SetActive(has);
                        if (has && _claimantsBuffer[a].Personality.AvatarSprite != null)
                        {
                            card.ClaimantAvatars[a].sprite = _claimantsBuffer[a].Personality.AvatarSprite;
                        }
                    }
                }

                if (card.StatusText != null)
                {
                    if (_claimantsBuffer.Count == 0)
                    {
                        card.StatusText.text = "<color=#B9A98C>Trống</color>";
                    }
                    else if (_claimantsBuffer.Count == 1)
                    {
                        AIAgent a = _claimantsBuffer[0];
                        string hex = ColorUtility.ToHtmlStringRGB(a.Personality.ThemeColor);
                        card.StatusText.text = $"<color=#{hex}><b>{a.DisplayName}</b></color>";
                    }
                    else
                    {
                        var names = new string[_claimantsBuffer.Count];
                        for (int k = 0; k < _claimantsBuffer.Count; k++) names[k] = _claimantsBuffer[k].DisplayName;
                        card.StatusText.text = $"<color=#FF5C6C><b>Tranh chấp:</b> {string.Join(" · ", names)}</color>";
                    }
                }
            }

            if (_headerText != null)
            {
                _headerText.text = conflictCount > 0
                    ? "<b>Sảnh Chọn Tướng</b>  <color=#9E1B24><b>· Đang tranh chấp</b></color>"
                    : "<b>Sảnh Chọn Tướng</b>";
            }
        }

        private static void PopulateClassSkillPreviews(HeroClassType cls, Image[] slots, SkillIconLibrarySO lib)
        {
            Sprite[] icons = cls switch
            {
                HeroClassType.Warrior => new[] { lib.WarriorShieldBreaker, lib.WarriorSplitAttack, lib.StatusArmorBreak },
                HeroClassType.Mage => new[] { lib.MageCastFire, lib.MageCastWater, lib.MageCastLightning, lib.MageHealTarget },
                HeroClassType.Archer => new[] { lib.ArcherMarkedShot, lib.ArcherSnipeShot, lib.ArcherMultiShot, lib.StatusMarked },
                HeroClassType.Paladin => new[] { lib.PaladinRaiseShield, lib.PaladinShieldBash },
                _ => Array.Empty<Sprite>()
            };

            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null) continue;
                bool active = i < icons.Length && icons[i] != null;
                // Hide the parent slot frame so 3-icon classes never display an empty 4th square!
                GameObject targetObj = slots[i].transform.parent != null ? slots[i].transform.parent.gameObject : slots[i].gameObject;
                targetObj.SetActive(active);
                if (active) slots[i].sprite = icons[i];
            }
        }
    }
}
