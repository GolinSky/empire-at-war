using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EmpireAtWar.Platform.Graphics
{
    /// <summary>Sun light shafts through map dust, asteroid haze and hazard clouds. Only on the High Fidelity renderer
    /// (High Fidelity, Ultra, Cinematic): it adds a quarter-resolution dust pass and a 32-tap smear every frame.</summary>
    public sealed class DustLightShaftsFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader shader;
        [SerializeField, Range(0f, 4f)] private float intensity = 1.2f;
        [SerializeField, Range(0.05f, 1f), Tooltip("Shaft length in screen heights.")]
        private float length = 0.35f;
        [SerializeField, Range(0.8f, 1f), Tooltip("Weight kept per sample along the shaft.")]
        private float decay = 0.96f;

        private Material _material;
        private DustLightShaftsPass _pass;

        public override void Create()
        {
            _material = CoreUtils.CreateEngineMaterial(shader);
            _pass = new DustLightShaftsPass(_material, length, decay, intensity);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            // Post-process-less cameras (minimap, previews) never show shafts.
            CameraType cameraType = renderingData.cameraData.cameraType;
            if (!renderingData.cameraData.postProcessEnabled || cameraType == CameraType.Preview ||
                cameraType == CameraType.Reflection ||
                UniversalRenderer.IsOffscreenDepthTexture(ref renderingData.cameraData))
                return;

            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_material);
        }
    }
}
