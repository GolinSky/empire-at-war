using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace EmpireAtWar.Platform.Graphics
{
    /// <summary>Turns the dust upsample off after transparents. The weight is a global, so without this the next
    /// camera that skips <see cref="MapDustVolumePass"/> (minimap, previews) would upsample this camera's dust.</summary>
    public sealed class MapDustVolumeResetPass : ScriptableRenderPass
    {
        private const string PASS_NAME = "Map Dust Volume Reset";

        /// <summary>1 while <c>_MapDustVolumeTexture</c> holds this camera's dust; read by MapDustVolume.shader.</summary>
        public static readonly int WeightId = Shader.PropertyToID("_MapDustVolumeWeight");

        public MapDustVolumeResetPass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
            profilingSampler = new ProfilingSampler(PASS_NAME);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            using var builder = renderGraph.AddRasterRenderPass<PassData>(PASS_NAME, out _, profilingSampler);
            builder.AllowPassCulling(false);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc(static (PassData _, RasterGraphContext context) =>
                context.cmd.SetGlobalFloat(WeightId, 0f));
        }

        private sealed class PassData
        {
        }
    }
}
