using AIArena.Core;
using AIArena.Data;
using AIArena.Drama;
using AIArena.StateMachine;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    /// <summary>
    /// Minimal 1-line live Commentary Ticker (SPEC 5.6) using crisp pixel sprite icons (0 emojis).
    /// Displays high-priority commentary for 3.5s then fades smoothly without ever blocking raycasts or overlapping HUD cards.
    /// </summary>
    public sealed class CommentaryTickerView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup _canvasGroup;
        [SerializeField] private Image _backgroundImage;
        [SerializeField] private Image _iconImage;
        [SerializeField] private TMP_Text _tickerText;

        private float _visibleTimer;
        private const float DisplayDuration = 3.6f;
        private const float FadeDuration = 0.55f;

        private static readonly Color GoldBorder = new(1.00f, 0.86f, 0.42f, 0.96f);
        private static readonly Color CrimsonBorder = new(1.00f, 0.48f, 0.48f, 0.98f);
        private static readonly Color NormalBorder = new(0.76f, 0.80f, 0.94f, 0.92f);

        public void Wire(CanvasGroup cg, Image bg, Image icon, TMP_Text txt)
        {
            _canvasGroup = cg;
            _backgroundImage = bg;
            _iconImage = icon;
            _tickerText = txt;
        }

        private void OnEnable()
        {
            EventBus.Instance.Subscribe<CommentaryBroadcastEvent>(OnCommentaryBroadcast);
            if (_canvasGroup != null) _canvasGroup.alpha = 0f;
        }

        private void OnDisable()
        {
            EventBus.Instance.Unsubscribe<CommentaryBroadcastEvent>(OnCommentaryBroadcast);
        }

        private void OnCommentaryBroadcast(CommentaryBroadcastEvent e)
        {
            if (string.IsNullOrWhiteSpace(e.Text)) return;

            if (_tickerText != null) _tickerText.text = e.Text;

            if (_iconImage != null)
            {
                Sprite icon = SectionController.HasInstance && SectionController.Instance.Database?.HighlightConfig != null
                    ? SectionController.Instance.Database.HighlightConfig.GetSpriteForHighlight(e.HighlightType)
                    : null;
                _iconImage.sprite = icon;
                _iconImage.enabled = icon != null;
            }

            if (_backgroundImage != null)
            {
                _backgroundImage.color = e.Score >= 80f ? CrimsonBorder : (e.Score >= 55f ? GoldBorder : NormalBorder);
            }

            _visibleTimer = DisplayDuration + FadeDuration;
            if (_canvasGroup != null) _canvasGroup.alpha = 1f;
        }

        private void Update()
        {
            if (_visibleTimer <= 0f || _canvasGroup == null) return;
            _visibleTimer -= Time.unscaledDeltaTime;
            if (_visibleTimer <= 0f)
            {
                _visibleTimer = 0f;
                _canvasGroup.alpha = 0f;
            }
            else if (_visibleTimer < FadeDuration)
            {
                _canvasGroup.alpha = Mathf.Clamp01(_visibleTimer / FadeDuration);
            }
        }
    }
}
