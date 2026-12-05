using UnityEngine;

namespace EmpireAtWar.Battle.Health
{
    /// <summary>
    /// Writes the per-wreck values of the EmpireAtWar/Ship Wreck shader. The shader animates the wreck from
    /// these values alone, so they are written once per spawn.
    /// </summary>
    public static class WreckMaterialProperties
    {
        // Past the end of any mesh: puts unused cut slots out of reach.
        public const float NO_CUT = 1000000f;

        private static readonly int AXIS_ID = Shader.PropertyToID("_WreckAxis");
        private static readonly int CENTER_ID = Shader.PropertyToID("_WreckCenter");
        private static readonly int CUTS_ID = Shader.PropertyToID("_WreckCuts");
        private static readonly int AXIS_RANGE_ID = Shader.PropertyToID("_WreckAxisRange");
        private static readonly int SEED_ID = Shader.PropertyToID("_WreckSeed");
        private static readonly int START_TIME_ID = Shader.PropertyToID("_WreckStartTime");
        private static readonly int LIFETIME_ID = Shader.PropertyToID("_WreckLifetime");
        private static readonly int DISSOLVE_DURATION_ID = Shader.PropertyToID("_WreckDissolveDuration");
        private static readonly int SEPARATION_SPEED_ID = Shader.PropertyToID("_WreckSeparationSpeed");
        private static readonly int TILT_SPEED_ID = Shader.PropertyToID("_WreckTiltSpeed");
        private static readonly int SINK_SPEED_ID = Shader.PropertyToID("_WreckSinkSpeed");
        private static readonly int GLOW_DURATION_ID = Shader.PropertyToID("_WreckGlowDuration");
        private static readonly int TORN_EDGE_WIDTH_ID = Shader.PropertyToID("_WreckTornEdgeWidth");
        private static readonly int HEAT_COLOR_ID = Shader.PropertyToID("_WreckHeatColor");
        private static readonly int DISSOLVE_EDGE_COLOR_ID = Shader.PropertyToID("_WreckDissolveEdgeColor");
        private static readonly int DISSOLVE_EDGE_WIDTH_ID = Shader.PropertyToID("_WreckDissolveEdgeWidth");
        private static readonly int DISSOLVE_NOISE_SCALE_ID = Shader.PropertyToID("_WreckDissolveNoiseScale");

        /// <summary>
        /// The cut frame, all world space: unit axis, center, sorted cut positions along the axis relative to the
        /// center (unused = <see cref="NO_CUT"/>) and the axis range (min, max) the parts lie in.
        /// </summary>
        public static void SetCutFrame(Material material, Vector3 axis, Vector3 center, Vector4 cuts,
            float axisMin, float axisMax, float seed)
        {
            material.SetVector(AXIS_ID, axis);
            material.SetVector(CENTER_ID, center);
            material.SetVector(CUTS_ID, cuts);
            material.SetVector(AXIS_RANGE_ID, new Vector4(axisMin, axisMax, 0f, 0f));
            material.SetFloat(SEED_ID, seed);
        }

        /// <summary>Start time (the shader's _Time.y clock), timing, motion and look of one wreck.</summary>
        public static void SetTimingAndLook(Material material, float startTime, UnitWreckData data)
        {
            material.SetFloat(START_TIME_ID, startTime);
            material.SetFloat(LIFETIME_ID, data.Lifetime);
            material.SetFloat(DISSOLVE_DURATION_ID, data.DissolveDuration);
            material.SetFloat(SEPARATION_SPEED_ID, data.SeparationSpeed);
            material.SetFloat(TILT_SPEED_ID, data.TiltSpeed);
            material.SetFloat(SINK_SPEED_ID, data.SinkSpeed);
            material.SetFloat(GLOW_DURATION_ID, data.GlowDuration);
            material.SetFloat(TORN_EDGE_WIDTH_ID, data.TornEdgeWidth);
            material.SetColor(HEAT_COLOR_ID, data.HeatColor);
            material.SetColor(DISSOLVE_EDGE_COLOR_ID, data.DissolveEdgeColor);
            material.SetFloat(DISSOLVE_EDGE_WIDTH_ID, data.DissolveEdgeWidth);
            material.SetFloat(DISSOLVE_NOISE_SCALE_ID, data.DissolveNoiseScale);
        }
    }
}
