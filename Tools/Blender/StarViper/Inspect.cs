using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Editor.Balance;
using UnityEditor;
using UnityEngine;

// Read-only: advanced-layer peers (stats, size, spacing, weapons). Uses SquadronData + saved view prefabs.
public static class StarViperInspect
{
    public static object Peers()
    {
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        return new[] { "AWing", "TIEAvenger", "EWing", "TIEDefender", "ARC170", "TWing", "Belbullab22", "StarViper" }
            .Where(name => AssetDatabase.LoadAssetAtPath<SquadronData>("Assets/Settings/Data/Squadron/" + name + "SquadronData.asset") != null)
            .Select(name =>
        {
            var data = AssetDatabase.LoadAssetAtPath<SquadronData>("Assets/Settings/Data/Squadron/" + name + "SquadronData.asset");
            var root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Models/Squadrons/" + name + "SquadronView.prefab");
            try
            {
                var bindings = BalancePrefabBindings.Components(root).OfType<EntityBindings>().Single();
                var fighter = BalancePrefabBindings.References(bindings.SquadronHealth, "fighters").Cast<FighterHardPoint>().First();
                var parts = BalancePrefabBindings.Components(fighter.gameObject).OfType<Component>().ToArray();
                Bounds? bounds = null;
                foreach (var filter in parts.OfType<MeshFilter>().Where(f => f.sharedMesh != null))
                    foreach (var vertex in filter.sharedMesh.vertices)
                    {
                        var point = filter.transform.TransformPoint(vertex) - fighter.transform.position;
                        if (bounds == null) bounds = new Bounds(point, Vector3.zero);
                        var grown = bounds.Value; grown.Encapsulate(point); bounds = grown;
                    }
                return (object)new
                {
                    name, data.MemberCount, hull = data.MemberCount * data.MemberHull, shields = data.MemberCount * data.MemberShields,
                    spacing = data.FormationSpacing, nav = data.NavigationRadius,
                    bodyScale = fighter.Body.localScale.x, size = bounds?.size.ToString("F2"),
                    mounts = parts.OfType<WeaponHardPoint>().Select(m => m.WeaponType + " " + EditorJsonUtility.ToJson(m)).ToArray(),
                    weapons = data.WeaponLoadout.Select(e =>
                    {
                        var p = weapons.GetProfile(e.WeaponType);
                        return e.WeaponType + " x" + e.Count + " family " + p.Family + " dmg " + p.Damage + " dps/gun " + p.DamagePerSecond + " range " + p.Range;
                    }).ToArray(),
                };
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }).ToArray();
    }
}
