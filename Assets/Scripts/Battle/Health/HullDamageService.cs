using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Battle.Health
{
    /// <summary>
    /// Uploads the shared hull damage look (ShipHullDamage.hlsl) once per battle, and the quality level whenever it
    /// changes. Per-unit damage travels in the renderer user value (UnitRenderStateComponent).
    /// </summary>
    public sealed class HullDamageService : IInitializable, ILateDisposable
    {

        private readonly HullDamageSettings _settings;

        public HullDamageService(HullDamageSettings settings)
        {
            _settings = settings;
        }

        public void Initialize()
        {
            HullDamageShaderGlobals.Upload(_settings);
            HullDamageShaderGlobals.UploadQuality(QualitySettings.GetQualityLevel());
            QualitySettings.activeQualityLevelChanged += HandleQualityChanged;
        }

        public void LateDispose()
        {
            QualitySettings.activeQualityLevelChanged -= HandleQualityChanged;
        }

        private static void HandleQualityChanged(int previousLevel, int currentLevel) => HullDamageShaderGlobals.UploadQuality(currentLevel);
    }
}
