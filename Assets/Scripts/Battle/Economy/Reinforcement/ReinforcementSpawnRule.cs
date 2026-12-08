using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;

namespace EmpireAtWar.Battle.Economy
{
    public sealed class ReinforcementSpawnRule : IReinforcementSpawnRule
    {
        private readonly IVisionService _vision;
        private readonly IBattleAreaService _areas;
        private readonly IShipSpawnClearance _shipClearance;
        private readonly IShipSpawnReachability _shipReachability;
        private readonly IStructureSpawnClearance _structureClearance;
        private readonly IMapModelObserver _mapModel;
        private readonly IHazardService _hazards;

        public ReinforcementSpawnRule(
            IVisionService vision,
            IBattleAreaService areas,
            IShipSpawnClearance shipClearance,
            IShipSpawnReachability shipReachability,
            IStructureSpawnClearance structureClearance,
            IMapModelObserver mapModel,
            IHazardService hazards)
        {
            _vision = vision;
            _areas = areas;
            _shipClearance = shipClearance;
            _shipReachability = shipReachability;
            _structureClearance = structureClearance;
            _mapModel = mapModel;
            _hazards = hazards;
        }

        public bool IsOpen(PlayerId team, Vector3 position) =>
            IsVisibleAndInBounds(team, position) && !_areas.IsBlocked(team, position);

        private bool IsVisibleAndInBounds(PlayerId team, Vector3 position)
        {
            Vector2 min = _mapModel.SizeRange.Min;
            Vector2 max = _mapModel.SizeRange.Max;
            return position.x >= min.x && position.x <= max.x &&
                   position.z >= min.y && position.z <= max.y &&
                   _vision.IsVisible(team, position) &&
                   !_hazards.BlocksReinforcement(position);
        }

        public bool CanSpawnShip(PlayerId owner, ShipType shipType, Vector3 position) =>
            IsOpen(owner, position) && _shipClearance.IsClear(owner, shipType, position) &&
            _shipReachability.IsReachable(owner, shipType, position);

        public bool CanSpawnShip(PlayerId owner, ShipType shipType, Vector3 position, Quaternion rotation) =>
            IsOpen(owner, position) && _shipClearance.IsClear(shipType, position, rotation) &&
            _shipReachability.IsReachable(owner, shipType, position);

        public bool CanLaunchStationDefenseShip(PlayerId owner, ShipType shipType, Vector3 position) =>
            IsOpenForStationDefense(owner, position) && _shipClearance.IsClear(owner, shipType, position) &&
            _shipReachability.IsReachable(owner, shipType, position);

        public bool CanLaunchStationDefenseShip(PlayerId owner, ShipType shipType, Vector3 position,
            Quaternion rotation) =>
            IsOpenForStationDefense(owner, position) && _shipClearance.IsClear(shipType, position, rotation) &&
            _shipReachability.IsReachable(owner, shipType, position);

        private bool IsOpenForStationDefense(PlayerId owner, Vector3 position)
        {
            if (!IsVisibleAndInBounds(owner, position))
            {
                return false;
            }

            var blockers = _areas.Get(BattleAreaLayer.SpawnBlock);
            for (int i = 0; i < blockers.Count; i++)
            {
                if (blockers[i].Owner.IsNone && blockers[i].Contains(position, 0f))
                {
                    return false;
                }
            }

            return true;
        }

        public bool IsOpenForStructure(PlayerId owner, Vector3 position) =>
            IsOpen(owner, position) && !_areas.IsStructureExcluded(position, _structureClearance.Radius);

        public bool CanSpawnStructure(PlayerId owner, Vector3 position) =>
            IsOpenForStructure(owner, position) && _structureClearance.IsClear(position);
    }
}
