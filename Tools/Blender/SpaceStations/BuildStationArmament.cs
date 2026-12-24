using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor.Rendering;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

// Run after BuildStationLevels. Keeps original IDs, unlock levels and artwork; extra mounts sit on hull triangles
// and keep the position chosen at their unlock level on every later level.
public static class BuildStationArmament
{
    private const string CONFIGS = "Tools/Blender/SpaceStations/";
    private const string GENERATED = "AdditionalWeaponMounts";
    // Matches the inspection's hull surface tolerance.
    private const float SURFACE_MATCH = .02f;
    private const int MAX_PLACEMENT_ATTEMPTS = 64;
    private const float MIN_SPACING = 1.5f;
    private static readonly int[] _levelFactor = { 1, 2, 4, 6, 8 };
    // Level 1 armament; level N installs this count times _levelFactor[N - 1] of every type.
    private static readonly (WeaponType Type, int Count)[] _levelOne =
    {
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationHeavyQuadTurboLaser"), 1), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationMediumQuadTurboLaser"), 1),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationHeavyMissileLauncher"), 1), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationMediumProtonTorpedo"), 1),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationQuadIonCannon"), 1), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationPointDefense"), 1), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationLaser"), 1),
    };
    // Source mounts keep their art class: each source (or earlier loadout) type moves to the station type of the same class.
    private static readonly (WeaponType From, WeaponType To)[] _originalRetype =
    {
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationHeavyQuadTurboLaser")),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("Laser"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationLaser")),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("ConcussionMissile"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationHeavyMissileLauncher")),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumMissileLauncher"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationHeavyMissileLauncher")),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("ProtonTorpedo"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationMediumProtonTorpedo")),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumProtonTorpedo"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationMediumProtonTorpedo")),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("IonCannon"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationQuadIonCannon")),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumDualIonCannon"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationQuadIonCannon")),
    };

    public static string Main(string faction)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Station construction requires Edit Mode.");
        var config = JObject.Parse(File.ReadAllText(CONFIGS + faction + ".json"));
        // Ids below this belong to source mounts, ids from it on to generated ones.
        int firstClone = config["mounts"].Max(m => (int)m["hardPoint"]) + 1;
        string viewPath = (string)config["view"];
        string[] levels = config["levels"].Select(p => (string)p).ToArray();
        var view = PrefabUtility.LoadPrefabContents(viewPath);
        var report = new JArray();
        try
        {
            var originals = view.GetComponentsInChildren<WeaponHardPoint>(true).Where(h => h.Id < firstClone).OrderBy(h => h.Id).ToArray();
            foreach (var original in originals)
            {
                var retype = _originalRetype.Where(pair => pair.From == original.WeaponType).ToArray();
                if (retype.Length == 1) SetWeaponType(original, retype[0].To);
                else if (!_levelOne.Any(entry => entry.Type == original.WeaponType))
                    throw new InvalidOperationException($"{faction}: source mount {original.Id} has unmapped {original.WeaponType}.");
            }
            var weapons = new List<WeaponHardPoint>();
            int nextId = view.GetComponentsInChildren<HardPoint>(true).Max(h => h.Id) + 1;
            var authoredUnlocks = config["mounts"].ToDictionary(m => (int)m["hardPoint"],
                m => ((JObject)m["anchors"]).Properties().Min(p => int.Parse(p.Name)));
            // Earlier clones are reused (same id) before new ones are made, so saved ids stay stable.
            var spareClones = new Queue<WeaponHardPoint>(view.GetComponentsInChildren<WeaponHardPoint>(true).Where(h => h.Id >= firstClone).OrderBy(h => h.Id));
            var byType = _levelOne.ToDictionary(entry => entry.Type, entry => originals.Where(h => h.WeaponType == entry.Type).ToList());
            var takenClones = new HashSet<WeaponHardPoint>();
            foreach (var entry in _levelOne)
                foreach (var clone in spareClones.Where(h => h.WeaponType == entry.Type && !takenClones.Contains(h)).ToArray())
                    if (byType[entry.Type].Count < entry.Count * _levelFactor[_levelFactor.Length - 1]) { byType[entry.Type].Add(clone); takenClones.Add(clone); }
            spareClones = new Queue<WeaponHardPoint>(spareClones.Where(h => !takenClones.Contains(h)));
            var template = originals.First(h => h.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationHeavyQuadTurboLaser"));
            foreach (var entry in _levelOne)
            {
                var existing = byType[entry.Type];
                while (existing.Count < entry.Count * _levelFactor[_levelFactor.Length - 1])
                {
                    WeaponHardPoint hardPoint;
                    if (spareClones.Count > 0) hardPoint = spareClones.Dequeue();
                    else
                    {
                        var clone = UnityEngine.Object.Instantiate(template.gameObject, template.transform.parent);
                        hardPoint = clone.GetComponent<WeaponHardPoint>();
                        var data = new SerializedObject(hardPoint);
                        data.FindProperty("<Id>k__BackingField").intValue = nextId++;
                        data.ApplyModifiedPropertiesWithoutUndo();
                    }
                    SetWeaponType(hardPoint, entry.Type);
                    hardPoint.gameObject.name = entry.Type + "_" + hardPoint.Id;
                    existing.Add(hardPoint);
                }
                var group = existing.Where(h => h.Id < firstClone).ToArray();
                // Originals unlock with their source anchor; clones fill each level up to the installed count.
                foreach (var original in group) SetUnlockLevel(original, authoredUnlocks[original.Id]);
                var clones = new Queue<WeaponHardPoint>(existing.Where(h => h.Id >= firstClone).OrderBy(h => h.Id));
                for (int level = 1; level <= _levelFactor.Length; level++)
                {
                    int missing = entry.Count * _levelFactor[level - 1] - group.Count(h => authoredUnlocks[h.Id] <= level)
                        - existing.Count(h => h.Id >= firstClone && !clones.Contains(h));
                    if (missing < 0) throw new InvalidOperationException($"{faction} authors more {entry.Type} mounts than level {level} installs.");
                    for (int index = 0; index < missing; index++) SetUnlockLevel(clones.Dequeue(), level);
                }
                weapons.AddRange(existing);
            }
            // A smaller loadout drops the highest earlier clones; the kept ids stay contiguous from 0.
            foreach (var extra in spareClones) UnityEngine.Object.DestroyImmediate(extra.gameObject);
            var points = view.GetComponentsInChildren<HardPoint>(true).OrderBy(h => h.Id).ToArray();
            var weaponById = weapons.ToDictionary(h => h.Id);
            var donorModel = AssetDatabase.LoadAssetAtPath<GameObject>(levels[4]).GetComponent<StationLevelArt>();
            var donorMounts = donorModel.Mounts.Where(m => m.HardPointId > 0 && m.HardPointId < firstClone).ToArray();
            string ArtClass(WeaponType type) => MountCode(type) == "PD" ? "LC" : MountCode(type);
            var placed = new Dictionary<int, Vector3>();
            // Every level is open at once: a new mount must sit on the hull of its unlock level and of every later level.
            var roots = levels.Select(PrefabUtility.LoadPrefabContents).ToArray();
            var levelOldMounts = new StationMount[levels.Length][];
            var levelHulls = new MeshRenderer[levels.Length][];
            var levelPlating = new MeshRenderer[levels.Length][];
            try
            {
                for (int level = 1; level <= levels.Length; level++)
                {
                    var model = roots[level - 1].GetComponent<StationLevelArt>();
                    var sourceIds = config["mounts"].Where(m => ((JObject)m["anchors"]).Properties().Min(p => int.Parse(p.Name)) <= level)
                        .Select(m => (int)m["hardPoint"]).ToArray();
                    var oldMounts = model.Mounts.Where(m => sourceIds.Contains(m.HardPointId)).ToArray();
                    Transform previous = roots[level - 1].transform.Find(GENERATED);
                    var hull = model.HullRenderers.OfType<MeshRenderer>().Where(r => r.enabled && (previous == null || !r.transform.IsChildOf(previous))).ToArray();
                    levelOldMounts[level - 1] = oldMounts;
                    levelHulls[level - 1] = hull;
                    levelPlating[level - 1] = hull.Where(r => !oldMounts.Any(m => m.Art != null && r.transform.IsChildOf(m.Art.transform))).ToArray();
                    if (previous != null) UnityEngine.Object.DestroyImmediate(previous.gameObject);
                }

                bool OnLaterHulls(int level, Vector3 position) => Enumerable.Range(level, levels.Length - level)
                    .All(later => Vector3.Distance(position, StationHardPointSurface.Place(roots[later].transform, levelPlating[later],
                        position, Array.Empty<Vector3>(), 0f, levelHulls[later])) <= SURFACE_MATCH);

                for (int level = 1; level <= levels.Length; level++)
                {
                    var root = roots[level - 1];
                    var model = root.GetComponent<StationLevelArt>();
                    var oldMounts = levelOldMounts[level - 1];
                    var hull = levelHulls[level - 1];
                    var plating = levelPlating[level - 1];
                    var generated = new GameObject(GENERATED).transform;
                    generated.SetParent(root.transform, false);
                    var mounts = new List<(int Id, Transform Point, GameObject Art)>();
                    var occupied = oldMounts.Select(m => root.transform.InverseTransformPoint(m.Point.position)).ToList();
                    float spacing = Mathf.Clamp(Mathf.Max(model.HullBounds.size.x, model.HullBounds.size.z) * .025f, 4f, 10f);
                    mounts.AddRange(oldMounts.Select(m => (m.HardPointId, m.Point, m.Art)));
                    foreach (var hardPoint in weapons.Where(h => h.UnlockLevel <= level).OrderBy(h => h.Id))
                    {
                        if (oldMounts.Any(m => m.HardPointId == hardPoint.Id)) continue;
                        var nearby = oldMounts.Where(m => weaponById.ContainsKey(m.HardPointId) && ArtClass(weaponById[m.HardPointId].WeaponType) == ArtClass(hardPoint.WeaponType)).ToArray();
                        var donor = donorMounts.First(m => ArtClass(weaponById[m.HardPointId].WeaponType) == ArtClass(hardPoint.WeaponType));
                        Vector3 preferred = nearby.Length > 0
                            ? root.transform.InverseTransformPoint(nearby[hardPoint.Id % nearby.Length].Point.position)
                            : donorModel.transform.InverseTransformPoint(donor.Point.position);
                        if (!placed.TryGetValue(hardPoint.Id, out Vector3 position))
                        {
                            var rejected = new List<Vector3>(occupied);
                            float clearance = spacing;
                            for (int attempt = 0; ; attempt++)
                            {
                                if (attempt == MAX_PLACEMENT_ATTEMPTS)
                                {
                                    // A crowded hull takes tighter mounts before giving up.
                                    if (clearance <= MIN_SPACING)
                                        throw new InvalidOperationException($"{faction}: no hull surface for hardpoint {hardPoint.Id} from level {level} on.");
                                    clearance = Mathf.Max(MIN_SPACING, clearance * .75f);
                                    rejected = new List<Vector3>(occupied);
                                    attempt = 0;
                                }
                                position = StationHardPointSurface.Place(root.transform, plating, preferred, rejected, clearance, hull);
                                if (OnLaterHulls(level, position)) break;
                                rejected.Add(position);
                            }
                            placed[hardPoint.Id] = position;
                        }
                        // Anchor names carry the weapon class like source anchors: GPnn_TYPE_00.
                        var anchor = new GameObject($"GP{hardPoint.Id:00}_{MountCode(hardPoint.WeaponType)}_00").transform;
                        anchor.SetParent(generated, false);
                        anchor.localPosition = position;
                        // Embedded weapon geometry has no separable artwork, matching existing Republic/CIS mounts.
                        GameObject art = null;
                        if (donor.Art != null)
                        {
                            art = UnityEngine.Object.Instantiate(donor.Art, generated);
                            art.name = "WeaponArt" + hardPoint.Id;
                            art.SetActive(true);
                            art.transform.position = root.transform.TransformPoint(position) + donor.Art.transform.position - donor.Point.position;
                            art.transform.rotation = donor.Art.transform.rotation;
                            art.transform.localScale = donor.Art.transform.lossyScale;
                            var artRenderers = art.GetComponentsInChildren<MeshRenderer>(true);
                            Bounds artBounds = artRenderers[0].bounds;
                            foreach (var renderer in artRenderers.Skip(1)) artBounds.Encapsulate(renderer.bounds);
                            art.transform.position += root.transform.TransformPoint(position) - new Vector3(artBounds.center.x, artBounds.min.y, artBounds.center.z);
                        }
                        occupied.Add(position);
                        mounts.Add((hardPoint.Id, anchor, art));
                    }
                    var data = new SerializedObject(model);
                    var array = data.FindProperty("<Mounts>k__BackingField");
                    array.arraySize = mounts.Count;
                    for (int index = 0; index < mounts.Count; index++)
                    {
                        var item = array.GetArrayElementAtIndex(index);
                        item.FindPropertyRelative("<HardPointId>k__BackingField").intValue = mounts[index].Id;
                        item.FindPropertyRelative("<Point>k__BackingField").objectReferenceValue = mounts[index].Point;
                        item.FindPropertyRelative("<Art>k__BackingField").objectReferenceValue = mounts[index].Art;
                    }
                    Assign(data.FindProperty("<HullRenderers>k__BackingField"), hull.Concat(generated.GetComponentsInChildren<MeshRenderer>(true)).ToArray());
                    data.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(root, levels[level - 1]);
                    report.Add(new JObject { ["level"] = level, ["hardpoints"] = mounts.Count, ["surfaceMounts"] = mounts.Count - oldMounts.Length });
                }
            }
            finally { foreach (var root in roots) PrefabUtility.UnloadPrefabContents(root); }
            var components = view.GetComponentsInChildren<MonoBehaviour>(true);
            SetArray(components.Single(c => c.GetType().Name == "HealthComponent"), "<ShipUnits>k__BackingField", points);
            SetArray(components.Single(c => c.GetType().Name == "WeaponComponent"), "hardPoints", weapons.OrderBy(h => h.Id).ToArray());
            SetArray(view.GetComponent<StationLevelComponent>(), "hardPoints", points);
            foreach (var hardPoint in points.Where(h => h.Id >= firstClone))
            {
                var anchor = (Transform)new SerializedObject(hardPoint).FindProperty("destroyedVfxAnchor").objectReferenceValue;
                anchor.localPosition = Vector3.zero;
            }
            var bindings = components.Single(c => c.GetType().Name == "EntityBindings");
            var bindingsData = new SerializedObject(bindings);
            var injectables = bindingsData.FindProperty("<Injectables>k__BackingField");
            var retained = Enumerable.Range(0, injectables.arraySize).Select(i => injectables.GetArrayElementAtIndex(i).objectReferenceValue)
                // Deleted clones read back as null; they leave the list with the other hardpoints.
                .Where(o => o != null && !(o is HardPoint));
            Assign(injectables, retained.Concat(points).ToArray());
            bindingsData.ApplyModifiedPropertiesWithoutUndo();
            // Reopen the view after model saves so nested instances include the newly saved mounts/art.
            PrefabUtility.SaveAsPrefabAsset(view, viewPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(view); }
        view = PrefabUtility.LoadPrefabContents(viewPath);
        try
        {
            var renderers = view.GetComponentsInChildren<MeshRenderer>(true);
            var components = view.GetComponentsInChildren<MonoBehaviour>(true);
            SetArray(components.Single(c => c.GetType().Name == "UnitRenderStateComponent"), "meshRenderers", renderers);
            SetArray(components.Single(c => c.GetType().Name == "FogVisibilityComponent"), "renderers", renderers);
            // Regenerated art copies replace the old ones: light overlays move from meshRenderers to lightRenderers again.
            var lightProblems = new System.Text.StringBuilder();
            UnitLightsSetup.AssignLightRenderers(view, lightProblems);
            if (lightProblems.Length > 0) throw new InvalidOperationException(faction + " light renderers: " + lightProblems);
            view.GetComponent<StationLevelComponent>().ApplyLevel(1);
            PrefabUtility.SaveAsPrefabAsset(view, viewPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(view); }
        AssetDatabase.SaveAssets();
        return faction + ": saved level 1 loadout x1/x2/x4/x6/x8; " + report;
    }

    private static void SetWeaponType(WeaponHardPoint hardPoint, WeaponType type)
    {
        var data = new SerializedObject(hardPoint);
        data.FindProperty("<WeaponType>k__BackingField").intValue = (int)type;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetUnlockLevel(HardPoint hardPoint, int level)
    {
        var data = new SerializedObject(hardPoint);
        data.FindProperty("unlockLevel").intValue = level;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static string MountCode(WeaponType weapon)
    {
        string name = weapon.ToString();
        if (name.Contains("TurboLaser")) return "TBL";
        if (name.Contains("IonCannon")) return "IC";
        if (name.Contains("PointDefense")) return "PD";
        if (name.Contains("Missile")) return "MIS";
        if (name.Contains("ProtonTorpedo")) return "PRT";
        return "LC";
    }

    private static void SetArray(UnityEngine.Object target, string field, UnityEngine.Object[] values)
    {
        var data = new SerializedObject(target);
        Assign(data.FindProperty(field), values);
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(target);
    }

    private static void Assign(SerializedProperty property, UnityEngine.Object[] values)
    {
        property.arraySize = values.Length;
        for (int index = 0; index < values.Length; index++) property.GetArrayElementAtIndex(index).objectReferenceValue = values[index];
    }
}
