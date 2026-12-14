using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace EmpireAtWar.Platform.Graphics
{
    /// <summary>Draws the dust volume (LightMode <c>MapDustVolume</c>) into a reduced-resolution premultiplied target,
    /// then upsamples it over the camera color with depth-aware edges. Runs before transparents, so lasers, engine
    /// glows and fire draw over the dust.</summary>
    public sealed class MapDustVolumePass : ScriptableRenderPass
    {
        private const string VOLUME_PASS_NAME = "Map Dust Volume";
        private const string COMPOSITE_PASS_NAME = "Map Dust Volume Composite";
        private static readonly ShaderTagId _volumePassTag = new("MapDustVolume");
        private static readonly int _stepsId = Shader.PropertyToID("_MapDustSteps");

        private readonly Material _compositeMaterial;
        private readonly int _resolutionDivider;
        private readonly int _steps;

        public MapDustVolumePass(Material compositeMaterial, int resolutionDivider, int steps)
        {
            _compositeMaterial = compositeMaterial;
            _resolutionDivider = resolutionDivider;
            _steps = steps;
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            profilingSampler = new ProfilingSampler(VOLUME_PASS_NAME);
            // Rays stop at the scene depth; the composite reads it to keep hull edges clean.
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            if (!resources.cameraDepthTexture.IsValid()) return;

            var cameraData = frameData.Get<UniversalCameraData>();
            var renderingData = frameData.Get<UniversalRenderingData>();
            var lightData = frameData.Get<UniversalLightData>();

            RenderTextureDescriptor descriptor = cameraData.cameraTargetDescriptor;
            descriptor.msaaSamples = 1;
            descriptor.depthStencilFormat = GraphicsFormat.None;
            descriptor.graphicsFormat = GraphicsFormat.R16G16B16A16_SFloat;
            descriptor.width = Mathf.Max(1, descriptor.width / _resolutionDivider);
            descriptor.height = Mathf.Max(1, descriptor.height / _resolutionDivider);
            TextureHandle dust = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor,
                "_MapDustVolume", true, FilterMode.Bilinear);

            using (var builder = renderGraph.AddRasterRenderPass<VolumePassData>(VOLUME_PASS_NAME, out var passData,
                       profilingSampler))
            {
                var filteringSettings = new FilteringSettings(RenderQueueRange.transparent);
                DrawingSettings drawingSettings = RenderingUtils.CreateDrawingSettings(_volumePassTag, renderingData,
                    cameraData, lightData, SortingCriteria.None);
                passData.Renderers = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults,
                    drawingSettings, filteringSettings));
                passData.Steps = _steps;
                builder.UseRendererList(passData.Renderers);
                builder.UseTexture(resources.cameraDepthTexture);
                builder.SetRenderAttachment(dust, 0, AccessFlags.Write);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (VolumePassData data, RasterGraphContext context) =>
                {
                    context.cmd.SetGlobalFloat(_stepsId, data.Steps);
                    context.cmd.DrawRendererList(data.Renderers);
                });
            }

            using (var builder = renderGraph.AddRasterRenderPass<CompositePassData>(COMPOSITE_PASS_NAME,
                       out var passData, profilingSampler))
            {
                passData.Source = dust;
                passData.Material = _compositeMaterial;
                builder.UseTexture(dust);
                builder.UseTexture(resources.cameraDepthTexture);
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (CompositePassData data, RasterGraphContext context) =>
                    Blitter.BlitTexture(context.cmd, data.Source, new Vector4(1f, 1f, 0f, 0f), data.Material, 0));
            }
        }

        private sealed class VolumePassData
        {
            public RendererListHandle Renderers;
            public int Steps;
        }

        private sealed class CompositePassData
        {
            public TextureHandle Source;
            public Material Material;
        }
    }
}
