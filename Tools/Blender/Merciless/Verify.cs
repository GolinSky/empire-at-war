using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Editor.Ship;
using EmpireAtWar.Game.Content;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Read-only check of the saved Merciless assets and registrations. Run with --entry VerifyMerciless.Main.</summary>
public static class VerifyMerciless
{
    private const int SHIP_TYPE = 405;
    private const string VIEW = "Assets/Prefabs/Models/Ships/Underworld/View/MercilessShipView.prefab";
    private const string VISUAL = "Assets/Prefabs/Models/Ships/Underworld/Models/Merciless.prefab";
    private const string DATA = "Assets/Settings/Data/Ship/Underworld/MercilessShipData.asset";
    private const string WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Underworld/MercilessWreckData.asset";
    private const string WRECK = "Assets/Prefabs/Models/Wrecks/MercilessWreckView.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/MercilessReinforcementView.prefab";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Underworld/MercilessIcon.png";
    private const string FACTION = "Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset";
    private const string SETTINGS = "Assets/Settings/Data/";
    private const float LENGTH = 210f;

    public static string Main()
    {
        var failures = new List<string>();
        void Expect(bool condition, string message) { if (!condition) failures.Add(message); }

        var view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var data = AssetDatabase.LoadAssetAtPath<ShipData>(DATA);
        HardPoint[] points = view.GetComponentsInChildren<HardPoint>(true);
        HardPoint[] units = view.GetComponentInChildren<HealthComponent>(true).ShipUnits.ToArray();
        var bindings = view.GetComponent<EntityBindings>();
        Expect(points.Length == 16 && units.Length == 16 && points.All(units.Contains), "every hardpoint is a ship unit");
        Expect(points.All(p => bindings.Injectables.Contains(p)) && bindings.Injectables.All(i => i != null), "injectables");
        Expect(units.Select((p, i) => p.Id == i).All(ok => ok), "hardpoint id == ShipUnits index");
        Expect(units.All(p => p.HealthOverride == 0f && p.HealthWeight > 0f && p.UnlockLevel == 1), "health settings");
        Expect(units.Select(p => p.name).SequenceEqual(new[]
            { "TurbolaserLeft", "TurbolaserRight", "ShieldGenerator", "Engines", "IonMegaCannon", "PlasmaMegaCannon",
              "MissileLauncherForwardLeft", "MissileLauncherForwardRight", "MissileLauncherAftLeft", "MissileLauncherAftRight",
              "PointDefenseBowLeft", "PointDefenseBowRight", "PointDefenseWingLeft", "PointDefenseWingRight",
              "PointDefenseAftLeft", "PointDefenseAftRight" }), "order");
        WeaponHardPoint[] weapons = units.OfType<WeaponHardPoint>().ToArray();
        Expect(References(view, "WeaponComponent", "hardPoints").SequenceEqual(weapons), "WeaponComponent mounts");
        Expect(weapons.Take(2).All(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyOctupleTurbolaser")), "turbolaser type");
        Expect(weapons.Length == 14 && weapons.Skip(4).Take(4).All(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualMissileLauncher")) &&
               weapons.Skip(8).All(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense") && w.MinYaw == -180f && w.MaxYaw == 180f) && weapons[2].WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AggressorIonMegaCannon") &&
               weapons[3].WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AggressorPlasmaMegaCannon"), "superweapon types");
        Object Serialized(WeaponHardPoint w, string field) => new SerializedObject(w).FindProperty(field).objectReferenceValue;
        Expect(Serialized(weapons[2], "salvoFollower") == weapons[3] &&
               weapons.Where((w, i) => i != 2).All(w => Serialized(w, "salvoFollower") == null), "ion mount leads the plasma mount only");
        Expect(weapons.All(w => !new SerializedObject(w).FindProperty("mainBattery").boolValue), "no main batteries");
        var profiles = AssetDatabase.LoadAssetAtPath<WeaponsData>(SETTINGS + "Models/Weapon/WeaponsData.asset");
        float reach = weapons.Max(w => profiles.GetProfile(w.WeaponType).Range);
        WeaponProfile ionShot = profiles.GetProfile(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AggressorIonMegaCannon")), plasmaShot = profiles.GetProfile(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AggressorPlasmaMegaCannon"));
        Expect(ionShot.Range == plasmaShot.Range && Mathf.Abs(ionShot.Range - profiles.GetProfile(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualMissileLauncher")).Range) < 0.01f &&
               ionShot.Reload == plasmaShot.Reload, $"cannon pair range {ionShot.Range:R}/{plasmaShot.Range:R} reload {ionShot.Reload:R}/{plasmaShot.Reload:R}");
        Expect(data.name == "MercilessShipData" && data.Range >= 878f && data.Range >= reach, $"radar {data.Range} covers gun range {reach}");
        Expect(AssetDatabase.GetAssetPath(new SerializedObject(data).FindProperty("shieldRegenTiers").objectReferenceValue) ==
               SETTINGS + "Ship/Underworld/UnderworldShipShieldRegenTiersData.asset" && data.ShieldRegenerateValue > 0f, "underworld shield regen");
        Expect(weapons.Skip(2).Take(2).All(w => w.MinYaw == -20f && w.MaxYaw == 20f), "40 degree cannon arcs");
        foreach (var group in weapons.GroupBy(w => w.WeaponType))
            Expect(data.WeaponLoadout.Any(e => e.WeaponType == group.Key && e.Count == group.Count()), "loadout " + group.Key);
        Expect(data.WeaponLoadout.Sum(e => e.Count) == weapons.Length, "loadout total");
        Expect(units.Count(p => p.HardPointType == HardPointType.Engines) == 1 &&
               units.Count(p => p.HardPointType == HardPointType.ShieldGenerator) == 1, "engines and shield generator");
        Expect(bindings.Hangar == null && bindings.WeaponPowerBeacons == null && data.HangarBays.Count == 0 &&
               view.GetComponentsInChildren<HangarComponent>(true).Length == 0, "no hangar, no beacons");
        Expect(data.UsesArtilleryStandoff && data.Abilities.SequenceEqual(new[] { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("FullSalvo"), EmpireAtWar.Editor.EditorAbilityCatalog.Ability("Cloak") }) &&
               data.Roles.HasFlag(UnitRole.Artillery), "artillery: standoff, Full Salvo, Cloak, role");
        Vector3[] surface = view.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.sharedMaterials.All(m => m.shader.name == "EmpireAtWar/Ship Lit"))
            .SelectMany(r =>
            {
                Mesh mesh = r.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] vertices = mesh.vertices;
                return mesh.triangles.Select(i => r.transform.TransformPoint(vertices[i]));
            }).ToArray();
        foreach (WeaponHardPoint mount in weapons.Skip(4))
            Expect(SurfaceDistance(surface, mount.transform.position) < 0.36f, mount.name + " on the hull surface");
        for (int i = 4; i < 14; i += 2)
        {
            Vector3 left = weapons[i].transform.position, right = weapons[i + 1].transform.position;
            Expect(Vector3.Distance(new Vector3(-left.x, left.y, left.z), right) < 0.01f && weapons[i].MinYaw == -weapons[i + 1].MaxYaw, "mirrored pair " + i);
        }
        var hullMaterials = new[] { "Assets/Art/Materials/Models/UnderworldShips/Merciless/Merciless_Hull.mat",
            "Assets/Art/Materials/Wrecks/Underworld/Merciless/Merciless_Hull_Wreck.mat" }.Select(AssetDatabase.LoadAssetAtPath<Material>);
        Expect(hullMaterials.All(m => m.GetTexture("_OcclusionMap") != null && m.GetFloat("_OcclusionUV") == 1f), "baked AO kept");
        foreach (WeaponHardPoint cannon in weapons.Skip(2).Take(2))
        {
            MeshRenderer barrel = view.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == cannon.name);
            Expect(Mathf.Abs(cannon.transform.position.z - barrel.bounds.max.z) < 0.01f, cannon.name + " muzzle at the barrel end");
        }

        Expect(data.Hull == 45000f && data.Shields == 18000f && data.ShipClass == ShipClass.Capital, "hero stats");
        Expect(data.WeaponDamageMultiplier == 1.3f && data.Roles != UnitRole.None && data.ShowBattleMarker, "damage multiplier, roles, battle icon");
        Bounds hull = ShipPickHullBaker.MeasureHull(view);
        var box = view.GetComponent<BoxCollider>();
        Expect(view.transform.localScale == Vector3.one && Mathf.Abs(hull.size.z - LENGTH) < 0.05f, "hull length " + hull.size.z);
        Expect(box.enabled && Vector3.Distance(box.size, hull.size) < 0.05f && view.GetComponents<MeshCollider>().Length == 0, "hull box");
        Expect(units[3].transform.position.z < 0f && units[4].transform.position.z > 0f, "bow faces +Z");
        Expect(Mathf.Abs(data.HullHalfLength - hull.extents.z) < 0.05f && Mathf.Abs(data.HullHalfWidth - hull.extents.x) < 0.05f &&
               data.VisionHull.Count >= 3, "baked hull data");
        ShipHullSpan Span(ShipData ship) => new ShipHullSpan(ship.Height + ship.HullBottom, ship.Height + ship.HullTop);
        string[] overlaps = AssetDatabase.FindAssets("t:ShipData", new[] { SETTINGS + "Ship" })
            .Select(guid => AssetDatabase.LoadAssetAtPath<ShipData>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(other => other.Height != data.Height && Span(other).Overlaps(Span(data))).Select(other => other.name)
            .Except(new[] { "ViscountDreadnoughtShipData", "DiamondShipData", "WavecrestShipData" }).ToArray();
        Expect(overlaps.Length == 0, "height span overlaps " + string.Join(",", overlaps));

        MeshRenderer[] glows = view.GetComponentsInChildren<MeshRenderer>(true).Where(ShipEngineGlowSetup.UsesEngineGlow).ToArray();
        MeshRenderer[] lights = UnitLightsSetup.LightRenderers(view);
        Object[] fog = References(view, "FogVisibilityComponent", "renderers");
        Object[] state = References(view, "UnitRenderStateComponent", "meshRenderers");
        Expect(glows.Length == 8 && glows.All(fog.Contains) && !glows.Any(state.Contains), "engine glows");
        Expect(lights.Length == 1 && lights.All(fog.Contains) &&
               References(view, "UnitRenderStateComponent", "lightRenderers").SequenceEqual(lights), "light renderer");
        Expect(UnitLightsHullPairing.FindPairedHull(lights[0], UnitLightsHullPairing.HullRenderers(view)) != null, "lights share the hull space");
        Expect(References(view, "ShipMoveComponent", "enginePlumes").Length == 4 &&
               References(view, "ShipMoveComponent", "enginePlumes").All(p => p != null && fog.Contains(p)), "engine plumes");

        foreach (string path in new[] { VIEW, VISUAL, WRECK, PREVIEW })
            foreach (Component component in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<Component>(true))
            {
                Expect(component != null, "missing script in " + path);
                if (component == null || component is Transform) continue;
                SerializedProperty property = new SerializedObject(component).GetIterator();
                while (property.NextVisible(true))
                    if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == null &&
                        property.objectReferenceEntityIdValue != EntityId.None)
                        failures.Add($"broken reference {path} {component.GetType().Name}.{property.propertyPath}");
            }
        // The hero shares the Aggressor's mesh and the maps that fit it; every other asset is its own.
        string[] shared = { "Aggressor.fbx", "Aggressor_Hull_Normal.png", "Aggressor_Hull_AO.png", "Aggressor_Lights.png" };
        // The walk stops at the FBX: its import settings name the Aggressor's materials, but the hero uses only its mesh.
        var visited = new HashSet<string>();
        var open = new Stack<string>(new[] { VIEW, DATA, PREVIEW, WRECK });
        while (open.Count > 0)
        {
            string path = open.Pop();
            if (!visited.Add(path) || path.EndsWith("/Aggressor.fbx", StringComparison.Ordinal)) continue;
            foreach (string next in AssetDatabase.GetDependencies(path, false)) open.Push(next);
        }
        string[] donor = visited.Where(path => path.Contains("Aggressor") && !shared.Contains(System.IO.Path.GetFileName(path))).ToArray();
        Expect(donor.Length == 0, "Aggressor assets: " + string.Join(",", donor));
        VerifyHero(view, data, units, Expect);
        Expect(data.Wreck == AssetDatabase.LoadAssetAtPath<Object>(WRECK_DATA) &&
               AssetDatabase.GUIDToAssetPath(data.Wreck.PrefabKey) == WRECK, "wreck");

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach (var (path, group) in new[] { (VIEW, "UnderworldUnitViews"), (WRECK, "UnderworldUnitViews"), (PREVIEW, "UnderworldUnitViews"),
                     (DATA, "Data"), (ICON, "SharedIcons") })
        {
            var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            string address = path == ICON ? ICON : System.IO.Path.GetFileNameWithoutExtension(path);
            Expect(entry != null && entry.parentGroup.Name == group && entry.address == address, "addressable " + path);
        }
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        Expect(Guid("Assets/Settings/AssetMappingData.asset", "assetMappings", "MercilessShipView") == VIEW, "mapping view");
        Expect(Guid("Assets/Settings/AssetMappingData.asset", "assetMappings", "MercilessShipData") == DATA, "mapping data");
        Expect(Guid(SETTINGS + "Ship/Shared/ShipsData.asset", "shipsData", SHIP_TYPE) == DATA, "ShipsData");
        Expect(Guid(SETTINGS + "Reinforcement/ReinforcementData.asset", "spawnShipWrapper", SHIP_TYPE) == PREVIEW, "ReinforcementData");
        Expect(Row(SETTINGS + "Models/ShipUi/ShipUiData.asset", "shipIconWrapper", SHIP_TYPE).objectReferenceValue == icon, "ShipUiData");
        Expect(Row(SETTINGS + "Models/Audio/ShipSfxData.asset", "ships", SHIP_TYPE) != null, "ShipSfxData");
        SerializedProperty unit = Row(FACTION, "ships", SHIP_TYPE);
        int Value(string name) => unit.FindPropertyRelative($"<{name}>k__BackingField").intValue;
        Expect(Value("Price") == 11000 && Value("BuildTime") == 63 && Value("UnitCapacity") == 10 && Value("AvailableLevel") == 3 &&
               Value("MaxCount") == 1 && unit.FindPropertyRelative("isHero").boolValue && unit.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue == icon, "roster row");
        string iconKey = unit.FindPropertyRelative("iconKey").stringValue;
        SerializedProperty icons = new SerializedObject(AssetDatabase.LoadAssetAtPath<Object>(SETTINGS + "Tooltip/TooltipIconData.asset")).FindProperty("icons");
        Expect(Enumerable.Range(0, icons.arraySize).Select(icons.GetArrayElementAtIndex).Count(row =>
            row.FindPropertyRelative("key").stringValue == iconKey && row.FindPropertyRelative("sprite").objectReferenceValue == icon) == 1, "tooltip icon");
        var type = (ShipType)SHIP_TYPE;
        Bounds hologram = ShipReinforcementPreviewSync.MeasureModel(AssetDatabase.LoadAssetAtPath<GameObject>(PREVIEW).transform);
        Expect(ShipReinforcementPreviewSync.LoadShipView(type) == view &&
               ShipReinforcementPreviewSync.IsMatch(hologram, ShipReinforcementPreviewSync.MeasureModel(view.transform)), "preview size");

        if (failures.Count > 0) throw new InvalidOperationException("FAILED:\n" + string.Join("\n", failures));
        return $"PASSED. {type} hull {hull.size}, radar {data.Range}, longest gun {reach}, damage {ShipRoleRules.TotalDamage(data, profiles):F0}/s, plasma {plasmaShot.Damage}+{plasmaShot.BlastDamage}, " +
            "shots per minute " + weapons.Sum(w => 60f * profiles.GetProfile(w.WeaponType).ShotsPerSalvo / profiles.GetProfile(w.WeaponType).Reload).ToString("F0") + $", shield regen {data.ShieldRegenerateValue}, roles {data.Roles}, mounts " + string.Join("; ", units.Select(p =>
            $"{p.Id} {AnimationUtility.CalculateTransformPath(p.transform, view.transform)} {p.transform.position}" +
            (p is WeaponHardPoint w ? $" {w.WeaponType} {w.MinYaw}..{w.MaxYaw}" : "")));
    }

    /// <summary>What the hero has beyond the Aggressor: cloak, own paint, the same mounts 1.2 times as far out, shared cannons, voice, AI job.</summary>
    private static void VerifyHero(GameObject view, ShipData data, HardPoint[] units, Action<bool, string> expect)
    {
        var bindings = view.GetComponent<EntityBindings>();
        CloakComponent cloak = bindings.Cloak;
        expect(cloak != null && !bindings.Injectables.Contains(cloak) && view.GetComponents<CloakComponent>().Length == 1, "cloak bound, not injectable");
        MeshRenderer[] model = view.transform.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.GetComponent<Shield>() == null).ToArray();
        expect(References(view, "CloakComponent", "hullRenderers").ToHashSet().SetEquals(model), "cloak covers hull, lights and glows");
        var cloakData = new SerializedObject(cloak);
        expect(cloakData.FindProperty("shieldRenderer").objectReferenceValue == view.GetComponentInChildren<Shield>(true).GetComponent<MeshRenderer>() &&
               cloakData.FindProperty("cloakMaterial").objectReferenceValue != null, "cloak shield and material");

        const string AGGRESSOR = "Assets/Prefabs/Models/Ships/Underworld/View/AggressorShipView.prefab";
        var donorView = AssetDatabase.LoadAssetAtPath<GameObject>(AGGRESSOR);
        var donorData = AssetDatabase.LoadAssetAtPath<ShipData>(SETTINGS + "Ship/Underworld/AggressorShipData.asset");
        HardPoint[] donorUnits = donorView.GetComponentInChildren<HealthComponent>(true).ShipUnits.ToArray();
        float scale = LENGTH / ShipPickHullBaker.MeasureHull(donorView).size.z;
        expect(Mathf.Abs(scale - 1.2f) < 0.001f && units.Zip(donorUnits, (a, b) => a.name == b.name &&
            Vector3.Distance(a.transform.position, b.transform.position * scale) < 0.01f &&
            (!(a is WeaponHardPoint x) || x.WeaponType == ((WeaponHardPoint)b).WeaponType && x.MinYaw == ((WeaponHardPoint)b).MinYaw &&
                x.MaxYaw == ((WeaponHardPoint)b).MaxYaw)).All(ok => ok), "Aggressor mounts at scale " + scale);
        expect(data.Speed == donorData.Speed && data.RotationSpeed == donorData.RotationSpeed && data.TurnAcceleration == donorData.TurnAcceleration &&
               data.HeightTier == donorData.HeightTier, "speed, turn and tier of the Aggressor");

        var hull = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Models/UnderworldShips/Merciless/Merciless_Hull.mat");
        expect(AssetDatabase.GetAssetPath(hull.GetTexture("_BaseMap")).EndsWith("Merciless_Hull.png") &&
               AssetDatabase.GetAssetPath(hull.GetTexture("_TeamMaskMap")).EndsWith("Merciless_Hull_TeamMask.png"), "hero paint");

        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>(SETTINGS + "Models/Weapon/WeaponsData.asset");
        foreach (WeaponType type in new[] { EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AggressorIonMegaCannon"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AggressorPlasmaMegaCannon") })
        {
            WeaponDefinition definition = weapons.GetDefinition(type);
            expect(definition.Scope == WeaponScope.Faction && definition.Faction == KnownFactions.UNDERWORLD && definition.Unit == "", type + " scope");
        }

        SerializedProperty voices = Row(SETTINGS + "Models/Audio/ShipSfxData.asset", "shipVoices", SHIP_TYPE);
        foreach (string action in new[] { "selection", "move", "attack" })
        {
            SerializedProperty clips = voices.FindPropertyRelative(action + ".array");
            expect(clips.arraySize > 0 && Enumerable.Range(0, clips.arraySize).All(i => AssetDatabase.GetAssetPath(
                clips.GetArrayElementAtIndex(i).objectReferenceValue).Contains("/Underworld/Merciless/")), "voice " + action);
        }
        expect(AssetDatabase.GetAssetPath(Row(SETTINGS + "Models/Audio/ShipSfxData.asset", "ships", SHIP_TYPE)
            .FindPropertyRelative("ready").objectReferenceValue).Contains("/Underworld/Merciless/"), "voice ready");

        SerializedProperty jobs = new SerializedObject(AssetDatabase.LoadAssetAtPath<Object>(SETTINGS + "AI/FleetJobs/UnderworldFleetJobs.asset")).FindProperty("entries");
        expect(Enumerable.Range(0, jobs.arraySize).Select(jobs.GetArrayElementAtIndex).Count(row =>
            row.FindPropertyRelative("ship").intValue == SHIP_TYPE) == 1, "one fleet job");
    }

