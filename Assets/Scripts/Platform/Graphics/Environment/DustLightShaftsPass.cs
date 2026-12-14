using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace EmpireAtWar.Platform.Graphics
{
    /// <summary>Draws sun-lit dust (LightMode <c>DustLightShafts</c>) at quarter resolution, smears it toward the sun
    /// and adds the shafts over the camera color before post-processing, so bloom and grading apply to them.</summary>
    public sealed class DustLightShaftsPass : ScriptableRenderPass
    {
        private const string DUST_PASS_NAME = "Dust Light Shafts Source";
        private const string SMEAR_PASS_NAME = "Dust Light Shafts Smear";
        private const string COMPOSITE_PASS_NAME = "Dust Light Shafts Composite";
        private const int SMEAR_SHADER_PASS = 0;
        private const int COMPOSITE_SHADER_PASS = 1;
        private const int RESOLUTION_DIVIDER = 4;
        private static readonly ShaderTagId _dustPassTag = new("DustLightShafts");
        private static readonly int _sunClipId = Shader.PropertyToID("_ShaftSunClip");
        private static readonly int _parametersId = Shader.PropertyToID("_ShaftParameters");

        private readonly Material _material;
        private readonly float _length;
        private readonly float _decay;
        private readonly float _intensity;

        public DustLightShaftsPass(Material material, float length, float decay, float intensity)
        {
            _material = material;
            _length = length;
            _decay = decay;
            _intensity = intensity;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            profilingSampler = new ProfilingSampler(COMPOSITE_PASS_NAME);
            // Dust is hidden behind hulls by comparing against the scene depth texture.
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            var cameraData = frameData.Get<UniversalCameraData>();
            var renderingData = frameData.Get<UniversalRenderingData>();
            var lightData = frameData.Get<UniversalLightData>();
            if (lightData.mainLightIndex < 0 || !resources.cameraDepthTexture.IsValid()) return;

            // The light shines along its forward axis; the shafts point back toward the sun.
            Vector3 toSun = -(Vector3)renderingData.cullResults.visibleLights[lightData.mainLightIndex]
                .localToWorldMatrix.GetColumn(2);
            Vector4 sunClip = cameraData.GetProjectionMatrix() * (cameraData.GetViewMatrix() *
                new Vector4(toSun.x, toSun.y, toSun.z, 0f));

            RenderTextureDescriptor descriptor = cameraData.cameraTargetDescriptor;
            descriptor.msaaSamples = 1;
            descriptor.depthStencilFormat = GraphicsFormat.None;
            descriptor.graphicsFormat = GraphicsFormat.B10G11R11_UFloatPack32;
            descriptor.width = Mathf.Max(1, descriptor.width / RESOLUTION_DIVIDER);
            descriptor.height = Mathf.Max(1, descriptor.height / RESOLUTION_DIVIDER);
            _material.SetVector(_sunClipId, sunClip);
            _material.SetVector(_parametersId,
                new Vector4(_length, _decay, _intensity, descriptor.width / (float)descriptor.height));

            TextureHandle dust = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor,
                "_DustLightShaftsSource", true, FilterMode.Bilinear);
            TextureHandle shafts = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor,
                "_DustLightShafts", false, FilterMode.Bilinear);

            using (var builder = renderGraph.AddRasterRenderPass<DustPassData>(DUST_PASS_NAME, out var passData,
                       profilingSampler))
            {
                var filteringSettings = new FilteringSettings(RenderQueueRange.transparent);
                DrawingSettings drawingSettings = RenderingUtils.CreateDrawingSettings(_dustPassTag, renderingData,
                    cameraData, lightData, SortingCriteria.None);
                passData.Renderers = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults,
                    drawingSettings, filteringSettings));
                builder.UseRendererList(passData.Renderers);
                builder.UseTexture(resources.cameraDepthTexture);
                builder.SetRenderAttachment(dust, 0, AccessFlags.Write);
                builder.SetRenderFunc(static (DustPassData data, RasterGraphContext context) =>
                    context.cmd.DrawRendererList(data.Renderers));
            }

            using (var builder = renderGraph.AddRasterRenderPass<BlitPassData>(SMEAR_PASS_NAME, out var passData,
                       profilingSampler))
            {
                passData.Source = dust;
                passData.Material = _material;
                passData.ShaderPass = SMEAR_SHADER_PASS;
                builder.UseTexture(dust);
                builder.SetRenderAttachment(shafts, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (BlitPassData data, RasterGraphContext context) => Blit(data, context));
            }

            using (var builder = renderGraph.AddRasterRenderPass<BlitPassData>(COMPOSITE_PASS_NAME, out var passData,
                       profilingSampler))
            {
                passData.Source = shafts;
                passData.Material = _material;
                passData.ShaderPass = COMPOSITE_SHADER_PASS;
                builder.UseTexture(shafts);
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (BlitPassData data, RasterGraphContext context) => Blit(data, context));
            }
        }

        private static void Blit(BlitPassData data, RasterGraphContext context)
        {
            Blitter.BlitTexture(context.cmd, data.Source, new Vector4(1f, 1f, 0f, 0f), data.Material,
                data.ShaderPass);
        }

        private sealed class DustPassData
        {
            public RendererListHandle Renderers;
        }

        private sealed class BlitPassData
        {
            public TextureHandle Source;
            public Material Material;
            public int ShaderPass;
        }
    }
}
