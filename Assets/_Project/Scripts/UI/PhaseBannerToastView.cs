using AIArena.Core;
using AIArena.Data;
using AIArena.StateMachine;
using TMPro;
using UnityEngine;

namespace AIArena.UI
{
    /// <summary>
    /// Golden fantasy ribbon banner that slides and fades smoothly for ~1.6s on each phase transition
    /// without blocking raycasts or overlapping Corner HUDs.
    /// </summary>
    public sealed class PhaseBannerToastView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup _canvasGroup;
        [SerializeField] private RectTransform _panelRect;
        [SerializeField] private TMP_Text _bannerText;

        private float _timer;
        private float _totalDuration = 1.65f;
        private Vector2 _restPos;
        private bool _restPosCaptured;

        public void Wire(CanvasGroup group, RectTransform panelRect, TMP_Text bannerText)
        {
            _canvasGroup = group;
            _panelRect = panelRect;
            _bannerText = bannerText;
        }

        private static PhaseBannerToastView _activeInstance;

        private void Awake()
        {
            _activeInstance = this;
            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 0f;
                _canvasGroup.blocksRaycasts = false;
                _canvasGroup.interactable = false;
            }
            if (_panelRect != null)
            {
                _restPos = _panelRect.anchoredPosition;
                _restPosCaptured = true;
            }
        }

        private void OnDestroy()
        {
            if (_activeInstance == this) _activeInstance = null;
        }

        public static void ShowGlobalNotice(string richMessage, float durationSeconds = 2.5f)
        {
            if (_activeInstance != null)
            {
                _activeInstance.ShowNotice(richMessage, durationSeconds);
            }
        }

        public void ShowNotice(string richMessage, float durationSeconds = 2.5f)
        {
            if (string.IsNullOrEmpty(richMessage) || _bannerText == null) return;
            _bannerText.text = richMessage;
            _totalDuration = Mathf.Max(1.0f, durationSeconds);
            _timer = _totalDuration;
        }

        private void OnEnable()
        {
            EventBus.Instance.Subscribe<PhaseChangedEvent>(OnPhaseChanged);
        }

        private void OnDisable()
        {
            EventBus.Instance.Unsubscribe<PhaseChangedEvent>(OnPhaseChanged);
        }

        private void OnPhaseChanged(PhaseChangedEvent e)
        {
            if (string.IsNullOrEmpty(e.PhaseLabel) || _bannerText == null) return;
            int sec = SectionController.HasInstance ? SectionController.Instance.SectionNumber : 1;
            _bannerText.text = $"Vòng {sec} · <b>{e.PhaseLabel}</b>";
            _totalDuration = 1.55f;
            _timer = _totalDuration;
        }

        private void Update()
        {
            if (_timer <= 0f || _canvasGroup == null) return;

            _timer = Mathf.Max(0f, _timer - Time.unscaledDeltaTime);
            float elapsed = _totalDuration - _timer;
            const float fadeIn = 0.24f;
            const float fadeOut = 0.30f;

            float alpha;
            float slideOffsetY = 0f;
            if (elapsed < fadeIn)
            {
                float t = elapsed / fadeIn;
                alpha = t;
                slideOffsetY = (1f - t) * 10f;
            }
            else if (_timer < fadeOut)
            {
                float t = _timer / fadeOut;
                alpha = t;
                slideOffsetY = (1f - t) * -6f;
            }
            else
            {
                alpha = 1f;
            }

            _canvasGroup.alpha = alpha;
            if (_restPosCaptured && _panelRect != null)
            {
                _panelRect.anchoredPosition = _restPos + new Vector2(0f, slideOffsetY);
            }
        }
    }
}
