using System;

namespace AIArena.Data
{
    [Serializable]
    public sealed class UserSettingsData
    {
        public int WindowPresetIndex = 0;
        public int CustomWidth = 720;
        public int CustomHeight = 720;
        public WindowLayoutMode LayoutMode = WindowLayoutMode.CornerBox;
        public WindowAnchorMode AnchorMode = WindowAnchorMode.CenterFree;
        public bool AlwaysOnTop = false;
        public bool Borderless = false;
        public bool AllowWindowDrag = true;
        public bool HasCustomWindowPos = false;
        public int SavedWindowPosX = 0;
        public int SavedWindowPosY = 0;

        public GraphicsTierMode GraphicsTier = GraphicsTierMode.Auto;
        public bool BackgroundPowerSaver = true;
        public bool EnableGpuComputeAI = true;

        public DialogueBackendMode DialogueBackend = DialogueBackendMode.OfflineVietnamese;

        // Legacy fields preserved for seamless settings upgrade
        public string OllamaUrl = "http://localhost:11434/api/generate";
        public string OllamaModel = "qwen2.5:3b";

        // Local Model (Ollama / LM Studio / OpenAI-compatible localhost)
        public LocalModelProtocol LocalProtocol = LocalModelProtocol.Ollama;
        public string LocalModelUrl = "http://localhost:11434/api/generate";
        public string LocalModelName = "qwen2.5:3b";
        public float LocalTimeoutSeconds = 8f;
        public float LocalTemperature = 0.85f;

        // External API Key (Google Gemini / OpenAI / Custom OpenAI-compatible)
        public ExternalApiPreset ExternalPreset = ExternalApiPreset.GoogleGemini;
        public string ExternalApiUrl = "https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";
        public string ExternalApiModel = "gemini-flash-lite-latest";
        public string ExternalApiKey = "";
        public float ExternalTimeoutSeconds = 10f;
        public float ExternalTemperature = 0.85f;
        public float ExternalMinIntervalSeconds = 6f;

        public bool FallbackToOfflineOnError = true;

        public void NormalizeLegacyAiFields()
        {
            if (string.IsNullOrWhiteSpace(LocalModelUrl))
                LocalModelUrl = !string.IsNullOrWhiteSpace(OllamaUrl) ? OllamaUrl : "http://localhost:11434/api/generate";
            if (string.IsNullOrWhiteSpace(LocalModelName))
                LocalModelName = !string.IsNullOrWhiteSpace(OllamaModel) ? OllamaModel : "qwen2.5:3b";
            LocalTimeoutSeconds = UnityEngine.Mathf.Clamp(LocalTimeoutSeconds <= 0f ? 8f : LocalTimeoutSeconds, 3f, 25f);
            LocalTemperature = UnityEngine.Mathf.Clamp(LocalTemperature <= 0f ? 0.85f : LocalTemperature, 0.1f, 1.4f);

            if (string.IsNullOrWhiteSpace(ExternalApiUrl))
                ExternalApiUrl = GetDefaultExternalUrl(ExternalPreset);
            // Auto-migrate retired Gemini 2.5 Flash-Lite model ID to active dynamic Flash-Lite alias
            if (ExternalPreset == ExternalApiPreset.GoogleGemini &&
                (string.IsNullOrWhiteSpace(ExternalApiModel) ||
                 string.Equals(ExternalApiModel.Trim(), "gemini-2.5-flash-lite", StringComparison.OrdinalIgnoreCase)))
            {
                ExternalApiModel = GetDefaultExternalModel(ExternalPreset);
            }
            else if (string.IsNullOrWhiteSpace(ExternalApiModel))
            {
                ExternalApiModel = GetDefaultExternalModel(ExternalPreset);
            }
            ExternalTimeoutSeconds = UnityEngine.Mathf.Clamp(ExternalTimeoutSeconds <= 0f ? 10f : ExternalTimeoutSeconds, 3f, 25f);
            ExternalTemperature = UnityEngine.Mathf.Clamp(ExternalTemperature <= 0f ? 0.85f : ExternalTemperature, 0.1f, 1.4f);
            ExternalMinIntervalSeconds = UnityEngine.Mathf.Clamp(ExternalMinIntervalSeconds <= 0f ? 6f : ExternalMinIntervalSeconds, 2f, 30f);
        }

