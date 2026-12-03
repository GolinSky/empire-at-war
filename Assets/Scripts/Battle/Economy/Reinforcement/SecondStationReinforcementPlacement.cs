using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Economy
{
    public sealed class SecondStationReinforcementPlacement : IReinforcementPlacement
    {
        private readonly IReinforcementSpawnRule _spawnRule;
        private readonly ReinforcementPreviewFactory _previewFactory;
        private readonly ProductionModel _playerFactionModel;
        private readonly SpaceStationFactory _stationFactory;
        private readonly UnitSpawnView _previewPrefab;
        private readonly PlayerId _owner;
        private readonly FactionType _faction;

        public SecondStationReinforcementPlacement(
            IReinforcementSpawnRule spawnRule,
            ReinforcementPreviewFactory previewFactory,
            ProductionModel playerFactionModel,
            SpaceStationFactory stationFactory,
            UnitSpawnView previewPrefab,
            PlayerId owner,
            FactionType faction)
        {
            _spawnRule = spawnRule;
            _previewFactory = previewFactory;
            _playerFactionModel = playerFactionModel;
            _stationFactory = stationFactory;
            _previewPrefab = previewPrefab;
            _owner = owner;
            _faction = faction;
        }

        // Structures keep their fixed spawn rotation.
        public bool IsRotatable => false;

        public UnitSpawnView CreatePreview() => _previewFactory.Create(_previewPrefab, Quaternion.identity);

        public Quaternion GetAutoFacing(Vector3 position) => throw new System.NotSupportedException();

        public bool IsPositionValid(Vector3 position, Quaternion rotation) => _spawnRule.CanSpawnStructure(_owner, position);

        public void Spawn(Vector3 position, Quaternion rotation)
        {
            IEntity station = _stationFactory.CreateSecond(_owner, _faction, position);
            station.GetFacade<IUnitDestroyedFacade>().Destroyed += () =>
                _playerFactionModel.ReleaseStructure<SecondStationUnitRequest>(SecondStationUnitRequest.REQUEST_ID);
        }
    }
}
