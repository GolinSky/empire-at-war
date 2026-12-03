using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Entities.Reinforcement;
using EmpireAtWar.Controllers.Factions;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Models.Players;
using UnityEngine;
using DefendPlatformEntity = EmpireAtWar.Battle.Entities.DefendPlatforms.DefendPlatform;

namespace EmpireAtWar.Services.Reinforcement
{
    public sealed class DefendPlatformReinforcementPlacement : IReinforcementPlacement
    {
        private readonly IReinforcementSpawnRule _spawnRule;
        private readonly ReinforcementPreviewFactory _previewFactory;
        private readonly ProductionModel _playerFactionModel;
        private readonly DefendPlatformFactory _defendPlatformFactory;
        private readonly UnitSpawnView _previewPrefab;
        private readonly PlayerId _owner;
        private readonly DefendPlatformType _platformType;

        public DefendPlatformReinforcementPlacement(
            IReinforcementSpawnRule spawnRule,
            ReinforcementPreviewFactory previewFactory,
            ProductionModel playerFactionModel,
            DefendPlatformFactory defendPlatformFactory,
            UnitSpawnView previewPrefab,
            PlayerId owner,
            DefendPlatformType platformType)
        {
            _spawnRule = spawnRule;
            _previewFactory = previewFactory;
            _playerFactionModel = playerFactionModel;
            _defendPlatformFactory = defendPlatformFactory;
            _previewPrefab = previewPrefab;
            _owner = owner;
            _platformType = platformType;
        }

        // Platforms turn like ships so their weapon arcs can face the threat.
        public bool IsRotatable => true;

        public UnitSpawnView CreatePreview() => _previewFactory.Create(_previewPrefab, Quaternion.identity);

        public Quaternion GetAutoFacing(Vector3 position) => _previewFactory.GetEnemyFacing(position);

        public bool IsPositionValid(Vector3 position, Quaternion rotation) => _spawnRule.CanSpawnStructure(_owner, position);

        public void Spawn(Vector3 position, Quaternion rotation)
        {
            DefendPlatformEntity platform = _defendPlatformFactory.Create(_owner, _platformType, position, rotation);
            platform.OnRelease += () =>
                _playerFactionModel.ReleaseStructure<DefendPlatformUnitRequest>(_platformType.ToString());
        }
    }
}
