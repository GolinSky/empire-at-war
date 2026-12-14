using EmpireAtWar.Battle.Map;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EmpireAtWar.Platform.Graphics
{
    /// <summary>Volumetric map dust clouds: raymarches the <c>MapDustVolume</c> pass of the battle's dust box at reduced
    /// resolution; the box itself upsamples the result in the transparent queue, after the decor nebula. Resolution
    /// and step count are per renderer asset, so cheaper quality tiers render the same dust with fewer pixels and
    /// steps.</summary>
    public sealed class MapDustVolumeFeature : ScriptableRendererFeature
    {
        [SerializeField, Tooltip("Hidden/EmpireAtWar/MapDustVolumeBlur: hides the per-pixel ray jitter.")]
        private Shader blurShader;
        [SerializeField, Range(2, 4), Tooltip("Screen resolution divider of the dust target (2 = half, 4 = quarter).")]
        private int resolutionDivider = 2;
        [SerializeField, Range(4, 48), Tooltip("Ray steps through the dust slab.")]
        private int steps = 20;
        [SerializeField, Tooltip("Hulls cast sun shadows into the dust (one shadow-map sample per lit ray step).")]
        private bool shipShadows;

        private Material _blurMaterial;
        private MapDustVolumePass _pass;
        private MapDustVolumeResetPass _resetPass;

        public override void Create()
        {
            _blurMaterial = CoreUtils.CreateEngineMaterial(blurShader);
            _pass = new MapDustVolumePass(_blurMaterial, resolutionDivider, steps, shipShadows);
            _resetPass = new MapDustVolumeResetPass();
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
            renderer.EnqueuePass(_resetPass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_blurMaterial);
        }
    }
}
