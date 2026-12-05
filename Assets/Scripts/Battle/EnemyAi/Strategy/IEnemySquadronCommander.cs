using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;

namespace EmpireAtWar.Battle.EnemyAi
{
    public interface IEnemySquadronCommander
    {
        /// <summary>Takes over orders for a station-launched AI squadron until it is released.</summary>
        void SetStationDefense(UnityEngine.Vector3? position);

        /// <summary>W68: a zone the ships wait to attack until a scout sees its defenders; null when none.</summary>
        void SetZoneScoutTarget(UnityEngine.Vector3? target);

        void Command(ISquadronFacade squadron, SquadronType squadronType);

        /// <summary>Wings sent to the own-side outer zone at the opening: 2 when fighter wings are cheap, else 1.</summary>
        void SetOuterWingCount(int count);

        /// <summary>From level 2 the patrol unit is a fighter or interceptor wing instead of a corvette.</summary>
        void SetWingPatrol(bool enabled);

        /// <summary>A patrol wing that met hostile ships and holds a safe point behind them: ships spawn there first.</summary>
        bool TryGetSpawnBeacon(out UnityEngine.Vector3 position);

        /// <summary>A patrol wing is wanted but none is free: production buys one outside the wing cap.</summary>
        bool NeedsPatrolWing { get; }

        /// <summary>
        /// P6: the far task a pathfinder stages for; null releases it. Takes a free fighter or interceptor wing at once
        /// unless a corvette already serves. True when a wing serves the task.
        /// </summary>
        bool SetPathfinderTask(UnityEngine.Vector3? task);

        /// <summary>P6: no free wing; the cheapest corvette is the pathfinder. False while no staging point is safe.</summary>
        bool TryUsePathfinderShip(IShipEntity ship, out UnityEngine.Vector3 staging);

        /// <summary>P6: the corvette pathfinder leaves the task; <c>"lost"</c> makes the next one a replacement.</summary>
        void ReleasePathfinderShip(string reason);

        /// <summary>P6: the pathfinder holds its staging point; ships bought for <paramref name="task"/> spawn beside it.</summary>
        bool TryGetPathfinder(out UnityEngine.Vector3 position, out UnityEngine.Vector3 task);
    }
}
