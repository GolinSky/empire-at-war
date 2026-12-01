using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Editor.Balance;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.ViewComponents.Health;
using EmpireAtWar.ViewComponents.Squadrons;
using UnityEditor;
using UnityEngine;

// Read-only: unity command script run --file Tools/Blender/BWing/Inspect.cs --entry BWingInspect.Run --json
// Dumps the bindings, fighters, guns and sizes of a squadron view (default donor: Y-Wing bomber).
public static class BWingInspect
{
    public static object Run() => Dump("YWingBomber");
    public static object Saved() => Dump("BWing");

    private static object Dump(string stem)
    {
        var root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Models/Squadrons/" + stem + "SquadronView.prefab");
        try
        {
            var bindings = BalancePrefabBindings.Components(root).OfType<EntityBindings>().Single();
            var fighters = BalancePrefabBindings.References(bindings.SquadronHealth, "fighters").Cast<FighterHardPoint>().ToList();
            return new
            {
                stem,
                rootScale = root.transform.localScale.ToString(),
                bindings = Props(bindings),
                components = BalancePrefabBindings.Components(root).OfType<Component>().Where(c => !(c is Transform))
                    .Select(c => c.name + ":" + c.GetType().Name).Distinct().ToArray(),
                fighters = fighters.Select(f => new
                {
                    f.name,
                    pos = f.transform.localPosition.ToString("F2"),
                    body = f.Body.name,
                    bodyChildren = f.Body.Cast<Transform>().Select(t => t.name + "@" + t.localPosition.ToString("F2") + " s" + t.localScale.ToString("F3")).ToArray(),
                    fields = Props(f),
                    colliders = BalancePrefabBindings.Components(f.gameObject).OfType<Collider>().Select(c => c.name + ":" + c.GetType().Name + (c is SphereCollider s ? " r=" + s.radius + " c=" + s.center : "")).ToArray(),
                    trails = BalancePrefabBindings.Components(f.gameObject).OfType<TrailRenderer>().Select(t => t.name + "@" + f.Body.InverseTransformPoint(t.transform.position).ToString("F2") + " w" + t.widthMultiplier + " t" + t.time).ToArray(),
                    guns = BalancePrefabBindings.Components(f.gameObject).OfType<WeaponHardPoint>().Select(g => g.name + ":" + g.GetType().Name + ":" + g.WeaponType + " id" + g.Id + " parent=" + g.transform.parent.name + " " + g.transform.localPosition.ToString("F2")).ToArray(),
                }).ToArray(),
                renderers = BalancePrefabBindings.Components(root).OfType<Renderer>().Count(r => r.enabled),
            };
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static List<string> Props(Object target)
    {
        var so = new SerializedObject(target);
        var props = new List<string>();
        var it = so.GetIterator(); it.NextVisible(true);
        do props.Add(it.propertyPath + ":" + it.propertyType
            + (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue ? "=" + it.objectReferenceValue.name + "(" + it.objectReferenceValue.GetType().Name + ")" : "")
            + (it.propertyType == SerializedPropertyType.Float ? "=" + it.floatValue : "")
            + (it.propertyType == SerializedPropertyType.Integer ? "=" + it.intValue : "")
            + (it.isArray && it.propertyType == SerializedPropertyType.Generic ? "[" + it.arraySize + "]" : ""));
        while (it.NextVisible(false));
        return props;
    }
}
