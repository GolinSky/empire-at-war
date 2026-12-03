using EmpireAtWar.Battle.Health;
using EmpireAtWar.Services.Audio;
using UnityEngine;

namespace EmpireAtWar.ViewComponents.Weapon
{
    /// <summary>
    /// Seismic Charge visuals: a pulsing marker, a refractive sphere that expands and implodes, then a planar wave.
    /// <see cref="shockwave"/> supplies the wave radius curve so damage follows the leading edge.
    /// </summary>
    public sealed class HarmonicBombVfx : MonoBehaviour
    {
        private const float SHADER_RADIUS = 0.9f;
        private const float MARKER_SCALE = 4f;
        private const float BUILDUP_RADIUS_FRACTION = 0.18f;
        private const float BUILDUP_POINT_RADIUS = 0.2f;
        private static readonly int RADIUS_ID = Shader.PropertyToID("_Radius");
        private static readonly int WIDTH_ID = Shader.PropertyToID("_Width");
        private static readonly int COLOR_ID = Shader.PropertyToID("_Color");
        private static readonly int INTENSITY_ID = Shader.PropertyToID("_Intensity");
        private static readonly int OPACITY_ID = Shader.PropertyToID("_Opacity");
        private static readonly int CORE_ID = Shader.PropertyToID("_Core");
        private static readonly int EDGE_NOISE_ID = Shader.PropertyToID("_EdgeNoise");

        [SerializeField] private MeshRenderer coreFlash;
        [Tooltip("Thin cyan leading edge of the wave.")]
        [SerializeField] private MeshRenderer shockwaveRing;
        [Tooltip("Refraction sphere for the fuse and a blue fire ring for the damage wave.")]
        [SerializeField] private ShockwaveVfx shockwave;
        [SerializeField] private SfxProfile detonation;
        [SerializeField] private float pulsePeriod = 0.5f;
        [SerializeField, Min(0.01f)] private float ignitionDuration = 0.2f;
        [SerializeField, Min(0f)] private float holdDuration = 0.4f;
        [SerializeField, Min(0.01f)] private float collapseDuration = 0.15f;
        [SerializeField] private float flashDuration = 0.15f;
        [SerializeField] private Color coreColor = new Color(0.91f, 1f, 1f);
        [SerializeField] private Color ringColor = new Color(0.263f, 0.875f, 1f);

        private MaterialPropertyBlock _properties;
        private float _fuse;
        private float _fuseElapsed;
        private float _elapsed;
        private float _blastRadius;
        private float _visualRadius;
        private float _travelTime;

        public SfxProfile Detonation => detonation;
        public ShockwaveVfx Shockwave => shockwave;
        public float VisibilityRadius => _elapsed >= 0f ? WaveRadiusAt(_elapsed, _blastRadius)
            : shockwave.IsRefracting ? shockwave.transform.localScale.x * 0.5f : 2f;

        /// <summary>Wave front radius <paramref name="elapsed"/> seconds after a detonation sized for <paramref name="blastRadius"/>.</summary>
        public float WaveRadiusAt(float elapsed, float blastRadius) => shockwave.RadiusAt(elapsed, blastRadius);

        /// <summary>Seconds after detonation until the front reaches <paramref name="blastRadius"/>.</summary>
        public float WaveTravelTime(float blastRadius) => shockwave.AgeAt(blastRadius, blastRadius);

        /// <summary>Seconds from detonation until the wave has faded.</summary>
        public float WaveDuration => shockwave.Duration;

        public void ShowMarker(Vector3 position, float fuse, float radius)
        {
            _properties ??= new MaterialPropertyBlock();
            _fuse = fuse;
            _blastRadius = radius;
            _fuseElapsed = 0f;
            _elapsed = -1f;
            transform.SetPositionAndRotation(position, Quaternion.identity);
            transform.localScale = Vector3.one;
            coreFlash.enabled = true;
            shockwaveRing.enabled = false;
            shockwave.Hide();
            gameObject.SetActive(true);
            AnimateFuse();
        }

