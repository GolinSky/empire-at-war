using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Platform.Saves
{
    /// <summary>The human's station level, research and production queue; queued items are already paid for.</summary>
    public sealed class HumanProductionSaveSource : PlayerSaveSource
    {
        private readonly ProductionModel _faction;
        private readonly FactionResearchModel _research;
        private readonly ProductionService _factionService;
        private readonly IEconomyProvider _economyProvider;
        private readonly IUnitRequestFactory _requests;
        private readonly FactionRoster _roster;
        private readonly FactionCatalog _factions;
        private readonly SaveMigrationSteps _migrations;
        private readonly StationLevelData _levels;
        private readonly SecondStationLevelModel _secondStation;

        public HumanProductionSaveSource(PlayerSaveRegistry registry, PlayerSlot owner, ProductionModel faction,
            FactionResearchModel research, ProductionService factionService, IEconomyProvider economyProvider,
            IUnitRequestFactory requests, FactionRoster roster, FactionCatalog factions, StationLevelData levels,
            SecondStationLevelModel secondStation, SaveMigrationSteps migrations)
            : base(registry, owner)
        {
            _secondStation = secondStation;
            _faction = faction;
            _research = research;
            _factionService = factionService;
            _economyProvider = economyProvider;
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
            save.Research = ResearchSave.CaptureAll(_research);
            save.Production = _faction.QueuedItems
                .Select(item => UnitRequestSave.From(item.UnitRequest, item.RemainingBuildTime)).ToArray();
        }

        public override void RestoreBeforeUnits(PlayerSave save)
        {
            _faction.CurrentLevel = save.StationLevel;
            _secondStation.CurrentLevel = save.SecondStationLevel;
            _economyProvider.RecalculateIncome(_factionService.StationIncomeSource);
            ResearchSave.RestoreAll(save.Research, _research);
            _faction.RestoreQueue(save.Production.Select(item =>
                new ProductionQueueItem(ShipRequestRestore.RestoreRequest(item, _requests, _roster,
                    _levels, _factions, _migrations), item.TimeLeft)));
        }
    }
}
