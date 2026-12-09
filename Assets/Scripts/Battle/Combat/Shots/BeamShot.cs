using UnityEngine;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>Beam that grows from the muzzle to the target, then holds. Used by beam hardpoints and the Proton Beam ability.</summary>
    public class BeamShot : ShotEffect
    {
        // Matches the ability damage tick; each pulse refreshes the shield contact spot so its rings keep coming.
        private const float SHIELD_CONTACT_INTERVAL = 0.2f;

        [SerializeField] private LineRenderer beam;
        [SerializeField] private ParticleSystem hitEffect;
        [Tooltip("Optional layered presentation; unassigned beam prefabs retain their existing visuals.")]
        [SerializeField] private BeamVisuals visuals;
        private Transform _muzzle;
        private Transform _target;

        private Transform _hullAnchor;
        private Vector3 _aimOffset;
        private Vector3 _lastOrigin;
        private Vector3 _lastAimPoint;

        [SerializeField] private float growthDuration = 0.3f;
        [SerializeField] private float holdDuration = 0.5f;
        [SerializeField] private float fadeDuration;
        private float _startTime;
        private float _stopTime;
        private Color _beamColor;
        private float _currentHoldDuration;
        private float _nextShieldContactTime;

        public float FadeDuration => fadeDuration;

        private bool _isHitPlaying;
        private bool _isStopping;

        /// <summary>Plays the beam outside the shot pool, e.g. from an ability.</summary>
        public void PlayBeam(Transform muzzle, Transform target, float holdDuration, WeaponProfile profile)
        {
            // Ability damage is resolved by its presenter immediately after this call.
            CaptureImpact();
            ApplyProfile(profile);
            StartBeam(muzzle, target, Vector3.zero, holdDuration, FindBeamHullAnchor(muzzle.position));
        }

        protected override float Play(Transform muzzle, Transform target, Vector3 aimOffset, WeaponProfile profile)
        {
            ApplyProfile(profile);
            StartBeam(muzzle, target, aimOffset, holdDuration);
            return GetFlightSeconds(_lastOrigin, _lastAimPoint, profile, LateSeconds);
        }

        private void ApplyProfile(WeaponProfile profile)
        {
            _beamColor = profile.Color;
            beam.startColor = profile.Color;
            beam.endColor = profile.Color;
            beam.widthMultiplier = profile.Size.x;
        }

        private void StartBeam(Transform muzzle, Transform target, Vector3 aimOffset, float hold, Transform hullAnchor = null)
        {
            _muzzle = muzzle;
            _target = target;
            _hullAnchor = hullAnchor;
            _aimOffset = aimOffset;
            _currentHoldDuration = hold;
            _startTime = Time.time;
            _lastOrigin = muzzle.position;
            _lastAimPoint = ResolveAimPoint(_lastOrigin, GetTargetPoint());
            beam.positionCount = 2;
            beam.SetPosition(0, _lastOrigin);
            beam.SetPosition(1, _lastOrigin);
            beam.enabled = true;
            _isHitPlaying = false;
            _isStopping = false;
            if (fadeDuration > 0f) SetOpacity(0f);
            hitEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (visuals != null)
            {
                visuals.Begin(beam.widthMultiplier, _lastOrigin, _beamColor);
                visuals.Tick(_lastOrigin, _lastOrigin, false, false);
            }
        }

        protected override void Update()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (BattleProfilerMarkers.ProjectileLaserUpdate.Auto())
            {
#endif
            if (beam.enabled || (visuals != null && !visuals.IsComplete))
            {
                UpdateBeam();
            }

            base.Update();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            }
#endif
        }

        private Vector3 GetTargetPoint() =>
            _hullAnchor != null && _hullAnchor.gameObject.activeInHierarchy && HasArmorImpact
                ? _hullAnchor.position
                : _target.position + _aimOffset;

        private void UpdateBeam()
        {
            if (_isStopping)
            {
                if (visuals != null)
                {
                    visuals.Tick(_lastOrigin, beam.GetPosition(1), false, false);
                }
                else
                {
                    float fade = Mathf.Clamp01((Time.time - _stopTime) / fadeDuration);
                    SetOpacity(1f - fade);
                    if (fade >= 1f)
                    {
                        beam.enabled = false;
                    }
                }
                return;
            }

            // Keep the last known points when the shooter or the target is destroyed mid-beam.
            if (_muzzle != null)
            {
                _lastOrigin = _muzzle.position;
            }
            bool targetPresent = _target != null && _target.gameObject.activeInHierarchy;
            if (targetPresent && !IsImpactTargetDestroyed)
            {
                _lastAimPoint = ResolveAimPoint(_lastOrigin, GetTargetPoint());
            }

            float elapsed = Time.time - _startTime;
            if (fadeDuration > 0f)
            {
                SetOpacity(Mathf.Clamp01(elapsed / fadeDuration));
            }
            float growth = Mathf.Clamp01(elapsed / growthDuration);
            Vector3 end = Vector3.Lerp(_lastOrigin, _lastAimPoint, growth);
            beam.SetPosition(0, _lastOrigin);
            beam.SetPosition(1, end);

            bool hasContact = growth >= 1f && targetPresent && HasLiveImpactTarget;
            if (hasContact && !_isHitPlaying)
            {
                _isHitPlaying = true;
                CompleteImpact(end, _lastAimPoint - _lastOrigin);
                _nextShieldContactTime = Time.time + SHIELD_CONTACT_INTERVAL;
            }
            else if (hasContact && Time.time >= _nextShieldContactTime)
            {
                SustainImpact(end);
                _nextShieldContactTime = Time.time + SHIELD_CONTACT_INTERVAL;
            }

            if (elapsed >= growthDuration + _currentHoldDuration)
            {
                StopBeam();
                return;
            }

            if (visuals != null)
            {
                visuals.Tick(_lastOrigin, end, hasContact, hasContact && HasArmorImpact);
            }
            else if (hasContact && HasArmorImpact)
            {
                hitEffect.transform.position = end;
                if (!hitEffect.isPlaying)
                {
                    hitEffect.Play(true);
                }
            }
            else if (hitEffect.isPlaying)
            {
                hitEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        public void StopBeam()
        {
            if (_isStopping || !beam.enabled)
            {
                return;
            }

            _isStopping = true;
            if (_isHitPlaying && HasLiveImpactTarget && _target != null && _target.gameObject.activeInHierarchy)
            {
                PlayBeamEndExplosion(beam.GetPosition(1));
            }

            if (visuals != null)
            {
                visuals.Stop();
            }
            else if (fadeDuration > 0f)
            {
                _beamColor = beam.startColor;
                _stopTime = Time.time;
            }
            else
            {
                beam.enabled = false;
            }
            hitEffect.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            _muzzle = null;
            _target = null;
            _hullAnchor = null;
        }

        public override float GetFlightSeconds(Vector3 muzzle, Vector3 aimPoint, WeaponProfile profile,
            float lateSeconds) => growthDuration;

        // Beams deal damage continuously while they hold on the target.
        public override float DamageDuration => holdDuration;

        public override float PostImpactSeconds => growthDuration + holdDuration + fadeDuration;

        private void SetOpacity(float opacity)
        {
            Color color = _beamColor;
            color.a *= opacity;
            beam.startColor = color;
            beam.endColor = color;
        }

        protected override void ResetVisuals()
        {
            beam.enabled = false;
            _isStopping = false;
            _isHitPlaying = false;
            _muzzle = null;
            _target = null;
            _hullAnchor = null;
            if (visuals != null)
            {
                visuals.ResetVisuals();
            }
            hitEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        protected override bool IsVisualComplete() => !beam.enabled && (visuals == null || visuals.IsComplete);
    }
}
