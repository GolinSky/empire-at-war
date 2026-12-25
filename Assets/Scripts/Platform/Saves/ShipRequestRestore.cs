using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Platform.Saves
{
    /// <summary>
    /// Saved purchases a roster can restore, including ships its faction no longer sells
    /// (<see cref="ISaveMigrationStep.TryGetShipSeller"/>).
    /// </summary>
    public static class ShipRequestRestore
    {
        internal static bool CanRestoreShip(FactionRoster roster, SaveMigrationSteps migrations, ShipType shipType) =>
            roster.Ships.ContainsKey(shipType) || migrations.TryGetShipSeller(roster.FactionType, shipType, out _);

        internal static ShipUnitRequest RestoreShipRequest(IUnitRequestFactory factory, FactionRoster roster,
            FactionCatalog factions, SaveMigrationSteps migrations, ShipType shipType) =>
            factory.ConstructUnitRequest(migrations.TryGetShipSeller(roster.FactionType, shipType, out FactionType seller)
                ? factions.Get(seller).Ships[shipType]
                : roster.Ships[shipType], shipType);

        internal static UnitRequest RestoreRequest(UnitRequestSave save, IUnitRequestFactory factory, FactionRoster roster,
            StationLevelData levels, FactionCatalog factions, SaveMigrationSteps migrations) =>
            save.Kind == UnitRequestKind.Ship
                ? RestoreShipRequest(factory, roster, factions, migrations, (ShipType)save.Key)
                : save.ToRequest(factory, roster, levels);
    }
}
