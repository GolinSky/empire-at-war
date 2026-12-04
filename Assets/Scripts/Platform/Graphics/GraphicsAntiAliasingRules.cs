using EmpireAtWar.Platform.Settings;
using UnityEngine.Rendering.Universal;

namespace EmpireAtWar.Platform.Graphics
{
    /// <summary>
    /// How the saved anti-aliasing choice combines with the upscaler (URP 17.4).
    /// Temporal upscalers (STP, DLSS, FSR 3) run URP's TAA path themselves, even at 100% render resolution, and
    /// URP turns that path off when MSAA is on; so they own anti-aliasing and force MSAA off.
    /// MSAA and TAA exclude each other; FXAA and SMAA are post-process passes.
    /// </summary>
    public static class GraphicsAntiAliasingRules
    {
        private const int NO_MSAA = 1;

        public static bool UpscalerOwnsAntiAliasing(GraphicsUpscaler upscaler) => upscaler switch
        {
            GraphicsUpscaler.Stp or GraphicsUpscaler.Dlss or GraphicsUpscaler.Fsr3 => true,
            _ => false,
        };

        public static int MsaaSamples(GraphicsAntiAliasing antiAliasing, GraphicsUpscaler upscaler)
        {
            if (UpscalerOwnsAntiAliasing(upscaler))
            {
                return NO_MSAA;
            }

            return antiAliasing switch
            {
                GraphicsAntiAliasing.Msaa2 => 2,
                GraphicsAntiAliasing.Msaa4 => 4,
                GraphicsAntiAliasing.Msaa8 => 8,
                _ => NO_MSAA,
            };
        }

        /// <summary>The camera's post-process mode. URP replaces it with TAA while a temporal upscaler runs.</summary>
        public static AntialiasingMode CameraMode(GraphicsAntiAliasing antiAliasing, GraphicsUpscaler upscaler)
        {
            if (UpscalerOwnsAntiAliasing(upscaler))
            {
                return AntialiasingMode.TemporalAntiAliasing;
            }

            return antiAliasing switch
            {
                GraphicsAntiAliasing.Fxaa => AntialiasingMode.FastApproximateAntialiasing,
                GraphicsAntiAliasing.Smaa => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
                GraphicsAntiAliasing.Taa => AntialiasingMode.TemporalAntiAliasing,
                _ => AntialiasingMode.None,
            };
        }

        public static string Label(GraphicsAntiAliasing antiAliasing) => antiAliasing switch
        {
            GraphicsAntiAliasing.Fxaa => "FXAA",
            GraphicsAntiAliasing.Smaa => "SMAA",
            GraphicsAntiAliasing.Msaa2 => "MSAA 2x",
            GraphicsAntiAliasing.Msaa4 => "MSAA 4x",
            GraphicsAntiAliasing.Msaa8 => "MSAA 8x",
            GraphicsAntiAliasing.Taa => "TAA",
            _ => "Off",
        };
    }
}
