using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using UnityEngine;
using EmpireAtWar.Core;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>Every super weapon and its purchase data; factions pick from it.</summary>
    [CreateAssetMenu(fileName = nameof(SuperWeaponCatalog), menuName = "Data/Factions/SuperWeaponCatalog")]
    public class SuperWeaponCatalog : Data
    {
        [SerializeField] private List<SuperWeaponDefinition> superWeapons = new List<SuperWeaponDefinition>();
        [SerializeField] private DictionaryWrapper<SuperWeaponType, FactionData> entries;

        public FactionData Get(SuperWeaponType type) => entries.Dictionary[type];

        public IReadOnlyList<SuperWeaponDefinition> SuperWeapons => superWeapons;

        public IEnumerable<SuperWeaponType> Types => superWeapons.Select(superWeapon => superWeapon.SuperWeaponType);

        public bool Contains(SuperWeaponType type) =>
            superWeapons.Exists(superWeapon => superWeapon.SuperWeaponType == type);

        public SuperWeaponDefinition GetDefinition(SuperWeaponType type) =>
            superWeapons.Find(superWeapon => superWeapon.SuperWeaponType == type)
            ?? throw new KeyNotFoundException($"No super weapon has the id {(int)type}.");

        public SuperWeaponDefinition GetDefinition(string key) =>
            superWeapons.Find(superWeapon => superWeapon.Key == key)
            ?? throw new KeyNotFoundException($"No super weapon has the key '{key}'.");
    }
}
