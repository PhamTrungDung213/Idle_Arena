using AIArena.Data;
using AIArena.Performance;
using UnityEngine;
using UnityEngine.EventSystems;

namespace AIArena.UI
{
    /// <summary>
    /// Crisp 150ms tactile hover/press scale micro-interaction for Fantasy UI buttons.
    /// Automatically stays static on EcoIGPU tier to minimize idle overhead.
    /// </summary>
    public sealed class FantasyButtonFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField] private float _hoverScale = 1.04f;
        [SerializeField] private float _pressScale = 0.95f;
        [SerializeField] private float _speed = 16f;

        private float _targetScale = 1f;
        private float _currentScale = 1f;
        private bool _hovered;
        private bool _pressed;

        private bool IsEcoMode =>
            GraphicsQualityController.HasInstance &&
            GraphicsQualityController.Instance.CurrentEffectiveTier == EffectiveGraphicsTier.EcoIGPU;

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
            UpdateTarget();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            _pressed = false;
            UpdateTarget();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _pressed = true;
            UpdateTarget();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _pressed = false;
            UpdateTarget();
        }

        private void OnDisable()
        {
            _hovered = false;
            _pressed = false;
            _targetScale = 1f;
            _currentScale = 1f;
            transform.localScale = Vector3.one;
        }

        private void UpdateTarget()
        {
            if (IsEcoMode)
            {
                _targetScale = 1f;
                return;
            }
            _targetScale = _pressed ? _pressScale : (_hovered ? _hoverScale : 1f);
        }

        private void Update()
        {
            if (Mathf.Approximately(_currentScale, _targetScale)) return;
            _currentScale = Mathf.MoveTowards(_currentScale, _targetScale, _speed * Time.unscaledDeltaTime);
            transform.localScale = new Vector3(_currentScale, _currentScale, 1f);
        }
    }
}
