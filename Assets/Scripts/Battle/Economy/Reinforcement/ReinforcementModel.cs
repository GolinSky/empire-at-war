using EmpireAtWar.Battle.Map;
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Economy
{
    public interface IReinforcementModelObserver : IModelObserver
    {
        event Action<int> OnCapacityChanged;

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

    public class ReinforcementModel : Model, IReinforcementModelObserver
    {
        private readonly ReinforcementData _data;
        private readonly Dictionary<ShipType, FactionData> _shipFactionData = new();
        private readonly Dictionary<SquadronType, FactionData> _squadronFactionData = new();
        private readonly Dictionary<UnitLimitKey, int> _reserveCounts = new();
        private readonly Dictionary<UnitLimitKey, UnitRequest> _reserveRequests = new();
        private readonly HashSet<long> _placedSquadrons = new();

        private int _currentUnitCapacity;

        public event Action<int> OnCapacityChanged;

        public event Action OnPlacementEnded;

        public event Action<UnitRequest, int> OnReserveCountChanged;

        public event Action<UnitRequest> OnReinforcementAdded;

        public int CurrentUnitCapacity
        {
            get => _currentUnitCapacity;
            private set
            {
                _currentUnitCapacity = value;
                OnCapacityChanged?.Invoke(_currentUnitCapacity);
            }
        }

        public int MaxUnitCapacity => _data.MaxUnitCapacity;
        public int CapacityLeft => MaxUnitCapacity - CurrentUnitCapacity;
        public bool IsTrySpawning { get; set; }
        public bool CanDeployPreview { get; set; }
        public bool HasReserve => _reserveCounts.Count > 0;

        public bool HasNonSquadronReserve
        {
            get
            {
                foreach (UnitRequest request in _reserveRequests.Values)
                {
                    if (request is not SquadronUnitRequest) return true;
                }

                return false;
            }
        }

        public ReinforcementModel(ReinforcementData data)
        {
            _data = data;
        }

        public void InvokePlacementEnded()
        {
            OnPlacementEnded?.Invoke();
        }

        /// <summary>Raised on every placement drag update and when placement is cancelled.</summary>
        public event Action PlacementHazardUpdated;

        /// <summary>The reinforcement-blocking hazard under the drag cursor; null when there is none.</summary>
        public SpaceHazardData PlacementHazard { get; private set; }

        public void UpdatePlacementHazard(SpaceHazardData hazard)
        {
            PlacementHazard = hazard;
            PlacementHazardUpdated?.Invoke();
        }

        /// <summary>Ships and squadrons count against population; structures never do.</summary>
        public static bool UsesCapacity(UnitRequest request) =>
            request is ShipUnitRequest || request is SquadronUnitRequest;

        public bool HasRoomFor(UnitRequest request) => request.FactionData.UnitCapacity <= CapacityLeft;

        /// <summary>How many reserve units of this kind fit under the population limit right now.</summary>
        public int GetDeployableCount(UnitRequest request)
        {
            int reserve = GetReserveCount(request);
            if (!UsesCapacity(request)) return reserve;
            int cost = request.FactionData.UnitCapacity;
            return cost > 0 ? Math.Min(reserve, CapacityLeft / cost) : reserve;
        }

        public bool CanSpawnUnit(ShipType shipType)
        {
            return _shipFactionData[shipType].UnitCapacity <= CapacityLeft;
        }

        public void AddUnitCapacity(ShipType shipType)
        {
            CurrentUnitCapacity += _shipFactionData[shipType].UnitCapacity;
        }

        public void RemoveUnitCapacity(ShipType shipType)
        {
            CurrentUnitCapacity -= _shipFactionData[shipType].UnitCapacity;
        }

        public void UpdateShipData(ShipUnitRequest shipUnitRequest)
        {
            if (!_shipFactionData.ContainsKey(shipUnitRequest.Key))
            {
                _shipFactionData.Add(shipUnitRequest.Key, shipUnitRequest.FactionData);
            }
        }

        public bool CanSpawnUnit(SquadronType squadronType)
        {
            return _squadronFactionData[squadronType].UnitCapacity <= CapacityLeft;
        }

        /// <summary>Placed squadrons that count against unit capacity; hangar squadrons never do.</summary>
        public IEnumerable<long> PlacedSquadrons => _placedSquadrons;

        public void AddUnitCapacity(SquadronType squadronType, long squadronId)
        {
            _placedSquadrons.Add(squadronId);
            CurrentUnitCapacity += _squadronFactionData[squadronType].UnitCapacity;
        }

        public void RemoveUnitCapacity(SquadronType squadronType, long squadronId)
        {
            _placedSquadrons.Remove(squadronId);
            CurrentUnitCapacity -= _squadronFactionData[squadronType].UnitCapacity;
        }

        public void UpdateSquadronData(SquadronUnitRequest squadronUnitRequest)
        {
            if (!_squadronFactionData.ContainsKey(squadronUnitRequest.Key))
            {
                _squadronFactionData.Add(squadronUnitRequest.Key, squadronUnitRequest.FactionData);
            }
        }

        public void AddReinforcement(UnitRequest unitRequest)
        {
            UnitLimitKey key = UnitLimitKey.From(unitRequest);
            _reserveCounts[key] = GetReserveCount(unitRequest) + 1;
            _reserveRequests[key] = unitRequest;
            OnReserveCountChanged?.Invoke(unitRequest, _reserveCounts[key]);
            OnReinforcementAdded?.Invoke(unitRequest);
        }

        /// <summary>Each kind of built unit waiting to be placed, with how many are waiting.</summary>
        public IEnumerable<KeyValuePair<UnitRequest, int>> Reserve
        {
            get
            {
                foreach (KeyValuePair<UnitLimitKey, int> entry in _reserveCounts)
                    yield return new KeyValuePair<UnitRequest, int>(_reserveRequests[entry.Key], entry.Value);
            }
        }

        public int GetReserveCount(UnitRequest request) =>
            _reserveCounts.TryGetValue(UnitLimitKey.From(request), out int count) ? count : 0;

        /// <summary>Online client: the host's population count; the client places no units itself.</summary>
        public void RestoreUnitCapacity(int current)
        {
            if (current != _currentUnitCapacity) CurrentUnitCapacity = current;
        }

        public void ConsumeReinforcement(UnitRequest request)
        {
            UnitLimitKey key = UnitLimitKey.From(request);
            int remaining = _reserveCounts[key] - 1;
            if (remaining == 0)
            {
                _reserveCounts.Remove(key);
                _reserveRequests.Remove(key);
            }
            else _reserveCounts[key] = remaining;
            OnReserveCountChanged?.Invoke(request, remaining);
        }
    }
}
