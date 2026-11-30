using EmpireAtWar.Services.Audio;
using EmpireAtWar.ViewComponents.Health;
using UnityEngine;

namespace EmpireAtWar.ViewComponents.Weapon
{
    /// <summary>
    /// Seismic Charge visuals: a pulsing core during the fuse that ignites and collapses, then a white flash and a
    /// travelling wave. <see cref="shockwave"/> is the single source of the wave radius, so damage follows the ring.
    /// </summary>
    public sealed class HarmonicBombView : MonoBehaviour
    {
        private const float SHADER_RADIUS = 0.9f;
        private const float MARKER_SCALE = 4f;
        private const float IGNITED_SCALE = 8f;
        private const float COLLAPSED_SCALE = 0.4f;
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
        [Tooltip("Distortion sphere and blue fire ring; its radius curve is the damage front.")]
        [SerializeField] private ShockwaveView shockwave;
        [SerializeField] private SfxProfile detonation;
        [SerializeField] private float pulsePeriod = 0.5f;
        [Tooltip("Seconds before detonation the core starts to swell.")]
        [SerializeField] private float ignitionDuration = 0.4f;
        [Tooltip("Seconds before detonation the core shrinks to a point.")]
        [SerializeField] private float collapseDuration = 0.1f;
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
        public ShockwaveView Shockwave => shockwave;
        public bool IsBlasting => _elapsed >= 0f;
        public float VisibilityRadius => _elapsed < 0f ? 2f : WaveRadiusAt(_elapsed, _blastRadius);

        /// <summary>Wave front radius <paramref name="elapsed"/> seconds after a detonation sized for <paramref name="blastRadius"/>.</summary>
        public float WaveRadiusAt(float elapsed, float blastRadius) => shockwave.RadiusAt(elapsed, blastRadius);

        /// <summary>Seconds after detonation until the front reaches <paramref name="blastRadius"/>.</summary>
        public float WaveTravelTime(float blastRadius) => shockwave.AgeAt(blastRadius, blastRadius);

        /// <summary>Seconds from detonation until the wave has faded.</summary>
        public float WaveDuration => shockwave.Duration;

        public void ShowMarker(Vector3 position, float fuse)
        {
            _properties ??= new MaterialPropertyBlock();
            _fuse = fuse;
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
            shockwave.Play(transform.position, radius);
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

        // Deployment pulse → ignition swell → collapse to a point; the detonation flash follows.
        private void AnimateFuse()
        {
            float time = Mathf.Min(_fuseElapsed, _fuse);
            float collapseStart = _fuse - collapseDuration;
            float ignitionStart = collapseStart - ignitionDuration;
            float scale;
            float intensity;
            if (time < ignitionStart)
            {
                scale = MARKER_SCALE;
                intensity = Mathf.Lerp(1.5f, 3f, 0.5f - 0.5f * Mathf.Cos(time * 2f * Mathf.PI / pulsePeriod));
            }
            else if (time < collapseStart)
            {
                float ignition = Mathf.InverseLerp(ignitionStart, collapseStart, time);
                scale = Mathf.Lerp(MARKER_SCALE, IGNITED_SCALE, ignition);
                intensity = Mathf.Lerp(2f, 10f, ignition);
            }
            else
            {
                float collapse = Mathf.InverseLerp(collapseStart, _fuse, time);
                scale = Mathf.Lerp(IGNITED_SCALE, COLLAPSED_SCALE, collapse * collapse);
                intensity = 10f;
            }
            coreFlash.transform.localScale = Vector3.one * scale;
            SetAppearance(coreFlash, SHADER_RADIUS, 0.1f, coreColor, intensity, 1f, true);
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
