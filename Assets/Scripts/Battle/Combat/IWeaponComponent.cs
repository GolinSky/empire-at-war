using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    public interface IWeaponComponent : IMonoComponent
    {
        /// <summary>Longest firing distance of any hardpoint.</summary>
        float AttackDistance { get; }

        /// <summary>What the loadout is built to fight: ship AI picks these enemies before the others.</summary>
        TargetPreference PreferredTarget { get; }

        /// <summary>Distance to hold against this target class so most of the effective damage can fire.</summary>
        float GetEngagementRange(ShipClass targetClass);

        void AddTarget(TargetGroup attackData, AttackType attackType);

        /// <summary>Radar contact → base target, skipped when the contact is destroyed or has no units.</summary>
        void AddBaseTarget(IEntity enemy);

        /// <summary>True when a target from this health source is already tracked; lets callers skip building TargetGroup.</summary>
        bool HasTarget(IDamageableFacade healthFacade);

        bool HasEnoughRange(float distance, float contactDistance, ShipClass targetClass);

        /// <summary>True while the guns reach the target at full engagement range, not just the pursuit stop distance.</summary>
        bool IsWithinReach(float distance, float contactDistance, ShipClass targetClass);

        /// <summary>
        /// False while a live main battery that bears on the target with the bow turned at it is still short of every
        /// live target hardpoint. Mains that cannot bear bow-on, or would stay short even at
        /// <paramref name="contactDistance"/> (hull to hull), are ignored; if none bears, any main in reach suffices.
        /// Ranges scale by <paramref name="reachFactor"/>.
        /// With <paramref name="isHolding"/>, the bearing mains in reach need only half of the bearing main weight.
        /// A loadout without main batteries that can fire on it: of the gun weight that would reach from the ship's
        /// stop point, half must reach bow-on (a third with <paramref name="isHolding"/>).
        /// </summary>
        bool MainBatteryReaches(IEntity target, float contactDistance, float reachFactor, bool isHolding);

        /// <summary>Offset to bring a target hardpoint into a live mount's range, or zero if already in reach.</summary>
        bool TryGetHardPointApproach(TargetGroup target, out Vector3 offset);

        bool CanUseSiegeApproach(IEntity target);

        void ResetTarget();

        /// <summary>
        /// Spread fire (attack-move): a gun skips an enemy that already holds more than an even share of this ship's
        /// guns while another enemy of the same preference is in its reach.
        /// </summary>
        void SetSpreadFire(bool spreads);
    }
}
