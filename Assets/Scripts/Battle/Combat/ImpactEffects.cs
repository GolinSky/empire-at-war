using EmpireAtWar.Battle.Health;
using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    public sealed class ImpactEffects
    {
        private readonly IImpactVfx _view;

        private readonly DamageMatrixData _damageMatrix;

        private readonly IFighterExplosionPool _explosions;

        public ImpactEffects(IImpactVfx view, DamageMatrixData damageMatrix, IFighterExplosionPool explosions)
        {
            _view = view;
            _damageMatrix = damageMatrix;
            _explosions = explosions;
        }

        public ImpactSurface ResolveSurface(IHealthModelObserver target, DamageType damageType)
        {
            if (target.IsDestroyed) return ImpactSurface.None;
            return target.HasShields && !_damageMatrix.IsShieldPiercing(damageType)
                ? ImpactSurface.Shield : ImpactSurface.Armor;
        }

        public void Play(ImpactSurface surface, Vector3 position, Vector3 direction, float size)
        {
            if (surface != ImpactSurface.None)
                _view.Emit(surface, position, direction, size);
        }

        internal void PlayBeamEndExplosion(Vector3 position, float impactSize)
        {
            _explosions.Play(position, Mathf.Clamp(impactSize * 2f, 0.6f, 2.5f));
        }

        public Vector3 GetImpactPosition(IHealthModelObserver target, DamageType damageType,
            Vector3 origin, Vector3 position)
        {
            return target is IShieldTarget shield
                ? shield.GetImpactPosition(origin, position, damageType)
                : position;
        }

        public void Play(IHealthModelObserver target, ImpactSurface surface, Vector3 position,
            Vector3 direction, float size, float damage)
        {
            if (surface == ImpactSurface.Shield && target is IShieldTarget shield &&
                shield.ShowShieldImpact(position, damage)) return;
            Play(surface, position, direction, size);
        }

        /// <summary>Refreshes a held contact on the target's shield; armor contact has its own sustained effects.</summary>
        public void Sustain(IHealthModelObserver target, DamageType damageType, Vector3 position, float damage)
        {
            if (ResolveSurface(target, damageType) == ImpactSurface.Shield && target is IShieldTarget shield)
                shield.SustainShieldImpact(position, damage);
        }
    }
}
