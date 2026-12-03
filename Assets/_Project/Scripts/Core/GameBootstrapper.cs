using AIArena.Chat;
using AIArena.Data;
using AIArena.Performance;
using AIArena.StateMachine;
using AIArena.Visuals;
using UnityEngine;

namespace AIArena.Core
{
    /// <summary>
    /// Composition root initializing persistent user settings, GPU quality profile, window layout,
    /// chat providers, audio/VFX libraries, and kicking off SectionController cleanly.
    /// </summary>
    public sealed class GameBootstrapper : MonoBehaviour
    {
        private const string SettingsFileName = "ai_arena_settings.json";

        [SerializeField] private GameDatabaseConfig _database;
        [SerializeField] private ComputeShader _combatRolloutCompute;

        public GameDatabaseConfig Database => _database;
        public UserSettingsData Settings { get; private set; }

        public void SetReferences(GameDatabaseConfig database, ComputeShader computeShader)
        {
            _database = database;
            _combatRolloutCompute = computeShader;
        }

        private void Start()
        {
            Settings = SaveSystem.LoadOrCreate<UserSettingsData>(SettingsFileName);
            Settings.NormalizeLegacyAiFields();
            if (_database != null && Settings.NormalizeWindowSettings(_database.WindowPresets))
            {
                SaveSettings();
            }

            if (GraphicsQualityController.HasInstance && _database != null)
            {
                GraphicsQualityController.Instance.ForceDisableGpuCompute = !Settings.EnableGpuComputeAI;
                GraphicsQualityController.Instance.SetBackgroundPowerSaver(Settings.BackgroundPowerSaver);
                GraphicsQualityController.Instance.ApplyTierMode(Settings.GraphicsTier);
            }

            if (AudioManager.HasInstance && _database != null)
            {
                AudioManager.Instance.SetLibrary(_database.AudioLibrary);
                AudioManager.Instance.ApplyVolumes(Settings.MasterVolume, Settings.BgmVolume, Settings.SfxVolume, Settings.VoiceVolume);
            }

            if (VFXManager.HasInstance && _database != null)
            {
                VFXManager.Instance.SetLibrary(_database.VFXLibrary);
            }

            if (WindowManager.HasInstance && _database != null)
            {
                WindowManager.Instance.SetConfig(_database.WindowPresets);
                WindowManager.Instance.OnWindowDraggedToPosition += HandleWindowDragged;
                WindowManager.Instance.ApplyWindowSettings(
                    Settings.CustomWidth,
                    Settings.CustomHeight,
                    Settings.LayoutMode,
                    Settings.AnchorMode,
                    Settings.AlwaysOnTop,
                    Settings.Borderless,
                    Settings.AllowWindowDrag,
                    Settings.HasCustomWindowPos,
                    Settings.SavedWindowPosX,
                    Settings.SavedWindowPosY);
            }

            if (ChatManager.HasInstance && _database != null)
            {
                ChatManager.Instance.Initialize(_database.DialogueBank, _database.Ollama, Settings.DialogueBackend);
                ChatManager.Instance.ApplyAiSettings(Settings);
                ChatManager.Instance.SpectatorRevealRecalled = Settings.SpectatorRevealRecalled;
            }

            if (SectionController.HasInstance && _database != null)
            {
                SectionController.Instance.Initialize(_database, _combatRolloutCompute, Settings);
            }
        }

        public void SaveSettings()
        {
            if (Settings != null)
            {
                SaveSystem.Save(SettingsFileName, Settings);
            }
        }

        private void HandleWindowDragged(int x, int y)
        {
            if (Settings == null) return;
            Settings.HasCustomWindowPos = true;
            Settings.SavedWindowPosX = x;
            Settings.SavedWindowPosY = y;
            SaveSettings();
        }

        private void OnDestroy()
        {
            if (WindowManager.HasInstance)
            {
                WindowManager.Instance.OnWindowDraggedToPosition -= HandleWindowDragged;
            }
        }
    }
}
