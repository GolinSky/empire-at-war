using EmpireAtWar.Battle.Flow;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    public sealed class EnemyPatrolShipController
    {
        // After "no safe target" the corvette fights with the fleet for a while: re-assigning it on the next decision
        // flipped its destination between the patrol point and the fleet order twice a second.
        private const float NO_TARGET_RETRY_SECONDS = 10f;

        private readonly EnemyPatrolService _patrol;
        private readonly EnemyPatrolSafety _safety;
        private readonly IEnemyEconomyObserver _faction;
        private readonly IEntityLocator _entities;
        private readonly IUnitOrderService _orders;
        private readonly PlayerSlot _owner;
        private readonly IEnemySquadronCommander _squadrons;
        private readonly IEnemyForwardSpawnAnchors _anchors;
        private readonly List<IShipEntity> _pathfinderCandidates = new List<IShipEntity>();
        private IShipEntity _ship;
        private Vector3 _issuedTarget;
        private bool _hasIssuedTarget;
        private float _retryAt = float.NegativeInfinity;
        // P6: the far task held for the pathfinder, the corvette serving it and the staging point it was sent to.
        private Vector3? _pathfinderTask;
        private IShipEntity _pathfinder;
        private Vector3? _pathfinderOrdered;

        public EnemyPatrolShipController(EnemyPatrolService patrol, EnemyPatrolSafety safety,
            IEnemyEconomyObserver faction, IEntityLocator entities, IUnitOrderService orders, PlayerSlot owner,
            IEnemySquadronCommander squadrons, IEnemyForwardSpawnAnchors anchors)
        {
            _patrol = patrol;
            _safety = safety;
            _faction = faction;
            _entities = entities;
            _orders = orders;
            _owner = owner;
            _squadrons = squadrons;
            _anchors = anchors;
        }

        /// <summary>One corvette keeps patrolling through ordinary fights and sieges: its firepower barely changes
        /// a battle, while the map knowledge it keeps fresh feeds capture, raid and recovery choices.
        /// It joins the fleet only when the station is about to fall or it is the last ship.</summary>
        public IShipEntity Select(IReadOnlyList<IShipEntity> ships, bool stationCritical)
        {
            // From level 2 a wing patrols instead (EnemySquadronCommander).
            IShipEntity selected = CanPatrol(_owner.Difficulty, ships.Count, stationCritical) &&
                                   !_faction.HasWingPatrolLevel && BattleClock.CurrentElapsed >= _retryAt
                ? FindCheapest(ships) : null;
            if (selected != _ship)
            {
                if (_ship != null)
                {
                    _patrol.Release($"ship:{_ship.EntityId}");
                    Log(_ship, "released", stationCritical ? "stationCritical" :
                        ships.Count <= 1 ? "lastShip" : _faction.HasWingPatrolLevel ? "wingPatrol" : "unavailable");
                }
                _ship = selected;
                _hasIssuedTarget = false;
                if (_ship != null)
                {
                    Log(_ship, "assigned", "cheapestCorvette");
                }
            }
            if (_ship == null)
            {
                return null;
            }
            // No safe point left: the patrol still goes out to the stalest reachable point, as intel and bait.
            if (!_patrol.TryGetTarget($"ship:{_ship.EntityId}", _ship.WorldPosition,
                    point => _safety.IsObjectiveSafe(_ship.EntityId, _ship.WorldPosition, point, _ship.NavigationRadius, true), out var target) &&
                !_patrol.TryGetTarget($"ship:{_ship.EntityId}", _ship.WorldPosition,
                    point => _safety.IsReachable(_ship.WorldPosition, point, _ship.NavigationRadius), out target))
            {
                Log(_ship, "released", "noSafeTarget");
                _ship = null;
                _hasIssuedTarget = false;
                _retryAt = BattleClock.CurrentElapsed + NO_TARGET_RETRY_SECONDS;
                return null;
            }
            // Re-issuing the same attack-move every decision rebuilt the route and braked the ship each time.
            if (_hasIssuedTarget && _issuedTarget == target && _ship.CurrentOrder == UnitOrderType.AttackMove)
            {
                return _ship;
            }

            using (ShipOrderTelemetry.Issue("patrol"))
            {
                _orders.IssueAttackMove(new[] { _entities.GetEntity(_ship.EntityId) }, target);
            }

            _issuedTarget = target;
            _hasIssuedTarget = true;
            return _ship;
        }

        /// <summary>
        /// P6 pathfinder (user 2026-12-05: ships got lost flying from the rear to far targets). A far task is the
        /// reinforcement rally (never a station defense) with no anchor a normal drop would accept within
        /// <see cref="EnemyForwardSpawnAnchors.BEACON_LEAD_RADIUS"/> (<see cref="IEnemyForwardSpawnAnchors.IsFarTask"/>);
        /// it is kept while the rally stays that close to it. A free wing serves it first; else the cheapest corvette
        /// (never the last ship) flies to the staging point and holds it. A lost corvette is replaced the next cycle.
        /// </summary>
        /// <param name="rally">The reinforcement rally when it is not a station defense; null otherwise.</param>
        /// <returns>The corvette serving as pathfinder (kept out of the task groups); null when none.</returns>
        public IShipEntity SelectPathfinder(IReadOnlyList<IShipEntity> ships, Vector3? rally)
        {
            _pathfinderTask = SelectPathfinderTask(rally);
            if (_pathfinder != null && !ships.Contains(_pathfinder))
            {
                _squadrons.ReleasePathfinderShip(
                    _entities.TryGetEntity(_pathfinder.EntityId, out IEntity entity) && !entity.Status.IsDestroyed
                        ? "unavailable" : EnemyWingPatrol.PATHFINDER_LOST);
                ClearPathfinder();
            }
            // A null task or a serving wing releases the corvette on the wing side.
            if (_squadrons.SetPathfinderTask(_pathfinderTask) || _pathfinderTask == null)
            {
                ClearPathfinder();
                return null;
            }
            if (ships.Count <= 1)
            {
                _squadrons.ReleasePathfinderShip("lastShip");
                ClearPathfinder();
                return null;
            }
            if (_pathfinder == null)
            {
                // The patrol corvette keeps patrolling.
                _pathfinderCandidates.Clear();
                foreach (IShipEntity ship in ships)
                {
                    if (ship != _ship)
                    {
                        _pathfinderCandidates.Add(ship);
                    }
                }

                _pathfinder = FindCheapest(_pathfinderCandidates);
            }
            if (_pathfinder == null)
            {
                return null;
            }
            // No safe staging point yet: the corvette waits where it is, out of the groups.
            if (!_squadrons.TryUsePathfinderShip(_pathfinder, out Vector3 staging))
            {
                return _pathfinder;
            }

            if (_pathfinderOrdered != staging)
            {
                using (ShipOrderTelemetry.Issue("pathfinder"))
                {
                    _orders.IssueMove(new[] { _entities.GetEntity(_pathfinder.EntityId) }, staging);
                }

                _pathfinderOrdered = staging;
            }
            return _pathfinder;
        }

        private Vector3? SelectPathfinderTask(Vector3? rally)
        {
            if (rally is not Vector3 point)
            {
                return null;
            }

            if (_pathfinderTask is Vector3 held && EnemyZoneGeometry.PlanarDistanceSquared(held, point) <=
                EnemyForwardSpawnAnchors.BEACON_LEAD_RADIUS * EnemyForwardSpawnAnchors.BEACON_LEAD_RADIUS)
            {
                return held;
            }

            return _anchors.IsFarTask(point) ? point : null;
        }

        private void ClearPathfinder()
        {
            _pathfinder = null;
            _pathfinderOrdered = null;
        }

        private IShipEntity FindCheapest(IReadOnlyList<IShipEntity> ships)
        {
            IShipEntity selected = null;
            float cheapest = float.MaxValue;
            foreach (IShipEntity ship in ships)
            {
                IEntity entity = _entities.GetEntity(ship.EntityId);
                if (entity.Status.ShipClass != ShipClass.Corvette ||
                    !_faction.ShipFactionData.TryGetValue(entity.GetFacade<IUnitTypeFacade>().UnitTypeId.ShipType, out var data) ||
                    data.Price > cheapest)
                {
                    continue;
                }

                if (data.Price == cheapest && selected != null && ship != _ship)
                {
                    continue;
                }

                cheapest = data.Price;
                selected = ship;
            }
            return selected;
        }

        internal static bool CanPatrol(EnemyAiDifficulty difficulty, int shipCount, bool stationCritical) =>
            difficulty != EnemyAiDifficulty.Easy && shipCount > 1 && !stationCritical;

        private void Log(IShipEntity ship, string action, string reason) => EnemyAiTelemetry.RecordEvent(
            _owner.Id, _owner.Faction, "patrolShip", $"ship={ship.EntityId};action={action};reason={reason}");
    }
}
