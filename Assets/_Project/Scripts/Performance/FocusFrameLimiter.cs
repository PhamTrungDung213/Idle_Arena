using UnityEngine;
using UnityEngine.Rendering;

namespace AIArena.Performance
{
    /// <summary>
    /// Reduces GPU render frequency automatically when the idle window is unfocused
    /// so laptops and iGPU machines stay cool while background simulation continues normally.
    /// </summary>
    public sealed class FocusFrameLimiter : MonoBehaviour
    {
        [SerializeField] private bool _enableBackgroundPowerSaver = true;

        private int _focusedFps = 60;
        private int _unfocusedFps = 24;
        private int _unfocusedRenderInterval = 2;
        private bool _isFocused = true;

        public bool EnableBackgroundPowerSaver
        {
            get => _enableBackgroundPowerSaver;
            set
            {
                _enableBackgroundPowerSaver = value;
                ApplyCurrentFocusState();
            }
        }

        public void Configure(int focusedFps, int unfocusedFps, int unfocusedRenderInterval)
        {
            _focusedFps = Mathf.Clamp(focusedFps, 20, 120);
            _unfocusedFps = Mathf.Clamp(unfocusedFps, 15, _focusedFps);
            _unfocusedRenderInterval = Mathf.Clamp(unfocusedRenderInterval, 1, 4);
            ApplyCurrentFocusState();
        }

        private void Awake()
        {
            Application.runInBackground = true;
            _isFocused = Application.isFocused;
            ApplyCurrentFocusState();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            _isFocused = hasFocus;
            ApplyCurrentFocusState();
        }

        private void ApplyCurrentFocusState()
        {
            QualitySettings.vSyncCount = 0;

            if (!_enableBackgroundPowerSaver || _isFocused)
            {
                Application.targetFrameRate = _focusedFps;
                OnDemandRendering.renderFrameInterval = 1;
            }
            else
            {
                Application.targetFrameRate = _unfocusedFps;
                OnDemandRendering.renderFrameInterval = _unfocusedRenderInterval;
            }
        }
    }
}
