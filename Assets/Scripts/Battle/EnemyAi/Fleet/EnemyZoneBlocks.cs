using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// A3: zones a force retreated or stalled from, each blocked for <see cref="WEAK_ZONE_SWITCH_SECONDS"/>. No ship is
    /// sent to a blocked zone and the weak-phase attack tries another one. One per <see cref="EnemyShipTaskGroupPlanner"/>.
    /// </summary>
    internal sealed class EnemyZoneBlocks
    {
        /// <summary>
        /// After a retreat or a stall the zone is blocked this long: no ship is sent there and the weak-phase attack
        /// tries another zone. A held zone under attack is never blocked (A2).
        /// </summary>
        public const float WEAK_ZONE_SWITCH_SECONDS = 90f;

        // A3: every zone a force retreated or stalled from, with the time it is blocked until.
        private readonly Dictionary<string, float> _blockedUntil = new Dictionary<string, float>();
        private readonly HashSet<string> _blockedZoneIds = new HashSet<string>();
        private readonly List<string> _expiredBlocks = new List<string>();
        private readonly EnemySiegeWatch _siegeWatch = new EnemySiegeWatch();
        private readonly EnemyZoneEvaluator _evaluator = new EnemyZoneEvaluator();
        private readonly ForceComposition _groupForce = new ForceComposition();
        private readonly EnemyZoneAllocationRecorder _recorder;
        private readonly Func<string, bool> _hasZoneForce;

        /// <param name="recorder">Writes the stalled-siege row.</param>
        /// <param name="hasZoneForce">Whether a zone still has an active force (cached delegate of the planner).</param>
        internal EnemyZoneBlocks(EnemyZoneAllocationRecorder recorder, Func<string, bool> hasZoneForce)
        {
            _recorder = recorder;
            _hasZoneForce = hasZoneForce;
        }

        /// <summary>Zones blocked now; refreshed by <see cref="Prune"/>, grown by a stall found afterwards.</summary>
        internal HashSet<string> ZoneIds => _blockedZoneIds;

        /// <summary>A zone force that retreats blocks its zone; the weak-phase attack switches to another one.</summary>
        internal void NoteRetreats(List<EnemyShipTaskGroup> zoneGroups, float now)
        {
            foreach (EnemyShipTaskGroup group in zoneGroups)
            {
                if (group.Context == null || group.Decision.State != EnemyStrategicState.RetreatValue)
                {
                    continue;
                }

                Block(group.ContextBuilder.AssignedZoneId, now);
            }
        }

        /// <summary>A3: drops expired blocks and refreshes the set of blocked zone ids.</summary>
        internal void Prune(float now)
        {
            _expiredBlocks.Clear();
            foreach (KeyValuePair<string, float> block in _blockedUntil)
            {
                if (now >= block.Value)
                {
                    _expiredBlocks.Add(block.Key);
                }
            }

            foreach (string zoneId in _expiredBlocks)
            {
                _blockedUntil.Remove(zoneId);
            }

            _blockedZoneIds.Clear();
            foreach (string zoneId in _blockedUntil.Keys)
            {
                _blockedZoneIds.Add(zoneId);
            }
        }

        /// <summary>
        /// A zone force whose verdict is not Go for <see cref="EnemySiegeWatch.STALLED_SIEGE_SECONDS"/> takes nothing and only waits to be
        /// caught: its zone is blocked like a retreat, so the ships are free again and the weak-phase attack switches to
        /// another zone. A1: the clock restarts whenever the force is a Go, the same line the late-game trim keeps.
        /// </summary>
        internal void NoteStalledSieges(List<EnemyShipTaskGroup> zoneGroups, IReadOnlyList<EnemyZoneObjective> zones,
            EnemyAllocationPool pool, float now)
        {
            _siegeWatch.ForgetZonesWithoutForce(_hasZoneForce);
            foreach (EnemyShipTaskGroup group in zoneGroups)
            {
                string zoneId = group.ContextBuilder.AssignedZoneId;
                int zone = EnemyShipTaskGroupPlanner.IndexOf(zones, zoneId);
                if (zone == EnemyZoneAllocator.RESERVE || zones[zone].IsHeldUnderAttack)
                {
                    _siegeWatch.Forget(zoneId);
                    continue;
                }
                if (_siegeWatch.IsStalledByResult(zoneId, zones[zone], now))
                {
                    _siegeWatch.Forget(zoneId);
                    Block(zoneId, now);
                    _recorder.StalledSiege(zoneId);
                    continue;
                }
                if (_siegeWatch.IsBelowAttackLineTooLong(zoneId, IsZoneForceGo(group, zones[zone], pool), now))
                {
                    Block(zoneId, now);
                }
            }
        }

        private void Block(string zoneId, float now)
        {
            _blockedUntil[zoneId] = now + WEAK_ZONE_SWITCH_SECONDS;
            _blockedZoneIds.Add(zoneId);
        }

        private bool IsZoneForceGo(EnemyShipTaskGroup group, EnemyZoneObjective zone, EnemyAllocationPool pool)
        {
            _groupForce.Clear();
            pool.AddForceOf(group, _groupForce);
            return _evaluator.Assess(zone, _groupForce, EnemyZoneEvaluator.COMMIT_ADVANTAGE).Verdict ==
                EnemyZoneVerdict.Go;
        }
    }
}
