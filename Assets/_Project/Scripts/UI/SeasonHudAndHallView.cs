using System.Text;
using AIArena.Core;
using AIArena.Data;
using AIArena.Seasons;
using AIArena.StateMachine;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    /// <summary>
    /// Part 4 Season UI (SPEC 4.8):
    /// 1. Compact permanently-visible Season Pill in top-center gap (zero overlap across 640x640 -> 1280x1280).
    /// 2. Season Opening Banner (auto-fade or click dismiss) with name, pixel icon rules, and "Lý do: ...".
    /// 3. Scrollable Hall of Fame ("Đại Sảnh Danh Vọng") Modal showing current Season rules + past Champions & Titles.
    /// </summary>
    public sealed class SeasonHudAndHallView : MonoBehaviour
    {
        [Header("Compact HUD Pill")]
        [SerializeField] private Button _pillButton;
        [SerializeField] private Image _pillIcon;
        [SerializeField] private Image _roundEventDotIcon;
        [SerializeField] private TMP_Text _pillText;

        [Header("Season Opening Banner")]
        [SerializeField] private GameObject _bannerRoot;
        [SerializeField] private CanvasGroup _bannerCg;
        [SerializeField] private Image _bannerIcon;
        [SerializeField] private TMP_Text _bannerTitleText;
        [SerializeField] private TMP_Text _bannerRulesText;
        [SerializeField] private TMP_Text _bannerReasonText;
        [SerializeField] private Button _bannerDismissBtn;

        [Header("Hall of Fame Modal")]
        [SerializeField] private GameObject _hallModalRoot;
        [SerializeField] private TMP_Text _hallTitleText;
        [SerializeField] private TMP_Text _hallBodyText;
        [SerializeField] private Button _hallCloseBtn;

        private float _bannerTimer;
        private bool _bannerVisible;

        public void Wire(
            Button pillBtn, Image pillIcon, Image evtDotIcon, TMP_Text pillText,
            GameObject bannerRoot, CanvasGroup bannerCg, Image bannerIcon, TMP_Text bannerTitle, TMP_Text bannerRules, TMP_Text bannerReason, Button bannerDismiss,
            GameObject hallModalRoot, TMP_Text hallTitle, TMP_Text hallBody, Button hallClose)
        {
            _pillButton = pillBtn;
            _pillIcon = pillIcon;
            _roundEventDotIcon = evtDotIcon;
            _pillText = pillText;
            _bannerRoot = bannerRoot;
            _bannerCg = bannerCg;
            _bannerIcon = bannerIcon;
            _bannerTitleText = bannerTitle;
            _bannerRulesText = bannerRules;
            _bannerReasonText = bannerReason;
            _bannerDismissBtn = bannerDismiss;
            _hallModalRoot = hallModalRoot;
            _hallTitleText = hallTitle;
            _hallBodyText = hallBody;
            _hallCloseBtn = hallClose;
        }

        private void Awake()
        {
            if (_pillButton != null) _pillButton.onClick.AddListener(ToggleHallModal);
            if (_bannerDismissBtn != null) _bannerDismissBtn.onClick.AddListener(HideBanner);
            if (_hallCloseBtn != null) _hallCloseBtn.onClick.AddListener(CloseHallModal);
            if (_bannerRoot != null) _bannerRoot.SetActive(false);
            if (_hallModalRoot != null) _hallModalRoot.SetActive(false);
        }

        private void OnEnable()
        {
            var bus = EventBus.Instance;
            bus.Subscribe<SeasonChangedEvent>(OnSeasonChanged);
            bus.Subscribe<RoundEventTriggeredEvent>(OnRoundEventTriggered);
            bus.Subscribe<SectionChangedEvent>(OnSectionChanged);
            bus.Subscribe<PhaseChangedEvent>(OnPhaseChanged);
            RefreshPill();
        }

        private void OnDisable()
        {
            var bus = EventBus.Instance;
            if (bus == null) return;
            bus.Unsubscribe<SeasonChangedEvent>(OnSeasonChanged);
            bus.Unsubscribe<RoundEventTriggeredEvent>(OnRoundEventTriggered);
            bus.Unsubscribe<SectionChangedEvent>(OnSectionChanged);
            bus.Unsubscribe<PhaseChangedEvent>(OnPhaseChanged);
        }

        private void OnPhaseChanged(PhaseChangedEvent e)
        {
            RefreshPill();
        }

        private void Start()
        {
            RefreshPill();
        }

        private void Update()
        {
            if (!_bannerVisible || _bannerRoot == null) return;
            _bannerTimer -= Time.unscaledDeltaTime;
            if (_bannerCg != null && _bannerTimer < 0.8f)
            {
                _bannerCg.alpha = Mathf.Clamp01(_bannerTimer / 0.8f);
            }
            if (_bannerTimer <= 0f)
            {
                HideBanner();
            }
        }

        private void OnSeasonChanged(SeasonChangedEvent e)
        {
            RefreshPill();
            if (!e.IsMigrationInit)
            {
                ShowBanner(e.SeasonName, e.RulesSummary, e.Reason, isEvent: false);
            }
        }

        private void OnRoundEventTriggered(RoundEventTriggeredEvent e)
        {
            RefreshPill();
            ShowBanner($"Sự Kiện Vòng: {e.DisplayName}", e.Description, "Hiệu lực trong 1 Vòng đấu này.", isEvent: true);
        }

        private void OnSectionChanged(SectionChangedEvent e)
        {
            RefreshPill();
        }

        public void RefreshPill()
        {
            var ctrl = SectionController.HasInstance ? SectionController.Instance : null;
            var dir = ctrl?.SeasonDirector;
            if (dir == null)
            {
                // SectionController initializes in Start(); keep pill alive until initialized so we receive SectionChangedEvent!
                if (_pillText != null) _pillText.text = "<b>Mùa 1</b> · Khởi Nguyên";
                return;
            }
            if (!dir.IsEnabled)
            {
                if (_pillButton != null) _pillButton.gameObject.SetActive(false);
                return;
            }

            if (_pillButton != null) _pillButton.gameObject.SetActive(true);
            var cfg = dir.Config;
            if (_pillIcon != null && cfg != null && cfg.IconSeasonRule != null)
            {
                _pillIcon.sprite = cfg.IconSeasonRule;
                _pillIcon.enabled = true;
            }

            bool hasEvt = !string.IsNullOrEmpty(dir.State.ActiveRoundEventId);
            if (_roundEventDotIcon != null)
            {
                if (cfg != null && cfg.IconRoundEvent != null) _roundEventDotIcon.sprite = cfg.IconRoundEvent;
                _roundEventDotIcon.enabled = hasEvt;
            }

            if (_pillText != null)
            {
                int secCap = cfg != null ? cfg.SectionsPerSeason : 10;
                string shortRule = dir.Rules.ActiveModifiers.Count > 0 ? dir.Rules.ActiveModifiers[0].DisplayName : "Khởi Nguyên";
                _pillText.text = $"<b>Mùa {dir.State.SeasonNumber}</b> ({dir.State.SectionInSeason}/{secCap}) · {shortRule}";
            }
        }

        private void ShowBanner(string title, string rules, string reason, bool isEvent)
        {
            if (_bannerRoot == null) return;
            var cfg = SectionController.HasInstance ? SectionController.Instance.Database?.SeasonConfig : null;
            if (_bannerIcon != null && cfg != null)
            {
                _bannerIcon.sprite = isEvent ? cfg.IconRoundEvent : cfg.IconSeasonCrown;
                _bannerIcon.enabled = _bannerIcon.sprite != null;
            }
            if (_bannerTitleText != null) _bannerTitleText.text = $"<b>{title}</b>";
            if (_bannerRulesText != null) _bannerRulesText.text = rules ?? string.Empty;
            if (_bannerReasonText != null) _bannerReasonText.text = reason ?? string.Empty;
            if (_bannerCg != null) _bannerCg.alpha = 1f;
            _bannerRoot.SetActive(true);
            _bannerVisible = true;
            _bannerTimer = isEvent ? 4.0f : 5.5f;
        }

        public void HideBanner()
        {
            _bannerVisible = false;
            if (_bannerRoot != null) _bannerRoot.SetActive(false);
        }

        public void ToggleHallModal()
        {
            if (_hallModalRoot == null) return;
            if (_hallModalRoot.activeSelf)
            {
                CloseHallModal();
                return;
            }
            RebuildHallContent();
            _hallModalRoot.SetActive(true);
            _hallModalRoot.transform.SetAsLastSibling();
        }

        public void CloseHallModal()
        {
            if (_hallModalRoot != null) _hallModalRoot.SetActive(false);
        }

        private void RebuildHallContent()
        {
            var ctrl = SectionController.HasInstance ? SectionController.Instance : null;
            var dir = ctrl?.SeasonDirector;
            if (dir == null)
            {
                if (_hallBodyText != null) _hallBodyText.text = "Chế độ Mùa đang tắt.";
                return;
            }

            if (_hallTitleText != null) _hallTitleText.text = "<b>Đại Sảnh Danh Vọng & Luật Mùa</b>";

            var sb = new StringBuilder(1024);
            int secCap = dir.Config != null ? dir.Config.SectionsPerSeason : 10;
            sb.AppendLine($"<color=#F7D774><b>{dir.State.SeasonName}</b></color> — Vòng {dir.State.SectionInSeason}/{secCap}");
            sb.AppendLine($"<color=#B8C4D8>{dir.State.SelectionReason}</color>");

            if (dir.Rules.ActiveModifiers.Count == 0)
            {
                sb.AppendLine("• Luật chuẩn: chưa có biến thể luật.");
            }
            else
            {
                for (int i = 0; i < dir.Rules.ActiveModifiers.Count; i++)
                {
                    var m = dir.Rules.ActiveModifiers[i];
                    string tag = m.IsRoundEvent ? "<color=#7BE3FF>[Sự kiện Vòng]</color> " : "<color=#F7D774>[Luật Mùa]</color> ";
                    sb.AppendLine($"• {tag}<b>{m.DisplayName}</b>: {m.Description}");
                }
                if (dir.Rules.RolledRandomDisabledSkill != CombatActionType.BasicAttack)
                {
                    string skillVi = AIArena.Combat.CombatSkillDisplayFormatter.GetSkillShortName(
                        new AIArena.Combat.CombatActionCommand { ActionType = dir.Rules.RolledRandomDisabledSkill });
                    sb.AppendLine($"• <color=#FF8877>Kỹ năng bị cấm mùa này:</color> {skillVi}");
                }
            }

            // Current Season standings
            sb.AppendLine();
            sb.Append("<b>Bảng điểm Mùa hiện tại:</b> ");
            string[] names = { "Bíp", "Cọc", "Mưu", "Keo" };
            for (int i = 0; i < 4; i++)
            {
                if (i > 0) sb.Append(" · ");
                sb.Append($"{names[i]}: <color=#F7D774>{dir.State.SectionPointsByAi[i]}V</color> ({dir.State.RoundWinsByAi[i]}H)");
            }
            sb.AppendLine();
            sb.AppendLine();

            // Past Seasons Hall of Fame
            sb.AppendLine("<color=#F7D774><b>Lịch Sử Các Mùa Đã Qua</b></color>");
            var hist = ctrl.MemoryStore?.SeasonHistory;
            if (hist == null || hist.Count == 0)
            {
                sb.AppendLine("<color=#9EA8BC>Chưa có mùa nào kết thúc. Vô địch Mùa 1 sẽ được khắc tên tại đây!</color>");
            }
            else
            {
                for (int i = hist.Count - 1; i >= 0; i--)
                {
                    var h = hist[i];
                    string ruleStr = h.ModifierNames != null && h.ModifierNames.Count > 0
                        ? string.Join(", ", h.ModifierNames)
                        : "Luật chuẩn";
                    sb.AppendLine($"<b>{h.SeasonName}</b> — Vô địch: <color=#F7D774><b>{h.ChampionName}</b></color> (Kịch tính TB: {h.DramaStats.MeanDramaScore:0.0})");
                    sb.AppendLine($"  Luật: {ruleStr}");
                    if (h.Titles != null && h.Titles.Count > 0)
                    {
                        sb.Append("  Danh hiệu: ");
                        for (int t = 0; t < h.Titles.Count; t++)
                        {
                            if (t > 0) sb.Append(" · ");
                            sb.Append($"{h.Titles[t].TitleName} ({h.Titles[t].AiName})");
                        }
                        sb.AppendLine();
                    }
                }
            }

            if (_hallBodyText != null) _hallBodyText.text = sb.ToString();
        }
    }
}