        /// <summary>
        /// Migrates legacy TaskbarStrip / non-square saved window settings cleanly onto the nearest
        /// supported Square preset so players upgrading from older builds never boot into a stretched bar.
        /// Returns true if any field was modified.
        /// </summary>
        public bool NormalizeWindowSettings(WindowPresetsConfig presets)
        {
            bool changed = false;

            if (LayoutMode != WindowLayoutMode.CornerBox)
            {
                LayoutMode = WindowLayoutMode.CornerBox;
                if (AnchorMode == WindowAnchorMode.BottomTaskbar)
                {
                    AnchorMode = WindowAnchorMode.CenterFree;
                }
                HasCustomWindowPos = false;
                changed = true;
            }

            if (presets != null && presets.Presets != null && presets.Presets.Count > 0)
            {
                int defIdx = UnityEngine.Mathf.Clamp(presets.DefaultPresetIndex, 0, presets.Presets.Count - 1);
                bool invalidSize = CustomWidth <= 0 || CustomHeight <= 0 || CustomWidth != CustomHeight;

                if (invalidSize || changed)
                {
                    var def = presets.Presets[defIdx];
                    WindowPresetIndex = defIdx;
                    CustomWidth = def.Width;
                    CustomHeight = def.Height;
                    LayoutMode = WindowLayoutMode.CornerBox;
                    HasCustomWindowPos = false;
                    return true;
                }

                // Sync WindowPresetIndex to the exact matching square preset if saved dimensions match one
                int matchedIdx = -1;
                for (int i = 0; i < presets.Presets.Count; i++)
                {
                    if (presets.Presets[i].Width == CustomWidth && presets.Presets[i].Height == CustomHeight)
                    {
                        matchedIdx = i;
                        break;
                    }
                }

                if (matchedIdx >= 0)
                {
                    if (WindowPresetIndex != matchedIdx)
                    {
                        WindowPresetIndex = matchedIdx;
                        changed = true;
                    }
                }
                else
                {
                    int clampedIdx = UnityEngine.Mathf.Clamp(WindowPresetIndex, 0, presets.Presets.Count - 1);
                    var preset = presets.Presets[clampedIdx];
                    if (WindowPresetIndex != clampedIdx || CustomWidth != preset.Width || CustomHeight != preset.Height)
                    {
                        WindowPresetIndex = clampedIdx;
                        CustomWidth = preset.Width;
                        CustomHeight = preset.Height;
                        changed = true;
                    }
                }
            }
            else if (CustomWidth <= 0 || CustomHeight <= 0 || CustomWidth != CustomHeight)
            {
                WindowPresetIndex = 0;
                CustomWidth = 720;
                CustomHeight = 720;
                HasCustomWindowPos = false;
                changed = true;
            }

            return changed;
        }

        public static string GetDefaultLocalUrl(LocalModelProtocol protocol) => protocol switch
        {
            LocalModelProtocol.OpenAICompatible => "http://localhost:1234/v1/chat/completions",
            _ => "http://localhost:11434/api/generate"
        };

        public static string GetDefaultExternalUrl(ExternalApiPreset preset) => preset switch
        {
            ExternalApiPreset.GoogleGemini => "https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent",
            ExternalApiPreset.OpenAI => "https://api.openai.com/v1/chat/completions",
            _ => "https://api.groq.com/openai/v1/chat/completions"
        };

        public static string GetDefaultExternalModel(ExternalApiPreset preset) => preset switch
        {
            ExternalApiPreset.GoogleGemini => "gemini-flash-lite-latest",
            ExternalApiPreset.OpenAI => "gpt-4o-mini",
            _ => "llama-3.1-8b-instant"
        };

        public float SimulationSpeed = 1f;
        public bool AutoShortenPhase2 = true;
        public bool SpectatorRevealRecalled = true;

        public float MasterVolume = 0.8f;
        public float BgmVolume = 0.45f;
        public float SfxVolume = 0.75f;
        public float VoiceVolume = 0.65f;

        public SaveStorageLocation StorageLocation = SaveStorageLocation.DocumentsFolder;
        public string CustomStoragePath = "";
        public bool SaveChatToChronicle = true;
    }
}
