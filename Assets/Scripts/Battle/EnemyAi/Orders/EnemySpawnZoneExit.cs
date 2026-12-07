using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// W55: ships of a group that rebuilds or holds leave the own spawn (default) zone in one compact formation; each
    /// keeps its exit point until it is out. One per <see cref="EnemyUnitCommander"/>.
    /// </summary>
    internal sealed class EnemySpawnZoneExit
    {
        private readonly IReinforcementZonesSystem _reinforcementZonesSystem;
        private readonly IEntityLocator _entityLocator;
        private readonly IUnitOrderService _unitOrderService;
        private readonly PlayerId _owner;
        private readonly Dictionary<IShipEntity, Vector3> _zoneExitTargets =
            new Dictionary<IShipEntity, Vector3>();

        internal EnemySpawnZoneExit(IReinforcementZonesSystem reinforcementZonesSystem, IEntityLocator entityLocator,
            IUnitOrderService unitOrderService, PlayerId owner)
        {
            _reinforcementZonesSystem = reinforcementZonesSystem;
            _entityLocator = entityLocator;
            _unitOrderService = unitOrderService;
            _owner = owner;
        }

        /// <summary>The ship no longer leaves the spawn zone (it left, died or its group moves on).</summary>
        internal void Forget(IShipEntity ship) => _zoneExitTargets.Remove(ship);

        internal void Clear() => _zoneExitTargets.Clear();

        internal void MoveShipsOut(IReadOnlyList<IShipEntity> ships)
        {
            List<IShipEntity> unassignedShips = new List<IShipEntity>();
            List<IEntity> unassignedEntities = new List<IEntity>();
            List<FormationPoint> positions = new List<FormationPoint>();
            List<float> radii = new List<float>();
            float maximumRadius = 0f;
            foreach (IShipEntity ship in ships)
            {
                if (!_entityLocator.TryGetEntity(ship.EntityId, out IEntity shipEntity) ||
                    shipEntity.Status.IsDestroyed)
                {
                    _zoneExitTargets.Remove(ship);
                    continue;
                }

                if (_zoneExitTargets.TryGetValue(ship, out Vector3 target))
                {
                    if (_reinforcementZonesSystem.TryGetDefaultZoneExitPosition(
                            _owner, ship.WorldPosition, ship.NavigationRadius, out _))
                    {
                        using (ShipOrderTelemetry.Issue("commander"))
                        {
                            _unitOrderService.IssueMove(new[] { shipEntity }, new[] { target });
                        }

                        continue;
                    }
                    _zoneExitTargets.Remove(ship);
                }

                if (!_reinforcementZonesSystem.TryGetDefaultZoneExitPosition(
                        _owner,
                        ship.WorldPosition,
                        ship.NavigationRadius,
                        out _))
                {
                    _zoneExitTargets.Remove(ship);
                    if (ship.CurrentOrder != UnitOrderType.None)
                    {
                        using (ShipOrderTelemetry.Issue("commander"))
                        {
                            _unitOrderService.IssueStop(new[] { shipEntity });
                        }
                    }

                    continue;
                }

                unassignedShips.Add(ship);
                unassignedEntities.Add(shipEntity);
                positions.Add(ToPoint(ship.WorldPosition));
                radii.Add(ship.NavigationRadius);
                maximumRadius = Mathf.Max(maximumRadius, ship.NavigationRadius);
            }

            if (unassignedShips.Count == 0)
            {
                return;
            }

            float formationClearance = maximumRadius *
                (2f * Mathf.Ceil(Mathf.Sqrt(unassignedShips.Count)) + 1f);
            if (!_reinforcementZonesSystem.TryGetDefaultZoneExitPosition(
                    _owner, unassignedShips[0].WorldPosition,
                    formationClearance, out Vector3 exitPosition))
            {
                throw new InvalidOperationException("An exiting fleet requires its default zone.");
            }

            List<FormationPoint> destinations = new List<FormationPoint>();
            FormationLayout.CalculateCompactDestinations(positions, radii,
                ToPoint(exitPosition), destinations);
            for (int i = 0; i < unassignedShips.Count; i++)
            {
                Vector3 target = ToVector(destinations[i]);
                _zoneExitTargets.Add(unassignedShips[i], target);
                using (ShipOrderTelemetry.Issue("commander"))
                {
                    _unitOrderService.IssueMove(new[] { unassignedEntities[i] }, new[] { target });
                }
            }
        }
    }
}
