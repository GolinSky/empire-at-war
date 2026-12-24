using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Editor;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Puts the pirate ships into every faction roster and fleet job lists with one shared entry each, then proposes
/// their role flags and corrects the class mates they shift. Run with `unity command script run --file Tools/DockShop/PirateShipRosters.cs --entry PirateShipRosters.X`:
/// Apply (absolute values, can run again; then DockShopUiBuilder.SetDockShips), Verify (reload and compare).
/// </summary>
public static class PirateShipRosters
{
    private const string FACTIONS = "Assets/Settings/Data/Factions/";
    private const string FLEET_JOBS = "Assets/Settings/Data/AI/FleetJobs/";
    private const string ICONS = "Assets/Art/Textures/Ui/Icons/ShipIcon/Pirate/";
    private const string SHIP_DATA = "Assets/Settings/Data/Ship/Pirate/";
    private const string WEAPONS = "Assets/Settings/Data/Models/Weapon/WeaponsData.asset";
    private static readonly string[] SELLERS = { "Empire", "Republic", "Rebellion", "Separatist", "Underworld" };

    private sealed class Offer
    {
        public ShipType Ship;
        public string Name;
        public string Role;
        public int Price;
        public int BuildTime;
        public int Population;
        public int MaxCount;
        public int Level = 1;
        public FleetJob Job;
        public FleetJobGrade Grade = FleetJobGrade.Cheap;
        // Grades follow price inside a faction: the station Keldabe (7,000) is Quality, so a dearer Anchor cannot rank below it.
        public FleetJobGrade UnderworldGrade = FleetJobGrade.Cheap;
    }

    private static readonly Offer[] OFFERS =
    {
        new Offer
        {
            Ship = ShipType.InterceptorFrigate, Name = "Interceptor Frigate", Role = "Line frigate / Medium turbolasers",
            Price = 1800, BuildTime = 25, Population = 4, MaxCount = 10, Job = FleetJob.Line
        },
        new Offer
        {
            Ship = ShipType.IPV1, Name = "IPV-1", Role = "Screener / Patrol corvette",
            Price = 1000, BuildTime = 18, Population = 3, MaxCount = 10, Job = FleetJob.Screen
        },
        new Offer
        {
            Ship = ShipType.MandalorianKeldabe, Name = "Mandalorian Keldabe", Role = "Capital / Heavy gun line",
            Price = 9000, BuildTime = 58, Population = 8, MaxCount = 3, Level = 4, Job = FleetJob.Anchor,
            Grade = FleetJobGrade.Standard, UnderworldGrade = FleetJobGrade.Quality
        }
    };

    public static string Apply()
    {
        foreach (string seller in SELLERS)
        {
            ScriptableObject faction = Load(FactionPath(seller));
            ScriptableObject jobs = Load(JobsPath(seller));
            var roster = new SerializedObject(faction);
            var jobList = new SerializedObject(jobs);
            foreach (Offer offer in OFFERS)
            {
                WriteEntry(Row(roster.FindProperty("ships.keyValue"), "key", offer.Ship), offer);
                SerializedProperty job = Row(jobList.FindProperty("entries"), "ship", offer.Ship);
                job.FindPropertyRelative("job").intValue = (int)offer.Job;
                job.FindPropertyRelative("grade").intValue =
                    (int)(seller == "Underworld" ? offer.UnderworldGrade : offer.Grade);
                job.FindPropertyRelative("squadron").intValue = 0;
            }
            Save(roster);
            Save(jobList);
        }

        // Role flags compare a ship with its class mates, so they are proposed after the roster rows exist.
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS);
        List<ShipRoleEntry> ships = ShipRoleRoster.Load();
        foreach (Offer offer in OFFERS)
        {
            var data = AssetDatabase.LoadAssetAtPath<ShipData>(DataPath(offer));
            ShipRoleEntry owner = ships.Single(entry => entry.Ship == data && entry.IsOwner);
            var serialized = new SerializedObject(data);
            serialized.FindProperty("roles").intValue =
                (int)ShipRoleRules.Propose(owner, ShipRoleRoster.ClassMates(ships, owner), weapons);
            Save(serialized);
        }

