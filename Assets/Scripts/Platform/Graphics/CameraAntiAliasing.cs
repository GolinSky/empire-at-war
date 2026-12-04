using System;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Camera;
using EmpireAtWar.Platform.Settings;
using UnityEngine.Rendering.Universal;

namespace EmpireAtWar.Platform.Graphics
{
    /// <summary>Applies the saved anti-aliasing choice to the battle camera. The pipeline's MSAA sample count is set by
    /// <see cref="GraphicsSettingsApplier"/>; the camera must also allow MSAA and pick its post-process mode.</summary>
    public sealed class CameraAntiAliasing : IInitializable, IDisposable
    {
        private readonly ICameraService _camera;
        private readonly ISettingsService _settings;
        private UniversalAdditionalCameraData _cameraData;

        public CameraAntiAliasing(ICameraService camera, ISettingsService settings)
        {
            _camera = camera;
            _settings = settings;
        }

        public void Initialize()
        {
            _cameraData = _camera.SceneCamera.GetUniversalAdditionalCameraData();
            _settings.SavedChanged += Apply;
            Apply();
        }

        public void Dispose()
        {
            _settings.SavedChanged -= Apply;
        }

        private void Apply()
        {
            GraphicsSettingsData graphics = _settings.Saved.Graphics;
            _camera.SceneCamera.allowMSAA =
                GraphicsAntiAliasingRules.MsaaSamples(graphics.AntiAliasing, graphics.Upscaler) > 1;
            _cameraData.antialiasing = GraphicsAntiAliasingRules.CameraMode(graphics.AntiAliasing, graphics.Upscaler);
            _cameraData.antialiasingQuality = AntialiasingQuality.High;
        }
    }
}
