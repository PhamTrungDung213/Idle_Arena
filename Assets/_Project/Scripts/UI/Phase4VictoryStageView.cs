using System;
using System.Collections.Generic;
using AIArena.AI;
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
    public struct LeaderboardRowRefs
    {
        public Image Background;
        public Image AvatarImage;
        public TMP_Text RankNameText;
        public TMP_Text StatsText;
    }

    [Serializable]
    public struct HighlightRowRefs
    {
        public GameObject RowRoot;
        public Image IconImage;
        public TMP_Text DescriptionText;
        public Image[] StarImages;
    }

    /// <summary>
    /// GĐ4 Dedicated Interface: Dark Fantasy Hall of Champions showing Champion Hero + Portrait + Crown,
    /// +10 VCoin reward banner, full 4-AI Section Leaderboard, Top-3 Memorable Highlights (Part 5),
    /// and countdown / Next Section button.
    /// </summary>
    public sealed class Phase4VictoryStageView : MonoBehaviour
    {
        [SerializeField] private Image _champHeroImage;
        [SerializeField] private Image _champAvatarImage;
        [SerializeField] private TMP_Text _champTitleText;
        [SerializeField] private TMP_Text _champRewardText;
        [SerializeField] private LeaderboardRowRefs[] _rows;
        [SerializeField] private GameObject _highlightsPanel;
        [SerializeField] private HighlightRowRefs[] _highlightRows;
        [SerializeField] private Image _countdownFill;
        [SerializeField] private TMP_Text _countdownText;
        [SerializeField] private Button _nextSectionButton;

        private readonly List<AIAgent> _sortedBuffer = new(4);

        public void Wire(
            Image champHero, Image champAvatar, TMP_Text champTitle, TMP_Text champReward,
            LeaderboardRowRefs[] rows, Image countdownFill, TMP_Text countdownText, Button nextSecBtn,
            GameObject highlightsPanel = null, HighlightRowRefs[] highlightRows = null)
        {
            _champHeroImage = champHero;
            _champAvatarImage = champAvatar;
            _champTitleText = champTitle;
            _champRewardText = champReward;
            _rows = rows;
            _highlightsPanel = highlightsPanel;
            _highlightRows = highlightRows;
            _countdownFill = countdownFill;
            _countdownText = countdownText;
            _nextSectionButton = nextSecBtn;
        }

        private void Awake()
        {
            if (_nextSectionButton != null)
            {
                _nextSectionButton.onClick.AddListener(OnNextSectionClicked);
            }
        }

        private void OnEnable()
        {
            EventBus.Instance.Subscribe<SectionVictoryEvent>(OnSectionVictory);
            EventBus.Instance.Subscribe<PhaseTimerUpdatedEvent>(OnTimerUpdated);
            RefreshAll();
        }

        private void OnDisable()
        {
            EventBus.Instance.Unsubscribe<SectionVictoryEvent>(OnSectionVictory);
            EventBus.Instance.Unsubscribe<PhaseTimerUpdatedEvent>(OnTimerUpdated);
        }

        private void OnSectionVictory(SectionVictoryEvent e) => RefreshAll();

        private void OnTimerUpdated(PhaseTimerUpdatedEvent e)
        {
            if (e.Phase != GamePhaseType.SectionEnd) return;
            if (_countdownFill != null && e.TotalSeconds > 0.01f)
            {
                _countdownFill.fillAmount = Mathf.Clamp01(e.RemainingSeconds / e.TotalSeconds);
            }
            if (_countdownText != null)
            {
                int sec = Mathf.CeilToInt(Mathf.Max(0f, e.RemainingSeconds));
                int nextSec = SectionController.HasInstance ? SectionController.Instance.SectionNumber + 1 : 2;
                _countdownText.text = $"Vòng {nextSec} bắt đầu sau <b>{sec / 60:00}:{sec % 60:00}</b>";
            }
        }

        private void OnNextSectionClicked()
        {
            AudioManager.Instance?.PlayUiClick();
            if (SectionController.HasInstance) SectionController.Instance.SkipCurrentPhase();
        }

        public void RefreshAll()
        {
            if (!SectionController.HasInstance || !SectionController.Instance.IsInitialized) return;
            var ctrl = SectionController.Instance;
            int winId = ctrl.LastSectionWinnerAiId;
            AIAgent champ = ctrl.GetAgent(winId) ?? (ctrl.Agents.Count > 0 ? ctrl.Agents[0] : null);

            if (champ != null)
            {
                if (_champAvatarImage != null && champ.Personality.AvatarSprite != null)
                    _champAvatarImage.sprite = champ.Personality.AvatarSprite;
                if (_champHeroImage != null && champ.Hero.ClassConfig != null && champ.Hero.ClassConfig.HeroSprite != null)
                    _champHeroImage.sprite = champ.Hero.ClassConfig.HeroSprite;
                if (_champTitleText != null)
                {
                    string hex = ColorUtility.ToHtmlStringRGB(champ.Personality.ThemeColor);
                    _champTitleText.text = $"<color=#{hex}><b>{champ.DisplayName}</b></color> · {SectionController.GetClassNameVi(champ.Hero.ClassType)}";
                }
                if (_champRewardText != null)
                {
                    int vReward = ctrl.Database.Economy.SectionWinnerVCoinReward;
                    _champRewardText.text = $"Đứng đầu Vòng {ctrl.SectionNumber}  ·  <color=#5CE1E6><b>+{vReward} VCoin</b></color> ({champ.Hero.Wallet.VCoin} VC)\nLối đánh: <color=#F7D774>{champ.Memory.LearnedPlaystyleTag}</color>";
                }
            }

            if (_rows == null) return;
            _sortedBuffer.Clear();
            for (int i = 0; i < ctrl.Agents.Count; i++) _sortedBuffer.Add(ctrl.Agents[i]);
            _sortedBuffer.Sort((a, b) =>
            {
                int cmp = b.Hero.RoundWins.CompareTo(a.Hero.RoundWins);
                if (cmp != 0) return cmp;
                cmp = b.Hero.SectionDamageDealt.CompareTo(a.Hero.SectionDamageDealt);
                if (cmp != 0) return cmp;
                return b.Hero.SectionKills.CompareTo(a.Hero.SectionKills);
            });

            int targetWins = ctrl.Database.Rules.RoundsToWinSection;
            for (int i = 0; i < _rows.Length && i < _sortedBuffer.Count; i++)
            {
                AIAgent a = _sortedBuffer[i];
                var row = _rows[i];
                if (row.AvatarImage != null && a.Personality.AvatarSprite != null)
                    row.AvatarImage.sprite = a.Personality.AvatarSprite;
                if (row.Background != null)
                {
                    row.Background.color = i == 0
                        ? new Color(0.24f, 0.18f, 0.08f, 0.94f)
                        : new Color(0.11f, 0.09f, 0.17f, 0.88f);
                }
                if (row.RankNameText != null)
                {
                    string hex = ColorUtility.ToHtmlStringRGB(a.Personality.ThemeColor);
                    string rankCol = i == 0 ? "#F7D774" : "#B9A98C";
                    row.RankNameText.text = $"<color={rankCol}><b>#{i + 1}</b></color>  <color=#{hex}><b>{a.DisplayName}</b></color> · {SectionController.GetClassNameVi(a.Hero.ClassType)}";
                }
                if (row.StatsText != null)
                {
                    row.StatsText.text = $"Thắng <b>{a.Hero.RoundWins}/{targetWins}</b> · {a.Hero.SectionDamageDealt} ST · {a.Hero.SectionKills} hạ · <color=#5CE1E6>{a.Hero.Wallet.VCoin} VC</color>";
                }
            }

            RefreshHighlights(ctrl);
        }

        private void RefreshHighlights(SectionController ctrl)
        {
            if (_highlightsPanel == null || _highlightRows == null) return;
            var drama = ctrl.DramaService;
            var hlCfg = ctrl.Database != null ? ctrl.Database.HighlightConfig : null;
            var top = drama != null && drama.IsEnabled ? drama.LastRoundTop3 : null;

            bool hasAny = top != null && top.Count > 0;
            _highlightsPanel.SetActive(hasAny);
            if (!hasAny) return;

            for (int i = 0; i < _highlightRows.Length; i++)
            {
                var r = _highlightRows[i];
                bool show = i < top.Count;
                if (r.RowRoot != null) r.RowRoot.SetActive(show);
                if (!show) continue;

                var h = top[i];
                if (r.IconImage != null && hlCfg != null)
                {
                    r.IconImage.sprite = hlCfg.GetSpriteForHighlight(h.Type);
                    r.IconImage.enabled = r.IconImage.sprite != null;
                }
                if (r.DescriptionText != null)
                {
                    r.DescriptionText.text = !string.IsNullOrWhiteSpace(h.CommentaryText)
                        ? h.CommentaryText
                        : $"{h.ActorName}: {h.Type}";
                }
                if (r.StarImages != null && hlCfg != null)
                {
                    int stars = h.StarRating;
                    for (int s = 0; s < r.StarImages.Length; s++)
                    {
                        if (r.StarImages[s] == null) continue;
                        r.StarImages[s].sprite = s < stars ? hlCfg.IconStarFilled : hlCfg.IconStarEmpty;
                        r.StarImages[s].enabled = r.StarImages[s].sprite != null;
                    }
                }
            }
        }
    }
}
