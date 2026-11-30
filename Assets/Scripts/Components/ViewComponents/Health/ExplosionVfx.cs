using System.Collections.Generic;
using EmpireAtWar.Components.Ship.Health;
using UnityEngine;

namespace EmpireAtWar.ViewComponents.Health
{
    public sealed class ExplosionVfx : MonoBehaviour
    {
        [SerializeField] private ParticleSystem particles;
        [SerializeField] private Renderer[] renderers;

        [SerializeField] private ParticleSystem[] sustainedEmitters = System.Array.Empty<ParticleSystem>();
        [Header("Distance detail")]
        [Tooltip("Sustained emitters that thin out when the effect is small on screen.")]
        [SerializeField] private ParticleSystem[] fireEmitters = System.Array.Empty<ParticleSystem>();
        [Tooltip("Sustained emitters that thin out when the effect is large on screen.")]
        [SerializeField] private ParticleSystem[] smokeEmitters = System.Array.Empty<ParticleSystem>();

        [Header("Hardpoint types")]
        [SerializeField] private TypeEffect[] typeEffects = System.Array.Empty<TypeEffect>();

        // Share of the authored fire rate kept when far, and of the smoke rate kept when close.
        private const float FAR_FIRE_RATE = 0.35f;
        private const float CLOSE_SMOKE_RATE = 0.6f;

        private bool _emitting = true;
        private float[] _fireRates;
        private float[] _smokeRates;
        private bool _isCloseDetail;

        public IReadOnlyList<Renderer> Renderers => renderers;
        public float StartSize => particles.main.startSize.constant;
        public bool HasSustainedEmission => sustainedEmitters.Length > 0;

        public void SetSustainedEmission(bool enabled)
        {
            if (_emitting == enabled) return;
            _emitting = enabled;
            foreach (ParticleSystem emitter in sustainedEmitters)
            {
                var emission = emitter.emission;
                emission.enabled = enabled;
            }
        }

        /// <summary>Close: full fire under thinner smoke. Far: full smoke over a little fire.</summary>
        public void SetCloseDetail(bool isClose)
        {
            if (_fireRates == null)
            {
                _fireRates = ReadRates(fireEmitters);
                _smokeRates = ReadRates(smokeEmitters);
            }
            else if (_isCloseDetail == isClose) return;

            _isCloseDetail = isClose;
            ScaleRates(fireEmitters, _fireRates, isClose ? 1f : FAR_FIRE_RATE);
            ScaleRates(smokeEmitters, _smokeRates, isClose ? CLOSE_SMOKE_RATE : 1f);
        }

        /// <summary>
        /// Turns on the extra emitters of this hardpoint type and returns its size multiplier; 1 when the prefab
        /// has no entry for the type.
        /// </summary>
        public float ShowHardPointType(HardPointType type)
        {
            float sizeMultiplier = 1f;
            foreach (TypeEffect effect in typeEffects)
            {
                bool matches = effect.type == type;
                if (effect.extras != null) effect.extras.SetActive(matches);
                if (matches) sizeMultiplier = effect.sizeMultiplier;
            }

            return sizeMultiplier;
        }

        private static float[] ReadRates(ParticleSystem[] emitters)
        {
            float[] rates = new float[emitters.Length];
            for (int i = 0; i < emitters.Length; i++) rates[i] = emitters[i].emission.rateOverTimeMultiplier;
            return rates;
        }

        private static void ScaleRates(ParticleSystem[] emitters, float[] rates, float share)
        {
            for (int i = 0; i < emitters.Length; i++)
            {
                var emission = emitters[i].emission;
                emission.rateOverTimeMultiplier = rates[i] * share;
            }
        }

        public bool IsPlaying => particles.IsAlive(true);
        public bool HasExpired => particles == null;

        public void Play() => particles.Play();

        /// <summary>Tints particles the root system emits from now on.</summary>
        public void SetStartColor(Color color)
        {
            var main = particles.main;
            main.startColor = color;
        }

        public void StopEmitting() => particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        public void Clear() => particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        [System.Serializable]
        private struct TypeEffect
        {
            public HardPointType type;
            [Tooltip("Optional emitters shown only for this type.")]
            public GameObject extras;
            [Min(0.01f)] public float sizeMultiplier;
        }
    }
}
