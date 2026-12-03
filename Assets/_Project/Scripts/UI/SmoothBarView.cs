using UnityEngine;
using UnityEngine.UI;

namespace AIArena.UI
{
    /// <summary>
    /// RPG health bar with a delayed golden ghost-drain trail so heavy hits and shield detonations feel weighty.
    /// Zero GC allocations; skips work once settled.
    /// </summary>
    public sealed class SmoothBarView : MonoBehaviour
    {
        [SerializeField] private Image _mainFill;
        [SerializeField] private Image _ghostFill;
        [SerializeField] private float _holdDelay = 0.12f;
        [SerializeField] private float _drainSpeed = 2.6f;

        private float _targetFill = 1f;
        private float _ghostValue = 1f;
        private float _holdTimer;
        private bool _dirty;

        public void Wire(Image mainFill, Image ghostFill)
        {
            _mainFill = mainFill;
            _ghostFill = ghostFill;
        }

        public void SetValue(float normalized, Color mainColor, Color ghostColor, bool instant = false)
        {
            normalized = Mathf.Clamp01(normalized);

            if (_mainFill != null)
            {
                _mainFill.fillAmount = normalized;
                _mainFill.color = mainColor;
            }

            if (_ghostFill != null)
            {
                _ghostFill.color = ghostColor;
            }

            if (instant || normalized >= _ghostValue)
            {
                _targetFill = normalized;
                _ghostValue = normalized;
                _holdTimer = 0f;
                _dirty = false;
                if (_ghostFill != null) _ghostFill.fillAmount = normalized;
                return;
            }

            // Took damage: hold ghost bar briefly, then glide smoothly down to new HP
            _targetFill = normalized;
            _holdTimer = _holdDelay;
            _dirty = true;
        }

        private void Update()
        {
            if (!_dirty || _ghostFill == null) return;

            if (_holdTimer > 0f)
            {
                _holdTimer -= Time.unscaledDeltaTime;
                return;
            }

            _ghostValue = Mathf.MoveTowards(_ghostValue, _targetFill, _drainSpeed * Time.unscaledDeltaTime);
            _ghostFill.fillAmount = _ghostValue;
            if (Mathf.Approximately(_ghostValue, _targetFill))
            {
                _dirty = false;
            }
        }
    }
}
