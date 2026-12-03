using AIArena.Core;
using AIArena.Data;
using AIArena.Performance;
using UnityEngine;

namespace AIArena.Visuals
{
    /// <summary>
    /// Subtle 1-2px pixel-safe camera micro-shake on Critical hits, Mage Elemental Combos,
    /// and Paladin Shield Detonations. Automatically disabled on EcoIGPU tier.
    /// </summary>
    public sealed class ArenaCameraShake : MonoBehaviour
    {
        private Vector3 _basePosition;
        private bool _baseCaptured;
        private float _remaining;
        private float _duration;
        private float _magnitude;

        private void EnsureBaseCaptured()
        {
            if (!_baseCaptured)
            {
                _basePosition = transform.localPosition;
                _baseCaptured = true;
            }
        }

        private void Awake()
        {
            EnsureBaseCaptured();
        }

        private void OnEnable()
        {
            EnsureBaseCaptured();
            EventBus.Instance.Subscribe<DamageDealtEvent>(OnDamageDealt);
        }

        private void OnDisable()
        {
            EventBus.Instance.Unsubscribe<DamageDealtEvent>(OnDamageDealt);
            if (_baseCaptured) transform.localPosition = _basePosition;
        }

        private void OnDamageDealt(DamageDealtEvent e)
        {
            if (GraphicsQualityController.HasInstance &&
                GraphicsQualityController.Instance.CurrentEffectiveTier == EffectiveGraphicsTier.EcoIGPU)
            {
                return;
            }

            if (e.IsShieldDetonation)
            {
                TriggerShake(0.14f, 0.26f);
            }
            else if (e.IsCombo)
            {
                TriggerShake(0.11f, 0.22f);
            }
            else if (e.IsCritical)
            {
                TriggerShake(0.065f, 0.14f);
            }
        }

        public void SetBaseOffsetX(float offsetX)
        {
            SetBaseOffset(offsetX, _basePosition.y);
        }

        public void SetBaseOffset(float offsetX, float offsetY)
        {
            EnsureBaseCaptured();
            _basePosition = new Vector3(offsetX, offsetY, _basePosition.z);
            if (_remaining <= 0f)
            {
                transform.localPosition = _basePosition;
            }
        }

        public void TriggerShake(float magnitude, float duration)
        {
            if (magnitude < _magnitude && _remaining > 0.05f) return;
            _magnitude = magnitude;
            _duration = Mathf.Max(0.05f, duration);
            _remaining = _duration;
        }

        private void LateUpdate()
        {
            if (_remaining <= 0f) return;

            _remaining -= Time.unscaledDeltaTime;
            if (_remaining <= 0f)
            {
                transform.localPosition = _basePosition;
                return;
            }

            float decay = _remaining / _duration;
            float amp = _magnitude * decay;
            // Snap offset to 1/16 world units (1 pixel at PPU=16) to preserve razor-sharp pixel art!
            float ox = Mathf.Round(Random.Range(-amp, amp) * 16f) / 16f;
            float oy = Mathf.Round(Random.Range(-amp, amp) * 16f) / 16f;
            transform.localPosition = _basePosition + new Vector3(ox, oy, 0f);
        }
    }
}
