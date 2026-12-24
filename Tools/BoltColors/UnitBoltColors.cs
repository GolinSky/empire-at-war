using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using UnityEditor;
using UnityEngine;

// Writes the bolt colors of Underworld and merchant dock units onto their view prefabs (WeaponComponent.boltColors).
// Sources: Forces of Corruption for its own units, Awakening of the Rebellion for the units imported from it.
// Rerun Apply after rebuilding one of these prefabs. Plasma shots keep their weapon color.
// unity command script run --file Tools/BoltColors/UnitBoltColors.cs --entry UnitBoltColors.Apply --json
// unity command script run --file Tools/BoltColors/UnitBoltColors.cs --entry UnitBoltColors.Report --json
public static class UnitBoltColors
{
    private const string MODELS = "Assets/Prefabs/Models/";
    private const string WEAPONS = "Assets/Settings/Data/Models/Weapon/WeaponsData.asset";
    private const string FACTIONS = "Assets/Settings/Data/Factions/Shared/FactionCatalog.asset";

    private static readonly Color RED = new Color(1f, 0.19f, 0.16f);
    private static readonly Color GREEN = new Color(0.2f, 1f, 0.25f);
    private static readonly Color ORANGE = new Color(1f, 0.45f, 0.05f);
    private static readonly Color BLUE = new Color(0.31f, 0.31f, 1f);
    private static readonly Color MASS_DRIVER_ORANGE = new Color(1f, 0.5f, 0.25f);
    private static readonly Color MASS_DRIVER_BLUE = new Color(0.29f, 0.77f, 1f);

    private static readonly WeaponFamily[] GUNS = { EmpireAtWar.Editor.EditorWeaponCatalog.Family("Laser"), EmpireAtWar.Editor.EditorWeaponCatalog.Family("Turbolaser"), EmpireAtWar.Editor.EditorWeaponCatalog.Family("PointDefense") };

    // The Aggressor and Merciless never get a mass driver color: their plasma mega-cannon is in that family.
    private static readonly Dictionary<string, (WeaponFamily Family, Color Color)[]> UNITS =
        new Dictionary<string, (WeaponFamily, Color)[]>
        {
            ["Ships/Underworld/View/CrusaderShipView"] = Guns(RED),
            ["Ships/Underworld/View/KeldabeShipView"] = Guns(RED, (EmpireAtWar.Editor.EditorWeaponCatalog.Family("MassDriver"), MASS_DRIVER_ORANGE)),
            ["Ships/Underworld/View/BloodstarShipView"] = Guns(RED),
            ["Ships/Underworld/View/KandosiiShipView"] = Guns(ORANGE),
            ["Ships/Underworld/View/TaggeBattlecruiserShipView"] = Guns(BLUE),
            ["Ships/Underworld/View/AggressorShipView"] = Guns(GREEN),
            ["Ships/Underworld/View/MercilessShipView"] = Guns(GREEN),
            ["Ships/Underworld/View/VengeanceShipView"] = new[] { (EmpireAtWar.Editor.EditorWeaponCatalog.Family("MassDriver"), MASS_DRIVER_ORANGE) },
            ["Ships/Pirate/View/IPV1ShipView"] = Guns(GREEN),
            ["Ships/Pirate/View/InterceptorFrigateShipView"] = Guns(GREEN, (EmpireAtWar.Editor.EditorWeaponCatalog.Family("Torpedo"), RED)),
            ["Ships/Pirate/View/MandalorianKeldabeShipView"] = Guns(RED, (EmpireAtWar.Editor.EditorWeaponCatalog.Family("MassDriver"), MASS_DRIVER_BLUE)),
            ["Ships/Rebellion/View/BothanAssaultCruiserShipView"] = new[] { (EmpireAtWar.Editor.EditorWeaponCatalog.Family("Torpedo"), RED) },
            ["Squadrons/StarViperSquadronView"] = new[] { (EmpireAtWar.Editor.EditorWeaponCatalog.Family("InterceptorLaser"), GREEN) },
            ["Squadrons/SkiprayBlastboatSquadronView"] = new[] { (EmpireAtWar.Editor.EditorWeaponCatalog.Family("FighterTorpedo"), RED) },
            ["Stations/Underworld/UnderworldSpaceStationView"] = Guns(RED, (EmpireAtWar.Editor.EditorWeaponCatalog.Family("Torpedo"), RED)),
        };

    public static object Apply()
    {
        foreach (KeyValuePair<string, (WeaponFamily Family, Color Color)[]> unit in UNITS)
        {
            string path = MODELS + unit.Key + ".prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var serialized = new SerializedObject(root.GetComponentsInChildren<WeaponComponent>(true).Single());
                SerializedProperty colors = serialized.FindProperty("boltColors");
                colors.arraySize = unit.Value.Length;
                for (int i = 0; i < unit.Value.Length; i++)
                {
                    SerializedProperty entry = colors.GetArrayElementAtIndex(i);
                    entry.FindPropertyRelative("family").intValue = (int)unit.Value[i].Family;
                    entry.FindPropertyRelative("color").colorValue = unit.Value[i].Color;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        return Report();
    }

    /// <summary>The color each mounted weapon fires from the saved prefabs, for every owner that changes it.</summary>
    public static object Report()
    {
        WeaponsData weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS);
        FactionCatalog factions = AssetDatabase.LoadAssetAtPath<FactionCatalog>(FACTIONS);
        var lines = new List<string>();
        foreach (string unit in UNITS.Keys)
        {
            GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(MODELS + unit + ".prefab");
            WeaponComponent weapon = view.GetComponentsInChildren<WeaponComponent>(true).Single();
            foreach (var mounts in view.GetComponentsInChildren<WeaponHardPoint>(true).GroupBy(mount => mount.WeaponType))
            {
                IEnumerable<string> colors = factions.Factions
                    .Select(owner => weapon.WithUnitBoltColor(weapons.GetProfile(mounts.Key, owner.FactionType)).Color)
                    .Distinct().Select(color => $"({color.r:0.##}, {color.g:0.##}, {color.b:0.##})");
                lines.Add($"{unit.Split('/').Last()} | {mounts.Count()} x {mounts.Key} | {string.Join(" / ", colors)}");
            }
        }

        return lines;
    }

    private static (WeaponFamily, Color)[] Guns(Color color, params (WeaponFamily, Color)[] others) =>
        GUNS.Select(family => (family, color)).Concat(others).ToArray();
}
