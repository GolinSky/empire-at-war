using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Players;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    /// <summary>
    /// Every ship each faction builds, from the faction definitions and the unit catalog. A ship data asset two factions
    /// share appears once per faction; <see cref="ShipRoleEntry.IsOwner"/> marks the one whose folder holds it (the first
    /// faction when no folder matches), and only that entry writes its roles.
    /// </summary>
    public static class ShipRoleRoster
    {
        private const string UNIT_CATALOG_PATH = "Assets/Settings/Data/Units/UnitCatalog.asset";

        public static List<ShipRoleEntry> Load()
        {
            UnitCatalog units = AssetDatabase.LoadAssetAtPath<UnitCatalog>(UNIT_CATALOG_PATH);
            var found = new List<(ShipData Ship, FactionType Faction, string FactionKey, float Price, string Path)>();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(FactionDefinition)))
            {
                FactionDefinition faction =
                    AssetDatabase.LoadAssetAtPath<FactionDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                foreach (KeyValuePair<ShipType, FactionData> ship in faction.Ships)
                {
                    string path = AssetDatabase.GUIDToAssetPath(units.GetShip(ship.Key).Data.AssetGUID);
                    found.Add((AssetDatabase.LoadAssetAtPath<ShipData>(path), faction.FactionType, faction.Key,
                        ship.Value.Price, path));
                }
            }
            var entries = new List<ShipRoleEntry>();
            foreach (var group in found.GroupBy(entry => entry.Ship))
            {
                var owner = group.FirstOrDefault(entry => entry.Path.Contains("/" + entry.FactionKey + "/"));
                if (owner.Ship == null) owner = group.First();
                foreach (var entry in group)
                    entries.Add(new ShipRoleEntry(entry.Ship, entry.Faction, entry.Price,
                        entry.Faction == owner.Faction));
            }
            return entries;
        }

        /// <summary>A faction class smaller than this compares with the class across every faction.</summary>
        public const int MIN_CLASS_MATES = 3;

        /// <summary>
        /// The ships of <paramref name="entry"/>'s faction and class, itself included. When that is fewer than
        /// <see cref="MIN_CLASS_MATES"/>, a median would only compare the ship with itself or split a pair, so it is
        /// every faction's ships of that class instead, each ship data asset once (its owner entry).
        /// </summary>
        public static List<ShipRoleEntry> ClassMates(IEnumerable<ShipRoleEntry> roster, ShipRoleEntry entry)
        {
            List<ShipRoleEntry> sameClass = roster.Where(mate => mate.Ship.ShipClass == entry.Ship.ShipClass).ToList();
            List<ShipRoleEntry> faction = sameClass.Where(mate => mate.Faction == entry.Faction).ToList();
            if (faction.Count >= MIN_CLASS_MATES) return faction;
            return sameClass.Where(mate => mate.IsOwner || mate.Ship == entry.Ship && mate.Faction == entry.Faction)
                .ToList();
        }
    }
}