        // The IPV-1 makes the Raider the median Empire corvette in damage: its Dps flag would fail ShipRoleValidationTests.
        RemoveRole("Empire/RaiderCorvette", UnitRole.Dps);
        // The Mandalorian Keldabe puts the Venator II exactly at the median speed of the Republic capitals.
        RemoveRole("Republic/VenatorII", UnitRole.Fast);
        return Verify();
    }

    private static void RemoveRole(string ship, UnitRole removed)
    {
        var serialized = new SerializedObject(AssetDatabase.LoadAssetAtPath<ShipData>($"Assets/Settings/Data/Ship/{ship}ShipData.asset"));
        SerializedProperty roles = serialized.FindProperty("roles");
        roles.intValue = (int)((UnitRole)roles.intValue & ~removed);
        Save(serialized);
    }

    public static string Verify()
    {
        var report = new StringBuilder();
        foreach (string seller in SELLERS)
        {
            AssetDatabase.ImportAsset(FactionPath(seller), ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(JobsPath(seller), ImportAssetOptions.ForceUpdate);
            var faction = (FactionDefinition)Load(FactionPath(seller));
            foreach (Offer offer in OFFERS)
            {
                FactionData entry = faction.Ships[offer.Ship];
                FleetJobEntry job = faction.FleetJobs.Entries.Single(row => row.Unit.Equals(UnitTypeId.Ship(offer.Ship)));
                report.AppendLine($"{seller} {offer.Ship}: '{entry.DisplayName}' / '{entry.Name}' / '{entry.Role}' {entry.Price}, " +
                    $"{entry.BuildTime} s, population {entry.UnitCapacity}, level {entry.AvailableLevel}, limit {entry.MaxCount}, " +
                    $"unique {entry.IsUnique}, icon {entry.Icon.name}, dock {faction.DockShips.Contains(offer.Ship)}, {job.Job} {job.Grade}");
            }
        }
        foreach (Offer offer in OFFERS)
        {
            AssetDatabase.ImportAsset(DataPath(offer), ImportAssetOptions.ForceUpdate);
            var data = AssetDatabase.LoadAssetAtPath<ShipData>(DataPath(offer));
            ShipRoleEntry owner = ShipRoleRoster.Load().Single(entry => entry.Ship == data && entry.IsOwner);
            report.AppendLine($"{offer.Ship}: roles {data.Roles} (compared as {owner.Faction}), " +
                $"picks strikecraft {ShipEngagement.PicksStrikecraft(data.Roles, data.ShipClass)}");
        }
        return report.ToString();
    }

    private static void WriteEntry(SerializedProperty row, Offer offer)
    {
        string iconPath = $"{ICONS}{offer.Ship}Icon.png";
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
        if (icon == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string guid, out long localId))
            throw new InvalidOperationException("Missing icon sprite " + iconPath);
        SerializedProperty entry = row.FindPropertyRelative("value");
        entry.FindPropertyRelative("displayName").stringValue = offer.Name;
        entry.FindPropertyRelative("<Name>k__BackingField").stringValue = offer.Name;
        entry.FindPropertyRelative("role").stringValue = offer.Role;
        entry.FindPropertyRelative("description").stringValue = string.Empty;
        entry.FindPropertyRelative("iconKey").stringValue = guid + ":" + localId;
        entry.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue = icon;
        entry.FindPropertyRelative("isHero").boolValue = false;
        entry.FindPropertyRelative("isUnique").boolValue = false;
        entry.FindPropertyRelative("<MaxCount>k__BackingField").intValue = offer.MaxCount;
        entry.FindPropertyRelative("<AvailableLevel>k__BackingField").intValue = offer.Level;
        entry.FindPropertyRelative("<Price>k__BackingField").intValue = offer.Price;
        entry.FindPropertyRelative("<BuildTime>k__BackingField").intValue = offer.BuildTime;
        entry.FindPropertyRelative("<UnitCapacity>k__BackingField").intValue = offer.Population;
    }

    /// <summary>The row whose <paramref name="field"/> names the ship, or a new one at the end.</summary>
    private static SerializedProperty Row(SerializedProperty rows, string field, ShipType ship)
    {
        for (int i = 0; i < rows.arraySize; i++)
        {
            SerializedProperty row = rows.GetArrayElementAtIndex(i);
            if (row.FindPropertyRelative(field).intValue == (int)ship) return row;
        }
        rows.arraySize++;
        SerializedProperty added = rows.GetArrayElementAtIndex(rows.arraySize - 1);
        added.FindPropertyRelative(field).intValue = (int)ship;
        return added;
    }

    private static string FactionPath(string faction) => $"{FACTIONS}{faction}/{faction}Faction.asset";

    private static string JobsPath(string faction) => $"{FLEET_JOBS}{faction}FleetJobs.asset";

    private static string DataPath(Offer offer) => $"{SHIP_DATA}{offer.Ship}ShipData.asset";

    private static ScriptableObject Load(string path) => AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);

    private static void Save(SerializedObject data)
    {
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data.targetObject);
        AssetDatabase.SaveAssetIfDirty(data.targetObject);
        // DictionaryWrapper caches its dictionary; clear it so the next read reflects the serialized rows.
        foreach (FieldInfo field in data.targetObject.GetType()
                     .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                     .Where(f => f.FieldType.IsGenericType &&
                                 f.FieldType.GetGenericTypeDefinition() == typeof(Utilities.ScriptUtils.EditorSerialization.DictionaryWrapper<,>)))
        {
            FieldInfo dictionary = field.FieldType.GetField("dictionary", BindingFlags.Instance | BindingFlags.NonPublic);
            object wrapper = field.GetValue(data.targetObject);
            if (dictionary != null && wrapper != null) dictionary.SetValue(wrapper, null);
        }
    }
}
