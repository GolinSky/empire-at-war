using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// Read-only: dumps a prefab hierarchy with component types and key transforms.
public static class CoyoteInspectDonor
{
    public static string Dump(string path)
    {
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var builder = new StringBuilder();
        Walk(root.transform, 0, builder);
        return builder.ToString();
    }

    private static void Walk(Transform node, int depth, StringBuilder builder)
    {
        var components = node.GetComponents<Component>().Where(c => !(c is Transform)).Select(c => c == null ? "MISSING" : c.GetType().Name);
        builder.Append(new string(' ', depth * 2)).Append(node.name)
            .Append(" [").Append(string.Join(",", components)).Append("] p=").Append(node.localPosition.ToString("F3"))
            .Append(" r=").Append(node.localEulerAngles.ToString("F1")).Append(" s=").Append(node.localScale.ToString("F3"))
            .Append(" L=").Append(node.gameObject.layer).Append(node.gameObject.activeSelf ? "" : " INACTIVE").AppendLine();
        foreach (Transform child in node)
            Walk(child, depth + 1, builder);
    }
}

public static class CoyoteInspectFields
{
    // Read-only: visible serialized fields of every MonoBehaviour under a prefab (object refs by name).
    public static string Dump(string path, string nameFilter)
    {
        var root = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(path);
        var builder = new System.Text.StringBuilder();
        foreach (var behaviour in root.GetComponentsInChildren<UnityEngine.MonoBehaviour>(true))
        {
            if (!string.IsNullOrEmpty(nameFilter) && !behaviour.name.Contains(nameFilter) && behaviour.transform != root.transform) continue;
            builder.AppendLine("== " + behaviour.name + " : " + behaviour.GetType().Name);
            var so = new UnityEditor.SerializedObject(behaviour);
            var p = so.GetIterator();
            bool enter = true;
            while (p.NextVisible(enter))
            {
                enter = p.propertyType == UnityEditor.SerializedPropertyType.Generic && p.depth < 2;
                if (p.name == "m_Script") continue;
                string value = p.propertyType switch
                {
                    UnityEditor.SerializedPropertyType.ObjectReference => p.objectReferenceValue == null ? "null" : p.objectReferenceValue.name + "(" + p.objectReferenceValue.GetType().Name + ")",
                    UnityEditor.SerializedPropertyType.Integer => p.intValue.ToString(),
                    UnityEditor.SerializedPropertyType.Float => p.floatValue.ToString(),
                    UnityEditor.SerializedPropertyType.Boolean => p.boolValue.ToString(),
                    UnityEditor.SerializedPropertyType.Enum => p.enumValueIndex.ToString(),
                    UnityEditor.SerializedPropertyType.String => p.stringValue,
                    UnityEditor.SerializedPropertyType.Vector2 => p.vector2Value.ToString(),
                    UnityEditor.SerializedPropertyType.Vector3 => p.vector3Value.ToString(),
                    _ => p.isArray ? "[" + p.arraySize + "]" : p.propertyType.ToString()
                };
                builder.Append(new string(' ', p.depth * 2 + 2)).Append(p.propertyPath).Append(" = ").AppendLine(value);
            }
        }
        return builder.ToString();
    }
}
