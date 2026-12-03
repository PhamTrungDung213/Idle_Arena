using System.Collections.Generic;
using System.Threading.Tasks;
using AIArena.Chat;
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
    /// Centered 4-tab Settings modal:
    /// 0: Cửa sổ · 1: Não AI (Offline / Local Model / External API Key + '?' Help + Test Connection)
    /// 2: Đồ họa · 3: Lưu & Âm.
    /// Switching AI mode hot-swaps the active provider immediately without resetting match state or AI memory.
    /// </summary>
    public sealed class SettingsPanelView : MonoBehaviour
    {
        [Header("Core & Navigation")]
        [SerializeField] private GameBootstrapper _bootstrapper;
        [SerializeField] private Button[] _tabButtons;
        [SerializeField] private Image[] _tabButtonImages;
        [SerializeField] private GameObject[] _tabPages;
        [SerializeField] private Button _applyButton;
        [SerializeField] private Button _closeButton;
        [SerializeField] private Button _scrimCloseButton;
        [SerializeField] private SettingsHelpPopoverView _helpPopover;

        [Header("Tab 0: Window")]
        [SerializeField] private TMP_Dropdown _windowPresetDropdown;
        [SerializeField] private TMP_Dropdown _anchorDropdown;
        [SerializeField] private Toggle _alwaysOnTopToggle;
        [SerializeField] private Toggle _borderlessToggle;
        [SerializeField] private Toggle _allowWindowDragToggle;
        [SerializeField] private Button _openPopupChatButton;

        [Header("Tab 1: AI Mind & External AI")]
        [SerializeField] private TMP_Dropdown _chatBackendDropdown;
        [SerializeField] private Button _aiModeHelpButton;
        [SerializeField] private GameObject _offlineInfoBox;
        [SerializeField] private GameObject _localConfigBox;
        [SerializeField] private GameObject _externalConfigBox;
        [SerializeField] private Button _localConfigHelpButton;
        [SerializeField] private TMP_Dropdown _localProtocolDropdown;
        [SerializeField] private TMP_InputField _localUrlInput;
        [SerializeField] private TMP_InputField _localModelInput;
        [SerializeField] private Slider _localTimeoutSlider;
        [SerializeField] private TMP_Text _localTimeoutLabel;
        [SerializeField] private Slider _localTempSlider;
        [SerializeField] private TMP_Text _localTempLabel;
        [SerializeField] private Button _externalConfigHelpButton;
        [SerializeField] private TMP_Dropdown _externalPresetDropdown;
        [SerializeField] private TMP_InputField _externalUrlInput;
        [SerializeField] private TMP_InputField _externalModelInput;
        [SerializeField] private TMP_InputField _externalApiKeyInput;
        [SerializeField] private Button _toggleApiKeyVisibilityButton;
        [SerializeField] private TMP_Text _toggleApiKeyLabel;
        [SerializeField] private Slider _externalIntervalSlider;
        [SerializeField] private TMP_Text _externalIntervalLabel;
        [SerializeField] private Slider _externalTimeoutSlider;
        [SerializeField] private TMP_Text _externalTimeoutLabel;
        [SerializeField] private Slider _externalTempSlider;
        [SerializeField] private TMP_Text _externalTempLabel;
        [SerializeField] private Toggle _fallbackToOfflineToggle;
        [SerializeField] private Button _testConnectionButton;
        [SerializeField] private TMP_Text _connectionStatusText;

        [Header("Tab 2: Graphics & Gameplay")]
        [SerializeField] private TMP_Text _hardwareInfoText;
        [SerializeField] private TMP_Dropdown _gpuTierDropdown;
        [SerializeField] private Toggle _powerSaverToggle;
        [SerializeField] private Toggle _gpuComputeAiToggle;
        [SerializeField] private Toggle _autoShortenPhase2Toggle;
        [SerializeField] private Toggle _spectatorRevealToggle;

        [Header("Tab 3: Save & Audio")]
        [SerializeField] private Slider _masterVolSlider;
        [SerializeField] private Slider _bgmVolSlider;
        [SerializeField] private Slider _sfxVolSlider;
        [SerializeField] private TMP_Dropdown _storageLocationDropdown;
        [SerializeField] private Button _storageHelpButton;
        [SerializeField] private GameObject _customStorageRow;
        [SerializeField] private TMP_InputField _customStoragePathInput;
        [SerializeField] private Button _migrateStorageButton;
        [SerializeField] private Toggle _saveChatChronicleToggle;
        [SerializeField] private TMP_Text _chronicleStatsText;
        [SerializeField] private TMP_Text _saveInfoText;
        [SerializeField] private Button _openSaveFolderButton;
        [SerializeField] private Button _backupSaveButton;
        [SerializeField] private Button _resetMemoryButton;
        [SerializeField] private TMP_Text _activeSummaryText;
        [SerializeField] private Button _quitGameButton;

        private int _activeTabIndex;
        private bool _apiKeyVisible;
        private bool _isTestingConnection;
        private bool _suppressDropdownCallbacks;
        private string _lastSavedClock = string.Empty;

        public void WireNavigation(
            GameBootstrapper bootstrapper,
            Button[] tabButtons, Image[] tabImages, GameObject[] tabPages,
            Button applyBtn, Button closeBtn, Button scrimBtn, SettingsHelpPopoverView helpPopover,
            TMP_Text activeSummaryText = null, Button quitGameBtn = null)
        {
            _bootstrapper = bootstrapper;
            _tabButtons = tabButtons;
            _tabButtonImages = tabImages;
            _tabPages = tabPages;
            _applyButton = applyBtn;
            _closeButton = closeBtn;
            _scrimCloseButton = scrimBtn;
            _helpPopover = helpPopover;
            _activeSummaryText = activeSummaryText;
            _quitGameButton = quitGameBtn;
        }

        public void WireWindowTab(
            TMP_Dropdown winPreset, TMP_Dropdown anchor,
            Toggle topToggle, Toggle borderlessToggle, Toggle dragToggle, Button popupChatBtn)
        {
            _windowPresetDropdown = winPreset;
            _anchorDropdown = anchor;
            _alwaysOnTopToggle = topToggle;
            _borderlessToggle = borderlessToggle;
            _allowWindowDragToggle = dragToggle;
            _openPopupChatButton = popupChatBtn;
        }

        public void WireAiTab(
            TMP_Dropdown backendDd, Button modeHelpBtn,
            GameObject offlineBox, GameObject localBox, GameObject externalBox,
            Button localHelpBtn, TMP_Dropdown localProtoDd, TMP_InputField localUrl, TMP_InputField localModel,
            Slider localTimeout, TMP_Text localTimeoutLbl, Slider localTemp, TMP_Text localTempLbl,
            Button extHelpBtn, TMP_Dropdown extPresetDd, TMP_InputField extUrl, TMP_InputField extModel,
            TMP_InputField extKey, Button toggleKeyBtn, TMP_Text toggleKeyLbl,
            Slider extInterval, TMP_Text extIntervalLbl, Slider extTimeout, TMP_Text extTimeoutLbl,
            Slider extTemp, TMP_Text extTempLbl,
            Toggle fallbackToggle, Button testBtn, TMP_Text statusTxt)
        {
            _chatBackendDropdown = backendDd;
            _aiModeHelpButton = modeHelpBtn;
            _offlineInfoBox = offlineBox;
            _localConfigBox = localBox;
            _externalConfigBox = externalBox;
            _localConfigHelpButton = localHelpBtn;
            _localProtocolDropdown = localProtoDd;
            _localUrlInput = localUrl;
            _localModelInput = localModel;
            _localTimeoutSlider = localTimeout;
            _localTimeoutLabel = localTimeoutLbl;
            _localTempSlider = localTemp;
            _localTempLabel = localTempLbl;
            _externalConfigHelpButton = extHelpBtn;
            _externalPresetDropdown = extPresetDd;
            _externalUrlInput = extUrl;
            _externalModelInput = extModel;
            _externalApiKeyInput = extKey;
            _toggleApiKeyVisibilityButton = toggleKeyBtn;
            _toggleApiKeyLabel = toggleKeyLbl;
            _externalIntervalSlider = extInterval;
            _externalIntervalLabel = extIntervalLbl;
            _externalTimeoutSlider = extTimeout;
            _externalTimeoutLabel = extTimeoutLbl;
            _externalTempSlider = extTemp;
            _externalTempLabel = extTempLbl;
            _fallbackToOfflineToggle = fallbackToggle;
            _testConnectionButton = testBtn;
            _connectionStatusText = statusTxt;
        }

        public void WireGraphicsTab(
            TMP_Text hwInfo, TMP_Dropdown gpuTier, Toggle powerSaver, Toggle gpuCompute,
            Toggle shortenPhase2, Toggle spectatorReveal)
        {
            _hardwareInfoText = hwInfo;
            _gpuTierDropdown = gpuTier;
            _powerSaverToggle = powerSaver;
            _gpuComputeAiToggle = gpuCompute;
            _autoShortenPhase2Toggle = shortenPhase2;
            _spectatorRevealToggle = spectatorReveal;
        }

        public void WireSaveAudioTab(
            Slider masterSlider, Slider bgmSlider, Slider sfxSlider,
            TMP_Text saveInfo, Button openSaveBtn, Button backupBtn, Button resetMemBtn,
            TMP_Dropdown storageDd = null, Button storageHelpBtn = null,
            GameObject customStorageRow = null, TMP_InputField customStorageInput = null,
            Button migrateBtn = null, Toggle saveChatToggle = null, TMP_Text chronicleStats = null)
        {
            _masterVolSlider = masterSlider;
            _bgmVolSlider = bgmSlider;
            _sfxVolSlider = sfxSlider;
            _saveInfoText = saveInfo;
            _openSaveFolderButton = openSaveBtn;
            _backupSaveButton = backupBtn;
            _resetMemoryButton = resetMemBtn;
            _storageLocationDropdown = storageDd;
            _storageHelpButton = storageHelpBtn;
            _customStorageRow = customStorageRow;
            _customStoragePathInput = customStorageInput;
            _migrateStorageButton = migrateBtn;
            _saveChatChronicleToggle = saveChatToggle;
            _chronicleStatsText = chronicleStats;
        }

        private void Awake()
        {
            if (_openSaveFolderButton != null) _openSaveFolderButton.onClick.AddListener(OnOpenSaveFolderClicked);
            if (_backupSaveButton != null) _backupSaveButton.onClick.AddListener(OnBackupClicked);
            if (_resetMemoryButton != null) _resetMemoryButton.onClick.AddListener(OnResetMemoryClicked);
            if (_openPopupChatButton != null) _openPopupChatButton.onClick.AddListener(OnOpenPopupChatClicked);
            if (_applyButton != null) _applyButton.onClick.AddListener(ApplyAndSave);
            if (_closeButton != null) _closeButton.onClick.AddListener(Close);
            if (_quitGameButton != null) _quitGameButton.onClick.AddListener(OnQuitGameClicked);
            if (_scrimCloseButton != null) _scrimCloseButton.onClick.AddListener(Close);

            if (_aiModeHelpButton != null) _aiModeHelpButton.onClick.AddListener(ShowAiModesHelp);
            if (_localConfigHelpButton != null) _localConfigHelpButton.onClick.AddListener(ShowLocalConfigHelp);
            if (_externalConfigHelpButton != null) _externalConfigHelpButton.onClick.AddListener(ShowExternalApiHelp);
            if (_storageHelpButton != null) _storageHelpButton.onClick.AddListener(ShowStorageHelp);
            if (_migrateStorageButton != null) _migrateStorageButton.onClick.AddListener(OnMigrateStorageClicked);
            if (_storageLocationDropdown != null) _storageLocationDropdown.onValueChanged.AddListener(OnStorageLocationChanged);
            if (_toggleApiKeyVisibilityButton != null) _toggleApiKeyVisibilityButton.onClick.AddListener(ToggleApiKeyVisibility);
            if (_testConnectionButton != null) _testConnectionButton.onClick.AddListener(OnTestConnectionClicked);

            if (_chatBackendDropdown != null) _chatBackendDropdown.onValueChanged.AddListener(OnBackendModeChanged);
            if (_localProtocolDropdown != null) _localProtocolDropdown.onValueChanged.AddListener(OnLocalProtocolChanged);
            if (_externalPresetDropdown != null) _externalPresetDropdown.onValueChanged.AddListener(OnExternalPresetChanged);

            if (_localTimeoutSlider != null) _localTimeoutSlider.onValueChanged.AddListener(_ => UpdateAiSliderLabels());
            if (_localTempSlider != null) _localTempSlider.onValueChanged.AddListener(_ => UpdateAiSliderLabels());
            if (_externalIntervalSlider != null) _externalIntervalSlider.onValueChanged.AddListener(_ => UpdateAiSliderLabels());
            if (_externalTimeoutSlider != null) _externalTimeoutSlider.onValueChanged.AddListener(_ => UpdateAiSliderLabels());
            if (_externalTempSlider != null) _externalTempSlider.onValueChanged.AddListener(_ => UpdateAiSliderLabels());

            if (_tabButtons != null)
            {
                for (int i = 0; i < _tabButtons.Length; i++)
                {
                    int tabIdx = i;
                    if (_tabButtons[i] != null)
                        _tabButtons[i].onClick.AddListener(() => SelectTab(tabIdx, playSound: true));
                }
            }
        }

        public void Close()
        {
            if (_helpPopover != null) _helpPopover.Hide();
            gameObject.SetActive(false);
        }

        public void SelectTab(int index, bool playSound = false)
        {
            if (_tabPages == null || _tabPages.Length == 0) return;
            _activeTabIndex = Mathf.Clamp(index, 0, _tabPages.Length - 1);
            if (playSound) AudioManager.Instance?.PlayTabSwitch();
            if (_helpPopover != null) _helpPopover.Hide();

            for (int i = 0; i < _tabPages.Length; i++)
            {
                if (_tabPages[i] != null) _tabPages[i].SetActive(i == _activeTabIndex);
            }

            if (_tabButtonImages != null)
            {
                Color selCol = new Color(1.00f, 0.90f, 0.58f, 1f);
                Color idleCol = new Color(0.68f, 0.63f, 0.76f, 0.95f);
                for (int i = 0; i < _tabButtonImages.Length; i++)
                {
                    if (_tabButtonImages[i] != null)
                        _tabButtonImages[i].color = i == _activeTabIndex ? selCol : idleCol;
                }
            }
        }

        public void ToggleOpen()
        {
            bool next = !gameObject.activeSelf;
            gameObject.SetActive(next);
            if (next)
            {
                transform.SetAsLastSibling();
                PopulateFromCurrentState();
                RefreshActiveSummaryLabel();
                SelectTab(_activeTabIndex, playSound: false);
            }
            else if (_helpPopover != null)
            {
                _helpPopover.Hide();
            }
        }

        private void PopulateFromCurrentState()
        {
            var s = _bootstrapper != null && _bootstrapper.Settings != null
                ? _bootstrapper.Settings
                : new UserSettingsData();
            s.NormalizeLegacyAiFields();
            if (WindowManager.HasInstance && WindowManager.Instance.PresetsConfig != null)
            {
                s.NormalizeWindowSettings(WindowManager.Instance.PresetsConfig);
            }

            _suppressDropdownCallbacks = true;
            try
            {
                if (_hardwareInfoText != null && GraphicsQualityController.HasInstance)
                    _hardwareInfoText.text = $"Thiết bị: {GraphicsQualityController.Instance.DetectedHardware.Summary}";

                if (_windowPresetDropdown != null && WindowManager.HasInstance && WindowManager.Instance.PresetsConfig != null)
                {
                    _windowPresetDropdown.ClearOptions();
                    var opts = new List<string>();
                    foreach (var p in WindowManager.Instance.PresetsConfig.Presets) opts.Add(p.Name);
                    _windowPresetDropdown.AddOptions(opts);
                    _windowPresetDropdown.value = Mathf.Clamp(s.WindowPresetIndex, 0, Mathf.Max(0, opts.Count - 1));
                }

                if (_anchorDropdown != null)
                {
                    _anchorDropdown.ClearOptions();
                    _anchorDropdown.AddOptions(new List<string>
                    {
                        "Giữa - Cạnh Dưới", "Góc Dưới-Phải", "Góc Dưới-Trái", "Góc Trên-Phải", "Giữa / Tự do"
                    });
                    _anchorDropdown.value = (int)s.AnchorMode;
                }

                if (_gpuTierDropdown != null)
                {
                    _gpuTierDropdown.ClearOptions();
                    _gpuTierDropdown.AddOptions(new List<string>
                    {
                        "Tự động", "Tiết kiệm (iGPU)", "Cân bằng", "Cao (Card rời)"
                    });
                    _gpuTierDropdown.value = (int)s.GraphicsTier;
                }

                if (_chatBackendDropdown != null)
                {
                    _chatBackendDropdown.ClearOptions();
                    _chatBackendDropdown.AddOptions(new List<string>
                    {
                        "Nội bộ (Offline — Tích hợp sẵn)",
                        "Model trên máy (Ollama / LM Studio)",
                        "Key API ngoài (Gemini / OpenAI / Tự chỉnh)"
                    });
                    _chatBackendDropdown.value = (int)s.DialogueBackend;
                }

                if (_localProtocolDropdown != null)
                {
                    _localProtocolDropdown.ClearOptions();
                    _localProtocolDropdown.AddOptions(new List<string>
                    {
                        "Ollama (/api/generate)",
                        "Chuẩn OpenAI (LM Studio / llama.cpp)"
                    });
                    _localProtocolDropdown.value = (int)s.LocalProtocol;
                }

                if (_externalPresetDropdown != null)
                {
                    _externalPresetDropdown.ClearOptions();
                    _externalPresetDropdown.AddOptions(new List<string>
                    {
                        "Google Gemini",
                        "OpenAI",
                        "Chuẩn OpenAI tự chỉnh (Groq / OpenRouter…)"
                    });
                    _externalPresetDropdown.value = (int)s.ExternalPreset;
                }

                if (_localUrlInput != null) _localUrlInput.text = s.LocalModelUrl;
                if (_localModelInput != null) _localModelInput.text = s.LocalModelName;
                if (_localTimeoutSlider != null) _localTimeoutSlider.value = s.LocalTimeoutSeconds;
                if (_localTempSlider != null) _localTempSlider.value = s.LocalTemperature;

                if (_externalUrlInput != null) _externalUrlInput.text = s.ExternalApiUrl;
                if (_externalModelInput != null) _externalModelInput.text = s.ExternalApiModel;
                if (_externalApiKeyInput != null)
                {
                    _apiKeyVisible = false;
                    _externalApiKeyInput.contentType = TMP_InputField.ContentType.Password;
                    _externalApiKeyInput.text = s.ExternalApiKey ?? string.Empty;
                    _externalApiKeyInput.ForceLabelUpdate();
                }
                if (_toggleApiKeyLabel != null) _toggleApiKeyLabel.text = "Hiện";

                if (_externalIntervalSlider != null) _externalIntervalSlider.value = s.ExternalMinIntervalSeconds;
                if (_externalTimeoutSlider != null) _externalTimeoutSlider.value = s.ExternalTimeoutSeconds;
                if (_externalTempSlider != null) _externalTempSlider.value = s.ExternalTemperature;
                if (_fallbackToOfflineToggle != null) _fallbackToOfflineToggle.isOn = s.FallbackToOfflineOnError;

                if (_alwaysOnTopToggle != null) _alwaysOnTopToggle.isOn = s.AlwaysOnTop;
                if (_borderlessToggle != null) _borderlessToggle.isOn = s.Borderless;
                if (_allowWindowDragToggle != null) _allowWindowDragToggle.isOn = s.AllowWindowDrag;
                if (_powerSaverToggle != null) _powerSaverToggle.isOn = s.BackgroundPowerSaver;
                if (_gpuComputeAiToggle != null) _gpuComputeAiToggle.isOn = s.EnableGpuComputeAI;
                if (_autoShortenPhase2Toggle != null) _autoShortenPhase2Toggle.isOn = s.AutoShortenPhase2;
                if (_spectatorRevealToggle != null) _spectatorRevealToggle.isOn = s.SpectatorRevealRecalled;
                if (_masterVolSlider != null) _masterVolSlider.value = s.MasterVolume;
                if (_bgmVolSlider != null) _bgmVolSlider.value = s.BgmVolume;
                if (_sfxVolSlider != null) _sfxVolSlider.value = s.SfxVolume;

                if (_storageLocationDropdown != null)
                {
                    _storageLocationDropdown.ClearOptions();
                    _storageLocationDropdown.AddOptions(new List<string>
                    {
                        "Documents (Ổ C — Mặc định)",
                        "Thư mục tự chọn (vd: E:\\AIArenaData)",
                        "Cạnh file game (SaveData\\)"
                    });
                    _storageLocationDropdown.value = (int)SaveSystem.ActiveLocation;
                }
                if (_customStoragePathInput != null)
                {
                    _customStoragePathInput.text = !string.IsNullOrEmpty(SaveSystem.ActiveCustomPath)
                        ? SaveSystem.ActiveCustomPath
                        : (s.CustomStoragePath ?? string.Empty);
                }
                if (_saveChatChronicleToggle != null) _saveChatChronicleToggle.isOn = s.SaveChatToChronicle;
            }
            finally
            {
                _suppressDropdownCallbacks = false;
            }

            RefreshAiConfigSubpanels();
            RefreshStorageSubpanel();
            UpdateAiSliderLabels();
            if (_connectionStatusText != null)
            {
                string activeName = ChatManager.HasInstance ? ChatManager.Instance.ActiveProviderName : "Nội bộ (Offline)";
                _connectionStatusText.text = $"<color=#B9A98C>Đang dùng: {activeName}</color>";
            }
            RefreshSaveStatusLabel();
        }

        private void OnBackendModeChanged(int _)
        {
            if (_suppressDropdownCallbacks) return;
            RefreshAiConfigSubpanels();
            if (_connectionStatusText != null)
                _connectionStatusText.text = "<color=#F7D774>Bấm 'Kiểm tra' hoặc 'Lưu & Áp dụng' để chuyển ngay (giữ nguyên ký ức).</color>";
        }

        private void OnLocalProtocolChanged(int val)
        {
            if (_suppressDropdownCallbacks) return;
            var proto = (LocalModelProtocol)val;
            if (_localUrlInput != null)
                _localUrlInput.text = UserSettingsData.GetDefaultLocalUrl(proto);
        }

        private void OnExternalPresetChanged(int val)
        {
            if (_suppressDropdownCallbacks) return;
            var preset = (ExternalApiPreset)val;
            if (_externalUrlInput != null)
                _externalUrlInput.text = UserSettingsData.GetDefaultExternalUrl(preset);
            if (_externalModelInput != null)
                _externalModelInput.text = UserSettingsData.GetDefaultExternalModel(preset);
        }

        private void RefreshAiConfigSubpanels()
        {
            var mode = _chatBackendDropdown != null
                ? (DialogueBackendMode)_chatBackendDropdown.value
                : DialogueBackendMode.OfflineVietnamese;

            if (_offlineInfoBox != null) _offlineInfoBox.SetActive(mode == DialogueBackendMode.OfflineVietnamese);
            if (_localConfigBox != null) _localConfigBox.SetActive(mode == DialogueBackendMode.LocalModel);
            if (_externalConfigBox != null) _externalConfigBox.SetActive(mode == DialogueBackendMode.ExternalApiKey);
            if (_testConnectionButton != null) _testConnectionButton.gameObject.SetActive(mode != DialogueBackendMode.OfflineVietnamese);
        }

        private void UpdateAiSliderLabels()
        {
            if (_localTimeoutLabel != null && _localTimeoutSlider != null)
                _localTimeoutLabel.text = $"{_localTimeoutSlider.value:0}s";
            if (_localTempLabel != null && _localTempSlider != null)
                _localTempLabel.text = $"{_localTempSlider.value:0.00}";
            if (_externalIntervalLabel != null && _externalIntervalSlider != null)
                _externalIntervalLabel.text = $"{_externalIntervalSlider.value:0}s";
            if (_externalTimeoutLabel != null && _externalTimeoutSlider != null)
                _externalTimeoutLabel.text = $"{_externalTimeoutSlider.value:0}s";
            if (_externalTempLabel != null && _externalTempSlider != null)
                _externalTempLabel.text = $"{_externalTempSlider.value:0.00}";
        }

        private void ToggleApiKeyVisibility()
        {
            if (_externalApiKeyInput == null) return;
            AudioManager.Instance?.PlayUiClick();
            _apiKeyVisible = !_apiKeyVisible;
            _externalApiKeyInput.contentType = _apiKeyVisible
                ? TMP_InputField.ContentType.Standard
                : TMP_InputField.ContentType.Password;
            _externalApiKeyInput.ForceLabelUpdate();
            if (_toggleApiKeyLabel != null) _toggleApiKeyLabel.text = _apiKeyVisible ? "Ẩn" : "Hiện";
        }

        private void ShowAiModesHelp()
        {
            if (_helpPopover == null) return;
            _helpPopover.Show(
                "Các chế độ suy nghĩ của AI",
                "<b>1. Nội bộ (Offline):</b> Chạy hoàn toàn trong game, 0% VRAM, 0 đồng, không cần mạng hay cài thêm gì. 4 AI vẫn có ký ức sự kiện, học đối thủ và tự vấn nội tâm.\n\n" +
                "<b>2. Model trên máy (Ollama / LM Studio):</b> Kết nối vào phần mềm AI chạy cục bộ trên máy bạn (miễn phí, không làm nặng file game) để 4 AI tự suy nghĩ hoàn toàn tự do bằng GPU/CPU của bạn.\n\n" +
                "<b>3. Key API ngoài:</b> Dùng khóa API riêng (Google Gemini, OpenAI, Groq, OpenRouter…) khi không muốn chạy model trên máy.\n\n" +
                "<color=#F7D774>Đổi qua lại bất kỳ lúc nào giữa trận — toàn bộ ký ức, VCoin và diễn biến của 4 AI đều giữ nguyên 100%.</color>");
        }

        private void ShowLocalConfigHelp()
        {
            if (_helpPopover == null) return;
            _helpPopover.Show(
                "Cấu hình Model trên máy",
                "• <b>Ollama:</b> Cài Ollama rồi tải model nhẹ (vd: <i>ollama pull qwen2.5:3b</i>). URL mặc định: <b>http://localhost:11434/api/generate</b>.\n" +
                "• <b>LM Studio / llama.cpp:</b> Chọn <i>Chuẩn OpenAI</i> và bật Local Server (mặc định <b>http://localhost:1234/v1/chat/completions</b>).\n" +
                "• <b>Sáng tạo (0.2 – 1.2):</b> Mức độ ngẫu nhiên của câu chữ. Thấp = ổn định/nghiêm túc, vừa (<b>0.85</b>) = tự nhiên, cao = bay bổng/khó đoán.\n" +
                "• <b>Lưu model sang ổ khác:</b> Đặt biến môi trường <i>OLLAMA_MODELS=E:\\OllamaModels</i>. Khi tắt app hoặc về Offline, 4 AI vẫn chơi tiếp bình thường.");
        }

        private void ShowExternalApiHelp()
        {
            if (_helpPopover == null) return;
            _helpPopover.Show(
                "Cấu hình Key API ngoài",
                "• Chọn nhanh <b>Google Gemini</b>, <b>OpenAI</b> hoặc <b>Chuẩn OpenAI tự chỉnh</b> (Groq, OpenRouter, DeepSeek…) rồi dán khóa API của bạn.\n" +
                "• <b>Bảo mật:</b> Khóa API chỉ lưu cục bộ trong <i>Documents\\AIArenaIdle\\ai_arena_settings.json</i>, không ghi log hay gửi đi nơi nào khác ngoài Endpoint bạn chọn.\n" +
                "• <b>Giãn cách gọi:</b> Đặt 6–15s để tránh gọi dồn dập tốn hạn mức khi treo máy hoặc bật tốc độ 2x/5x.\n" +
                "• <b>Sáng tạo (0.2 – 1.2):</b> Độ bay bổng trong suy nghĩ/lời nói — thấp là nhất quán, vừa (<b>0.85</b>) là tự nhiên, cao là bất ngờ/phiêu hơn.");
        }

        private UserSettingsData BuildDraftAiSettings()
        {
            var draft = new UserSettingsData
            {
                DialogueBackend = _chatBackendDropdown != null
                    ? (DialogueBackendMode)_chatBackendDropdown.value
                    : DialogueBackendMode.OfflineVietnamese,
                LocalProtocol = _localProtocolDropdown != null
                    ? (LocalModelProtocol)_localProtocolDropdown.value
                    : LocalModelProtocol.Ollama,
                LocalModelUrl = _localUrlInput != null ? _localUrlInput.text.Trim() : string.Empty,
                LocalModelName = _localModelInput != null ? _localModelInput.text.Trim() : string.Empty,
                LocalTimeoutSeconds = _localTimeoutSlider != null ? _localTimeoutSlider.value : 8f,
                LocalTemperature = _localTempSlider != null ? _localTempSlider.value : 0.85f,
                ExternalPreset = _externalPresetDropdown != null
                    ? (ExternalApiPreset)_externalPresetDropdown.value
                    : ExternalApiPreset.GoogleGemini,
                ExternalApiUrl = _externalUrlInput != null ? _externalUrlInput.text.Trim() : string.Empty,
                ExternalApiModel = _externalModelInput != null ? _externalModelInput.text.Trim() : string.Empty,
                ExternalApiKey = _externalApiKeyInput != null ? _externalApiKeyInput.text.Trim() : string.Empty,
                ExternalMinIntervalSeconds = _externalIntervalSlider != null ? _externalIntervalSlider.value : 6f,
                ExternalTimeoutSeconds = _externalTimeoutSlider != null ? _externalTimeoutSlider.value : 10f,
                ExternalTemperature = _externalTempSlider != null ? _externalTempSlider.value : 0.85f,
                FallbackToOfflineOnError = _fallbackToOfflineToggle == null || _fallbackToOfflineToggle.isOn
            };
            draft.NormalizeLegacyAiFields();
            return draft;
        }

        private void OnTestConnectionClicked()
        {
            if (_isTestingConnection) return;
            AudioManager.Instance?.PlayUiClick();
            _ = RunConnectionTestAsync();
        }

        private async Task RunConnectionTestAsync()
        {
            _isTestingConnection = true;
            if (_connectionStatusText != null)
                _connectionStatusText.text = "<color=#F7D774>Đang kiểm tra kết nối…</color>";

            try
            {
                var draft = BuildDraftAiSettings();
                var res = await ChatManager.TestProviderConnectionAsync(draft);
                if (this == null) return;
                if (_connectionStatusText != null)
                {
                    string col = res.Success ? "#22C55E" : "#FF6B6B";
                    _connectionStatusText.text = $"<color={col}>{res.Message}</color>";
                }
            }
            finally
            {
                _isTestingConnection = false;
            }
        }

        private void OnStorageLocationChanged(int _)
        {
            if (_suppressDropdownCallbacks) return;
            RefreshStorageSubpanel();
        }

        private void RefreshStorageSubpanel()
        {
            var loc = _storageLocationDropdown != null
                ? (SaveStorageLocation)_storageLocationDropdown.value
                : SaveSystem.ActiveLocation;
            if (_customStorageRow != null)
                _customStorageRow.SetActive(loc == SaveStorageLocation.CustomDirectory);
            if (_migrateStorageButton != null)
            {
                bool changed = loc != SaveSystem.ActiveLocation || loc == SaveStorageLocation.CustomDirectory;
                _migrateStorageButton.gameObject.SetActive(changed);
            }
        }

        private void ShowStorageHelp()
        {
            if (_helpPopover == null) return;
            _helpPopover.Show(
                "Nơi lưu dữ liệu & Nhật ký trọn đời",
                "• <b>Documents (Ổ C — Mặc định):</b> Tách rời thư mục cài game, build lại hoặc xóa folder game không bao giờ mất ký ức AI.\n" +
                "• <b>Thư mục tự chọn (vd: E:\\AIArenaData):</b> Không tốn ổ C mà vẫn tách khỏi thư mục build game.\n" +
                "• <b>Cạnh file game (SaveData\\):</b> Kiểu Portable — mang cả thư mục game sang máy khác mang theo luôn ký ức.\n" +
                "• <b>Nhật ký trọn đời (JSONL):</b> Ghi nối tiếp mọi biến cố, lời nói & nội tâm (~15 MB/tháng treo 24/7), không tải hết lên RAM.");
        }

        private void OnMigrateStorageClicked()
        {
            AudioManager.Instance?.PlayUiClick();
            if (_storageLocationDropdown == null) return;

            var targetLoc = (SaveStorageLocation)_storageLocationDropdown.value;
            string customPath = _customStoragePathInput != null ? _customStoragePathInput.text.Trim() : string.Empty;

            if (SectionController.HasInstance)
            {
                SectionController.Instance.SaveAllProgressNow();
            }

            if (SaveSystem.MigrateStorageLocation(targetLoc, customPath, out string msg))
            {
                if (_bootstrapper != null && _bootstrapper.Settings != null)
                {
                    _bootstrapper.Settings.StorageLocation = targetLoc;
                    _bootstrapper.Settings.CustomStoragePath = SaveSystem.ActiveCustomPath;
                    _bootstrapper.SaveSettings();
                }
                if (SectionController.HasInstance)
                {
                    SectionController.Instance.ChronicleStore?.ReloadIndexAndStats();
                }
                RefreshStorageSubpanel();
                RefreshSaveStatusLabel("Đã chuyển thư mục lưu");
            }
            else
            {
                RefreshSaveStatusLabel($"<color=#FF6B6B>{msg}</color>");
            }
        }

        private void RefreshSaveStatusLabel(string customNote = null)
        {
            if (_chronicleStatsText != null)
            {
                string stats = SectionController.HasInstance && SectionController.Instance.ChronicleStore != null
                    ? SectionController.Instance.ChronicleStore.FormatStatsSummary()
                    : "Nhật ký trọn đời: 0 dòng · 0 KB";
                _chronicleStatsText.text = stats;
            }
            if (_saveInfoText == null) return;
            string note = string.IsNullOrEmpty(customNote) ? "" : $" · <color=#22C55E>{customNote}</color>";
            _saveInfoText.text = $"Đang lưu: {SaveSystem.SaveDirectory}{note}";
        }

        private void OnOpenSaveFolderClicked()
        {
            AudioManager.Instance?.PlayUiClick();
            SaveSystem.OpenSaveFolder();
        }

        private void OnBackupClicked()
        {
            AudioManager.Instance?.PlayUiClick();
            if (SectionController.HasInstance)
            {
                string path = SectionController.Instance.CreateManualBackupSnapshot();
                RefreshSaveStatusLabel(string.IsNullOrEmpty(path) ? "Chưa có dữ liệu" : "Đã sao lưu");
            }
        }

        private void OnResetMemoryClicked()
        {
            AudioManager.Instance?.PlayUiClick();
            if (SectionController.HasInstance)
            {
                SectionController.Instance.ResetAllProgressAndMemory();
                RefreshSaveStatusLabel("Đã đặt lại từ Vòng 1");
            }
        }

        private void OnOpenPopupChatClicked()
        {
            AudioManager.Instance?.PlayUiClick();
            var inGameChat = FindAnyObjectByType<ChatWindowView>(FindObjectsInactive.Include);
            if (inGameChat != null)
            {
                inGameChat.ToggleFloatingOpen();
            }
            Close();
        }

        private void ApplyAndSave()
        {
            AudioManager.Instance?.PlayUiClick();
            if (_bootstrapper == null || _bootstrapper.Settings == null)
            {
                Close();
                return;
            }

            UserSettingsData s = _bootstrapper.Settings;
            int prevPreset = s.WindowPresetIndex;
            WindowAnchorMode prevAnchor = s.AnchorMode;

            if (_windowPresetDropdown != null) s.WindowPresetIndex = _windowPresetDropdown.value;
            if (_anchorDropdown != null) s.AnchorMode = (WindowAnchorMode)_anchorDropdown.value;
            if (_gpuTierDropdown != null) s.GraphicsTier = (GraphicsTierMode)_gpuTierDropdown.value;
            if (_alwaysOnTopToggle != null) s.AlwaysOnTop = _alwaysOnTopToggle.isOn;
            if (_borderlessToggle != null) s.Borderless = _borderlessToggle.isOn;
            if (_allowWindowDragToggle != null) s.AllowWindowDrag = _allowWindowDragToggle.isOn;
            if (_powerSaverToggle != null) s.BackgroundPowerSaver = _powerSaverToggle.isOn;
            if (_gpuComputeAiToggle != null) s.EnableGpuComputeAI = _gpuComputeAiToggle.isOn;
            if (_autoShortenPhase2Toggle != null) s.AutoShortenPhase2 = _autoShortenPhase2Toggle.isOn;
            if (_spectatorRevealToggle != null) s.SpectatorRevealRecalled = _spectatorRevealToggle.isOn;
            if (_masterVolSlider != null) s.MasterVolume = _masterVolSlider.value;
            if (_bgmVolSlider != null) s.BgmVolume = _bgmVolSlider.value;
            if (_sfxVolSlider != null) s.SfxVolume = _sfxVolSlider.value;
            if (_saveChatChronicleToggle != null)
            {
                s.SaveChatToChronicle = _saveChatChronicleToggle.isOn;
                if (SectionController.HasInstance && SectionController.Instance.ChronicleStore != null)
                {
                    SectionController.Instance.ChronicleStore.Enabled = s.SaveChatToChronicle;
                }
            }

            // AI Mode & External AI Config (Hot-Swapped with zero interruption!)
            var draftAi = BuildDraftAiSettings();
            s.DialogueBackend = draftAi.DialogueBackend;
            s.LocalProtocol = draftAi.LocalProtocol;
            s.LocalModelUrl = draftAi.LocalModelUrl;
            s.LocalModelName = draftAi.LocalModelName;
            s.OllamaUrl = draftAi.LocalModelUrl;
            s.OllamaModel = draftAi.LocalModelName;
            s.LocalTimeoutSeconds = draftAi.LocalTimeoutSeconds;
            s.LocalTemperature = draftAi.LocalTemperature;
            s.ExternalPreset = draftAi.ExternalPreset;
            s.ExternalApiUrl = draftAi.ExternalApiUrl;
            s.ExternalApiModel = draftAi.ExternalApiModel;
            s.ExternalApiKey = draftAi.ExternalApiKey;
            s.ExternalMinIntervalSeconds = draftAi.ExternalMinIntervalSeconds;
            s.ExternalTimeoutSeconds = draftAi.ExternalTimeoutSeconds;
            s.ExternalTemperature = draftAi.ExternalTemperature;
            s.FallbackToOfflineOnError = draftAi.FallbackToOfflineOnError;

            if (s.WindowPresetIndex != prevPreset || s.AnchorMode != prevAnchor)
            {
                s.HasCustomWindowPos = false;
            }

            if (WindowManager.HasInstance && WindowManager.Instance.PresetsConfig != null && WindowManager.Instance.PresetsConfig.Presets.Count > 0)
            {
                var list = WindowManager.Instance.PresetsConfig.Presets;
                var preset = list[Mathf.Clamp(s.WindowPresetIndex, 0, list.Count - 1)];
                s.CustomWidth = preset.Width;
                s.CustomHeight = preset.Height;
                s.LayoutMode = preset.LayoutMode;

                WindowManager.Instance.ApplyWindowSettings(
                    s.CustomWidth, s.CustomHeight, s.LayoutMode, s.AnchorMode,
                    s.AlwaysOnTop, s.Borderless, s.AllowWindowDrag,
                    s.HasCustomWindowPos, s.SavedWindowPosX, s.SavedWindowPosY);
            }

            if (GraphicsQualityController.HasInstance)
            {
                GraphicsQualityController.Instance.ForceDisableGpuCompute = !s.EnableGpuComputeAI;
                GraphicsQualityController.Instance.SetBackgroundPowerSaver(s.BackgroundPowerSaver);
                GraphicsQualityController.Instance.ApplyTierMode(s.GraphicsTier);
            }

            if (ChatManager.HasInstance)
            {
                ChatManager.Instance.ApplyAiSettings(s);
                ChatManager.Instance.SpectatorRevealRecalled = s.SpectatorRevealRecalled;
            }

            if (SectionController.HasInstance)
            {
                SectionController.Instance.AutoShortenPhase2 = s.AutoShortenPhase2;
            }

            if (AudioManager.HasInstance)
            {
                AudioManager.Instance.ApplyVolumes(s.MasterVolume, s.BgmVolume, s.SfxVolume, s.VoiceVolume);
            }

            _bootstrapper.SaveSettings();
            _lastSavedClock = System.DateTime.Now.ToString("HH:mm:ss");
            RefreshActiveSummaryLabel();
            string summary = BuildCompactActiveSummary(s);
            Close();
            PhaseBannerToastView.ShowGlobalNotice($"<color=#66EE88><b>Đã áp dụng & lưu</b></color> · {summary}", 2.6f);
        }

        private void RefreshActiveSummaryLabel()
        {
            if (_activeSummaryText == null) return;
            UserSettingsData s = _bootstrapper != null && _bootstrapper.Settings != null
                ? _bootstrapper.Settings
                : null;
            if (s == null)
            {
                _activeSummaryText.text = string.Empty;
                return;
            }
            string savedTag = string.IsNullOrEmpty(_lastSavedClock) ? "" : $" <color=#66EE88>· Đã lưu {_lastSavedClock}</color>";
            _activeSummaryText.text = $"<color=#EBCC82>Đang chạy:</color> {BuildCompactActiveSummary(s)}{savedTag}";
        }

        private static string BuildCompactActiveSummary(UserSettingsData s)
        {
            string aiLabel = s.DialogueBackend switch
            {
                DialogueBackendMode.ExternalApiKey => string.IsNullOrWhiteSpace(s.ExternalApiKey)
                    ? "API ngoài (chưa có Key → Offline)"
                    : $"API ({s.ExternalApiModel})",
                DialogueBackendMode.LocalModel => $"Local ({s.LocalModelName})",
                _ => "Nội bộ (Offline)"
            };
            string winLabel = s.Borderless ? "Không viền" : "Có viền";
            return $"{aiLabel} · {winLabel}";
        }

        private void OnQuitGameClicked()
        {
            AudioManager.Instance?.PlayUiClick();
            _bootstrapper?.SaveSettings();
            if (SectionController.HasInstance && SectionController.Instance.IsInitialized)
            {
                SectionController.Instance.SaveAllProgressNow();
            }

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
