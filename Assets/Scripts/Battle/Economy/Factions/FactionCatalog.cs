using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>All playable factions. A new faction is one <see cref="FactionDefinition"/> added here.</summary>
    [CreateAssetMenu(fileName = nameof(FactionCatalog), menuName = "Data/Factions/FactionCatalog")]
    public class FactionCatalog : Data
    {
        [SerializeField] private FactionDefinition[] factions;

        public IReadOnlyList<FactionDefinition> Factions => factions;

        public FactionDefinition Get(FactionType factionType)
        {
            foreach (FactionDefinition faction in factions)
                if (faction.FactionType == factionType) return faction;
            throw new KeyNotFoundException($"No faction definition for faction id {(int)factionType}.");
        }

        public FactionDefinition Get(FactionId id) =>
            TryGet(id, out FactionDefinition definition)
                ? definition
                : throw new KeyNotFoundException($"No faction definition for {id}.");

        /// <summary>False for <see cref="FactionId.None"/> and for an id no faction has.</summary>
        public bool TryGet(FactionId id, out FactionDefinition definition)
        {
            foreach (FactionDefinition faction in factions)
            {
                if (faction.Id == id)
                {
                    definition = faction;
                    return true;
                }
            }

            definition = null;
            return false;
        }

        public bool TryGetByKey(string key, out FactionDefinition definition)
        {
            foreach (FactionDefinition faction in factions)
            {
                if (faction.Key == key)
                {
                    definition = faction;
                    return true;
                }
            }

            definition = null;
            return false;
        }

        public FactionDefinition GetByKey(string key) =>
            TryGetByKey(key, out FactionDefinition definition)
                ? definition
                : throw new KeyNotFoundException($"No faction definition with key '{key}'.");

        public bool Contains(FactionType factionType)
        {
            foreach (FactionDefinition faction in factions)
            {
                if (faction.FactionType == factionType)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The faction's place in <see cref="Factions"/>, which is also its row in every faction dropdown.</summary>
        public int IndexOf(FactionType factionType)
        {
            for (int index = 0; index < factions.Length; index++)
            {
                if (factions[index].FactionType == factionType)
                {
                    return index;
                }
            }

            throw new KeyNotFoundException($"No faction definition for faction id {(int)factionType}.");
        }

        /// <summary>The faction in a dropdown row; the reverse of <see cref="IndexOf"/>.</summary>
        public FactionDefinition At(int index) => factions[index];

        /// <summary>Dropdown rows in <see cref="Factions"/> order.</summary>
        public string[] GetDisplayNames() => Array.ConvertAll(factions, faction => faction.DisplayName);

        public FactionData GetShipFactionData(ShipType shipType) =>
            TryGetShipFactionData(shipType, out FactionData data)
                ? data
                : throw new KeyNotFoundException($"No faction data for ship {UnitKeys.Get(shipType)}.");

        /// <summary>False for a ship no roster builds, such as one retired from the game but still in old saves.</summary>
        public bool TryGetShipFactionData(ShipType shipType, out FactionData data)
        {
            foreach (FactionDefinition faction in factions)
                if (faction.Ships.TryGetValue(shipType, out data)) return true;
            data = null;
            return false;
        }

        /// <summary>
        /// The faction this ship belongs to: <paramref name="owner"/> when its roster builds the ship
        /// (ships such as the Tector sit in several rosters), otherwise the first faction that builds it.
        /// </summary>
        public FactionType GetShipFaction(ShipType shipType, FactionType owner)
        {
            if (Get(owner).Ships.ContainsKey(shipType)) return owner;
            foreach (FactionDefinition faction in factions)
                if (faction.Ships.ContainsKey(shipType)) return faction.FactionType;
            throw new KeyNotFoundException($"No faction builds ship {UnitKeys.Get(shipType)}.");
        }

        /// <summary>The faction this squadron belongs to; same rule as <see cref="GetShipFaction"/>.</summary>
        public FactionType GetSquadronFaction(SquadronType squadronType, FactionType owner)
        {
            if (Get(owner).Squadrons.ContainsKey(squadronType)) return owner;
            foreach (FactionDefinition faction in factions)
                if (faction.Squadrons.ContainsKey(squadronType)) return faction.FactionType;
            throw new KeyNotFoundException($"No faction fields squadron {UnitKeys.Get(squadronType)}.");
        }

        public FactionData GetSquadronFactionData(SquadronType squadronType) =>
            TryGetSquadronFactionData(squadronType, out FactionData data)
                ? data
                : throw new KeyNotFoundException($"No faction data for squadron {UnitKeys.Get(squadronType)}.");

        /// <summary>False for a squadron no roster fields; same rule as <see cref="TryGetShipFactionData"/>.</summary>
        public bool TryGetSquadronFactionData(SquadronType squadronType, out FactionData data)
        {
            foreach (FactionDefinition faction in factions)
                if (faction.Squadrons.TryGetValue(squadronType, out data)) return true;
            data = null;
            return false;
        }
    }
}
