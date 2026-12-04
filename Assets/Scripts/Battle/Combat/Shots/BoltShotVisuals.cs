using EmpireAtWar.Battle.Health;
using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>One mount's bolts: every shot is drawn, since bolts are particles of a shared layer, not pooled objects.</summary>
    internal sealed class BoltShotVisuals : IShotVisuals
    {
        private readonly BoltFlightBatch _bolts;
        private readonly BoltShot _prefab;
        private readonly WeaponProfile _profile;
        private readonly Transform _owner;
        private readonly ImpactEffects _impacts;

        internal BoltShotVisuals(BoltFlightBatch bolts, BoltShot prefab, WeaponProfile profile, Transform owner,
            ImpactEffects impacts)
        {
            _bolts = bolts;
            _prefab = prefab;
            _profile = profile;
            _owner = owner;
            _impacts = impacts;
        }

        public void Play(TargetGroup attackData, IHardPointTarget target, Vector3 aimOffset, bool isHit,
            IncomingMissile missile, float lateSeconds)
        {
            _bolts.Launch(_prefab, _profile, _owner, target.Transform, target.Pivot, aimOffset, attackData.TargetHealth,
                _impacts, _profile.Damage, ShotVisualSizing.GetImpactSize(_profile, attackData.TargetClass), isHit,
                missile, lateSeconds);
        }

        // Bolts in flight belong to the batch and finish on their own.
        public void Release() { }
    }
}
