using UnityEngine;

namespace EmpireAtWar.Battle.Health
{
    /// <summary>
    /// An expanding refraction sphere around a destroyed unit, drawn by <see cref="ShockwaveRefractionFeature"/>,
    /// with a flat fire ring on its equator. Both share one progress value.
    /// </summary>
    public sealed class ShockwaveVfx : MonoBehaviour
    {
        private static readonly int _progressId = Shader.PropertyToID("_Progress");
        // The fire ring is this much wider than the sphere.
        private const float FIRE_RING_SCALE = 1.15f;

        [SerializeField] private MeshRenderer sphere;
        [Tooltip("Flat XZ fire ring; a child of this object, so it grows with the sphere.")]
        [SerializeField] private MeshRenderer fireRing;
        [SerializeField, Min(0.01f)] private float duration = 2.4f;
        [Tooltip("Sphere radius when the wave forms, as a multiple of the hull radius.")]
        [SerializeField, Min(0f)] private float startRadius = 0.3f;
        [Tooltip("Sphere radius when the wave fades out, as a multiple of the hull radius.")]
        [SerializeField, Min(0f)] private float endRadius = 2.5f;
        [Tooltip("Farthest the wave travels past the hull, in world units, so dreadnoughts don't get map-sized waves.")]
        [SerializeField, Min(0f)] private float maxReachPastHull = 250f;
        [Tooltip("Ease-out strength: radius = 1 - (1 - t)^power. 2 bursts out then slows; higher covers more ground early and crawls at the end.")]
        [SerializeField, Min(1f)] private float easePower = 2f;

        private MaterialPropertyBlock _block;
        private float _hullRadius;
        private float _age;
        private bool _isOnScreen;

        /// <summary>Shockwaves inside the battle camera's view; the renderer feature copies the frame only while this is above zero.</summary>
        public static int OnScreenCount { get; private set; }

        public bool IsAlive => _age < duration;
        public bool IsRefracting => gameObject.activeInHierarchy && sphere.enabled;

        /// <summary>Seconds from <see cref="Play"/> until the wave fades out.</summary>
        public float Duration => duration;

        /// <summary>World bounds of the sphere and the wider fire ring at the current size.</summary>
        public Bounds Bounds => new Bounds(transform.position, transform.localScale * FIRE_RING_SCALE);

        private void OnDisable()
        {
            SetOnScreen(false);
        }

        /// <summary>Hides the sphere and fire ring; a hidden sphere is culled, so the refraction pass skips it.</summary>
        public void SetVisible(bool visible)
        {
            sphere.forceRenderingOff = !visible;
            fireRing.forceRenderingOff = !visible;
        }

        /// <summary>Sphere radius <paramref name="age"/> seconds after a wave around a hull of <paramref name="hullRadius"/> starts.</summary>
        public float RadiusAt(float age, float hullRadius)
        {
            float progress = Mathf.Clamp01(age / duration);
            // Ease-out: the wave bursts out fast, then slows as it spreads.
            float eased = 1f - Mathf.Pow(1f - progress, easePower);
            return Mathf.Lerp(hullRadius * startRadius, FinalRadius(hullRadius), eased);
        }

        /// <summary>Seconds until the sphere reaches <paramref name="radius"/>; <see cref="Duration"/> if it never does.</summary>
        public float AgeAt(float radius, float hullRadius)
        {
            float eased = Mathf.InverseLerp(hullRadius * startRadius, FinalRadius(hullRadius), radius);
            return (1f - Mathf.Pow(1f - eased, 1f / easePower)) * duration;
        }

        private float FinalRadius(float hullRadius) =>
            hullRadius + Mathf.Min(hullRadius * (endRadius - 1f), maxReachPastHull);

        public void SetOnScreen(bool onScreen)
        {
            if (_isOnScreen == onScreen) return;
            _isOnScreen = onScreen;
            OnScreenCount += onScreen ? 1 : -1;
        }

        public void ShowBuildup(float radius, float progress)
        {
            _block ??= new MaterialPropertyBlock();
            transform.localScale = Vector3.one * (radius * 2f);
            _block.SetFloat(_progressId, progress);
            sphere.SetPropertyBlock(_block);
            sphere.enabled = true;
            fireRing.enabled = false;
            gameObject.SetActive(true);
        }

        public void Play(Vector3 center, float hullRadius, bool showRefraction = true)
        {
            _block ??= new MaterialPropertyBlock();
            _hullRadius = hullRadius;
            _age = 0f;
            transform.SetPositionAndRotation(center, Quaternion.identity);
            sphere.enabled = showRefraction;
            fireRing.enabled = true;
            if (!showRefraction) SetOnScreen(false);
            gameObject.SetActive(true);
            Apply();
        }

        public void Advance(float deltaTime)
        {
            _age += deltaTime;
            Apply();
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }

        private void Apply()
        {
            float progress = Mathf.Clamp01(_age / duration);
            float radius = RadiusAt(_age, _hullRadius);
            // The unit sphere mesh has radius 0.5.
            transform.localScale = Vector3.one * (radius * 2f);
            _block.SetFloat(_progressId, progress);
            sphere.SetPropertyBlock(_block);
            fireRing.SetPropertyBlock(_block);
        }
    }
}
