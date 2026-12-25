using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor;
using EmpireAtWar.Editor.AI;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Editor.Ship;
using EmpireAtWar.Game.Content;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Read-only audit of the saved Pirate Interceptor Frigate assets and registrations. Entry: InterceptorFrigateVerify.Run.</summary>
public static class InterceptorFrigateVerify
{
    private const string VIEW = "Assets/Prefabs/Models/Ships/Pirate/View/InterceptorFrigateShipView.prefab";
    private const string DATA = "Assets/Settings/Data/Ship/Pirate/InterceptorFrigateShipData.asset";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/InterceptorFrigateReinforcementView.prefab";
    private const string WRECK = "Assets/Prefabs/Models/Wrecks/InterceptorFrigateWreckView.prefab";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Pirate/InterceptorFrigateIcon.png";
    private static readonly string[] HELPERS = { "BlastFront", "BlastLeft", "BlastRight", "Shadow", "Collision" };
    private const int SHIP_TYPE = 500;

    public static string Run()
    {
        var failures = new List<string>();
        void Expect(bool condition, string message) { if (!condition) failures.Add(message); }

        GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var data = AssetDatabase.LoadAssetAtPath<ShipData>(DATA);
        var weaponsData = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        MonoBehaviour Find(string type) => view.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c.GetType().Name == type);
        Expect(view.GetComponentsInChildren<Component>(true).All(c => c != null), "missing script");
        foreach (string path in new[] { VIEW, PREVIEW, WRECK, "Assets/Prefabs/Models/Ships/Pirate/Models/InterceptorFrigate.prefab" })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Expect(prefab.transform.localScale == Vector3.one, "root scale " + path);
            Expect(prefab.GetComponentsInChildren<Transform>(true).All(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0), "missing script " + path);
            Expect(prefab.GetComponentsInChildren<Transform>(true).All(t => !HELPERS.Contains(t.name)), "helper mesh " + path);
            foreach (Component component in prefab.GetComponentsInChildren<Component>(true))
            {
                SerializedProperty property = new SerializedObject(component).GetIterator();
                while (property.Next(true))
                    if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == null &&
                        !property.objectReferenceEntityIdValue.Equals(default(EntityId)))
                        failures.Add($"broken reference {path} {component.name}.{property.propertyPath}");
            }
            Expect(prefab.GetComponentsInChildren<MeshRenderer>(true).All(r => r.sharedMaterials.All(m => m != null) &&
                r.GetComponent<MeshFilter>().sharedMesh != null), "empty mesh or material " + path);
        }
        Expect(UnitHelperMeshStripper.FindHelpers(new[] { VIEW, PREVIEW, WRECK }, new string[0]).All(h => h.BlockedBy != null), "strippable helpers");
        var beacons = Find("WeaponPowerBeaconComponent");
        Expect(new SerializedObject(Find("EntityBindings")).FindProperty("<WeaponPowerBeacons>k__BackingField").objectReferenceValue == beacons &&
               Refs(beacons, "beacons").Count is >= 3 and <= 7, "alert lamps");
        Expect(EditorUnitCatalog.Load().GetShip((ShipType)SHIP_TYPE).Key == "InterceptorFrigate", "ship 500 definition");

        HardPoint[] points = view.GetComponentsInChildren<HardPoint>(true);
        WeaponHardPoint[] weapons = points.OfType<WeaponHardPoint>().ToArray();
        List<Object> units = Refs(Find("HealthComponent"), "<ShipUnits>k__BackingField");
        List<Object> injectables = Refs(Find("EntityBindings"), "<Injectables>k__BackingField");
        Expect(points.Length == 7 && units.Count == 7 && points.All(units.Contains), "ShipUnits != every hardpoint");
        Expect(units.Select(u => u.name).SequenceEqual(new[] { "TorpedoLauncher", "TurbolaserLeft", "TurbolaserRight", "Engines",
            "ShieldGenerator", "PointDefenseLeft", "PointDefenseRight" }), "ShipUnits order");
        Expect(points.All(injectables.Contains) && injectables.All(o => o != null) && injectables.Distinct().Count() == injectables.Count, "Injectables");
        Expect(points.All(p => units.IndexOf(p) == p.Id), "hardpoint ids follow ShipUnits order");
        Expect(points.All(p => p.HealthOverride == 0f && p.HealthWeight > 0f && p.UnlockLevel == 1), "hardpoint health settings");
        Expect(points.Count(p => p.HardPointType == HardPointType.Engines) == 1 &&
               points.Count(p => p.HardPointType == HardPointType.ShieldGenerator) == 1, "engine and shield generator");
        Expect(Refs(Find("WeaponComponent"), "hardPoints").ToHashSet().SetEquals(weapons), "WeaponComponent mounts");
        Expect(weapons.Count(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser")) == 2 &&
               weapons.Count(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumProtonTorpedo")) == 1 && weapons.Length == 5, "weapon types");
        WeaponHardPoint[] defense = weapons.Where(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense")).ToArray();
        Expect(defense.Length == 2 && defense.All(w => w.MinYaw == -180f && w.MaxYaw == 180f &&
               !new SerializedObject(w).FindProperty("mainBattery").boolValue), "point defense arc or flag");
        Expect(defense.Length == 2 && Vector3.Distance(Vector3.Scale(defense[0].Position, new Vector3(-1f, 1f, 1f)), defense[1].Position) < 0.01f,
            "point defense mirrored");
        Transform[] anchors = points.Select(p => (Transform)new SerializedObject(p).FindProperty("destroyedVfxAnchor").objectReferenceValue).ToArray();
        Expect(anchors.All(a => a != null && a.IsChildOf(view.transform)) && anchors.Distinct().Count() == 7, "destruction anchors");
        foreach (EmpireAtWar.Battle.Economy.FactionDefinition faction in AssetDatabase.FindAssets("t:FactionDefinition")
                     .Select(guid => AssetDatabase.LoadAssetAtPath<EmpireAtWar.Battle.Economy.FactionDefinition>(AssetDatabase.GUIDToAssetPath(guid))))
            Expect(faction.Ships[(ShipType)SHIP_TYPE].UnitCapacity == 4 && faction.Ships[(ShipType)SHIP_TYPE].Price == 1800, "roster row " + faction.name);
        Expect(data.WeaponLoadout.Select(e => (e.WeaponType, e.Count))
            .SequenceEqual(WeaponLoadoutBaker.DeriveLoadout(view).Select(e => (e.WeaponType, e.Count))), "baked loadout");

        MeshRenderer[] hull = view.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled &&
            r.GetComponent<Shield>() == null && !ShipEngineGlowSetup.UsesEngineGlow(r)).ToArray();
        Bounds bounds = hull.Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
        Expect(Mathf.Abs(bounds.size.z - 58f) < 0.05f, "hull length " + bounds.size.z);
        Expect(points.Where(p => p.HardPointType == HardPointType.Engines).All(p => p.transform.position.z < -25f) &&
               weapons.Single(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumProtonTorpedo")).transform.position.z > 25f, "bow +Z");
        // Inside the point defense range of 300, measured from the aft mounts.
        foreach (WeaponHardPoint mount in weapons)
            Expect(WeaponTargetSelector.TryCalculateAim(Vector3.forward * 250f, mount.Position, mount.transform.parent.rotation,
                weaponsData.GetProfile(mount.WeaponType).Range, mount.MinYaw, mount.MaxYaw, out _, out _), mount.name + " cannot fire ahead");
        List<Object> fog = Refs(Find("FogVisibilityComponent"), "renderers");
        Expect(view.GetComponentsInChildren<Renderer>(true).Where(r => !(r is SpriteRenderer)).All(fog.Contains) && fog.All(o => o != null), "fog list");
        MonoBehaviour state = Find("UnitRenderStateComponent");
        Expect(Refs(state, "meshRenderers").ToHashSet().SetEquals(ShipLitSetupTool.TeamColoredRenderers(view)), "team colored renderers");
        MeshRenderer[] lights = UnitLightsSetup.LightRenderers(view);
        Expect(lights.Length == 1 && Refs(state, "lightRenderers").SequenceEqual(lights) &&
               UnitLightsHullPairing.FindPairedHull(lights[0], UnitLightsHullPairing.HullRenderers(view)) != null, "window light pairing");
        Expect(new SerializedObject(Find("ShipMoveComponent")).FindProperty("enginePlumes").arraySize == 4, "plumes");
        Expect(view.GetComponentsInChildren<MonoBehaviour>(true).All(c => c.GetType().Name != "HangarComponent"), "no hangar");
        Expect(hull.All(r => !r.name.Contains("Blast") && !r.name.Contains("Collision") && r.name != "shadow"), "helper meshes");

        foreach (string path in new[] { VIEW, PREVIEW, WRECK, DATA })
        {
            string[] donor = AssetDatabase.GetDependencies(path, true).Where(p => p.Contains("CD273")).ToArray();
            Expect(donor.Length == 0, path + " depends on " + string.Join(",", donor));
        }

        Expect(data.ShipClass == ShipClass.Frigate && data.Hull == 6000f && data.Shields == 3000f && data.Speed == 45f &&
               data.WeaponDamageMultiplier == 2f, "class, hull, shields, speed, damage multiplier");
        Expect(data.Abilities.SequenceEqual(new[] { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostWeaponPower") }) && data.HangarBays.Count == 0, "abilities, hangar");
        Expect(AssetDatabase.GUIDToAssetPath(data.Wreck.PrefabKey) == WRECK, "wreck");

        // Highest hulls must clear every ship at another height (ShipHeightTierTests).
        foreach (string guid in AssetDatabase.FindAssets("t:ShipData"))
        {
            var other = AssetDatabase.LoadAssetAtPath<ShipData>(AssetDatabase.GUIDToAssetPath(guid));
            if (other.Height == data.Height || other.name is "ViscountDreadnoughtShipData" or "DiamondShipData" or "WavecrestShipData") continue;
            Expect(other.Height + other.HullTop < data.Height + data.HullBottom || other.Height + other.HullBottom > data.Height + data.HullTop,
                "height span overlaps " + other.name);
        }

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach (var (path, group, address) in new[]
                 {
                     (VIEW, "View", "InterceptorFrigateShipView"), (PREVIEW, "View", "InterceptorFrigateReinforcementView"),
                     (WRECK, "View", "InterceptorFrigateWreckView"), (DATA, "Data", "InterceptorFrigateShipData"), (ICON, "SharedIcons", ICON)
                 })
        {
            var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            Expect(entry != null && entry.parentGroup.Name == group && entry.address == address, "addressable " + path);
        }

        // AO on UV2, on the live and the wreck hull (Tools/ShipAo).
        foreach (string path in new[] { "Models/PirateShips", "Wrecks/Pirate" })
        {
            string file = path.StartsWith("Wrecks", StringComparison.Ordinal) ? "InterceptorFrigate_Hull_Wreck.mat" : "InterceptorFrigate_Hull.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/Materials/{path}/InterceptorFrigate/{file}");
            Expect(AssetDatabase.GetAssetPath(material.GetTexture("_OcclusionMap")).EndsWith("/InterceptorFrigate_Hull_AO.png", StringComparison.Ordinal) &&
                   material.GetFloat("_OcclusionUV") == 1f, "AO map " + file);
        }
        Expect(view.GetComponentsInChildren<MeshFilter>(true).Where(f => ShipAoScope.IsBakedOnUv2(f.GetComponent<MeshRenderer>().sharedMaterial))
            .All(f => f.sharedMesh.uv2.Length == f.sharedMesh.vertexCount), "hull mesh without UV2");

        string Guid(string path) => AssetDatabase.AssetPathToGUID(path);
        string Yaml(string path) => File.ReadAllText("Assets/Settings/" + path).Replace("\r", "");
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        SerializedProperty Row(string path, string array, object key)
        {
            SerializedProperty rows = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/" + path)).FindProperty(array);
            return Enumerable.Range(0, rows.arraySize).Select(rows.GetArrayElementAtIndex).Single(r => key is int n
                ? r.FindPropertyRelative("key").intValue == n : r.FindPropertyRelative("key").stringValue == (string)key).FindPropertyRelative("value");
        }
        Expect(Row("Data/Ship/Shared/ShipsData.asset", "shipsData.keyValue", SHIP_TYPE).FindPropertyRelative("m_AssetGUID").stringValue == Guid(DATA), "ShipsData");
        Expect(Row("AssetMappingData.asset", "assetMappings.keyValue", "InterceptorFrigateShipView").FindPropertyRelative("m_AssetGUID").stringValue == Guid(VIEW) &&
               Row("AssetMappingData.asset", "assetMappings.keyValue", "InterceptorFrigateShipData").FindPropertyRelative("m_AssetGUID").stringValue == Guid(DATA), "AssetMappingData");
        Expect(Row("Data/Reinforcement/ReinforcementData.asset", "spawnShipWrapper.keyValue", SHIP_TYPE).FindPropertyRelative("m_AssetGUID").stringValue == Guid(PREVIEW), "ReinforcementData");
        Expect(icon != null && Row("Data/Models/ShipUi/ShipUiData.asset", "shipIconWrapper.keyValue", SHIP_TYPE).objectReferenceValue == icon, "ShipUiData");
        Expect(Yaml("Data/Tooltip/TooltipIconData.asset").Contains("key: " + Guid(ICON) + ":21300000"), "TooltipIconData");
        foreach (string row in new[] { "ships.keyValue", "shipVoices.keyValue" })
        {
            SerializedProperty mine = Row("Data/Models/Audio/ShipSfxData.asset", row, SHIP_TYPE), donor = Row("Data/Models/Audio/ShipSfxData.asset", row, (int)KnownShips.NEBULON_B);
            Expect(SerializedProperty.DataEquals(mine, donor), "sounds " + row);
        }
        // Through the runtime lookups, not only the serialized rows.
        T Asset<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>("Assets/Settings/" + path);
        Expect(Asset<ShipsData>("Data/Ship/Shared/ShipsData.asset").GetShipDataPath((ShipType)SHIP_TYPE) == Guid(DATA), "ShipsData lookup");
        Expect(Asset<EmpireAtWar.Battle.Economy.ReinforcementData>("Data/Reinforcement/ReinforcementData.asset").GetSpawnPrefabKey((ShipType)SHIP_TYPE) == Guid(PREVIEW), "ReinforcementData lookup");
        Expect(Asset<EmpireAtWar.Platform.Assets.AssetMappingData>("AssetMappingData.asset").GetAssetKey("InterceptorFrigateShipView") == Guid(VIEW), "AssetMappingData lookup");
        Expect(ShipReinforcementPreviewSync.IsMatch(ShipReinforcementPreviewSync.MeasureModel(AssetDatabase.LoadAssetAtPath<GameObject>(PREVIEW).transform),
            ShipReinforcementPreviewSync.MeasureModel(view.transform)), "placement size");

        return $"size={bounds.size} triangles={hull.Where(r => !r.name.StartsWith("Beacon")).Sum(r => r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3)} ShipUnits={units.Count} span={data.HullBottom:F1}..{data.HullTop:F1} radius={data.NavigationRadius:F1} roles={data.Roles} " +
               $"damage/s={ShipRoleRules.TotalDamage(data, weaponsData):F1} x{data.WeaponDamageMultiplier} " +
               string.Join(" ", points.Select(p => $"{p.Id}:{p.name}/{p.HardPointType}{p.transform.position:F1}")) + "\n" +
               (failures.Count == 0 ? "ALL CHECKS PASSED" : "FAILURES:\n  " + string.Join("\n  ", failures));
    }

    private static List<Object> Refs(Object target, string field)
    {
        SerializedProperty property = new SerializedObject(target).FindProperty(field);
        return Enumerable.Range(0, property.arraySize).Select(i => property.GetArrayElementAtIndex(i).objectReferenceValue).ToList();
    }
}
