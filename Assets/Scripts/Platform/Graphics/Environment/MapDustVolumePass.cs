using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace EmpireAtWar.Platform.Graphics
{
    /// <summary>Draws the dust volume (LightMode <c>MapDustVolume</c>) into a reduced-resolution premultiplied target
    /// before transparents and publishes it as <c>_MapDustVolumeTexture</c>. The dust box's UniversalForward pass
    /// upsamples it at Transparent-430: over the decor nebula, under lasers, engine glows and fire.</summary>
    public sealed class MapDustVolumePass : ScriptableRenderPass
    {
        private const string VOLUME_PASS_NAME = "Map Dust Volume";
        private const string BLUR_HORIZONTAL_PASS_NAME = "Map Dust Volume Blur H";
        private const string BLUR_VERTICAL_PASS_NAME = "Map Dust Volume Blur V";
        private const int BLUR_HORIZONTAL_SHADER_PASS = 0;
        private const int BLUR_VERTICAL_SHADER_PASS = 1;
        private static readonly ProfilingSampler _blurSampler = new("Map Dust Volume Blur");
        private static readonly ShaderTagId _volumePassTag = new("MapDustVolume");
        private static readonly int _stepsId = Shader.PropertyToID("_MapDustSteps");
        private static readonly int _textureId = Shader.PropertyToID("_MapDustVolumeTexture");
        private static readonly int _texelSizeId = Shader.PropertyToID("_MapDustVolumeTexelSize");
        private static readonly GlobalKeyword _shipShadowsKeyword = GlobalKeyword.Create("_MAP_DUST_SHIP_SHADOWS");

        private readonly Material _blurMaterial;
        private readonly int _resolutionDivider;
        private readonly int _steps;
        private readonly bool _shipShadows;

        public MapDustVolumePass(Material blurMaterial, int resolutionDivider, int steps, bool shipShadows)
        {
            _blurMaterial = blurMaterial;
            _resolutionDivider = resolutionDivider;
            _steps = steps;
            _shipShadows = shipShadows;
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            profilingSampler = new ProfilingSampler(VOLUME_PASS_NAME);
            // Rays stop at the scene depth; the transparent-queue upsample reads it to keep hull edges clean.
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
            TextureHandle blurred = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor,
                "_MapDustVolumeBlur", false, FilterMode.Bilinear);

            using (var builder = renderGraph.AddRasterRenderPass<VolumePassData>(VOLUME_PASS_NAME, out var passData,
                       profilingSampler))
            {
                var filteringSettings = new FilteringSettings(RenderQueueRange.transparent);
                // Back to front: stacked dust boxes blend premultiplied "over", so the deeper box draws first.
                DrawingSettings drawingSettings = RenderingUtils.CreateDrawingSettings(_volumePassTag, renderingData,
                    cameraData, lightData, SortingCriteria.CommonTransparent);
                passData.Renderers = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults,
                    drawingSettings, filteringSettings));
                passData.Steps = _steps;
                // Sampled only where the main light has a shadow map this frame.
                passData.ShipShadows = _shipShadows && resources.mainShadowsTexture.IsValid();
                if (passData.ShipShadows) builder.UseTexture(resources.mainShadowsTexture);
                passData.TexelSize = new Vector4(1f / descriptor.width, 1f / descriptor.height, descriptor.width,
                    descriptor.height);
                builder.UseRendererList(passData.Renderers);
                builder.UseTexture(resources.cameraDepthTexture);
                builder.SetRenderAttachment(dust, 0, AccessFlags.Write);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (VolumePassData data, RasterGraphContext context) =>
                {
                    context.cmd.SetGlobalFloat(_stepsId, data.Steps);
                    context.cmd.SetKeyword(_shipShadowsKeyword, data.ShipShadows);
                    context.cmd.SetGlobalVector(_texelSizeId, data.TexelSize);
                    context.cmd.SetGlobalFloat(MapDustVolumeResetPass.WeightId, 1f);
                    context.cmd.DrawRendererList(data.Renderers);
                });
            }

            // Separable depth-aware blur: dust → blurred (horizontal) → dust (vertical).
            AddBlurPass(renderGraph, resources, dust, blurred, BLUR_HORIZONTAL_PASS_NAME, BLUR_HORIZONTAL_SHADER_PASS,
                false);
            // The dust box upsamples the result in the transparent queue (MapDustVolume.shader, UniversalForward).
            AddBlurPass(renderGraph, resources, blurred, dust, BLUR_VERTICAL_PASS_NAME, BLUR_VERTICAL_SHADER_PASS,
                true);
        }

        private void AddBlurPass(RenderGraph renderGraph, UniversalResourceData resources, TextureHandle source,
            TextureHandle destination, string passName, int shaderPass, bool publish)
        {
            using var builder = renderGraph.AddRasterRenderPass<BlurPassData>(passName, out var passData,
                _blurSampler);
            passData.Source = source;
            passData.Material = _blurMaterial;
            passData.ShaderPass = shaderPass;
            builder.UseTexture(source);
            builder.UseTexture(resources.cameraDepthTexture);
            builder.SetRenderAttachment(destination, 0, AccessFlags.WriteAll);
            if (publish) builder.SetGlobalTextureAfterPass(destination, _textureId);
            builder.SetRenderFunc(static (BlurPassData data, RasterGraphContext context) =>
                Blitter.BlitTexture(context.cmd, data.Source, new Vector4(1f, 1f, 0f, 0f), data.Material,
                    data.ShaderPass));
        }

        private sealed class VolumePassData
        {
            public RendererListHandle Renderers;
            public int Steps;
            public bool ShipShadows;
            public Vector4 TexelSize;
        }

        private sealed class BlurPassData
        {
            public TextureHandle Source;
            public Material Material;
            public int ShaderPass;
        }
    }
}
