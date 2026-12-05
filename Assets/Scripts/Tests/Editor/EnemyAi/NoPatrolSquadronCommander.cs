using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>Wing commander stand-in for production tests: never asks for a patrol wing and has no pathfinder.</summary>
    public sealed class NoPatrolSquadronCommander : IEnemySquadronCommander
    {
        public bool NeedsPatrolWing => false;

        public void SetStationDefense(Vector3? position) { }

        public void SetZoneScoutTarget(Vector3? target) { }

        public void Command(ISquadronFacade squadron, SquadronType squadronType) { }

        public void SetOuterWingCount(int count) { }

        public void SetWingPatrol(bool enabled) { }

        public bool TryGetSpawnBeacon(out Vector3 position)
        {
            position = default;
            return false;
        }

        public bool SetPathfinderTask(Vector3? task) => false;

        public bool TryUsePathfinderShip(IShipEntity ship, out Vector3 staging)
        {
            staging = default;
            return false;
        }

        public void ReleasePathfinderShip(string reason) { }

        public bool TryGetPathfinder(out Vector3 position, out Vector3 task)
        {
            position = default;
            task = default;
            return false;
        }
    }
}
