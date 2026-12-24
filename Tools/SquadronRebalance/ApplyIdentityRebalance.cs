using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using UnityEditor;
using UnityEngine;

// One-time authoring operation, invoked through unity command script run outside Assets.
// Values: EmpireAtWarDocumentation/Review/Bugs/Squadron_Faction_Identity_Rebalance.md (PairTuner, 2026-11-28).
public static class ApplyIdentityRebalance
{
    private const string SQUADRON_FOLDER = "Assets/Settings/Data/Squadron/";
    private const string WEAPONS = "Assets/Settings/Data/Models/Weapon/WeaponsData.asset";
    private const string STATION = "Assets/Settings/Data/Models/SpaceStation/SpaceStationData.asset";
    private const string FACTIONS = "Assets/Settings/Data/Factions";
    private const string SHIPS = "Assets/Settings/Data/Ship/Shared/ShipsData.asset";
    private const float BUILD_SECONDS_PER_CREDIT = 1f / 40f;
    private const int STATION_ACTIVE = 3;
    // Hangar reserves hold credits, not squadrons: a bay holds budget / squadron price (at least 1), so a free
    // squadron from a Rebel bay is worth as much as the cheaper squadrons from an Empire bay (battle 2026-11-28 19:13).
    // Budgets = the 2026-11-28 squadron counts x 450 credits.
    private const int STATION_RESERVE_BUDGET = 4050;

    // name: hull, shields (per fighter).
    private static readonly Dictionary<string, (float Hull, float Shields)> Durability = new()
    {
        ["XWing"] = (401, 134), ["ARC170"] = (261, 23), ["V19Torrent"] = (215, 19), ["TIEFighter"] = (123, 0),
        ["TIEBrute"] = (135, 0), ["TIEAvenger"] = (204, 26), ["TIEDefender"] = (1140, 476), ["Vulture"] = (100, 0),
        ["AWing"] = (390, 129), ["VWing"] = (181, 15), ["TIEInterceptor"] = (122, 0), ["Belbullab22"] = (34, 0),
        // TIE Interceptor 122: survives one X-Wing hit (91.1) even with +34% damage.
        // Escorts follow their line fighter: Vader's = TIE Fighter; Luke's keep their old ratio to the X-Wing.
        ["DarthVaderTIEAdvanced"] = (123, 0), ["LukeRedSquadron"] = (424, 168),
    };

    private static readonly Dictionary<string, (float Cruise, float Combat)> Speeds = new()
    {
        ["TIEFighter"] = (86, 98),
    };

    // Anti-capital DPS = 0.6 x price: 2026-11-28 values x 0.90 / 1.08 / 1.16 / 0.88 / 1.04 / 0.93 (Hyena from 1.333).
    private static readonly Dictionary<string, float> Warhead = new()
    {
        ["YWingBomber"] = 0.9f, ["YWing"] = 1.08f, ["NTB630"] = 1.16f, ["TIEPunisher"] = 0.88f,
        ["DroidBomber"] = 1.04f, ["HyenaBomber"] = 1.2397f,
    };

    // weaponType: damageMultiplier (laser damage per hit vs a fighter: TIE 56.3, Brute 69.9, Avenger 56.3,
    // A-Wing 186, V-Wing 140, TIE Interceptor 115.5, Belbullab 38.6).
    private static readonly Dictionary<int, float> WeaponDamage = new()
    {
        [131] = 2.5022f, [165] = 2.5022f, [132] = 1.0862f, [133] = 2.5022f,
        [141] = 8.2667f, [140] = 6.2222f, [139] = 5.1333f, [122] = 0.5719f,
    };

    // Squadron prices; regular squadrons also get build time = price / 40 s.
    private static readonly Dictionary<SquadronType, int> Prices = new()
    {
        [SquadronType.AWing] = 750, [SquadronType.XWing] = 500, [SquadronType.YWingBomber] = 600,
        [SquadronType.ARC170] = 450, [SquadronType.YWing] = 550, [SquadronType.NTB630] = 500,
        [SquadronType.V19Torrent] = 400, [SquadronType.VWing] = 625,
        [SquadronType.Belbullab22] = 350, [SquadronType.DroidBomber] = 400, [SquadronType.Vulture] = 300,
        [SquadronType.HyenaBomber] = 475,
        [SquadronType.TIEFighter] = 350, [SquadronType.TIEBomber] = 450, [SquadronType.TIEAvenger] = 500,
        [SquadronType.TIEInterceptor] = 550, [SquadronType.TIEBrute] = 400, [SquadronType.TIEPunisher] = 550,
        [SquadronType.TIEDefender] = 1000,
    };

    // Heroes: price only, build time kept.
    private static readonly Dictionary<SquadronType, int> HeroPrices = new()
    {
        [SquadronType.ObiWanKenobiEta2] = 1600, [SquadronType.MaceWinduEta2] = 1600,
        [SquadronType.AnakinSkywalkerEta2] = 1600, [SquadronType.JangoFettSlaveI] = 1700,
        [SquadronType.AsajjVentressGinivex] = 1700, [SquadronType.SevranceTannGinivex] = 1700,
    };

