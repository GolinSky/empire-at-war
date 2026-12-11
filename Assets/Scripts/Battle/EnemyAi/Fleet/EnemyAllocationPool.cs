using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Orders;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The ships <see cref="EnemyShipTaskGroupPlanner"/>'s zone allocator may move this cycle, one force each, and the
    /// weak-phase target the whole pool can attack. One per planner; its lists and forces are reused every cycle.
    /// </summary>
    internal sealed class EnemyAllocationPool
    {
        /// <summary>The weak-phase attack needs the whole pool to reach this share of the target's defenders.</summary>
        public const float WEAK_ATTACK_FLOOR = 0.6f;

        private readonly EnemyStrategicContextBuilder _pool;
        private readonly List<IShipEntity> _ships = new List<IShipEntity>();
        private readonly List<ForceComposition> _forces = new List<ForceComposition>();
        private readonly List<ForceComposition> _forceCache = new List<ForceComposition>();
        private readonly ForceComposition _total = new ForceComposition();

        /// <param name="pool">The planner's pool builder: builds ship forces and knows the pool zones.</param>
        internal EnemyAllocationPool(EnemyStrategicContextBuilder pool)
        {
            _pool = pool;
            Distance = GetDistance;
        }

        /// <summary>The pooled ships; index i matches <see cref="Forces"/>[i] and the allocator's assignment.</summary>
        internal List<IShipEntity> Ships => _ships;

        internal List<ForceComposition> Forces => _forces;

        /// <summary>Cached delegate for the allocator: flat distance from a pooled ship index to a pool zone center.</summary>
        internal Func<int, int, float> Distance { get; }

        /// <summary>
        /// Ships the allocator may move: every zone force, and the reserve unless it defends the station, assaults the
        /// base or answers an allied station or a hostile armada; never a flagship or a home guard ship (J1). False when
        /// there is none.
        /// </summary>
        internal bool Collect(IReadOnlyList<IShipEntity> ships, EnemyShipTaskGroup reserve, EnemyFlagship flagship,
            IReadOnlyList<IShipEntity> homeGuard)
        {
            _ships.Clear();
            _forces.Clear();
            bool reserveBusy = reserve.Decision.State is EnemyStrategicState.AssaultBase or EnemyStrategicState.DefendBase ||
                reserve.IsAnsweringTeam;
            foreach (IShipEntity ship in ships)
            {
                if (reserve.Ships.Contains(ship) && (reserveBusy || ship.CurrentOrder == UnitOrderType.Retreat))
                {
                    continue;
                }

                // P4 (user 2026-12-09): a flagship always stays with the main force; no zone or capture force takes it.
                // J1: the home guard stays at the station while the defense holds.
                if (flagship.IsFlagship(ship) || Contains(homeGuard, ship))
                {
                    continue;
                }

                if (_forceCache.Count == _forces.Count)
                {
                    _forceCache.Add(new ForceComposition());
                }

                ForceComposition force = _forceCache[_forces.Count];
                if (!_pool.TryBuildShipForce(ship, force))
                {
                    continue;
                }

                _ships.Add(ship);
                _forces.Add(force);
            }
            return _ships.Count > 0;
        }

        internal Vector3 GetCenter()
        {
            Vector3 sum = Vector3.zero;
            foreach (IShipEntity ship in _ships)
            {
                sum += ship.WorldPosition;
            }

            return sum / _ships.Count;
        }

        internal float GetSpeed()
        {
            float speed = float.PositiveInfinity;
            foreach (IShipEntity ship in _ships)
            {
                if (ship.NavigationSpeed > 0f)
                {
                    speed = Mathf.Min(speed, ship.NavigationSpeed);
                }
            }

            return float.IsPositiveInfinity(speed) ? 1f : speed;
        }

        /// <summary>Adds the force of every pooled ship in <paramref name="group"/> to <paramref name="force"/>.</summary>
        internal void AddForceOf(EnemyShipTaskGroup group, ForceComposition force)
        {
            for (int i = 0; i < _ships.Count; i++)
            {
                if (group.Ships.Contains(_ships[i]))
                {
                    force.Add(_forces[i]);
                }
            }
        }

        /// <summary>
        /// Weak phase target: the outer zone the whole pool rates best against its defenders, never a blocked zone (a
        /// force retreated or stalled there), and only while the pool reaches <see cref="WEAK_ATTACK_FLOOR"/>. The
        /// center is never a weak-phase target.
        /// </summary>
        internal int SelectWeakTarget(IReadOnlyList<EnemyZoneObjective> zones, HashSet<string> blockedZoneIds)
        {
            _total.Clear();
            foreach (ForceComposition force in _forces)
            {
                _total.Add(force);
            }

            int best = EnemyZoneAllocator.RESERVE;
            float bestAdvantage = float.NegativeInfinity;
            for (int zone = 0; zone < zones.Count; zone++)
            {
                EnemyZoneObjective objective = zones[zone];
                if (objective.IsDenied || objective.IsCenter || blockedZoneIds.Contains(objective.Id))
                {
                    continue;
                }

                float advantage = objective.Defenders.IsEmpty ? float.PositiveInfinity :
                    CombatMatchup.Advantage(_total, objective.Defenders);
                if (advantage <= bestAdvantage)
                {
                    continue;
                }

                best = zone;
                bestAdvantage = advantage;
            }
            // A pool far too weak for every zone gathers instead of feeding the attack.
            return bestAdvantage >= WEAK_ATTACK_FLOOR ? best : EnemyZoneAllocator.RESERVE;
        }

        private float GetDistance(int ship, int zone)
        {
            Vector3 offset = _ships[ship].WorldPosition - _pool.PoolZones.GetPoolZoneCenter(zone);
            offset.y = 0f;
            return offset.magnitude;
        }

        private static bool Contains(IReadOnlyList<IShipEntity> ships, IShipEntity ship)
        {
            for (int i = 0; i < ships.Count; i++)
            {
                if (ships[i] == ship)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
