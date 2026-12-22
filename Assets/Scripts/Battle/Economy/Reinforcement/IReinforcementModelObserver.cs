using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Economy
{
    public interface IReinforcementModelObserver : IModelObserver
    {
        event Action<int> OnCapacityChanged;

        /// <summary>A drag placement began; the value tells whether the player may turn the unit.</summary>
        event Action<bool> OnPlacementStarted;

        event Action OnPlacementEnded;

        event Action<UnitRequest, int> OnReserveCountChanged;

        event Action<UnitRequest> OnReinforcementAdded;

        bool IsTrySpawning { get; }
        int MaxUnitCapacity { get; }
        int CurrentUnitCapacity { get; }
        int CapacityLeft { get; }
        bool HasReserve { get; }
        IEnumerable<KeyValuePair<UnitRequest, int>> Reserve { get; }

        bool CanSpawnUnit(ShipType shipType);

        bool CanSpawnUnit(SquadronType squadronType);
    }
}
