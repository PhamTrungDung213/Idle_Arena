using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIArena.Data
{
    [Serializable]
    public struct GraphicsTierPreset
    {
        public EffectiveGraphicsTier Tier;
        public string DisplayName;
        public int FocusedFps;
        public int UnfocusedFps;
        public int UnfocusedRenderInterval;
        public bool EnableBloom;
        [Range(0f, 2f)] public float BloomIntensity;
        public bool EnableDynamic2DLights;
        public bool EnableFullShaderFX;
        [Range(0.25f, 1.5f)] public float ParticleBudgetMultiplier;
        public bool EnableGpuComputeAI;
        public int GpuRolloutCount;
    }

    [CreateAssetMenu(fileName = "GraphicsTierConfig", menuName = "AI Arena/Config/Graphics Tier Config")]
    public sealed class GraphicsTierConfig : ScriptableObject
    {
        public List<GraphicsTierPreset> Presets = new()
        {
            new GraphicsTierPreset
            {
                Tier = EffectiveGraphicsTier.EcoIGPU,
                DisplayName = "Eco (iGPU / Tiết kiệm)",
                FocusedFps = 60,
                UnfocusedFps = 20,
                UnfocusedRenderInterval = 3,
                EnableBloom = false,
                BloomIntensity = 0f,
                EnableDynamic2DLights = false,
                EnableFullShaderFX = false,
                ParticleBudgetMultiplier = 0.5f,
                EnableGpuComputeAI = false,
                GpuRolloutCount = 0
            },
            new GraphicsTierPreset
            {
                Tier = EffectiveGraphicsTier.Balanced,
                DisplayName = "Balanced (Laptop / iGPU mạnh)",
                FocusedFps = 60,
                UnfocusedFps = 30,
                UnfocusedRenderInterval = 2,
                EnableBloom = true,
                BloomIntensity = 0.35f,
                EnableDynamic2DLights = false,
                EnableFullShaderFX = true,
                ParticleBudgetMultiplier = 0.75f,
                EnableGpuComputeAI = true,
                GpuRolloutCount = 64
            },
            new GraphicsTierPreset
            {
                Tier = EffectiveGraphicsTier.HighDGPU,
                DisplayName = "High (Card rời dGPU)",
                FocusedFps = 60,
                UnfocusedFps = 30,
                UnfocusedRenderInterval = 1,
                EnableBloom = true,
                BloomIntensity = 0.65f,
                EnableDynamic2DLights = true,
                EnableFullShaderFX = true,
                ParticleBudgetMultiplier = 1.0f,
                EnableGpuComputeAI = true,
                GpuRolloutCount = 512
            }
        };

        public GraphicsTierPreset GetPreset(EffectiveGraphicsTier tier)
        {
            for (int i = 0; i < Presets.Count; i++)
            {
                if (Presets[i].Tier == tier)
                {
                    return Presets[i];
                }
            }
            return Presets.Count > 0 ? Presets[0] : default;
        }
    }
}
