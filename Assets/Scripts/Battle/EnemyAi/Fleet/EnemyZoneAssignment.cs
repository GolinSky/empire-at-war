using System.Collections.Generic;
using EmpireAtWar.Battle.Entities.Ships;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Where each pooled ship (<see cref="EnemyAllocationPool"/> order) is now and where it goes this cycle: the zone
    /// allocator's pick and the rules that override it (recalls, siege raids, W47 zone plans, W68 scout first). One per
    /// <see cref="EnemyShipTaskGroupPlanner"/>; both lists are reused every cycle.
    /// </summary>
    internal sealed class EnemyZoneAssignment
    {
        /// <summary>Most ships one siege raid takes.</summary>
        public const int SIEGE_RAID_MAX_SHIPS = 2;

        private readonly List<int> _current = new List<int>();
        private readonly List<int> _target = new List<int>();

        /// <summary>Per pooled ship, the zone index its force holds now, or <see cref="EnemyZoneAllocator.RESERVE"/>.</summary>
        internal List<int> Current => _current;

        /// <summary>Per pooled ship, the zone index it goes to, or <see cref="EnemyZoneAllocator.RESERVE"/>.</summary>
        internal List<int> Target => _target;

        /// <summary>Every ship goes to the reserve.</summary>
        internal void RecallAll()
        {
            for (int i = 0; i < _target.Count; i++)
            {
                _target[i] = EnemyZoneAllocator.RESERVE;
            }
        }

        /// <summary>Every ship not sent to a held zone under attack goes to the reserve.</summary>
        internal void RecallUnlessHeldUnderAttack(IReadOnlyList<EnemyZoneObjective> zones)
        {
            for (int i = 0; i < _target.Count; i++)
            {
                if (_target[i] != EnemyZoneAllocator.RESERVE && !zones[_target[i]].IsHeldUnderAttack)
                {
                    _target[i] = EnemyZoneAllocator.RESERVE;
                }
            }
        }

        /// <summary>
        /// Station pressure: no ship changes its zone except to the reserve, or, when <paramref name="siegeRaid"/>, to a
        /// siege raid zone (<see cref="IsSiegeRaid"/>).
        /// </summary>
        internal void HoldMoves(IReadOnlyList<EnemyZoneObjective> zones, bool siegeRaid)
        {
            for (int i = 0; i < _target.Count; i++)
            {
                if (_target[i] != _current[i] && !(siegeRaid && IsSiegeRaid(zones, _target[i])))
                {
                    _target[i] = EnemyZoneAllocator.RESERVE;
                }
            }
        }

        /// <summary>P1d: a sieging main force keeps its ships; only zone forces and new ships go to zones.</summary>
        internal void KeepReserveShipsHome(EnemyShipTaskGroup reserve, List<IShipEntity> poolShips)
        {
            for (int i = 0; i < _target.Count; i++)
            {
                if (_current[i] == EnemyZoneAllocator.RESERVE && reserve.Ships.Contains(poolShips[i]))
                {
                    _target[i] = EnemyZoneAllocator.RESERVE;
                }
            }
        }

        /// <summary>
        /// W47 zone plans after the allocator: a RaidAndLeave zone that is taken and clear of armed hostiles lets every
        /// ship go (no garrison). After the opening, the first AllyCombined zone with ships sent to it asks the team for
        /// a combined strike (allies gather at its hold-back point); newly sent ships wait until allied ships can reach
        /// the zone, then the request turns committed and both attack. No such zone clears the request.
        /// </summary>
        internal void ApplyZonePlans(IReadOnlyList<EnemyZoneObjective> zones, Vector3 home, bool opening,
            EnemyZoneAllocator allocator, EnemyStrategicContextBuilder pool)
        {
            bool requested = false;
            for (int zone = 0; zone < zones.Count; zone++)
            {
                EnemyZonePlan plan = allocator.GetPlan(zone);
                if (EnemyZoneTaskRules.LeavesZone(plan, zones[zone]))
                {
                    for (int i = 0; i < _target.Count; i++)
                    {
                        if (_target[i] == zone)
                        {
                            _target[i] = EnemyZoneAllocator.RESERVE;
                        }
                    }

                    continue;
                }
                if (opening || plan != EnemyZonePlan.AllyCombined || zones[zone].IsOwned || !_target.Contains(zone))
                {
                    continue;
                }

                Vector3 center = pool.PoolZones.GetPoolZoneCenter(zone);
                bool alliesNear = pool.ZoneStrike.CanAlliesReach(center);
                if (!requested)
                {
                    pool.ZoneStrike.RequestStrike(zones[zone].Id, center, pool.PoolZones.GetPoolHoldBackPoint(zone, home),
                        zones[zone].Defenders, committed: alliesNear);
                    requested = true;
                }
                if (!EnemyZoneTaskRules.WaitsForAllies(plan, alliesNear))
                {
                    continue;
                }

                for (int i = 0; i < _target.Count; i++)
                {
                    if (_target[i] == zone && _current[i] != zone)
                    {
                        _target[i] = _current[i];
                    }
                }
            }
            if (!requested)
            {
                pool.ZoneStrike.ClearRequest();
            }
        }

        /// <summary>
        /// W68 scout first (<see cref="EnemyZoneScoutGate"/>): ships newly sent to a zone with stale defenders wait while
        /// a scouting wing looks; after the wing head start the fastest of them goes alone as the scout; once the zone is
        /// seen, or the wait ran out, the force commits.
        /// </summary>
        /// <returns>Center of the first zone whose force waits for a scout; null when none waits.</returns>
        internal Vector3? ScoutBeforeCommit(IReadOnlyList<EnemyZoneObjective> zones, EnemyZoneScoutGate scoutGate,
            List<IShipEntity> poolShips, EnemyStrategicContextBuilder pool, float now)
        {
            Vector3? scoutTarget = null;
            for (int zone = 0; zone < zones.Count; zone++)
            {
                if (!IsNewlyAssigned(zone))
                {
                    scoutGate.Release(zones[zone].Id);
                    continue;
                }
                EnemyScoutStep step = scoutGate.Step(zones[zone].Id, zones[zone].IsHeld, _current.Contains(zone), now);
                if (step == EnemyScoutStep.Commit)
                {
                    continue;
                }

                scoutTarget ??= pool.PoolZones.GetPoolZoneCenter(zone);
                int scout = step == EnemyScoutStep.ShipScouts ? FindFastestNewlyAssigned(zone, poolShips) : EnemyZoneAllocator.RESERVE;
                for (int i = 0; i < _target.Count; i++)
                {
                    if (_target[i] == zone && _current[i] != zone && i != scout)
                    {
                        _target[i] = _current[i];
                    }
                }
            }

            return scoutTarget;
        }

        /// <summary>
        /// A zone a broke AI under siege may still send ships to: no armed hostile there, and at most
        /// <see cref="SIEGE_RAID_MAX_SHIPS"/> ships allocated to it.
        /// </summary>
        private bool IsSiegeRaid(IReadOnlyList<EnemyZoneObjective> zones, int zone)
        {
            if (zone == EnemyZoneAllocator.RESERVE || !EnemyZoneRules.HasNoArmedHostile(zones[zone]))
            {
                return false;
            }

            int ships = 0;
            for (int i = 0; i < _target.Count; i++)
            {
                if (_target[i] == zone)
                {
                    ships++;
                }
            }

            return ships <= SIEGE_RAID_MAX_SHIPS;
        }

        private bool IsNewlyAssigned(int zone)
        {
            for (int i = 0; i < _target.Count; i++)
            {
                if (_target[i] == zone && _current[i] != zone)
                {
                    return true;
                }
            }

            return false;
        }

        private int FindFastestNewlyAssigned(int zone, List<IShipEntity> poolShips)
        {
            int fastest = EnemyZoneAllocator.RESERVE;
            for (int i = 0; i < _target.Count; i++)
            {
                if (_target[i] == zone && _current[i] != zone && (fastest == EnemyZoneAllocator.RESERVE ||
                    poolShips[i].NavigationSpeed > poolShips[fastest].NavigationSpeed))
                {
                    fastest = i;
                }
            }

            return fastest;
        }
    }
}