        public void BeginBlast(float radius)
        {
            _elapsed = 0f;
            _blastRadius = radius;
            _visualRadius = WaveRadiusAt(WaveDuration, radius);
            _travelTime = WaveTravelTime(radius);
            shockwaveRing.transform.localScale = Vector3.one * (2f * _visualRadius / SHADER_RADIUS);
            shockwave.Play(transform.position, radius, showRefraction: false);
            AnimateBlast();
        }

        public void SetVisible(bool visible)
        {
            coreFlash.forceRenderingOff = !visible;
            shockwaveRing.forceRenderingOff = !visible;
            shockwave.SetVisible(visible);
        }

        /// <returns>True once the wave has faded and the view can return to its pool.</returns>
        public bool Advance(float deltaTime)
        {
            if (_elapsed < 0f)
            {
                _fuseElapsed += deltaTime;
                AnimateFuse();
                return false;
            }
            _elapsed += deltaTime;
            shockwave.Advance(deltaTime);
            AnimateBlast();
            return _elapsed >= WaveDuration;
        }

        private void AnimateFuse()
        {
            float time = Mathf.Min(_fuseElapsed, _fuse);
            float buildupDuration = ignitionDuration + holdDuration + collapseDuration;
            float buildupTime = buildupDuration - (_fuse - time);
            coreFlash.enabled = buildupTime < 0f;
            if (coreFlash.enabled)
            {
                coreFlash.transform.localScale = Vector3.one * MARKER_SCALE;
                float intensity = Mathf.Lerp(1.5f, 3f, 0.5f - 0.5f * Mathf.Cos(time * 2f * Mathf.PI / pulsePeriod));
                SetAppearance(coreFlash, SHADER_RADIUS, 0.1f, coreColor, intensity, 1f, true);
                return;
            }

            float peakRadius = _blastRadius * BUILDUP_RADIUS_FRACTION;
            float pointRadius = Mathf.Min(BUILDUP_POINT_RADIUS, peakRadius);
            if (buildupTime < ignitionDuration)
            {
                float ignition = buildupTime / ignitionDuration;
                float remaining = 1f - ignition;
                float swell = 1f - remaining * remaining * remaining;
                shockwave.ShowBuildup(Mathf.Lerp(pointRadius, peakRadius, swell), ignition * 0.2f);
            }
            else
            {
                float collapse = Mathf.InverseLerp(ignitionDuration + holdDuration, buildupDuration, buildupTime);
                float radius = Mathf.Lerp(peakRadius, pointRadius, collapse * collapse * collapse);
                shockwave.ShowBuildup(radius, Mathf.Lerp(0.2f, 1f, collapse));
            }
        }

        private void AnimateBlast()
        {
            float flash = Mathf.Clamp01(_elapsed / flashDuration);
            coreFlash.enabled = flash < 1f;
            coreFlash.transform.localScale = Vector3.one * Mathf.Lerp(MARKER_SCALE, _blastRadius * 0.28f, flash);
            SetAppearance(coreFlash, SHADER_RADIUS, 0.1f, coreColor, 10f, (1f - flash) * (1f - flash), true);

            // The cyan edge sits on the damage front; it fades only after the front has passed the blast radius.
            float front = WaveRadiusAt(_elapsed, _blastRadius);
            float progress = Mathf.Clamp01(_elapsed / WaveDuration);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_travelTime, WaveDuration, _elapsed));
            shockwaveRing.enabled = _elapsed < WaveDuration;
            SetAppearance(shockwaveRing, SHADER_RADIUS * front / _visualRadius,
                Mathf.Lerp(0.065f, 0.012f, progress), ringColor, 5f, fade, false);
        }

        private void SetAppearance(MeshRenderer target, float radius, float width, Color color,
            float intensity, float opacity, bool core)
        {
            _properties.Clear();
            _properties.SetFloat(RADIUS_ID, radius);
            _properties.SetFloat(WIDTH_ID, width);
            _properties.SetColor(COLOR_ID, color);
            _properties.SetFloat(INTENSITY_ID, intensity);
            _properties.SetFloat(OPACITY_ID, opacity);
            _properties.SetFloat(CORE_ID, core ? 1f : 0f);
            _properties.SetFloat(EDGE_NOISE_ID, core ? 0f : 0.15f);
            target.SetPropertyBlock(_properties);
        }
    }
}
