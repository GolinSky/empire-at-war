using EmpireAtWar.Battle.Map;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EmpireAtWar.Platform.Graphics
{
    /// <summary>Volumetric map dust clouds: raymarches the <c>MapDustVolume</c> pass of the battle's dust box at reduced
    /// resolution and upsamples it over the camera color. Resolution and step count are per renderer asset, so
    /// cheaper quality tiers render the same dust with fewer pixels and steps.</summary>
    public sealed class MapDustVolumeFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader compositeShader;
        [SerializeField, Range(2, 4), Tooltip("Screen resolution divider of the dust target (2 = half, 4 = quarter).")]
        private int resolutionDivider = 2;
        [SerializeField, Range(4, 48), Tooltip("Ray steps through the dust slab.")]
        private int steps = 20;

        private Material _compositeMaterial;
        private MapDustVolumePass _pass;

        public override void Create()
        {
            _compositeMaterial = CoreUtils.CreateEngineMaterial(compositeShader);
            _pass = new MapDustVolumePass(_compositeMaterial, resolutionDivider, steps);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            // Only battles have a dust volume; post-process-less cameras (minimap, previews) never show it.
            CameraType cameraType = renderingData.cameraData.cameraType;
            if (MapSpaceDust.ActiveVolumeCount == 0 || !renderingData.cameraData.postProcessEnabled ||
                cameraType == CameraType.Preview || cameraType == CameraType.Reflection ||
                UniversalRenderer.IsOffscreenDepthTexture(ref renderingData.cameraData))
                return;

            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_compositeMaterial);
        }
    }
}