    public static object Apply()
    {
        if (EditorApplication.isPlaying || EditorApplication.isCompiling)
            throw new InvalidOperationException("Rebalance requires an idle Editor.");
        var report = new List<string>();
        ApplySquadrons(report);
        ApplyWeapons(report);
        ApplyFactions(report);
        ApplyStation(report);
        AssetDatabase.SaveAssets();
        return report;
    }

    private static void ApplySquadrons(List<string> report)
    {
        foreach (string name in Durability.Keys.Concat(Speeds.Keys).Concat(Warhead.Keys).Distinct())
        {
            string path = SQUADRON_FOLDER + name + "SquadronData.asset";
            var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            if (asset == null) throw new InvalidOperationException("Missing " + path);
            using var data = new SerializedObject(asset);
            if (Durability.TryGetValue(name, out var durability))
            {
                Set(data, "MemberHull", durability.Hull, report, name);
                Set(data, "MemberShields", durability.Shields, report, name);
            }
            if (Speeds.TryGetValue(name, out var speed))
            {
                Set(data, "CruiseSpeed", speed.Cruise, report, name);
                Set(data, "CombatSpeed", speed.Combat, report, name);
            }
            if (Warhead.TryGetValue(name, out float warhead))
                Set(data, "WarheadDamageMultiplier", warhead, report, name);
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }
    }

