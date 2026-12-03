using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>
    /// The player's reinforcement reserve on the authority: adds bought units and deploys a dropped batch.
    /// Owns the deploy and rejection events for both the authority and the local drag.
    /// </summary>
    public sealed class ReinforcementDeployment : IReinforcementPool, IReinforcementCommandHandler, IInitializable,
        ILateDisposable
    {
        private readonly ReinforcementModel _model;
        private readonly ReinforcementPlacementFactory _placementFactory;
        private readonly PlayerSlot _owner;
        private readonly IPlayerRegistry _playerRegistry;
        private readonly PlayerCommandHandlers _commandHandlers;

        public event Action<UnitRequest> ReinforcementDeployed;
        public event Action CapacityRejected;
        public event Action PlacementRejected;

        public ReinforcementDeployment(ReinforcementModel model, ReinforcementPlacementFactory placementFactory,
            PlayerSlot owner, IPlayerRegistry playerRegistry, PlayerCommandHandlers commandHandlers)
        {
            _model = model;
            _placementFactory = placementFactory;
            _owner = owner;
            _playerRegistry = playerRegistry;
            _commandHandlers = commandHandlers;
        }

        public void Initialize()
        {
            _playerRegistry.RegisterReinforcementReserve(_owner.Id, _model);
            _commandHandlers.RegisterReinforcements(_owner.Id, this);
        }

        public void LateDispose()
        {
            _playerRegistry.UnregisterReinforcementReserve(_owner.Id);
            _commandHandlers.UnregisterReinforcements(_owner.Id);
        }

        internal void ReportCapacityRejected() => CapacityRejected?.Invoke();

        internal void ReportPlacementRejected() => PlacementRejected?.Invoke();

        public void Add(UnitRequest request)
        {
            switch (request)
            {
                case ShipUnitRequest shipUnitRequest:
                    _model.UpdateShipData(shipUnitRequest);
                    _model.AddReinforcement(shipUnitRequest);
                    break;
                case SquadronUnitRequest squadronUnitRequest:
                    _model.UpdateSquadronData(squadronUnitRequest);
                    _model.AddReinforcement(squadronUnitRequest);
                    break;
                case MiningFacilityUnitRequest miningFacilityUnitRequest:
                    _model.AddReinforcement(miningFacilityUnitRequest);
                    break;
                case DefendPlatformUnitRequest defendPlatformUnitRequest:
                    _model.AddReinforcement(defendPlatformUnitRequest);
                    break;
                case SecondStationUnitRequest secondStationUnitRequest:
                    _model.AddReinforcement(secondStationUnitRequest);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(request));
            }
        }

        /// <summary>Authority side of a drop: blocked slots are skipped and their units stay in the reserve.</summary>
        public void Deploy(DeployReinforcementCommand command)
        {
            if (!TryFindReserve(command.Kind, command.Key, out UnitRequest request))
            {
                PlacementRejected?.Invoke();
                return;
            }

            if (!_placementFactory.TryCreate(request, out IReinforcementPlacement placement))
            {
                CapacityRejected?.Invoke();
                return;
            }

            bool usesCapacity = ReinforcementModel.UsesCapacity(request);
            bool isCapacityBlocked = false;
            int deployedCount = 0;
            Quaternion rotation = Quaternion.Euler(0f, command.Yaw, 0f);
            foreach (Vector3 slot in command.Slots)
            {
                if (_model.GetReserveCount(request) == 0) break;
                if (!placement.IsPositionValid(slot, rotation)) continue;
                if (usesCapacity && !_model.HasRoomFor(request))
                {
                    isCapacityBlocked = true;
                    break;
                }

                placement.Spawn(slot, rotation);
                _model.ConsumeReinforcement(request);
                deployedCount++;
                ReinforcementDeployed?.Invoke(request);
            }

            if (isCapacityBlocked || deployedCount == 0 && usesCapacity && !_model.HasRoomFor(request))
            {
                CapacityRejected?.Invoke();
            }
            else if (deployedCount == 0)
            {
                PlacementRejected?.Invoke();
            }
        }

        private bool TryFindReserve(UnitRequestKind kind, int key, out UnitRequest request)
        {
            foreach (KeyValuePair<UnitRequest, int> entry in _model.Reserve)
            {
                UnitRequestKey candidate = UnitRequestKey.From(entry.Key);
                if (candidate.Kind != kind || candidate.Key != key) continue;
                request = entry.Key;
                return true;
            }

            request = null;
            return false;
        }
    }
}
