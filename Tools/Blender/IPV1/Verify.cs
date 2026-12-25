using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor;
using EmpireAtWar.Editor.AI;
using EmpireAtWar.Editor.Rendering;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;

/// <summary>Reads the saved IPV-1 assets and registrations back through the project's own lookups. Read-only.</summary>
public static class VerifyIPV1
{
    const string VIEW = "Assets/Prefabs/Models/Ships/Pirate/View/IPV1ShipView.prefab";
    const string DATA = "Assets/Settings/Data/Ship/Pirate/IPV1ShipData.asset";
    const string WRECK = "Assets/Prefabs/Models/Wrecks/IPV1WreckView.prefab";
    const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/IPV1ReinforcementView.prefab";
    const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Pirate/IPV1Icon.png";
    const int ID = 501;

    public static string Main()
    {
        var log = new List<string>();
        void Check(bool condition, string what) { if (!condition) throw new InvalidOperationException("FAILED: " + what); log.Add("ok " + what); }
        var type = EditorUnitCatalog.Load().Ships.Single(ship => ship.Key == "IPV1").TypeId.ShipType;
        Check((int)type == ID, "IPV1 ship id = " + ID);
        var data = AssetDatabase.LoadAssetAtPath<ShipData>(DATA);
        var view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);

        var ships = AssetDatabase.LoadAssetAtPath<ShipsData>("Assets/Settings/Data/Ship/Shared/ShipsData.asset");
        Check(AssetDatabase.GUIDToAssetPath(ships.GetShipDataPath(type)) == DATA, "ShipsData -> data");
        Check(ShipReinforcementPreviewSync.LoadShipView(type) == view && WeaponLoadoutBaker.LoadShipView(data) == view, "AssetMappingData view -> prefab");
        var reinforcement = AssetDatabase.LoadAssetAtPath<ReinforcementData>("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        Check(AssetDatabase.GUIDToAssetPath(reinforcement.GetSpawnPrefabKey(type)) == PREVIEW, "ReinforcementData -> preview");
        Check(ShipReinforcementPreviewSync.Sync(type, view) == ShipReinforcementPreviewSync.IN_SYNC, "preview matches the view hull");
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        var ui = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset"));
        Check(Values(ui, "shipIconWrapper").Single().objectReferenceValue == sprite, "ShipUiData -> icon (one entry)");
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out string guid, out long local);
        var icons = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/Data/Tooltip/TooltipIconData.asset")).FindProperty("icons");
        Check(Rows(icons).Single(r => r.FindPropertyRelative("key").stringValue == guid + ":" + local).FindPropertyRelative("sprite").objectReferenceValue == sprite, "TooltipIconData -> icon");
        var sounds = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/Data/Models/Audio/ShipSfxData.asset"));
        foreach (var field in new[] { "ships", "shipVoices" })
        {
            var rows = Rows(sounds.FindProperty(field + ".keyValue"));
            var mine = rows.Single(r => r.FindPropertyRelative("key").intValue == ID).FindPropertyRelative("value");
            Check(SerializedProperty.DataEquals(mine, rows.Single(r => r.FindPropertyRelative("key").intValue == 301).FindPropertyRelative("value")), "ShipSfxData." + field + " = Corellian Corvette entry");
        }
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach (var (path, group, address) in new[] { (VIEW, "View", "IPV1ShipView"), (WRECK, "View", "IPV1WreckView"), (PREVIEW, "View", "IPV1ReinforcementView"),
            (DATA, "Data", "IPV1ShipData"), (ICON, "SharedIcons", ICON) })
        {
            var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            Check(entry != null && entry.parentGroup.Name == group && entry.address == address, "Addressables " + group + " / " + address);
        }