    private static void ApplyWeapons(List<string> report)
    {
        var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(WEAPONS);
        using var data = new SerializedObject(asset);
        SerializedProperty weapons = data.FindProperty("weapons");
        var found = new HashSet<int>();
        for (int i = 0; i < weapons.arraySize; i++)
        {
            SerializedProperty weapon = weapons.GetArrayElementAtIndex(i);
            int type = weapon.FindPropertyRelative("weaponType").intValue;
            if (!WeaponDamage.TryGetValue(type, out float value)) continue;
            SerializedProperty damage = weapon.FindPropertyRelative("damageMultiplier");
            report.Add($"weapon {type} damageMultiplier {damage.floatValue} -> {value}");
            damage.floatValue = value;
            found.Add(type);
        }
        if (found.Count != WeaponDamage.Count)
            throw new InvalidOperationException("Weapons not found: " + string.Join(",", WeaponDamage.Keys.Except(found)));
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);
    }

    private static void ApplyFactions(List<string> report)
    {
        var done = new HashSet<SquadronType>();
        foreach (FactionDefinition faction in AssetDatabase.FindAssets("t:FactionDefinition", new[] { FACTIONS })
                     .Select(guid => AssetDatabase.LoadAssetAtPath<FactionDefinition>(AssetDatabase.GUIDToAssetPath(guid))))
        {
            using var data = new SerializedObject(faction);
            SerializedProperty entries = data.FindProperty("squadronRoster");
            for (int i = 0; i < entries.arraySize; i++)
            {
                SerializedProperty entry = entries.GetArrayElementAtIndex(i);
                SquadronType type = ((UnitDefinition)entry.FindPropertyRelative("unit").objectReferenceValue).TypeId.SquadronType;
                SerializedProperty value = entry.FindPropertyRelative("data");
                SerializedProperty price = value.FindPropertyRelative("<Price>k__BackingField");
                SerializedProperty build = value.FindPropertyRelative("<BuildTime>k__BackingField");
                if (Prices.TryGetValue(type, out int newPrice))
                {
                    int newBuild = (int)Math.Round(newPrice * BUILD_SECONDS_PER_CREDIT, MidpointRounding.AwayFromZero);
                    report.Add($"{faction.FactionType} {type} price {price.intValue} -> {newPrice}, build {build.intValue} -> {newBuild}");
                    price.intValue = newPrice;
                    build.intValue = newBuild;
                    done.Add(type);
                }
                else if (HeroPrices.TryGetValue(type, out int heroPrice))
                {
                    report.Add($"{faction.FactionType} {type} price {price.intValue} -> {heroPrice}");
                    price.intValue = heroPrice;
                    done.Add(type);
                }
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(faction);
        }
        var missing = Prices.Keys.Concat(HeroPrices.Keys).Except(done).ToList();
        if (missing.Count > 0) throw new InvalidOperationException("Squadrons not in any roster: " + string.Join(",", missing));
    }

    private static void ApplyStation(List<string> report)
    {
        var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(STATION);
        using var data = new SerializedObject(asset);
        SerializedProperty entries = data.FindProperty("hangarBays.keyValue");
        for (int i = 0; i < entries.arraySize; i++)
        {
            SerializedProperty entry = entries.GetArrayElementAtIndex(i);
            SerializedProperty bay = entry.FindPropertyRelative("value");
            SerializedProperty active = bay.FindPropertyRelative("maxActive");
            SerializedProperty reserve = bay.FindPropertyRelative("reserve");
            var type = (SquadronType)bay.FindPropertyRelative("squadronType").intValue;
            int newReserve = ReserveFor(STATION_RESERVE_BUDGET, type);
            report.Add($"station {(FactionType)entry.FindPropertyRelative("key").intValue} {type} " +
                       $"{active.intValue}/{reserve.intValue} -> {STATION_ACTIVE}/{newReserve}");
            active.intValue = STATION_ACTIVE;
            reserve.intValue = newReserve;
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);
    }

    // Carriers launch the same number of squadrons at once by ship size (faction UnitCapacity).
    // Ships with HangarMaxActive 0 keep launching nothing (user decision 2026-11-19: FPS, vision).
    private static (int Launch, int Budget) CarrierTier(int capacity) =>
        capacity <= 5 ? (1, 2700) : capacity <= 10 ? (2, 5400) : capacity <= 20 ? (3, 8100) : (4, 10800);

    private static int ReserveFor(float budget, SquadronType type) =>
        Prices.TryGetValue(type, out int price)
            ? Math.Max(1, (int)Math.Round(budget / price, MidpointRounding.AwayFromZero))
            : throw new InvalidOperationException("No price for hangar squadron " + type);

    public static object ApplyCarriers()
    {
        if (EditorApplication.isPlaying || EditorApplication.isCompiling)
            throw new InvalidOperationException("Rebalance requires an idle Editor.");
        var ships = AssetDatabase.LoadAssetAtPath<EmpireAtWar.Battle.Entities.Ships.ShipsData>(SHIPS);
        var owners = new Dictionary<string, List<(FactionType Faction, ShipType Ship, int Capacity)>>();
        foreach (string guid in AssetDatabase.FindAssets("t:FactionDefinition", new[] { FACTIONS }))
        {
            var faction = AssetDatabase.LoadAssetAtPath<FactionDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            foreach (var ship in faction.Ships)
            {
                string path = AssetDatabase.GUIDToAssetPath(ships.GetShipDataPath(ship.Key));
                if (!owners.TryGetValue(path, out var list))
                    owners[path] = list = new List<(FactionType, ShipType, int)>();
                list.Add((faction.FactionType, ship.Key, ship.Value.UnitCapacity));
            }
        }

        // Validate everything (capacities, prices) before the first change, so a failure leaves no edits in memory.
        var plan = new List<(EmpireAtWar.Battle.Entities.Ships.ShipData Ship, string Label, int Launch, int Budget)>();
        foreach (var (path, list) in owners)
        {
            var ship = AssetDatabase.LoadAssetAtPath<EmpireAtWar.Battle.Entities.Ships.ShipData>(path);
            if (ship.HangarBays.Count == 0 || ship.HangarMaxActive == 0) continue;
            if (list.Select(owner => owner.Capacity).Distinct().Count() > 1)
                throw new InvalidOperationException($"{path} is shared with different capacities.");
            var (launch, budget) = CarrierTier(list[0].Capacity);
            foreach (var bay in ship.HangarBays) ReserveFor(budget, bay.SquadronType);
            plan.Add((ship, $"{list[0].Faction} {list[0].Ship} (cap {list[0].Capacity})", launch, budget));
        }

        var report = new List<string>();
        foreach (var (ship, label, launch, budget) in plan)
        {
            using var data = new SerializedObject(ship);
            SerializedProperty bays = data.FindProperty("hangarBays");
            SerializedProperty cap = data.FindProperty("<HangarMaxActive>k__BackingField");
            int perBayActive = (launch + bays.arraySize - 1) / bays.arraySize;
            var before = new List<string>();
            var after = new List<string>();
            for (int i = 0; i < bays.arraySize; i++)
            {
                SerializedProperty bay = bays.GetArrayElementAtIndex(i);
                SerializedProperty bayActive = bay.FindPropertyRelative("maxActive");
                SerializedProperty bayReserve = bay.FindPropertyRelative("reserve");
                // The ship's budget is split evenly between its bays.
                int newReserve = ReserveFor((float)budget / bays.arraySize,
                    (SquadronType)bay.FindPropertyRelative("squadronType").intValue);
                before.Add($"{bayActive.intValue}/{bayReserve.intValue}");
                bayActive.intValue = perBayActive;
                bayReserve.intValue = newReserve;
                after.Add($"{perBayActive}/{newReserve}");
            }
            report.Add($"{label}: cap {cap.intValue} -> {launch}, bays {string.Join(" ", before)} -> {string.Join(" ", after)}");
            cap.intValue = launch;
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(ship);
        }
        AssetDatabase.SaveAssets();
        return report;
    }

    private static SerializedProperty Field(SerializedObject data, string name) =>
        data.FindProperty($"<{name}>k__BackingField") ?? throw new InvalidOperationException("Missing field " + name);

    private static void Set(SerializedObject data, string name, float value, List<string> report, string unit)
    {
        SerializedProperty field = Field(data, name);
        report.Add($"{unit} {name} {field.floatValue} -> {value}");
        field.floatValue = value;
    }
}
