using TMPro;
using UnityEngine;

namespace AIArena.Visuals
{
    /// <summary>
    /// Crisp overhead pixel-parchment speech bubble attached to each HeroUnit so AI banter,
    /// bluffs, and threats come alive directly in the arena even when ChatDock is collapsed.
    /// </summary>
    public sealed class HeroSpeechBubbleView : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer _bubbleBackground;
        [SerializeField] private TextMeshPro _bubbleText;

        private float _remaining;
        private float _fadeDuration = 0.25f;
        private Vector3 _baseLocalPos;
        private bool _initialized;

        public void Wire(SpriteRenderer bg, TextMeshPro text)
        {
            _bubbleBackground = bg;
            _bubbleText = text;
        }

        private void Awake()
        {
            _baseLocalPos = transform.localPosition;
            _initialized = true;
            SetVisible(false);
        }

        public void ShowMessage(string rawText, float duration = 3.2f)
        {
            if (string.IsNullOrWhiteSpace(rawText)) return;
            if (!_initialized)
            {
                _baseLocalPos = transform.localPosition;
                _initialized = true;
            }

            string clean = rawText.Trim();
            if (clean.Length > 26)
            {
                clean = clean.Substring(0, 25).TrimEnd() + "...";
            }

            if (_bubbleText != null)
            {
                _bubbleText.text = clean;
                Color c = _bubbleText.color;
                c.a = 1f;
                _bubbleText.color = c;
            }

            if (_bubbleBackground != null)
            {
                // Auto-size sliced parchment bubble neatly around the short snippet
                float width = Mathf.Clamp(0.75f + clean.Length * 0.095f, 1.4f, 3.15f);
                _bubbleBackground.size = new Vector2(width, 0.54f);
                Color bc = _bubbleBackground.color;
                bc.a = 1f;
                _bubbleBackground.color = bc;
            }

            _remaining = duration;
            transform.localPosition = _baseLocalPos;
            SetVisible(true);
        }

        private void Update()
        {
            if (_remaining <= 0f) return;

            _remaining -= Time.deltaTime;
            if (_remaining <= 0f)
            {
                SetVisible(false);
                return;
            }

            // Gentle pop-in scale & smooth end fade
            float alpha = _remaining < _fadeDuration ? Mathf.Clamp01(_remaining / _fadeDuration) : 1f;
            if (_bubbleBackground != null)
            {
                Color bc = _bubbleBackground.color;
                bc.a = alpha;
                _bubbleBackground.color = bc;
            }
            if (_bubbleText != null)
            {
                Color tc = _bubbleText.color;
                tc.a = alpha;
                _bubbleText.color = tc;
            }
        }

        private void SetVisible(bool visible)
        {
            if (_bubbleBackground != null) _bubbleBackground.enabled = visible;
            if (_bubbleText != null) _bubbleText.enabled = visible;
        }
    }
}
