using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>
    /// Leaves dirty dust around a unit while its main batteries fire: at most one puff per
    /// <see cref="MIN_PUFF_INTERVAL"/>, near the firing mount, sized from the weapon's shot size. Units hidden by fog
    /// leave none.
    /// </summary>
    public sealed class UnitFiringHaze : IInitializable, ILateDisposable
    {
        // Visual pacing only, so it reads Time.time (not BattleClock).
        public const float MIN_PUFF_INTERVAL = 2.5f;
        // Puff diameter per unit of the weapon's shot width (WeaponProfile.Size.x), clamped to a readable range.
        private const float DIAMETER_PER_SHOT_SIZE = 30f;
        private const float MIN_DIAMETER = 30f;
        private const float MAX_DIAMETER = 180f;
        // Random scatter around the mount, as a fraction of the puff diameter.
        private const float SCATTER = 0.35f;

        private readonly IWeaponFireEvents _fireEvents;
        private readonly IFiringHaze _haze;
        private readonly IFogVisibilityFacade _fogVisibility;

        private float _nextPuffTime = float.NegativeInfinity;

        public UnitFiringHaze(IWeaponFireEvents fireEvents, IFiringHaze haze, IFogVisibilityFacade fogVisibility)
        {
            _fireEvents = fireEvents;
            _haze = haze;
            _fogVisibility = fogVisibility;
        }

        public void Initialize() => _fireEvents.MainBatterySalvoStarted += HandleSalvoStarted;

        public void LateDispose() => _fireEvents.MainBatterySalvoStarted -= HandleSalvoStarted;

        private void HandleSalvoStarted(WeaponProfile profile, Transform muzzle, Vector3 aimPoint)
        {
            if (Time.time < _nextPuffTime || _fogVisibility.IsHiddenByFog)
            {
                return;
            }

            float diameter = Mathf.Clamp(profile.Size.x * DIAMETER_PER_SHOT_SIZE, MIN_DIAMETER, MAX_DIAMETER);
            Vector3 position = muzzle.position + Random.insideUnitSphere * (diameter * SCATTER);
            if (_haze.TryPuff(position, diameter))
            {
                _nextPuffTime = Time.time + MIN_PUFF_INTERVAL;
            }
        }
    }
}
