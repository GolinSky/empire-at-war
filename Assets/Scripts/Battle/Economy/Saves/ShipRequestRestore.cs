using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>Saved ship purchases a roster can restore, including the legacy Rebel Quasar Fire.</summary>
    public static class ShipRequestRestore
    {
        internal static bool CanRestoreShip(FactionRoster roster, ShipType shipType) =>
            roster.Ships.ContainsKey(shipType) || IsLegacyRebelQuasar(roster, shipType);

        internal static ShipUnitRequest RestoreShipRequest(IUnitRequestFactory factory, FactionRoster roster,
            FactionCatalog factions, ShipType shipType) =>
            factory.ConstructUnitRequest(IsLegacyRebelQuasar(roster, shipType)
                ? factions.Get(KnownFactions.EMPIRE).Ships[shipType]
                : roster.Ships[shipType], shipType);

        private static bool IsLegacyRebelQuasar(FactionRoster roster, ShipType shipType) =>
            roster.FactionType == KnownFactions.REBELLION && shipType == KnownShips.QUASAR_FIRE;
    }
}
