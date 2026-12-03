using AIArena.Core;
using AIArena.Data;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AIArena.Performance
{
    /// <summary>
    /// Singleton applying adaptive GPU settings (Bloom, 2D Lights, Shader FX, Particle budget, FPS, Compute AI)
    /// across integrated (Eco) and discrete (High) graphics cards.
    /// </summary>
    [RequireComponent(typeof(FocusFrameLimiter))]
    public sealed class GraphicsQualityController : MonoSingleton<GraphicsQualityController>
    {
        [SerializeField] private GraphicsTierConfig _tierConfig;
        [SerializeField] private Volume _globalVolume;
        [SerializeField] private Light2D[] _dynamicFxLights;

        private FocusFrameLimiter _frameLimiter;

        public HardwareProfile DetectedHardware { get; private set; }
        public GraphicsTierMode SelectedMode { get; private set; } = GraphicsTierMode.Auto;
        public EffectiveGraphicsTier CurrentEffectiveTier { get; private set; } = EffectiveGraphicsTier.Balanced;
        public GraphicsTierPreset ActivePreset { get; private set; }
        public bool ForceDisableGpuCompute { get; set; }

        public bool IsGpuComputeAllowed =>
            !ForceDisableGpuCompute &&
            DetectedHardware.SupportsComputeShaders &&
            ActivePreset.EnableGpuComputeAI &&
            ActivePreset.GpuRolloutCount > 0;

        public bool IsFullShaderFxEnabled => ActivePreset.EnableFullShaderFX;
        public float ParticleBudgetMultiplier => Mathf.Max(0.25f, ActivePreset.ParticleBudgetMultiplier);

        protected override void OnSingletonAwake()
        {
            _frameLimiter = GetComponent<FocusFrameLimiter>();
            DetectedHardware = HardwareProfileDetector.Detect();
            ApplyTierMode(GraphicsTierMode.Auto);
        }

        public void SetReferences(GraphicsTierConfig config, Volume volume, Light2D[] fxLights)
        {
            _tierConfig = config;
            _globalVolume = volume;
            _dynamicFxLights = fxLights;
            if (Application.isPlaying)
            {
                ApplyTierMode(SelectedMode);
            }
        }

        public void SetBackgroundPowerSaver(bool enabled)
        {
            if (_frameLimiter != null)
            {
                _frameLimiter.EnableBackgroundPowerSaver = enabled;
            }
        }

        public void ApplyTierMode(GraphicsTierMode mode)
        {
            SelectedMode = mode;
            CurrentEffectiveTier = mode switch
            {
                GraphicsTierMode.EcoIGPU => EffectiveGraphicsTier.EcoIGPU,
                GraphicsTierMode.Balanced => EffectiveGraphicsTier.Balanced,
                GraphicsTierMode.HighDGPU => EffectiveGraphicsTier.HighDGPU,
                _ => DetectedHardware.RecommendedTier
            };

            ActivePreset = _tierConfig != null
                ? _tierConfig.GetPreset(CurrentEffectiveTier)
                : BuildFallbackPreset(CurrentEffectiveTier);

            ApplyPixelQualitySettings();
            ApplyVolumeSettings();
            ApplyDynamicLights();
            ApplyFrameLimits();

            EventBus.Instance.Publish(new GraphicsTierChangedEvent
            {
                EffectiveTier = CurrentEffectiveTier,
                GpuComputeEnabled = IsGpuComputeAllowed,
                ParticleMultiplier = ParticleBudgetMultiplier
            });
        }

        private void ApplyPixelQualitySettings()
        {
            // Keep pixel edges razor sharp on all tiers per 2d-pixel-perfect standard
            QualitySettings.antiAliasing = 0;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
        }

        private void ApplyVolumeSettings()
        {
            if (_globalVolume == null) return;
            VolumeProfile prof = Application.isPlaying ? _globalVolume.profile : _globalVolume.sharedProfile;
            if (prof == null) return;

            _globalVolume.enabled = ActivePreset.EnableBloom;
            if (prof.TryGet<Bloom>(out var bloom) && bloom != null)
            {
                bloom.active = ActivePreset.EnableBloom;
                bloom.intensity.value = ActivePreset.BloomIntensity;
            }
        }

        private void ApplyDynamicLights()
        {
            if (_dynamicFxLights == null) return;
            for (int i = 0; i < _dynamicFxLights.Length; i++)
            {
                if (_dynamicFxLights[i] != null)
                {
                    _dynamicFxLights[i].enabled = ActivePreset.EnableDynamic2DLights;
                }
            }
        }

        private void ApplyFrameLimits()
        {
            if (_frameLimiter != null)
            {
                _frameLimiter.Configure(
                    ActivePreset.FocusedFps,
                    ActivePreset.UnfocusedFps,
                    ActivePreset.UnfocusedRenderInterval);
            }
        }

        private static GraphicsTierPreset BuildFallbackPreset(EffectiveGraphicsTier tier)
        {
            return new GraphicsTierPreset
            {
                Tier = tier,
                DisplayName = tier.ToString(),
                FocusedFps = 60,
                UnfocusedFps = tier == EffectiveGraphicsTier.EcoIGPU ? 20 : 30,
                UnfocusedRenderInterval = tier == EffectiveGraphicsTier.EcoIGPU ? 3 : 1,
                EnableBloom = tier != EffectiveGraphicsTier.EcoIGPU,
                BloomIntensity = tier == EffectiveGraphicsTier.HighDGPU ? 0.6f : 0.3f,
                EnableDynamic2DLights = tier == EffectiveGraphicsTier.HighDGPU,
                EnableFullShaderFX = tier != EffectiveGraphicsTier.EcoIGPU,
                ParticleBudgetMultiplier = tier == EffectiveGraphicsTier.EcoIGPU ? 0.5f : 1f,
                EnableGpuComputeAI = tier != EffectiveGraphicsTier.EcoIGPU,
                GpuRolloutCount = tier == EffectiveGraphicsTier.HighDGPU ? 512 : (tier == EffectiveGraphicsTier.Balanced ? 64 : 0)
            };
        }
    }
}
