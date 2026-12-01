// Read-only dump of serialized fields on a squadron view and visual prefab bounds.
// unity command script eval --file Tools/Blender/TriFighter/Inspect.cs --auto-import true
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

string Dump(Object target)
{
    var text = new StringBuilder(target.GetType().Name + "@" + target.name + ": ");
    var it = new SerializedObject(target).GetIterator();
    if (it.NextVisible(true))
        do
        {
            if (it.name == "m_Script") continue;
            if (it.isArray && it.propertyType != SerializedPropertyType.String)
            {
                text.Append(it.propertyPath + "[" + it.arraySize + "]{");
                for (int i = 0; i < Mathf.Min(it.arraySize, 30); i++)
                {
                    var e = it.GetArrayElementAtIndex(i);
                    text.Append(e.propertyType == SerializedPropertyType.ObjectReference
                        ? (e.objectReferenceValue ? e.objectReferenceValue.GetType().Name + ":" + e.objectReferenceValue.name : "null") + ","
                        : e.propertyType + ",");
                }
                text.Append("}; ");
            }
            else if (it.propertyType == SerializedPropertyType.ObjectReference)
                text.Append(it.propertyPath + "=" + (it.objectReferenceValue ? it.objectReferenceValue.name : "null") + "; ");
            else if (it.propertyType == SerializedPropertyType.Float) text.Append(it.propertyPath + "=" + it.floatValue + "; ");
            else if (it.propertyType == SerializedPropertyType.Integer || it.propertyType == SerializedPropertyType.Enum) text.Append(it.propertyPath + "=" + it.intValue + "; ");
            else if (it.propertyType == SerializedPropertyType.Boolean) text.Append(it.propertyPath + "=" + it.boolValue + "; ");
        }
        while (it.NextVisible(false));
    return text.ToString();
}

Bounds RendererBounds(GameObject root)
{
    var b = new Bounds(); var first = true;
    foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled))
    {
        var m = r.GetComponent<MeshFilter>().sharedMesh.bounds;
        for (int i = 0; i < 8; i++)
        {
            var p = root.transform.worldToLocalMatrix.MultiplyPoint3x4(r.transform.localToWorldMatrix.MultiplyPoint3x4(
                m.center + Vector3.Scale(m.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p);
        }
    }
    return b;
}

var output = new StringBuilder();
var view = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Squadrons/VultureSquadronView.prefab");
var fighter = view.transform.Find("Fighter0");
foreach (var c in fighter.GetComponentsInChildren<MonoBehaviour>(true)) output.AppendLine(Dump(c));
foreach (var c in view.GetComponents<MonoBehaviour>()) output.AppendLine(Dump(c));
output.AppendLine(Dump(view.GetComponentInChildren<EmpireAtWar.Components.Weapon.WeaponComponent>(true)));
foreach (var name in new[] { "Vulture", "V19Torrent", "TIEInterceptor", "Belbullab22SquadronView" })
{
    var path = "Assets/Prefabs/Models/Squadrons/" + name + ".prefab";
    var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
    output.AppendLine(name + " bounds " + RendererBounds(go.transform.Find("Fighter0") ? go.transform.Find("Fighter0").gameObject : go));
}
var data = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/Data/Squadron/TIEInterceptorSquadronData.asset");
output.AppendLine(Dump(data));
return output.ToString();