        Check(AssetDatabase.GUIDToAssetPath(data.Wreck.PrefabKey) == WRECK, "wreck data -> wreck prefab");
        Check(data.Hull == 1000 && data.Shields == 500 && data.Speed == 50 && data.ShipClass == ShipClass.Corvette && data.HangarBays.Count == 0 &&
            data.Abilities.Single() == EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostWeaponPower"), "ship data values");
        log.Add($"   roles {data.Roles}, height {data.Height}, nav {data.NavigationRadius}, hull {data.HullBottom:F3}..{data.HullTop:F3}, half {data.HullHalfLength:F3} x {data.HullHalfWidth:F3}, outline {data.VisionHull.Count}, regen {data.ShieldRegenerateValue}");

        var bindings = view.GetComponent<EntityBindings>();
        var health = view.GetComponentsInChildren<HealthComponent>(true).Single();
        var points = view.GetComponentsInChildren<HardPoint>(true);
        Check(health.ShipUnits.Count == points.Length && points.Length == 9 && !points.Except(health.ShipUnits).Any(), "ShipUnits = every hardpoint (9)");
        Check(!points.Except(bindings.Injectables.OfType<HardPoint>()).Any() && bindings.Injectables.All(i => i != null), "Injectables hold every hardpoint, none empty");
        Check(health.ShipUnits.Select((p, i) => p.Id == i).All(x => x), "hardpoint ids 0..8 in health order");
        Check(bindings.Hangar == null && bindings.WeaponPowerBeacons != null, "no hangar; weapon power lamps bound");
        Check(WeaponLoadoutBaker.DeriveLoadout(view).Single().Count == 7 && data.WeaponLoadout.Single().Count == 7 && data.WeaponLoadout.Single().WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("Laser"), "loadout 7 x Laser = mounts");
        foreach (var point in health.ShipUnits)
            log.Add("   " + point.Id + " " + point.name + " " + point.HardPointType + " " + point.transform.position.ToString("F2") + (point is WeaponHardPoint w ? " " + w.WeaponType + " " + w.MinYaw + ".." + w.MaxYaw : ""));

        Check(view.transform.localScale == Vector3.one, "view root scale 1");
        var hull = view.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == "Hull");
        var bounds = hull.bounds;
        Check(Mathf.Abs(bounds.size.z - 13.9f) < .01f, "world length " + bounds.size.ToString("F3"));
        log.Add("   triangles " + hull.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3);
        var state = Rows(new SerializedObject(view.GetComponentInChildren<EmpireAtWar.Battle.Entities.UnitRenderStateComponent>(true)).FindProperty("meshRenderers")).Select(r => r.objectReferenceValue).ToArray();
        Check(state.Length == ShipLitSetupTool.TeamColoredRenderers(view).Length && !ShipLitSetupTool.TeamColoredRenderers(view).Except(state).Any(), "render state lists every hull/shield renderer");
        var spread = view.GetComponentsInChildren<TrailRenderer>(true);
        Check(spread.Length == 3, "3 engine plumes at " + string.Join(" ", spread.Select(t => t.transform.position.ToString("F2"))));
        log.Add("   lamps " + string.Join(" ", bindings.WeaponPowerBeacons.GetComponentsInChildren<MeshRenderer>(true).Select(l => l.transform.position.ToString("F2"))));

        foreach (var path in new[] { VIEW, WRECK, PREVIEW, "Assets/Prefabs/Models/Ships/Pirate/Models/IPV1.prefab" })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Check(prefab.GetComponentsInChildren<Transform>(true).All(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0), path + " no missing scripts");
            Check(!prefab.GetComponentsInChildren<Component>(true).Any(HasBrokenReference), path + " no broken references");
            Check(!AssetDatabase.GetDependencies(path, true).Any(IsForeign), path + " no donor art");
        }
        Check(!AssetDatabase.GetDependencies(DATA, true).Any(IsForeign), "data has no donor art");
        Check(!UnitHelperMeshStripper.FindHelpers(new[] { VIEW, PREVIEW, "Assets/Prefabs/Models/Ships/Pirate/Models/IPV1.prefab" }, new string[0]).Any(h => h.BlockedBy == null), "no helper meshes left");
        // AO on UV2, on the live and the wreck hull (Tools/ShipAo).
        foreach (var path in new[] { "Models/PirateShips/IPV1/IPV1_Hull.mat", "Wrecks/Pirate/IPV1/IPV1_Hull_Wreck.mat" })
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/" + path);
            Check(AssetDatabase.GetAssetPath(material.GetTexture("_OcclusionMap")).EndsWith("/IPV1_Hull_AO.png") && material.GetFloat("_OcclusionUV") == 1, "AO map on " + path);
        }
        var hullMesh = hull.GetComponent<MeshFilter>().sharedMesh;
        Check(hullMesh.uv2.Length == hullMesh.vertexCount, "hull mesh carries UV2");
        return string.Join("\n", log);
    }

    static bool IsForeign(string path) => path.Contains("CR70") || path.Contains("CorellianCorvette") || path.Contains("Ships/") && path.StartsWith("Assets/Art/") && !path.Contains("PirateShips/");

    static bool HasBrokenReference(Component component)
    {
        var property = new SerializedObject(component).GetIterator();
        while (property.Next(true))
            if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == null && property.objectReferenceEntityIdValue != EntityId.None) return true;
        return false;
    }

    static SerializedProperty[] Rows(SerializedProperty array) => Enumerable.Range(0, array.arraySize).Select(i => array.GetArrayElementAtIndex(i)).ToArray();
    static IEnumerable<SerializedProperty> Values(SerializedObject asset, string wrapper) =>
        Rows(asset.FindProperty(wrapper + ".keyValue")).Where(r => r.FindPropertyRelative("key").intValue == ID).Select(r => r.FindPropertyRelative("value"));
}