    private static float SurfaceDistance(Vector3[] triangles, Vector3 point)
    {
        float best = float.MaxValue;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            var plane = new Plane(a, b, c);
            Vector3 foot = plane.ClosestPointOnPlane(point);
            bool inside = Vector3.Dot(Vector3.Cross(b - a, foot - a), plane.normal) >= -1e-4f &&
                          Vector3.Dot(Vector3.Cross(c - b, foot - b), plane.normal) >= -1e-4f &&
                          Vector3.Dot(Vector3.Cross(a - c, foot - c), plane.normal) >= -1e-4f;
            if (inside) best = Mathf.Min(best, Vector3.Distance(foot, point));
        }
        return best;
    }

    private static Object[] References(GameObject root, string component, string field)
    {
        SerializedProperty array = new SerializedObject(root.GetComponentsInChildren<MonoBehaviour>(true)
            .Single(c => c.GetType().Name == component)).FindProperty(field);
        return Enumerable.Range(0, array.arraySize).Select(i => array.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
    }

    private static string Guid(string path, string table, object key) =>
        AssetDatabase.GUIDToAssetPath(Row(path, table, key).FindPropertyRelative("m_AssetGUID").stringValue);

    private static SerializedProperty Row(string path, string table, object key)
    {
        SerializedProperty array = new SerializedObject(AssetDatabase.LoadAssetAtPath<Object>(path)).FindProperty(table + ".keyValue");
        return Enumerable.Range(0, array.arraySize).Select(array.GetArrayElementAtIndex).Single(row => key is int id
            ? row.FindPropertyRelative("key").intValue == id
            : row.FindPropertyRelative("key").stringValue == (string)key).FindPropertyRelative("value");
    }
}
