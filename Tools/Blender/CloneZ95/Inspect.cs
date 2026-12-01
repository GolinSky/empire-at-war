using System.Linq;
using EmpireAtWar.Editor.Balance;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.ViewComponents.Health;
using EmpireAtWar.ViewComponents.Squadrons;
using UnityEditor;
using UnityEngine;

// unity command script run --file Tools/Blender/CloneZ95/Inspect.cs --entry CloneZ95Inspect.Run --json
// Read-only dump of a squadron view: hierarchy, components, serialized object references of the root bindings.
public static class CloneZ95Inspect
{
    public static object Run() => Dump("Assets/Prefabs/Models/Squadrons/CloneZ95SquadronView.prefab", 99);
    public static object Donor() => Dump("Assets/Prefabs/Models/Squadrons/ARC170SquadronView.prefab", 1);

    private static object Dump(string path, int fighterLimit)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var bindings = BalancePrefabBindings.Components(root).OfType<EntityBindings>().Single();
            var fighters = BalancePrefabBindings.References(bindings.SquadronHealth, "fighters").Cast<FighterHardPoint>().ToArray();
            return new
            {
                root = root.name,
                fighterCount = fighters.Length,
                flight = BalancePrefabBindings.References(bindings.SquadronFlight, "fighters").Count(),
                hardPoints = BalancePrefabBindings.References(bindings.Weapons.Single(), "hardPoints").Count(),
                injectables = BalancePrefabBindings.References(bindings, "<Injectables>k__BackingField").Count(),
                fog = BalancePrefabBindings.References(bindings.FogVisibility.Single(), "renderers").Count(),
                bindingsFields = Fields(bindings),
                rootFields = root.GetComponents<Component>().Where(c => !(c is Transform) && !(c is EntityBindings)).SelectMany(c => Fields(c).Select(f => c.GetType().Name + ":" + f)).ToArray(),
                tree = Tree(root.transform, 0, fighters.Skip(fighterLimit).Select(f => f.transform).ToArray()),
                fighterFields = fighters.Take(fighterLimit).Select(f => Fields(f)).ToArray(),
                gunFields = fighters.Take(fighterLimit).SelectMany(f => BalancePrefabBindings.Components(f.gameObject).OfType<WeaponHardPoint>()).Select(g => Fields(g)).ToArray(),
            };
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static string[] Tree(Transform t, int depth, Transform[] skip)
    {
        if (skip.Contains(t)) return new[] { new string(' ', depth) + t.name + " (skipped)" };
        var line = new string(' ', depth) + t.name + " pos" + t.localPosition.ToString("F3") + " rot" + t.localEulerAngles.ToString("F0")
            + " scl" + t.localScale.ToString("F3") + " [" + string.Join(",", t.GetComponents<Component>().Where(c => !(c is Transform)).Select(c => c == null ? "MISSING" : c.GetType().Name)) + "]";
        return new[] { line }.Concat(t.Cast<Transform>().SelectMany(c => Tree(c, depth + 1, skip))).ToArray();
    }

    private static string[] Fields(Object target)
    {
        var so = new SerializedObject(target);
        var it = so.GetIterator();
        var rows = new System.Collections.Generic.List<string>();
        bool enter = true;
        while (it.NextVisible(enter))
        {
            enter = it.propertyType == SerializedPropertyType.Generic && !it.isArray;
            if (it.name == "m_Script") continue;
            string value = it.propertyType switch
            {
                SerializedPropertyType.ObjectReference => it.objectReferenceValue == null ? "null" : it.objectReferenceValue.name + ":" + it.objectReferenceValue.GetType().Name,
                SerializedPropertyType.Integer => it.intValue.ToString(),
                SerializedPropertyType.Float => it.floatValue.ToString(),
                SerializedPropertyType.Boolean => it.boolValue.ToString(),
                SerializedPropertyType.Enum => it.enumValueIndex >= 0 && it.enumValueIndex < it.enumNames.Length ? it.enumNames[it.enumValueIndex] : it.intValue.ToString(),
                SerializedPropertyType.Vector3 => it.vector3Value.ToString("F3"),
                SerializedPropertyType.Vector2 => it.vector2Value.ToString("F3"),
                _ => it.isArray ? "array[" + it.arraySize + "]" : it.propertyType.ToString()
            };
            rows.Add(target.name + "." + it.propertyPath + "=" + value);
            if (it.isArray && it.propertyType == SerializedPropertyType.Generic)
                for (int i = 0; i < it.arraySize && i < 8; i++)
                {
                    var e = it.GetArrayElementAtIndex(i);
                    if (e.propertyType == SerializedPropertyType.ObjectReference)
                        rows.Add("  [" + i + "]=" + (e.objectReferenceValue == null ? "null" : e.objectReferenceValue.name + ":" + e.objectReferenceValue.GetType().Name));
                }
        }
        return rows.ToArray();
    }
}
