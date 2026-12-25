using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Game.Content;
using EmpireAtWar.Platform.Saves;

namespace EmpireAtWar.Game.Saves
{
    /// <summary>The Rebellion sold the Quasar Fire before the Empire did; its saved ones keep the Empire's price and limits.</summary>
    public sealed class RebelQuasarFirePurchase : ISaveMigrationStep
    {
        public int Order => 20;

        public bool TryGetShipSeller(FactionType player, ShipType ship, out FactionType seller)
        {
            seller = KnownFactions.EMPIRE;
            return player == KnownFactions.REBELLION && ship == KnownShips.QUASAR_FIRE;
        }
    }
}
