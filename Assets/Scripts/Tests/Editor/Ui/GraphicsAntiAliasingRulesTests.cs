using EmpireAtWar.Platform.Graphics;
using EmpireAtWar.Platform.Settings;
using NUnit.Framework;
using UnityEngine.Rendering.Universal;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ui")]
    public sealed class GraphicsAntiAliasingRulesTests
    {
        [TestCase(GraphicsUpscaler.Stp)]
        [TestCase(GraphicsUpscaler.Dlss)]
        [TestCase(GraphicsUpscaler.Fsr3)]
        public void TemporalUpscaler_ForcesTaaPathAndNoMsaa(GraphicsUpscaler upscaler)
        {
            foreach (GraphicsAntiAliasing choice in System.Enum.GetValues(typeof(GraphicsAntiAliasing)))
            {
                Assert.That(GraphicsAntiAliasingRules.UpscalerOwnsAntiAliasing(upscaler), Is.True);
                Assert.That(GraphicsAntiAliasingRules.MsaaSamples(choice, upscaler), Is.EqualTo(1), choice.ToString());
                Assert.That(GraphicsAntiAliasingRules.CameraMode(choice, upscaler),
                    Is.EqualTo(AntialiasingMode.TemporalAntiAliasing), choice.ToString());
            }
        }

        [TestCase(GraphicsUpscaler.Bilinear)]
        [TestCase(GraphicsUpscaler.Fsr1)]
        public void SpatialUpscaler_UsesSavedChoice(GraphicsUpscaler upscaler)
        {
            Assert.That(GraphicsAntiAliasingRules.UpscalerOwnsAntiAliasing(upscaler), Is.False);
            Assert.That(GraphicsAntiAliasingRules.MsaaSamples(GraphicsAntiAliasing.Msaa4, upscaler), Is.EqualTo(4));
            Assert.That(GraphicsAntiAliasingRules.CameraMode(GraphicsAntiAliasing.Smaa, upscaler),
                Is.EqualTo(AntialiasingMode.SubpixelMorphologicalAntiAliasing));
        }

        [Test]
        public void MsaaAndTaa_NeverCombine()
        {
            foreach (GraphicsUpscaler upscaler in System.Enum.GetValues(typeof(GraphicsUpscaler)))
            {
                foreach (GraphicsAntiAliasing choice in System.Enum.GetValues(typeof(GraphicsAntiAliasing)))
                {
                    bool msaa = GraphicsAntiAliasingRules.MsaaSamples(choice, upscaler) > 1;
                    bool taa = GraphicsAntiAliasingRules.CameraMode(choice, upscaler) == AntialiasingMode.TemporalAntiAliasing;
                    Assert.That(msaa && taa, Is.False, $"{upscaler} + {choice}");
                }
            }
        }

        [Test]
        public void MsaaChoices_LeaveCameraPostProcessOff()
        {
            Assert.That(GraphicsAntiAliasingRules.CameraMode(GraphicsAntiAliasing.Msaa8, GraphicsUpscaler.Bilinear),
                Is.EqualTo(AntialiasingMode.None));
        }
    }
}
