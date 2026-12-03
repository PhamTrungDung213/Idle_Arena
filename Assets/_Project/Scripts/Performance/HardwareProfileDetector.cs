using AIArena.Data;
using UnityEngine;

namespace AIArena.Performance
{
    public readonly struct HardwareProfile
    {
        public readonly string GpuName;
        public readonly string GpuVendor;
        public readonly int VramMB;
        public readonly bool SupportsComputeShaders;
        public readonly bool IsLikelyDiscreteGpu;
        public readonly EffectiveGraphicsTier RecommendedTier;

        public HardwareProfile(
            string gpuName,
            string gpuVendor,
            int vramMB,
            bool supportsCompute,
            bool isDiscrete,
            EffectiveGraphicsTier recommended)
        {
            GpuName = gpuName;
            GpuVendor = gpuVendor;
            VramMB = vramMB;
            SupportsComputeShaders = supportsCompute;
            IsLikelyDiscreteGpu = isDiscrete;
            RecommendedTier = recommended;
        }

        public string Summary => $"{GpuName} ({VramMB} MB VRAM, Compute:{SupportsComputeShaders}) -> {RecommendedTier}";
    }

    /// <summary>
    /// Detects iGPU vs dGPU capabilities to select the optimal graphics and AI compute tier automatically.
    /// </summary>
    public static class HardwareProfileDetector
    {
        public static HardwareProfile Detect()
        {
            string name = SystemInfo.graphicsDeviceName ?? "Unknown GPU";
            string vendor = SystemInfo.graphicsDeviceVendor ?? "Unknown";
            int vram = SystemInfo.graphicsMemorySize;
            bool compute = SystemInfo.supportsComputeShaders;

            string lowerName = name.ToLowerInvariant();
            string lowerVendor = vendor.ToLowerInvariant();

            bool looksIntegrated =
                lowerName.Contains("intel") ||
                lowerVendor.Contains("intel") ||
                lowerName.Contains("uhd") ||
                lowerName.Contains("iris") ||
                lowerName.Contains("hd graphics") ||
                lowerName.Contains("vega") ||
                lowerName.Contains("radeon(tm) graphics") ||
                lowerName.Contains("apple m") ||
                lowerName.Contains("llvmpipe") ||
                lowerName.Contains("microsoft basic");

            bool looksDiscrete =
                !looksIntegrated &&
                (lowerName.Contains("rtx") ||
                 lowerName.Contains("gtx") ||
                 lowerName.Contains("geforce") ||
                 lowerName.Contains("quadro") ||
                 lowerName.Contains("radeon rx") ||
                 lowerName.Contains("arc ") ||
                 vram >= 3500);

            EffectiveGraphicsTier tier;
            if (looksDiscrete && compute && vram >= 2048)
            {
                tier = EffectiveGraphicsTier.HighDGPU;
            }
            else if (compute && vram >= 1024 && !lowerName.Contains("microsoft basic"))
            {
                tier = EffectiveGraphicsTier.Balanced;
            }
            else
            {
                tier = EffectiveGraphicsTier.EcoIGPU;
            }

            return new HardwareProfile(name, vendor, vram, compute, looksDiscrete, tier);
        }
    }
}
