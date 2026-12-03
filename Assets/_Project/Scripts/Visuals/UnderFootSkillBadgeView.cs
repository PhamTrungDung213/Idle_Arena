using TMPro;
using UnityEngine;

namespace AIArena.Visuals
{
    /// <summary>
    /// Compact world-space RPG skill telegraph pill anchored right beneath each hero's boots on the
    /// 2.5D isometric floor. Automatically expands OUTWARD away from the arena center (left-side heroes
    /// expand left, right-side heroes expand right) so it NEVER overlaps another hero's head or the shrine!
    /// </summary>
    public sealed class UnderFootSkillBadgeView : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer _pillBackground;
        [SerializeField] private SpriteRenderer _skillIconRenderer;
        [SerializeField] private TMP_Text _labelText;

        private float _flashTimer;
        private Color _basePillTint = Color.white;
        private bool _hasOutwardAlignment;
        private bool _expandLeft;
        private Vector3 _baseLocalPos;
        private bool _baseCaptured;

        public void Wire(SpriteRenderer pillBg, SpriteRenderer skillIcon, TMP_Text label)
        {
            _pillBackground = pillBg;
            _skillIconRenderer = skillIcon;
            _labelText = label;
            Hide();
        }

        /// <summary>
        /// Anchors the badge to grow outward from the hero's boots toward the outer stone floor,
        /// guaranteeing zero overlap with neighboring heroes or the center mossy shrine.
        /// </summary>
        public void SetOutwardAlignment(bool expandLeft)
        {
            CaptureBase();
            _hasOutwardAlignment = true;
            _expandLeft = expandLeft;
        }

        private void CaptureBase()
        {
            if (!_baseCaptured)
            {
                _baseLocalPos = transform.localPosition;
                _baseCaptured = true;
            }
        }

        public void ShowSkillIntent(Sprite icon, string text, Color accent, bool isExecuting)
        {
            CaptureBase();
            if (string.IsNullOrEmpty(text))
            {
                Hide();
                return;
            }

            if (_pillBackground != null)
            {
                _pillBackground.enabled = true;
                _basePillTint = isExecuting
                    ? Color.Lerp(Color.white, accent, 0.55f)
                    : Color.Lerp(Color.white, accent, 0.25f);
                _pillBackground.color = _basePillTint;
            }

            bool hasIcon = icon != null && _skillIconRenderer != null;
            if (_skillIconRenderer != null)
            {
                _skillIconRenderer.enabled = hasIcon;
                _skillIconRenderer.sprite = icon;
            }

            if (_labelText != null)
            {
                _labelText.enabled = true;
                _labelText.text = text;
                _labelText.ForceMeshUpdate();

                float textW = Mathf.Clamp(_labelText.preferredWidth, 0.85f, 3.60f);
                float iconPad = hasIcon ? 0.56f : 0.14f;
                float totalW = Mathf.Clamp(textW + iconPad + 0.36f, 1.38f, 4.35f);

                if (_pillBackground != null)
                {
                    _pillBackground.size = new Vector2(totalW, 0.56f);
                }

                // Shift pill center outward so its inner edge never encroaches past +-0.62u inward from boots!
                float shiftX = 0f;
                if (_hasOutwardAlignment)
                {
                    float halfW = totalW * 0.5f;
                    const float maxInwardReach = 0.62f;
                    if (halfW > maxInwardReach)
                    {
                        float excess = halfW - maxInwardReach;
                        shiftX = _expandLeft ? -excess : excess;
                    }
                }
                transform.localPosition = new Vector3(_baseLocalPos.x + shiftX, _baseLocalPos.y, _baseLocalPos.z);

                if (hasIcon)
                {
                    _skillIconRenderer.transform.localPosition = new Vector3(-totalW * 0.5f + 0.32f, 0f, -0.02f);
                    _labelText.transform.localPosition = new Vector3(0.22f, 0.01f, -0.03f);
                }
                else
                {
                    _labelText.transform.localPosition = new Vector3(0f, 0.01f, -0.03f);
                }
            }

            if (isExecuting)
            {
                _flashTimer = 0.26f;
            }
        }

        public void ShowStatusTag(string statusMarkup, Sprite optionalIcon = null)
        {
            if (string.IsNullOrEmpty(statusMarkup))
            {
                Hide();
                return;
            }

            ShowSkillIntent(optionalIcon, statusMarkup, new Color(0.85f, 0.72f, 0.42f, 1f), isExecuting: false);
        }

        public void Hide()
        {
            if (_pillBackground != null) _pillBackground.enabled = false;
            if (_skillIconRenderer != null) _skillIconRenderer.enabled = false;
            if (_labelText != null)
            {
                _labelText.text = string.Empty;
                _labelText.enabled = false;
            }
        }

        private void Update()
        {
            if (_flashTimer <= 0f) return;
            _flashTimer = Mathf.Max(0f, _flashTimer - Time.deltaTime);
            float pulse = 1f + Mathf.Sin((_flashTimer / 0.26f) * Mathf.PI) * 0.10f;
            transform.localScale = Vector3.one * pulse;
            if (_flashTimer <= 0f)
            {
                transform.localScale = Vector3.one;
            }
        }
    }
}
