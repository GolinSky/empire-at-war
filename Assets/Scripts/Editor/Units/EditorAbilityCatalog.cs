using System;
using EmpireAtWar.Battle.Abilities;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    /// <summary>The ability table, for editor code, tests and tool scripts that name an ability by key.</summary>
    public static class EditorAbilityCatalog
    {
        private const string CATALOG_PATH = "Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset";

        public static ShipAbilityCatalog Load() => AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(CATALOG_PATH);

        public static ShipAbilityId Ability(string key)
        {
            foreach ((ShipAbilityId id, ShipAbilityDefinition definition) in Load().Abilities)
            {
                if (definition.Key == key)
                {
                    return id;
                }
            }

            throw new ArgumentException($"No ability has the key '{key}'.", nameof(key));
        }
    }
}
