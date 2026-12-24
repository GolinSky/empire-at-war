using System.Linq;
using System.Reflection;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Platform.Assets;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools.Utils;
using SpaceStationEntity = EmpireAtWar.Battle.Entities.SpaceStations.SpaceStation;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ui")]
    public sealed class StationLevelComponentTests
    {
        private const string PREFABS = "Assets/Prefabs/Models/Stations/";
        private const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int LEVELS = 5;
        private const float PIVOT_TOLERANCE = .01f;
        private static readonly int[] ART_PIECES = { 5, 8, 11, 14, 18 };

        private static string ViewPath(string faction) => PREFABS + faction + "/" + faction + "SpaceStationView.prefab";

        private static string LevelPath(string faction, int level) =>
            PREFABS + faction + "/" + (faction == "Rebellion" ? "Rebel" : faction == "Separatist" ? "Cis" : faction) + "SpaceStationLevel" + level + ".prefab";

        private static StationLevelArt LoadModel(string faction, int level) =>
            AssetDatabase.LoadAssetAtPath<GameObject>(LevelPath(faction, level)).GetComponent<StationLevelArt>();

        [TestCase(1, 3656)]
        [TestCase(2, 4235)]
        [TestCase(3, 4641)]
        [TestCase(4, 6001)]
        [TestCase(5, 7407)]
        public void RebelLevel_UsesItsOriginalHullWithCompleteArt(int level, int triangles)
        {
            var model = LoadModel("Rebellion", level);
            // Copied weapon art for the extra armament lives under AdditionalWeaponMounts; only source art is counted.
            Transform generated = model.transform.Find("AdditionalWeaponMounts");
            var source = model.HullRenderers.Where(r => !r.transform.IsChildOf(generated)).ToArray();
            var hull = source.Single(r => r.name == "Level_0" + level);
            var mesh = hull.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(source, Has.Length.EqualTo(ART_PIECES[level - 1] + 1));
            Assert.That(mesh.triangles.Length / 3, Is.EqualTo(triangles));
            Assert.That(AssetDatabase.GetAssetPath(mesh), Does.EndWith("/Level" + level + "/RebelSpaceStationLevel" + level + "Hull.asset"));
            foreach (var renderer in source.Where(r => r != hull))
            {
                Assert.That(AssetDatabase.GetAssetPath(renderer.GetComponent<MeshFilter>().sharedMesh), Does.Contain("/RebelSpaceStation/Attachments/"));
                Assert.That(renderer.transform.parent.parent.name.ToUpperInvariant(), Is.EqualTo(renderer.name.ToUpperInvariant() + "_BONE"));
                Assert.That(renderer.sharedMaterial, Is.SameAs(hull.sharedMaterial));
            }
            Assert.That(mesh.uv, Has.Length.EqualTo(mesh.vertexCount));
        }

        [TestCase(1, 6800)]
        [TestCase(2, 9236)]
        [TestCase(3, 9744)]
        [TestCase(4, 14160)]
        [TestCase(5, 16960)]
        public void RepublicLevel_UsesItsDistinctOriginalCumulativeHull(int level, int triangles)
        {
            var model = LoadModel("Republic", level);
            Assert.That(model.HullRenderers, Has.Length.EqualTo(level));
            Assert.That(model.HullRenderers.Sum(r => r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3), Is.EqualTo(triangles));
            foreach (var renderer in model.HullRenderers)
            {
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                string path = AssetDatabase.GetAssetPath(mesh);
                Assert.That(path, Does.EndWith("/Level" + level + "/RepublicSpaceStationLevel" + level + ".fbx"));
                Assert.That(((ModelImporter)AssetImporter.GetAtPath(path)).importNormals, Is.EqualTo(ModelImporterNormals.Import));
                Assert.That(mesh.normals, Has.Length.EqualTo(mesh.vertexCount));
            }
        }

        [Test]
        public void RepublicWreck_UsesOnlyFinalLevelHull()
        {
            var station = AssetDatabase.LoadAssetAtPath<GameObject>(ViewPath("Republic"));
            var levels = new SerializedObject(station.GetComponent<StationLevelComponent>()).FindProperty("levelModels");
            var finalModel = (StationLevelArt)levels.GetArrayElementAtIndex(LEVELS - 1).objectReferenceValue;
            var sources = ShipWreckBuilder.GetSourceRenderers(station);
            Assert.That(sources, Is.EquivalentTo(finalModel.HullRenderers));
            var wreck = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Wrecks/RepublicSpaceStationWreckView.prefab");
            Assert.That(wreck.transform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(wreck.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh),
                Is.EquivalentTo(sources.Select(r => r.GetComponent<MeshFilter>().sharedMesh)));
        }

        [Test]
        public void RepublicEmbeddedArt_StaysVisibleWhenHardPointIsDestroyed()
        {
            var root = PrefabUtility.LoadPrefabContents(ViewPath("Republic"));
            try
            {
                var view = root.GetComponent<StationLevelComponent>();
                typeof(StationLevelComponent).GetMethod("Awake", PRIVATE_INSTANCE).Invoke(view, null);
                view.ApplyLevel(LEVELS);
                foreach (var point in root.GetComponentsInChildren<HardPoint>(true))
                {
                    point.SetInstalled(false);
                    point.UpdateData(0f);
                }
                view.ApplyLevel(LEVELS);
                Assert.That(view.CurrentModel.HullRenderers.All(r => r.gameObject.activeInHierarchy), Is.True);
                Assert.That(view.CurrentModel.Mounts.All(m => m.Art == null), Is.True);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        [Test]
        public void EachLevel_HullRenderersCarryMeshPickColliders([Values("Rebellion", "Empire", "Republic", "Separatist", "Underworld")] string faction,
            [NUnit.Framework.Range(1, LEVELS)] int level)
        {
            // The hull box encloses nearby platforms; pointer picks must hit the station's own meshes.
            foreach (var renderer in LoadModel(faction, level).HullRenderers)
            {
                var collider = renderer.GetComponent<MeshCollider>();
                Assert.That(collider, Is.Not.Null, renderer.name);
                Assert.That(collider.enabled && !collider.convex && !collider.isTrigger, Is.True, renderer.name);
                Assert.That(collider.sharedMesh, Is.SameAs(renderer.GetComponent<MeshFilter>().sharedMesh), renderer.name);
            }
        }

        [Test]
        public void EachLevel_HasCompleteVisualAndGameplayData([Values("Rebellion", "Empire", "Republic", "Separatist", "Underworld")] string faction,
            [NUnit.Framework.Range(1, LEVELS)] int level)
        {
            var model = LoadModel(faction, level);
            var root = model.gameObject;
            Assert.That(root.transform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(model.ShieldMesh, Is.Not.Null);
            Assert.That(model.ShieldPlanes, Has.Length.EqualTo(1024));
            Assert.That(model.LaunchExit.IsChildOf(root.transform), Is.True);
            Assert.That(model.LaunchExit.localPosition.y, Is.LessThan(model.HullBounds.min.y));
            Assert.That(root.GetComponentsInChildren<Transform>(true).Any(t => t.name == (faction == "Republic" ? "HP_Spawn_01" : "Spawn_00")), Is.True);
            Assert.That(root.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled)
                .SelectMany(r => r.sharedMaterials).All(m => m != null && m.shader != null), Is.True);
            Assert.That(root.GetComponentsInChildren<MeshRenderer>(true).Any(r => r.enabled && (r.name.Contains("Shadow") || r.name.EndsWith("_Blast"))), Is.False);
        }

        // EaW swaps station levels in place; the original models share one origin, so shared anchors never move.
        [TestCase("Rebellion")]
        [TestCase("Empire")]
        [TestCase("Republic")]
        [TestCase("Separatist")]
        [TestCase("Underworld")]
        public void Levels_ShareOnePivot(string faction)
        {
            Vector3? pivot = null;
            var anchors = new System.Collections.Generic.Dictionary<string, Vector3>();
            for (int level = 1; level <= LEVELS; level++)
            {
                var model = LoadModel(faction, level);
                Vector3 source = model.transform.Find(model.name).localPosition;
                if (faction == "Separatist")
                    source = model.transform.InverseTransformPoint(model.Mounts.Single(m => m.HardPointId == 0).Point.position);
                if (pivot.HasValue) Assert.That(Vector3.Distance(source, pivot.Value), Is.LessThan(PIVOT_TOLERANCE), "Level " + level);
                pivot = source;
                foreach (var point in model.Mounts.Select(m => m.Point))
                {
                    Vector3 position = model.transform.InverseTransformPoint(point.position);
                    if (anchors.TryGetValue(point.name, out Vector3 previous))
                        Assert.That(Vector3.Distance(previous, position), Is.LessThan(PIVOT_TOLERANCE), point.name + " at level " + level);
                    else anchors[point.name] = position;
                }
            }
        }

        [TestCase("Rebellion")]
        [TestCase("Empire")]
        [TestCase("Republic")]
        [TestCase("Separatist")]
        [TestCase("Underworld")]
        public void Mounts_MatchUnlockedHardPointTypesAndArt(string faction)
        {
            var hardPoints = AssetDatabase.LoadAssetAtPath<GameObject>(ViewPath(faction))
                .GetComponentsInChildren<HardPoint>(true).ToDictionary(h => h.Id);
            for (int level = 1; level <= LEVELS; level++)
            {
                var model = LoadModel(faction, level);
                Assert.That(model.Mounts.Select(m => m.HardPointId).OrderBy(i => i),
                    Is.EqualTo(hardPoints.Values.Where(h => h.UnlockLevel <= level).Select(h => h.Id).OrderBy(i => i)), "Level " + level);
                foreach (var mount in model.Mounts)
                {
                    Assert.That(mount.Point.IsChildOf(model.transform), Is.True);
                    if (faction == "Republic" || faction == "Separatist") Assert.That(mount.Art, Is.Null, "RaW embeds weapon art in the hull.");
                    // Forces of Corruption embeds part of the weapon art and attaches the rest.
                    else if (faction != "Underworld" || mount.Art != null)
                    {
                        Assert.That(mount.Art.transform.IsChildOf(model.transform), Is.True);
                        Assert.That(mount.Art.GetComponentsInChildren<MeshRenderer>(true), Is.Not.Empty);
                    }
                    bool missileSubstitution = faction == "Separatist" && new[] {8, 10, 15}.Contains(mount.HardPointId);
                    hardPoints[mount.HardPointId].TryGetWeaponType(out WeaponType weapon);
                    Assert.That(missileSubstitution ? mount.Point.name.Contains("_CCM_") && CombatLogKeys.Get(weapon).Contains("ProtonTorpedo")
                        : MountTypeMatches(mount.Point.name, hardPoints[mount.HardPointId]), Is.True,
                        mount.Point.name + " mounts " + hardPoints[mount.HardPointId].name);
                }
            }
        }

        [Test]
        public void EveryFactionStation_MountsTheSameWeaponsAtEachLevel([NUnit.Framework.Range(1, LEVELS)] int level)
        {
            WeaponType[] Weapons(string faction) => AssetDatabase.LoadAssetAtPath<GameObject>(ViewPath(faction))
                .GetComponentsInChildren<WeaponHardPoint>(true).Where(h => h.UnlockLevel <= level)
                .Select(h => h.WeaponType).ToArray();
            WeaponType[] expected = Weapons("Republic");
            Assert.That(expected, Is.Not.Empty);
            foreach (string faction in new[] { "Rebellion", "Empire", "Separatist", "Underworld" })
                Assert.That(Weapons(faction), Is.EquivalentTo(expected), faction);
        }

        [Test]
        public void EntityLevelHandler_SwapsModelsWithoutReplacingGameplay([Values("Rebellion", "Empire", "Republic", "Separatist", "Underworld")] string faction,
            [Values(1, 5)] int initialLevel)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(ViewPath(faction));
            try
            {
                var station = root.GetComponent<SpaceStationEntity>();
                var view = root.GetComponent<StationLevelComponent>();
                var data = AssetDatabase.LoadAssetAtPath<SpaceStationData>("Assets/Settings/Data/Models/SpaceStation/SpaceStationData.asset");
                var selectionMarker = (RectTransform)new SerializedObject(view).FindProperty("selectionMarker").objectReferenceValue;
                var upgrade = new RecordingHealthUpgrade();
                typeof(SpaceStationEntity).GetField("_healthUpgrade", PRIVATE_INSTANCE).SetValue(station, upgrade);
                typeof(SpaceStationEntity).GetField("<Data>k__BackingField", PRIVATE_INSTANCE).SetValue(station, data);
                MethodInfo apply = typeof(SpaceStationEntity).GetMethod("ApplyLevel", PRIVATE_INSTANCE);
                var models = root.GetComponentsInChildren<StationLevelArt>(true);
                var hardpoints = root.GetComponentsInChildren<HardPoint>(true).OrderBy(h => h.Id).ToArray();
                var shield = root.GetComponentInChildren<Shield>(true);
                var launch = root.transform.Find("HangarLaunchPoint");
                var fog = new SerializedObject(root.GetComponents<MonoBehaviour>().Single(c => c.GetType().Name == "FogVisibilityComponent"));
                var team = new SerializedObject(root.GetComponents<MonoBehaviour>().Single(c => c.GetType().Name == "UnitRenderStateComponent"));
                // Light overlays carry the light blink in their user value, so they sit in lightRenderers instead.
                Assert.That(team.FindProperty("meshRenderers").arraySize + team.FindProperty("lightRenderers").arraySize,
                    Is.EqualTo(root.GetComponentsInChildren<MeshRenderer>(true).Length));
                root.transform.SetPositionAndRotation(new Vector3(100, 20, -300), Quaternion.Euler(0, 60, 0));
                foreach (int level in new[] {initialLevel, 2, 3, 4, 5, 5})
                {
                    apply.Invoke(station, new object[] {level});
                    var current = view.CurrentModel;
                    Assert.That(models.Count(m => m.gameObject.activeSelf), Is.EqualTo(1));
                    Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(current.gameObject), Is.EqualTo(LevelPath(faction, level)));
                    Assert.That(upgrade.Level, Is.EqualTo(level));
                    Assert.That(upgrade.HullScale, Is.EqualTo(data.GetLevelStats(level).HullMultiplier));
                    Assert.That(root.GetComponent<BoxCollider>().center, Is.EqualTo(current.HullBounds.center));
                    Assert.That(root.GetComponent<BoxCollider>().size, Is.EqualTo(current.HullBounds.size));
                    float selectionSize = Mathf.Max(current.HullBounds.size.x, current.HullBounds.size.z);
                    Assert.That(selectionMarker.rect.width, Is.EqualTo(selectionSize).Within(.001f));
                    Assert.That(selectionMarker.rect.height, Is.EqualTo(selectionSize).Within(.001f));
                    Assert.That(shield.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(current.ShieldMesh));
                    Assert.That(shield.transform.localPosition, Is.EqualTo(current.ShieldCenter));
                    Assert.That(Vector3.Distance(launch.position, current.LaunchExit.position), Is.LessThan(.001f));
                    foreach (var mount in current.Mounts)
                        Assert.That(Vector3.Distance(hardpoints.Single(h => h.Id == mount.HardPointId).transform.position, mount.Point.position), Is.LessThan(.001f));
                    var explosions = (Renderer[])typeof(SpaceStationEntity).GetField("explosionHullRenderers", PRIVATE_INSTANCE).GetValue(station);
                    Assert.That(explosions, Is.EqualTo(current.HullRenderers));
                    foreach (var renderer in current.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        Assert.That(References(fog.FindProperty("renderers"), renderer), Is.True);
                        Assert.That(References(team.FindProperty("meshRenderers"), renderer) ||
                                    References(team.FindProperty("lightRenderers"), renderer), Is.True);
                    }
                    Assert.That(root.GetComponentsInChildren<HardPoint>(true).OrderBy(h => h.Id), Is.EqualTo(hardpoints));
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // Hardpoints move onto each level's mounts; a baked anchor offset would leave the fire floating off the hull.
        [Test]
        public void DestructionVfxAnchor_StaysOnItsMountAtEveryLevel([Values("Rebellion", "Empire", "Republic", "Separatist", "Underworld")] string faction)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(ViewPath(faction));
            try
            {
                var view = root.GetComponent<StationLevelComponent>();
                var hardPoints = root.GetComponentsInChildren<HardPoint>(true).ToDictionary(h => h.Id);
                for (int level = 1; level <= LEVELS; level++)
                {
                    view.ApplyLevel(level);
                    foreach (var mount in view.CurrentModel.Mounts)
                    {
                        hardPoints[mount.HardPointId].TryGetSurfaceVfx(out Transform anchor, out _);
                        Assert.That(Vector3.Distance(anchor.position, mount.Point.position), Is.LessThan(.001f),
                            hardPoints[mount.HardPointId].name + " at level " + level);
                    }
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        [TestCase("Rebellion")]
        [TestCase("Empire")]
        public void DestroyedHardPoint_HidesItsArtUntilRestored(string faction)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(ViewPath(faction));
            try
            {
                var view = root.GetComponent<StationLevelComponent>();
                typeof(StationLevelComponent).GetMethod("Awake", PRIVATE_INSTANCE).Invoke(view, null);
                view.ApplyLevel(LEVELS);
                foreach (var mount in view.CurrentModel.Mounts)
                {
                    var hardPoint = root.GetComponentsInChildren<HardPoint>(true).Single(h => h.Id == mount.HardPointId);
                    // Uninstalled views skip the destruction explosion, which needs runtime asset injection.
                    hardPoint.SetInstalled(false);
                    hardPoint.UpdateData(0f);
                    Assert.That(mount.Art.activeSelf, Is.False, mount.Art.name);
                    Assert.That(view.CurrentModel.Mounts.Where(m => m.HardPointId != mount.HardPointId).All(m => m.Art.activeSelf), Is.True);
                    view.ApplyLevel(LEVELS);
                    Assert.That(mount.Art.activeSelf, Is.False, "Level refresh must keep destroyed art hidden.");
                    hardPoint.UpdateData(1f);
                    Assert.That(mount.Art.activeSelf, Is.True, mount.Art.name);
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        [Test]
        public void FactionMapping_UsesOwnModelsForEachLeveledFaction()
        {
            var mapping = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/AssetMappingData.asset"));
            var rows = mapping.FindProperty("assetMappings.keyValue");
            var levels = AssetDatabase.LoadAssetAtPath<StationLevelData>("Assets/Settings/Data/Factions/Shared/StationLevelData.asset");
            foreach (var faction in new[] {TestFactions.REBELLION, TestFactions.REPUBLIC, TestFactions.EMPIRE, TestFactions.SEPARATIST, TestFactions.UNDERWORLD})
            {
                var row = Enumerable.Range(0, rows.arraySize).Select(rows.GetArrayElementAtIndex).Single(p => p.FindPropertyRelative("key").stringValue == FactionLogKeys.Get(faction) + "SpaceStationView");
                string path = AssetDatabase.GUIDToAssetPath(row.FindPropertyRelative("value.m_AssetGUID").stringValue);
                Assert.That(path, Is.EqualTo(ViewPath(FactionLogKeys.Get(faction))));
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                bool leveled = faction == TestFactions.REBELLION || faction == TestFactions.EMPIRE || faction == TestFactions.REPUBLIC || faction == TestFactions.SEPARATIST || faction == TestFactions.UNDERWORLD;
                Assert.That(root.GetComponent<StationLevelComponent>() != null, Is.EqualTo(leveled));
                if (!leveled) continue;
                Assert.That(new SerializedObject(root.GetComponent<StationLevelComponent>()).FindProperty("levelModels").arraySize, Is.EqualTo(levels.MaxLevel));
                Assert.That(root.GetComponentsInChildren<StationLevelArt>(true).Count(m => m.gameObject.activeSelf), Is.EqualTo(1));
            }
        }

        [Test]
        public void ViewKey_LoadsAStationForEveryCatalogFaction()
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            foreach (FactionDefinition faction in TestFactionCatalog.Load().Factions)
            {
                Assert.That(assets.LoadComponent<SpaceStationEntity>(SpaceStationAssets.GetViewKey(faction)), Is.Not.Null,
                    faction.Key);
            }
        }

        [TestCase("Rebellion")]
        [TestCase("Empire")]
        [TestCase("Republic")]
        [TestCase("Separatist")]
        [TestCase("Underworld")]
        public void ShieldSwap_UsesNewSurfaceForImpacts(string faction)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(ViewPath(faction));
            try
            {
                var view = root.GetComponent<StationLevelComponent>();
                var shield = root.GetComponentInChildren<Shield>(true);
                view.ApplyLevel(1);
                Vector3 small = view.CurrentModel.HullBounds.center;
                Vector3 smallHit = shield.GetSurfacePosition(small + new Vector3(1000, 0, 0), small);
                Assert.That(view.CurrentModel.HullBounds.Contains(small), Is.True);
                view.ApplyLevel(LEVELS);
                Vector3 large = view.CurrentModel.HullBounds.center;
                Vector3 largeHit = shield.GetSurfacePosition(large + new Vector3(1000, 0, 0), large);
                Assert.That(largeHit.x - large.x, Is.GreaterThan(smallHit.x - small.x + 1));
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void DomeRepair_PreservesGeometryAndKeepsDomeUvJoinsContinuous(int level)
        {
            string folder = "Assets/Art/Models/SpaceStations/RebelSpaceStation/Level" + level + "/";
            string name = "RebelSpaceStationLevel" + level;
            var raw = AssetDatabase.LoadAssetAtPath<GameObject>(folder + name + ".fbx");
            var renderer = raw.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == "Level_0" + level);
            var source = renderer.GetComponent<MeshFilter>().sharedMesh;
            var repaired = AssetDatabase.LoadAssetAtPath<Mesh>(folder + name + "Hull.asset");
            // The AO UV2 unwrap (ShipAoUv2Postprocessor) splits vertices on UV2 seams but keeps the triangle order,
            // so the hull is compared corner by corner; its normals keep float noise below 1e-5.
            int[] sourceTriangles = source.triangles;
            int[] repairedTriangles = repaired.triangles;
            Assert.That(repairedTriangles.Length, Is.EqualTo(sourceTriangles.Length));
            Assert.That(Corners(repaired.vertices, repairedTriangles), Is.EqualTo(Corners(source.vertices, sourceTriangles)));
            Assert.That(Corners(repaired.normals, repairedTriangles), Is.EqualTo(Corners(source.normals, sourceTriangles))
                .Using(new Vector3EqualityComparer(1e-5f)));
            Assert.That(repaired.bounds, Is.EqualTo(source.bounds));
            var before = Corners(source.uv, sourceTriangles);
            var after = Corners(repaired.uv, repairedTriangles);
            var changed = Enumerable.Range(0, before.Length).Where(i => before[i] != after[i]).ToArray();
            Assert.That(changed.Length, Is.GreaterThan(100));
            var points = Corners(source.vertices, sourceTriangles).Select(renderer.transform.TransformPoint).ToArray();
            foreach (int index in changed)
            {
                Assert.That(after[index].x, Is.InRange(.36f, .67f));
                Assert.That(after[index].y, Is.InRange(-.26f, -.03f));
                Assert.That(points[index].y, Is.InRange(3.02f, 5.05f));
                foreach (int other in changed.Where(j => j > index && Vector3.Distance(points[index], points[j]) < .00003f))
                    Assert.That(Vector2.Distance(after[index], after[other]), Is.LessThan(.00001f),
                        "Dome UV join at corners " + index + " / " + other);
            }
            Assert.That(repaired.tangents.All(t => !float.IsNaN(t.x) && !float.IsNaN(t.y) && !float.IsNaN(t.z)), Is.True);

            static T[] Corners<T>(T[] values, int[] triangles) => triangles.Select(vertex => values[vertex]).ToArray();
        }

        // Anchor names carry the source weapon class: FPnn_TYPE_00, HPnn_SHG_Bone for the shield generator, or GPnn_TYPE_00 for added mounts.
        private static bool MountTypeMatches(string anchor, HardPoint hardPoint)
        {
            hardPoint.TryGetWeaponType(out WeaponType weapon);
            string name = CombatLogKeys.Get(weapon);
            return anchor.Split('_')[1].ToUpperInvariant().TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9') switch
            {
                "SHG" or "SHIELD" => hardPoint.HardPointType == HardPointType.ShieldGenerator,
                "TBL" or "TL" => name.Contains("TurboLaser"),
                "LC" => name.EndsWith("Laser") && !name.Contains("TurboLaser"),
                "CCM" or "CM" or "MIS" => name.Contains("Missile"),
                "PRT" or "TRP" or "PT" => name.Contains("ProtonTorpedo"),
                // Vanilla Underworld mass driver and plasma turret positions.
                "MD" => name.Contains("TurboLaser"),
                "PC" => name.Contains("Missile"),
                "PD" => name.Contains("PointDefense"),
                "IC" => name.Contains("IonCannon"),
                _ => false
            };
        }

        private static bool References(SerializedProperty array, UnityEngine.Object reference) =>
            Enumerable.Range(0, array.arraySize).Any(i => array.GetArrayElementAtIndex(i).objectReferenceValue == reference);

        private sealed class RecordingHealthUpgrade : IHealthUpgrade
        {
            public int Level { get; private set; }
            public float HullScale { get; private set; }
            public void Upgrade(int level, float hullScale, float shieldsScale, float shieldRegenerateScale, float hardPointScale = 1f)
            {
                Level = level;
                HullScale = hullScale;
            }
        }
    }
}
