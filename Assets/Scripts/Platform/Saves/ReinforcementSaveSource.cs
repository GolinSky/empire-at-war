using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Platform.Saves
{
    /// <summary>
    /// The human's built units waiting to be placed, and the bookkeeping of placed ones: restored ships and
    /// squadrons count against unit capacity again, placed structures against their structure limit.
    /// Only placed squadrons are counted, so hangar squadrons stay free even after their carrier is lost;
    /// capture-site facilities are not counted either, as when they were first built.
    /// </summary>
    public sealed class ReinforcementSaveSource : PlayerSaveSource
    {
        private readonly ReinforcementModel _reinforcements;
        private readonly ReinforcementDeployment _reinforcementService;
        private readonly ProductionModel _faction;
        private readonly IUnitRequestFactory _requests;
        private readonly FactionRoster _roster;
        private readonly FactionCatalog _factions;
        private readonly SaveMigrationSteps _migrations;
        private readonly StationLevelData _levels;

        public ReinforcementSaveSource(PlayerSaveRegistry registry, PlayerSlot owner, ReinforcementModel reinforcements,
            ReinforcementDeployment reinforcementService, ProductionModel faction, IUnitRequestFactory requests,
            FactionRoster roster, FactionCatalog factions, StationLevelData levels, SaveMigrationSteps migrations)
            : base(registry, owner)
        {
            _reinforcements = reinforcements;
            _reinforcementService = reinforcementService;
            _faction = faction;
            _requests = requests;
            _roster = roster;
            _factions = factions;
            _migrations = migrations;
            _levels = levels;
        }

        public override void Capture(PlayerSave save)
        {
            save.Reserve = _reinforcements.Reserve
                .SelectMany(entry => Enumerable.Repeat(UnitRequestSave.From(entry.Key), entry.Value)).ToArray();
            save.PaidSquadrons = _reinforcements.PlacedSquadrons.ToArray();
        }

        public override void RestoreBeforeUnits(PlayerSave save)
        {
            foreach (UnitRequestSave reserved in save.Reserve)
            {
                UnitRequest request = ShipRequestRestore.RestoreRequest(reserved, _requests, _roster,
                    _levels, _factions, _migrations);
                // A built structure keeps its limit slot while it waits to be placed.
                if (request is MiningFacilityUnitRequest || request is DefendPlatformUnitRequest ||
                    request is SecondStationUnitRequest)
                    _faction.ReserveStructure(request);
                // So does a built unique ship or squadron (hero, dreadnought): only one may be queued, in reserve or deployed.
                if (PurchaseLimits.IsUniqueRequest(request, out UnitTypeId unique))
                    _faction.SetUniqueReserved(unique, true);
                _reinforcementService.Add(request);
            }
        }

        public override void RestoreAfterUnits(PlayerSave save, BattleRestoreContext context)
        {
            foreach (UnitSave unit in context.Save.Units.Where(unit => unit.Owner == Owner))
            {
                if (unit.UnitType.IsShip)
                {
                    _reinforcements.UpdateShipData(ShipRequestRestore.RestoreShipRequest(
                        _requests, _roster, _factions, _migrations, unit.UnitType.ShipType));
                    _reinforcements.AddUnitCapacity(unit.UnitType.ShipType);
                    ShipType shipType = unit.UnitType.ShipType;
                    context.Ships[unit.Id].GetFacade<IUnitDestroyedFacade>().Destroyed +=
                        () => _reinforcements.RemoveUnitCapacity(shipType);
                }
                else if (save.PaidSquadrons.Contains(unit.Id))
                {
                    var squadronType = unit.UnitType.SquadronType;
                    long squadronId = unit.Id;
                    _reinforcements.UpdateSquadronData(_requests.ConstructUnitRequest(
                        _roster.Squadrons[squadronType], squadronType));
                    _reinforcements.AddUnitCapacity(squadronType, squadronId);
                    context.Squadrons[squadronId].Released +=
                        () => _reinforcements.RemoveUnitCapacity(squadronType, squadronId);
                }
            }

            foreach (StructureSave structure in context.Save.Structures.Where(structure =>
                         structure.Owner == Owner && structure.Kind == StructureKind.SecondStation))
            {
                _faction.ReserveStructure(_requests.ConstructSecondStationRequest(_levels.GetSecondStationFactionData(_roster.FactionType)));
                context.SecondStations[structure.Id].GetFacade<IUnitDestroyedFacade>().Destroyed += () =>
                    _faction.ReleaseStructure<SecondStationUnitRequest>(SecondStationUnitRequest.REQUEST_ID);
            }

            foreach (StructureSave structure in OwnedPlacedStructures(context))
            {
                if (structure.Kind == StructureKind.MiningFacility)
                {
                    MiningFacilityType type = structure.MiningFacilityType;
                    _faction.ReserveStructure(_requests.ConstructUnitRequest(_roster.MiningFacilities[type], type));
                    context.MiningFacilities[structure.Id].GetFacade<IUnitDestroyedFacade>().Destroyed += () =>
                        _faction.ReleaseStructure<MiningFacilityUnitRequest>(StructureKeys.Get(type));
                }
                else
                {
                    DefendPlatformType type = structure.DefendPlatformType;
                    _faction.ReserveStructure(_requests.ConstructUnitRequest(_roster.DefendPlatforms[type], type));
                    context.DefendPlatforms[structure.Id].GetFacade<IUnitDestroyedFacade>().Destroyed += () =>
                        _faction.ReleaseStructure<DefendPlatformUnitRequest>(StructureKeys.Get(type));
                }
            }
        }

        private IEnumerable<StructureSave> OwnedPlacedStructures(BattleRestoreContext context) =>
            context.Save.Structures.Where(structure => structure.Owner == Owner &&
                structure.Kind is not (StructureKind.SpaceStation or StructureKind.SecondStation) &&
                !context.SiteFacilities.Contains(structure.Id));
    }
}
