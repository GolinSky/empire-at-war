using System.Linq;
using System.Text;
using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Components.FogOfWar;
using EmpireAtWar.Components.Squadrons.Flight;
using EmpireAtWar.Components.Squadrons.Health;
using EmpireAtWar.Components.Weapon;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.Reinforcement;
using EmpireAtWar.Entities.Squadrons.Data;
using EmpireAtWar.ViewComponents.Health;
using EmpireAtWar.ViewComponents.Squadrons;
using UnityEditor;
using UnityEngine;

/// <summary>Read-only checks of the saved N-1 assets.
/// Run: unity command script run --file Tools/Blender/NabooN1/Verify.cs --entry NabooN1Verify.Main</summary>
public static class NabooN1Verify
{
    private static readonly string[] PATHS =
    {
        "Assets/Prefabs/Models/Squadrons/NabooN1.prefab",
        "Assets/Prefabs/Models/Squadrons/NabooN1SquadronView.prefab",
        "Assets/Prefabs/Ui/Reinforcement/NabooN1ReinforcementView.prefab",
        "Assets/Settings/Data/Squadron/NabooN1SquadronData.asset",
        "Assets/Art/Textures/Ui/Icons/SquadronIcon/Republic/NabooN1Icon.png",
    };

    public static string Main()
    {
        var report = new StringBuilder();
        foreach (var path in PATHS)
        {
            report.AppendLine($"{path} guid={AssetDatabase.AssetPathToGUID(path)}");
            var donor = AssetDatabase.GetDependencies(path, true).Where(d => d.Contains("ARC170")).ToArray();
            Check(donor.Length == 0, $"{path} depends on donor: {string.Join(",", donor)}");
            if (path.EndsWith(".prefab"))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                int missing = prefab.GetComponentsInChildren<Transform>(true).Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
                Check(missing == 0, $"{path} missing scripts {missing}");
            }
        }

        var data = AssetDatabase.LoadAssetAtPath<SquadronData>(PATHS[3]);
        var view = AssetDatabase.LoadAssetAtPath<GameObject>(PATHS[1]);
        var fighters = view.GetComponentsInChildren<FighterHardPoint>(true);
        var weapons = view.GetComponentInChildren<WeaponComponent>(true);
        var mounts = view.GetComponentsInChildren<WeaponHardPoint>(true);
        var loadout = new SerializedObject(data).FindProperty("weaponLoadout");
        int loadoutTotal = 0;
        for (int i = 0; i < loadout.arraySize; i++)
        {
            var entry = loadout.GetArrayElementAtIndex(i);
            var type = (WeaponType)entry.FindPropertyRelative("weaponType").intValue;
            int count = entry.FindPropertyRelative("count").intValue;
            loadoutTotal += count;
            int mounted = mounts.Count(m => m.WeaponType == type);
            Check(mounted == count, $"loadout {type} {count} != mounts {mounted}");
            report.AppendLine($"loadout {type}={count} mounts={mounted}");
        }

        Check(fighters.Length == data.MemberCount, $"fighters {fighters.Length} != MemberCount {data.MemberCount}");
        Check(loadoutTotal == mounts.Length, $"loadout {loadoutTotal} != mounts {mounts.Length}");
        Check(mounts.Select(m => m.Id).Distinct().Count() == mounts.Length, "duplicate hardpoint ids");
        int listed = new SerializedObject(weapons).FindProperty("hardPoints").arraySize;
        Check(listed == mounts.Length, $"WeaponComponent lists {listed} of {mounts.Length}");
        Check(fighters.Select(f => f.Id).OrderBy(i => i).SequenceEqual(Enumerable.Range(0, fighters.Length)), "fighter ids not 0..n-1");
        Check(new SerializedObject(view.GetComponent<SquadronHealthComponent>()).FindProperty("fighters").arraySize == fighters.Length, "health fighters");
        Check(new SerializedObject(view.GetComponent<SquadronFlightComponent>()).FindProperty("fighters").arraySize == fighters.Length, "flight fighters");
        var fog = new SerializedObject(view.GetComponent<FogVisibilityComponent>()).FindProperty("renderers");
        int enabled = view.GetComponentsInChildren<MeshRenderer>(true).Count(r => r.enabled);
        Check(fog.arraySize == enabled, $"fog {fog.arraySize} != enabled renderers {enabled}");
        var injectables = new SerializedObject(view.GetComponent<EntityBindings>()).FindProperty("<Injectables>k__BackingField");
        Check(injectables.arraySize == fighters.Length * 3, $"injectables {injectables.arraySize}");
        foreach (var torpedo in view.GetComponentsInChildren<FighterTorpedoHardPoint>(true))
        {
            var parent = torpedo.GetComponentInParent<FighterHardPoint>(true);
            Check(new SerializedObject(torpedo).FindProperty("fighterIndex").intValue == parent.Id, "torpedo fighterIndex");
        }

        foreach (var fighter in fighters)
        {
            var bounds = fighter.GetComponentsInChildren<Renderer>().Where(r => r.enabled).Select(r => r.bounds)
                .Aggregate((a, b) => { a.Encapsulate(b); return a; });
            report.AppendLine($"{fighter.name} pos={fighter.transform.localPosition:F2} size={bounds.size:F3} " +
                string.Join(" ", fighter.GetComponentsInChildren<WeaponHardPoint>(true).Select(m => $"{m.name}#{m.Id}:{m.WeaponType}@{m.transform.localPosition:F3}")));
        }

        var preview = AssetDatabase.LoadAssetAtPath<GameObject>(PATHS[2]);
        var spawn = new SerializedObject(preview.GetComponent<UnitSpawnView>());
        var hologram = (Material)spawn.FindProperty("hologramMaterial").objectReferenceValue;
        var listedRenderers = spawn.FindProperty("meshRenderers");
        for (int i = 0; i < listedRenderers.arraySize; i++)
        {
            var renderer = (MeshRenderer)listedRenderers.GetArrayElementAtIndex(i).objectReferenceValue;
            Check(renderer.sharedMaterials.All(m => m == hologram), $"preview renderer {renderer.name} not hologram");
        }

        report.AppendLine($"preview renderers={listedRenderers.arraySize} hologram={hologram.name}");
        report.AppendLine($"data member={data.MemberCount} hull={data.MemberHull} shields={data.MemberShields} cruise={data.CruiseSpeed} combat={data.CombatSpeed} spacing={data.FormationSpacing} nav={data.NavigationRadius}");
        report.AppendLine("ALL CHECKS PASSED");
        return report.ToString();
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new System.InvalidOperationException(message);
        }
    }
}
