using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Assets;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>Turns a reinforcement request into the placement rules for that unit kind.</summary>
    public sealed class ReinforcementPlacementFactory
    {
        private readonly IReinforcementSpawnRule _spawnRule;
        private readonly IAssetService _assetService;

        private readonly ReinforcementPreviewFactory _previewFactory;
        private readonly ReinforcementModel _model;
        private readonly ReinforcementData _data;
        private readonly ProductionModel _playerFactionModel;
        private readonly ShipFactory _shipFactory;
        private readonly ISquadronSpawner _squadronSpawner;
        private readonly MiningFacilityFactory _miningFacilityFactory;
        private readonly DefendPlatformFactory _defendPlatformFactory;
        private readonly SpaceStationFactory _stationFactory;
        private readonly UnitCatalog _units;
        private readonly PlayerSlot _owner;

        public ReinforcementPlacementFactory(
            IReinforcementSpawnRule spawnRule,
            IAssetService assetService,
            ReinforcementPreviewFactory previewFactory,
            ReinforcementModel model,
            ReinforcementData data,
            ProductionModel playerFactionModel,
            ShipFactory shipFactory,
            ISquadronSpawner squadronSpawner,
            MiningFacilityFactory miningFacilityFactory,
            DefendPlatformFactory defendPlatformFactory,
            SpaceStationFactory stationFactory,
            UnitCatalog units,
            PlayerSlot owner)
        {
            _spawnRule = spawnRule;
            _assetService = assetService;
            _previewFactory = previewFactory;
            _model = model;
            _data = data;
            _playerFactionModel = playerFactionModel;
            _shipFactory = shipFactory;
            _squadronSpawner = squadronSpawner;
            _miningFacilityFactory = miningFacilityFactory;
            _defendPlatformFactory = defendPlatformFactory;
            _stationFactory = stationFactory;
            _units = units;
            _owner = owner;
        }

        /// <summary>Returns false when the population limit leaves no room for the unit.</summary>
        public bool TryCreate(UnitRequest request, out IReinforcementPlacement placement)
        {
            switch (request)
            {
                case ShipUnitRequest shipRequest when !_model.CanSpawnUnit(shipRequest.Key):
                case SquadronUnitRequest squadronRequest when !_model.CanSpawnUnit(squadronRequest.Key):
                    placement = null;
                    return false;
                case ShipUnitRequest shipRequest:
                    ShipDefinition ship = _units.GetShip(shipRequest.Key);
                    placement = new ShipReinforcementPlacement(_spawnRule, _previewFactory,
                        _model, _shipFactory, LoadPreview(ship.ReinforcementPreview.AssetGUID), _owner.Id,
                        shipRequest.Key,
                        _assetService.Load<ShipData>(ship.Data.AssetGUID).Height);
                    return true;
                case SquadronUnitRequest squadronRequest:
                    SquadronDefinition squadron = _units.GetSquadron(squadronRequest.Key);
                    placement = new SquadronReinforcementPlacement(_spawnRule,
                        _previewFactory, _model, _squadronSpawner, LoadPreview(squadron.ReinforcementPreview.AssetGUID),
                        _owner.Id, squadronRequest.Key);
                    return true;
                case MiningFacilityUnitRequest facilityRequest:
                    placement = new MiningFacilityReinforcementPlacement(_spawnRule, _previewFactory,
                        _playerFactionModel, _miningFacilityFactory, LoadPreview(_data.GetSpawnPrefabKey(facilityRequest.Key)),
                        _owner.Id, facilityRequest.Key);
                    return true;
                case DefendPlatformUnitRequest platformRequest:
                    placement = new DefendPlatformReinforcementPlacement(_spawnRule, _previewFactory,
                        _playerFactionModel, _defendPlatformFactory, LoadPreview(_data.GetSpawnPrefabKey(platformRequest.Key)),
                        _owner.Id, platformRequest.Key);
                    return true;
                case SecondStationUnitRequest:
                    placement = new SecondStationReinforcementPlacement(_spawnRule, _previewFactory,
                        _playerFactionModel, _stationFactory, LoadPreview(_data.GetSecondStationPrefabKey(_owner.Faction)),
                        _owner.Id, _owner.Faction);
                    return true;
                default:
                    throw new ArgumentOutOfRangeException(nameof(request));
            }
        }

        private UnitSpawnView LoadPreview(string key) => _assetService.LoadComponent<UnitSpawnView>(key);
    }
}
