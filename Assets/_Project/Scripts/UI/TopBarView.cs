using AIArena.Core;
using AIArena.Data;
using AIArena.Performance;
using AIArena.StateMachine;
using AIArena.Visuals;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    /// <summary>
    /// Top compact bar showing Section counter, Phase label, countdown timer, GPU badge,
    /// floating Chat toggle button (with live unread badge), speed toggle (1x/2x/5x), Skip Phase, and Settings.
    /// </summary>
    public sealed class TopBarView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _sectionPhaseText;
        [SerializeField] private TMP_Text _timerText;
        [SerializeField] private TMP_Text _statusBadgeText;
        [SerializeField] private Button _chatButton;
        [SerializeField] private TMP_Text _chatButtonLabel;
        [SerializeField] private Button _speedButton;
        [SerializeField] private TMP_Text _speedButtonLabel;
        [SerializeField] private Button _skipButton;
        [SerializeField] private Button _settingsButton;

        [SerializeField] private ChatWindowView _chatWindow;
        [SerializeField] private SettingsPanelView _settingsPanel;
        [SerializeField] private ResponsiveLayoutController _layoutController;

        private readonly float[] _speeds = { 1f, 2f, 5f };
        private int _speedIndex;
        private string _currentPhaseLabel = "GĐ1: Chọn Tướng";
        private int _currentSection = 1;

        public void Wire(
            TMP_Text sectionPhase, TMP_Text timer, TMP_Text badge,
            Button chatBtn, TMP_Text chatLbl, ChatWindowView chatWindow,
            Button speedBtn, TMP_Text speedLbl, Button skipBtn,
            Button settingsBtn, SettingsPanelView settingsPanel, ResponsiveLayoutController layoutCtrl)
        {
            _sectionPhaseText = sectionPhase;
            _timerText = timer;
            _statusBadgeText = badge;
            _chatButton = chatBtn;
            _chatButtonLabel = chatLbl;
            _chatWindow = chatWindow;
            _speedButton = speedBtn;
            _speedButtonLabel = speedLbl;
            _skipButton = skipBtn;
            _settingsButton = settingsBtn;
            _settingsPanel = settingsPanel;
            _layoutController = layoutCtrl;
        }

        private void OnEnable()
        {
            var bus = EventBus.Instance;
            bus.Subscribe<SectionChangedEvent>(OnSectionChanged);
            bus.Subscribe<PhaseChangedEvent>(OnPhaseChanged);
            bus.Subscribe<PhaseTimerUpdatedEvent>(OnTimerUpdated);
            bus.Subscribe<GraphicsTierChangedEvent>(OnGraphicsChanged);
            bus.Subscribe<WeaponDroppedEvent>(OnWeaponDropped);

            if (_chatButton != null) _chatButton.onClick.AddListener(OnChatClicked);
            if (_speedButton != null) _speedButton.onClick.AddListener(OnSpeedClicked);
            if (_skipButton != null) _skipButton.onClick.AddListener(OnSkipClicked);
            if (_settingsButton != null) _settingsButton.onClick.AddListener(OnSettingsClicked);
            if (_chatWindow != null) _chatWindow.OnVisibilityOrUnreadChanged += OnChatBadgeChanged;

            RefreshBadges();
            SyncSpeedFromController();
            OnChatBadgeChanged(_chatWindow != null ? _chatWindow.UnreadWhileClosed : 0, _chatWindow != null && _chatWindow.IsOpen);
        }

        private void Start()
        {
            SyncSpeedFromController();
        }

        private void SyncSpeedFromController()
        {
            if (!SectionController.HasInstance) return;
            float cur = SectionController.Instance.SimulationSpeed;
            int bestIdx = 0;
            float bestDiff = float.MaxValue;
            for (int i = 0; i < _speeds.Length; i++)
            {
                float d = Mathf.Abs(_speeds[i] - cur);
                if (d < bestDiff) { bestDiff = d; bestIdx = i; }
            }
            _speedIndex = bestIdx;
            if (_speedButtonLabel != null) _speedButtonLabel.text = $"{_speeds[_speedIndex]:0}x";
        }

        private void OnDisable()
        {
            var bus = EventBus.Instance;
            bus.Unsubscribe<SectionChangedEvent>(OnSectionChanged);
            bus.Unsubscribe<PhaseChangedEvent>(OnPhaseChanged);
            bus.Unsubscribe<PhaseTimerUpdatedEvent>(OnTimerUpdated);
            bus.Unsubscribe<GraphicsTierChangedEvent>(OnGraphicsChanged);
            bus.Unsubscribe<WeaponDroppedEvent>(OnWeaponDropped);

            if (_chatButton != null) _chatButton.onClick.RemoveListener(OnChatClicked);
            if (_speedButton != null) _speedButton.onClick.RemoveListener(OnSpeedClicked);
            if (_skipButton != null) _skipButton.onClick.RemoveListener(OnSkipClicked);
            if (_settingsButton != null) _settingsButton.onClick.RemoveListener(OnSettingsClicked);
            if (_chatWindow != null) _chatWindow.OnVisibilityOrUnreadChanged -= OnChatBadgeChanged;
        }

        private void OnSectionChanged(SectionChangedEvent e)
        {
            _currentSection = e.SectionNumber;
            RefreshHeader();
        }

        private void OnPhaseChanged(PhaseChangedEvent e)
        {
            _currentPhaseLabel = e.PhaseLabel;
            RefreshHeader();
            FormatTime(e.DurationSeconds);
        }

        private void OnTimerUpdated(PhaseTimerUpdatedEvent e)
        {
            FormatTime(e.RemainingSeconds);
        }

        private void OnGraphicsChanged(GraphicsTierChangedEvent e) => RefreshBadges();
        private void OnWeaponDropped(WeaponDroppedEvent e) => RefreshBadges();

        private void OnChatBadgeChanged(int unread, bool isOpen)
        {
            if (_chatButtonLabel == null) return;
            if (isOpen)
            {
                _chatButtonLabel.text = "<color=#F7D774>Chat</color>";
            }
            else if (unread > 0)
            {
                _chatButtonLabel.text = $"Chat <color=#F7D774>({unread})</color>";
            }
            else
            {
                _chatButtonLabel.text = "Chat";
            }
        }

        private void RefreshHeader()
        {
            if (_sectionPhaseText != null)
            {
                _sectionPhaseText.text = $"<b>Vòng {_currentSection}</b> · {_currentPhaseLabel}";
            }
        }

        private void FormatTime(float seconds)
        {
            if (_timerText == null) return;
            int total = Mathf.CeilToInt(Mathf.Max(0f, seconds));
            int min = total / 60;
            int sec = total % 60;
            _timerText.text = $"{min:00}:{sec:00}";
        }

        private void RefreshBadges()
        {
            // Keep TopBar diegetic and uncluttered; hardware/GPU info lives strictly inside Settings!
            if (_statusBadgeText != null)
            {
                _statusBadgeText.text = string.Empty;
            }
        }

        private void OnChatClicked()
        {
            if (_chatWindow != null) _chatWindow.ToggleFloatingOpen();
        }

        private void OnSpeedClicked()
        {
            AudioManager.Instance?.PlayUiClick();
            _speedIndex = (_speedIndex + 1) % _speeds.Length;
            float spd = _speeds[_speedIndex];
            if (SectionController.HasInstance) SectionController.Instance.SetSimulationSpeed(spd);
            if (_speedButtonLabel != null) _speedButtonLabel.text = $"{spd:0}x";
        }

        private void OnSkipClicked()
        {
            AudioManager.Instance?.PlayUiClick();
            if (SectionController.HasInstance) SectionController.Instance.SkipCurrentPhase();
        }

        private void OnSettingsClicked()
        {
            AudioManager.Instance?.PlayUiClick();
            if (_settingsPanel != null) _settingsPanel.ToggleOpen();
        }
    }
}
