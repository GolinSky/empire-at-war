using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities.Ships;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyShipTaskGroupPlanner"/>'s telemetry: <c>zoneAlloc</c> rows (one per change of the split of ships
    /// over zones, and stalled sieges) and <c>zoneDefense</c> rows (P1b). One per planner; it owns the last allocation
    /// text and the held zones under attack seen so far.
    /// </summary>
    internal sealed class EnemyZoneAllocationRecorder
    {
        private readonly EnemyStrategicContextBuilder _pool;
        private readonly EnemyStrategicContextBuilder _contextBuilder;
        // P1b telemetry: held zones under attack → when the attack began and the most own ships seen there since.
        private readonly Dictionary<string, (float Since, int MostPresent)> _defendedZones =
            new Dictionary<string, (float, int)>();
        private readonly List<string> _endedDefenses = new List<string>();
        private string _lastAllocation;

        /// <param name="pool">Writes the <c>zoneAlloc</c> rows and rates zone centers.</param>
        /// <param name="contextBuilder">Writes the <c>zoneDefense</c> rows.</param>
        internal EnemyZoneAllocationRecorder(EnemyStrategicContextBuilder pool, EnemyStrategicContextBuilder contextBuilder)
        {
            _pool = pool;
            _contextBuilder = contextBuilder;
        }

        /// <summary>A zone force stalled without flipping its zone; the zone is blocked.</summary>
        internal void StalledSiege(string zoneId) =>
            _pool.RecordZoneAllocation(FormattableString.Invariant(
                $"stall=noFlip;zone={zoneId};seconds={EnemySiegeWatch.STALL_NO_FLIP_SECONDS:F0}"));

        /// <summary>One <c>zoneAlloc</c> row whenever the split of ships over zones changes.</summary>
        internal void Allocation(IReadOnlyList<EnemyZoneObjective> zones, bool behind, int poolShips, int reserveShips,
            int gather, Vector3 staging, bool isLastStand, Vector3? scoutTarget, bool plannedWave, string recall,
            IReadOnlyList<int> assignment, EnemyZoneAllocator allocator, ISet<string> blockedZoneIds)
        {
            var text = new System.Text.StringBuilder();
            text.Append(FormattableString.Invariant(
                $"pool={poolShips};reserve={reserveShips};gather={(gather == EnemyZoneAllocator.RESERVE ? "none" : zones[gather].Id)};staging=({staging.x:F0} {staging.z:F0});behind={behind};lastStand={isLastStand};scout={(scoutTarget.HasValue ? FormattableString.Invariant($"({scoutTarget.Value.x:F0} {scoutTarget.Value.z:F0})") : "none")};plannedWave={plannedWave};recall={recall};zones="));
            for (int zone = 0; zone < zones.Count; zone++)
            {
                int assigned = 0;
                foreach (int target in assignment)
                {
                    if (target == zone)
                    {
                        assigned++;
                    }
                }

                text.Append(FormattableString.Invariant(
                    $"{zones[zone].Id}:ships{assigned}:defenders{zones[zone].Defenders.UnitCount}:statics{zones[zone].StaticDefenders}:plan={allocator.GetPlan(zone)}:garrison={allocator.GetGarrison(zone)}{(zones[zone].IsDenied ? ":" + zones[zone].DenyReason : "")}{(blockedZoneIds.Contains(zones[zone].Id) ? ":blocked" : "")} "));
            }
            string allocation = text.ToString();
            if (allocation == _lastAllocation)
            {
                return;
            }

            _lastAllocation = allocation;
            _pool.RecordZoneAllocation(allocation);
        }

        /// <summary>
        /// P1b telemetry: one <c>zoneDefense</c> row when a held zone comes under attack (<c>start</c>), each time more
        /// own ships stand within the engagement radius of its center than before (<c>arrive</c>), and when the attack
        /// ends (<c>end</c>). Battle 132426: new ships never reached the center fight.
        /// </summary>
        internal void ZoneDefense(IReadOnlyList<EnemyZoneObjective> zones, IReadOnlyList<IShipEntity> ships,
            IReadOnlyList<int> assignment, EnemyZoneAllocator allocator, EnemyShipTaskGroup reserve, float now)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _endedDefenses.Clear();
            foreach (string id in _defendedZones.Keys)
            {
                bool attacked = false;
                foreach (EnemyZoneObjective zone in zones)
                {
                    if (zone.Id == id && zone.IsHeldUnderAttack)
                    {
                        attacked = true;
                    }
                }

                if (!attacked)
                {
                    _endedDefenses.Add(id);
                }
            }
            foreach (string id in _endedDefenses)
            {
                RecordDefenseRow(id, "end", _defendedZones[id].MostPresent, 0, 0, now - _defendedZones[id].Since);
                _defendedZones.Remove(id);
            }
            for (int zone = 0; zone < zones.Count; zone++)
            {
                if (!zones[zone].IsHeldUnderAttack)
                {
                    continue;
                }

                Vector3 center = _pool.PoolZones.GetPoolZoneCenter(zone);
                int present = 0;
                foreach (IShipEntity ship in ships)
                {
                    if (EnemyZoneGeometry.PlanarDistance(ship.WorldPosition, center) <=
                        EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS)
                    {
                        present++;
                    }
                }

                int assigned = 0;
                foreach (int target in assignment)
                {
                    if (target == zone)
                    {
                        assigned++;
                    }
                }

                string id = zones[zone].Id;
                if (!_defendedZones.TryGetValue(id, out (float Since, int MostPresent) defense))
                {
                    _defendedZones[id] = (now, present);
                    RecordDefenseRow(id, "start", present, assigned, zones[zone].Defenders.UnitCount, 0f,
                        FormattableString.Invariant(
                            $"; plan={allocator.GetPlan(zone)}; denied={(zones[zone].IsDenied ? zones[zone].DenyReason : "none")}; reserveState={reserve.Decision.State}"));
                    continue;
                }
                if (present <= defense.MostPresent)
                {
                    continue;
                }

                _defendedZones[id] = (defense.Since, present);
                RecordDefenseRow(id, "arrive", present, assigned, zones[zone].Defenders.UnitCount, now - defense.Since);
            }
#endif
        }

        private void RecordDefenseRow(string zone, string kind, int present, int assigned, int attackers, float seconds,
            string detail = "") =>
            _contextBuilder.RecordStabilityEvent("zoneDefense", FormattableString.Invariant(
                $"zone={zone}; event={kind}; present={present}; assigned={assigned}; attackers={attackers}; seconds={seconds:F1}") + detail);
    }
}
