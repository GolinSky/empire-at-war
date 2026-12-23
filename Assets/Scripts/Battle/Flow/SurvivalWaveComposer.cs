using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>
    /// Builds a Survival wave from the attacker's roster, so balance and roster changes need no wave edits.
    /// Wave N fields every ship unlocked at level N or below. Each tier sends the same unit total for every
    /// faction: <see cref="UNITS_PER_ROSTER_SLOT"/> per ship of the largest roster at that tier, split over
    /// the faction's ships at that tier; unique ships come alone. One unlocked squadron type joins each
    /// wave, rotating through the non-unique roster, with one more squadron per wave.
    /// </summary>
    public sealed class SurvivalWaveComposer
    {
        private const int UNITS_PER_ROSTER_SLOT = 2;
        private const int MAX_SPAWN_GROUPS = 4;

        private readonly FactionCatalog _catalog;

        public SurvivalWaveComposer(FactionCatalog catalog)
        {
            _catalog = catalog;
        }

        public int GetSpawnGroupCount(int wave) => Math.Min(wave, MAX_SPAWN_GROUPS);

        public IReadOnlyList<SurvivalWaveEntry> Compose(FactionType faction, int wave)
        {
            FactionDefinition roster = _catalog.Get(faction);
            List<SurvivalWaveEntry> entries = new();
            for (int tier = 1; tier <= wave; tier++) AddTier(roster, tier, entries);

            AddSquadron(roster, wave, entries);
            return entries;
        }

        private void AddTier(FactionDefinition roster, int tier, List<SurvivalWaveEntry> entries)
        {
            KeyValuePair<ShipType, FactionData>[] ships = GetTierShips(roster, tier).ToArray();
            if (ships.Length == 0) return;

            int total = UNITS_PER_ROSTER_SLOT * _catalog.Factions
                .Max(faction => GetTierShips(faction, tier).Count());
            KeyValuePair<ShipType, FactionData>[] regular = ships.Where(ship => !ship.Value.IsUnique).ToArray();
            int share = regular.Length == 0 ? 0 : Math.Max(0, total - (ships.Length - regular.Length));
            int index = 0;
            foreach (KeyValuePair<ShipType, FactionData> ship in ships)
            {
                int quantity = ship.Value.IsUnique
                    ? 1
                    : Math.Max(1, share / regular.Length + (index++ < share % regular.Length ? 1 : 0));
                entries.Add(new SurvivalWaveEntry(UnitTypeId.Ship(ship.Key), quantity));
            }
        }

        private IEnumerable<KeyValuePair<ShipType, FactionData>> GetTierShips(FactionDefinition roster, int tier) =>
            roster.Ships.Where(ship => ship.Value.AvailableLevel == tier && !IsMerchantShip(ship.Key));

        /// <summary>
        /// A ship the Merchant Space Dock sells to several factions belongs to none of them (the pirate ships), so no
        /// attack wave fields it (user 2026-12-22). A dock ship of one faction is that faction's own and stays.
        /// </summary>
        private bool IsMerchantShip(ShipType ship) =>
            _catalog.Factions.Count(faction => faction.DockShips.Contains(ship)) > 1;

        private static void AddSquadron(FactionDefinition roster, int wave, List<SurvivalWaveEntry> entries)
        {
            SquadronType[] squadrons = roster.Squadrons
                .Where(squadron => !squadron.Value.IsUnique && squadron.Value.AvailableLevel <= wave)
                .Select(squadron => squadron.Key).ToArray();
            if (squadrons.Length == 0) return;

            entries.Add(new SurvivalWaveEntry(UnitTypeId.Squadron(squadrons[(wave - 1) % squadrons.Length]), wave + 1));
        }
    }
}
