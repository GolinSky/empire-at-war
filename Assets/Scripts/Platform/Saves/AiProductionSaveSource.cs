using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Platform.Saves
{
    /// <summary>
    /// The AI's station level, research, paid builds and unit limits. Restored ships, paid squadrons, and
    /// structures not built by a capture site take their limit slots again, as when they were built.
    /// </summary>
    public sealed class AiProductionSaveSource : PlayerSaveSource
    {
        private readonly EnemyFactionModel _faction;
        private readonly FactionResearchModel _research;
        private readonly EnemyProductionService _controller;
        private readonly EnemyUnitLimitModel _limits;
        private readonly IUnitRequestFactory _requests;
        private readonly FactionRoster _roster;
        private readonly FactionCatalog _factions;
        private readonly SaveMigrationSteps _migrations;
        private readonly StationLevelData _levels;
        private readonly IProductionAccess _production;
        private readonly SecondStationLevelModel _secondStation;

        public AiProductionSaveSource(PlayerSaveRegistry registry, PlayerSlot owner, EnemyFactionModel faction,
            FactionResearchModel research, EnemyProductionService controller, EnemyUnitLimitModel limits,
            IUnitRequestFactory requests, FactionRoster roster, FactionCatalog factions, StationLevelData levels,
            IProductionAccess production, SecondStationLevelModel secondStation, SaveMigrationSteps migrations)
            : base(registry, owner)
        {
            _secondStation = secondStation;
            _production = production;
            _faction = faction;
            _research = research;
            _controller = controller;
            _limits = limits;
            _requests = requests;
            _roster = roster;
            _factions = factions;
            _migrations = migrations;
            _levels = levels;
        }

        public override void Capture(PlayerSave save)
        {
            save.StationLevel = _faction.CurrentLevel;
            save.SecondStationLevel = _secondStation.CurrentLevel;
            save.AiAdditionalStationsBuilt = _faction.AdditionalStationsBuilt;
            save.Research = ResearchSave.CaptureAll(_research);
            save.PendingBuilds = _controller.PendingBuilds
                .Select(build => UnitRequestSave.From(build.Request, build.TimeLeft)).ToArray();
            save.ShipOrders = _limits.ShipOrdersCount;
            save.PaidSquadrons = _controller.BuiltSquadrons.ToArray();
        }

        public override void RestoreBeforeUnits(PlayerSave save)
        {
            // A hosted ally copies its host's level.
            if (_production.ProductionHost == Owner) _faction.CurrentLevel = save.StationLevel;
            _faction.AdditionalStationsBuilt = save.AiAdditionalStationsBuilt;
            // Older saves can still show the retained level of a destroyed second station.
            if (_faction.AdditionalStationsBuilt == 0 && save.SecondStationLevel > 1)
                _faction.AdditionalStationsBuilt = 1;
            _secondStation.CurrentLevel = save.SecondStationLevel;
            ResearchSave.RestoreAll(save.Research, _research);
            for (int i = 0; i < save.ShipOrders; i++) _limits.RecordShipOrder();
            foreach (UnitRequestSave build in save.PendingBuilds)
                _controller.RestorePendingBuild(ShipRequestRestore.RestoreRequest(build, _requests, _roster,
                    _levels, _factions, _migrations), build.TimeLeft);
        }

        public override void RestoreAfterUnits(PlayerSave save, BattleRestoreContext context)
        {
            foreach (UnitSave unit in context.Save.Units.Where(unit => unit.Owner == Owner))
            {
                if (unit.UnitType.IsShip)
                {
                    var shipType = unit.UnitType.ShipType;
                    _controller.AdoptShip(context.Ships[unit.Id],
                        ShipRequestRestore.RestoreShipRequest(_requests, _roster, _factions, _migrations, shipType));
                }
                else if (save.PaidSquadrons.Contains(unit.Id))
                {
                    var squadronType = unit.UnitType.SquadronType;
                    _controller.AdoptSquadron(context.Squadrons[unit.Id],
                        _requests.ConstructUnitRequest(_roster.Squadrons[squadronType], squadronType));
                }
            }

            foreach (StructureSave structure in context.Save.Structures.Where(structure =>
                         structure.Owner == Owner && structure.Kind == StructureKind.SecondStation))
                _controller.AdoptSecondStation(context.SecondStations[structure.Id],
                    _requests.ConstructSecondStationRequest(_levels.GetSecondStationFactionData(_roster.FactionType)));

            foreach (StructureSave structure in context.Save.Structures.Where(structure => structure.Owner == Owner &&
                         structure.Kind is not (StructureKind.SpaceStation or StructureKind.SecondStation) &&
                         !context.SiteFacilities.Contains(structure.Id)))
            {
                if (structure.Kind == StructureKind.MiningFacility)
                    _controller.AdoptMiningFacility(context.MiningFacilities[structure.Id], _requests.ConstructUnitRequest(
                        _roster.MiningFacilities[structure.MiningFacilityType], structure.MiningFacilityType));
                else
                    _controller.AdoptDefendPlatform(context.DefendPlatforms[structure.Id], _requests.ConstructUnitRequest(
                        _roster.DefendPlatforms[structure.DefendPlatformType], structure.DefendPlatformType));
            }
        }
    }
}
