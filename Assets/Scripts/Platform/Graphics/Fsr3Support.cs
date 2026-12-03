using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace EmpireAtWar.Platform.Graphics
{
    /// <summary>Whether this GPU has the compute and texture formats FSR 3 needs.</summary>
    public static class Fsr3Support
    {
        public static bool IsSupported()
        {
            if (!SystemInfo.supportsComputeShaders || SystemInfo.graphicsShaderLevel < 50) return false;
            GraphicsFormat[] formats =
            {
                GraphicsFormat.R8_UNorm, GraphicsFormat.R16_SFloat, GraphicsFormat.R16G16_SFloat,
                GraphicsFormat.R32_SFloat, GraphicsFormat.R32G32B32A32_SFloat,
                GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.R8G8B8A8_UNorm
            };
            foreach (var format in formats)
                if (!SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.LoadStore) ||
                    !SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Sample)) return false;
            return SystemInfo.IsFormatSupported(GraphicsFormat.R32_UInt, GraphicsFormatUsage.LoadStore) &&
                SystemInfo.IsFormatSupported(GraphicsFormat.R32G32_SFloat, GraphicsFormatUsage.Sample);
        }
    }
}
