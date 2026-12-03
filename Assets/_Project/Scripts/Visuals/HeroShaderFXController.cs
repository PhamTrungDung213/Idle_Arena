using AIArena.Performance;
using UnityEngine;

namespace AIArena.Visuals
{
    /// <summary>
    /// Controls PixelHeroFX.shader uniforms through MaterialPropertyBlock (zero material leaks, preserves SRP batching).
    /// Respects adaptive GPU GraphicsQualityController settings automatically.
    /// </summary>
    public sealed class HeroShaderFXController : MonoBehaviour
    {
        private static readonly int FlashAmountId = Shader.PropertyToID("_FlashAmount");
        private static readonly int FlashColorId = Shader.PropertyToID("_FlashColor");
        private static readonly int AuraAmountId = Shader.PropertyToID("_AuraAmount");
        private static readonly int AuraColorId = Shader.PropertyToID("_AuraColor");
        private static readonly int ShimmerAmountId = Shader.PropertyToID("_ShimmerAmount");
        private static readonly int ShimmerColorId = Shader.PropertyToID("_ShimmerColor");
        private static readonly int GrayscaleId = Shader.PropertyToID("_Grayscale");

        [SerializeField] private SpriteRenderer _renderer;

        private MaterialPropertyBlock _mpb;
        private float _flashTimer;
        private float _flashDuration = 0.16f;
        private Color _flashColor = Color.white;
        private float _auraAmount;
        private Color _auraColor = Color.red;
        private float _shimmerAmount;
        private Color _shimmerColor = new(1f, 0.85f, 0.25f);
        private float _grayscale;

        private void Awake()
        {
            if (_renderer == null) _renderer = GetComponentInChildren<SpriteRenderer>();
            _mpb = new MaterialPropertyBlock();
        }

        public void TriggerHitFlash(Color color, float duration = 0.16f)
        {
            _flashColor = color;
            _flashDuration = Mathf.Max(0.05f, duration);
            _flashTimer = _flashDuration;
            PushBlock();
        }

        public void SetAura(float amount, Color color)
        {
            _auraAmount = Mathf.Clamp01(amount);
            _auraColor = color;
            PushBlock();
        }

        public void SetRarityShimmer(float amount, Color color)
        {
            _shimmerAmount = Mathf.Clamp01(amount);
            _shimmerColor = color;
            PushBlock();
        }

        public void SetDeadGrayscale(bool dead)
        {
            _grayscale = dead ? 1f : 0f;
            PushBlock();
        }

        private void Update()
        {
            if (_flashTimer > 0f)
            {
                _flashTimer = Mathf.Max(0f, _flashTimer - Time.deltaTime);
                PushBlock();
            }
        }

        private void PushBlock()
        {
            if (_renderer == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            bool fullFx = !GraphicsQualityController.HasInstance || GraphicsQualityController.Instance.IsFullShaderFxEnabled;
            float flashVal = _flashDuration > 0f ? Mathf.Clamp01(_flashTimer / _flashDuration) : 0f;

            _renderer.GetPropertyBlock(_mpb);
            _mpb.SetFloat(FlashAmountId, flashVal);
            _mpb.SetColor(FlashColorId, _flashColor);
            _mpb.SetFloat(AuraAmountId, fullFx ? _auraAmount : 0f);
            _mpb.SetColor(AuraColorId, _auraColor);
            _mpb.SetFloat(ShimmerAmountId, fullFx ? _shimmerAmount : 0f);
            _mpb.SetColor(ShimmerColorId, _shimmerColor);
            _mpb.SetFloat(GrayscaleId, _grayscale);
            _renderer.SetPropertyBlock(_mpb);
        }
    }
}
