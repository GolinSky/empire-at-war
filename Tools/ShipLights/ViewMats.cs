using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
public static class ViewMats
{
    public static string Main(string[] views)
    {
        var sb = new StringBuilder();
        foreach (var view in views)
        {
            var path = AssetDatabase.FindAssets(view + " t:Prefab").Select(AssetDatabase.GUIDToAssetPath).First(p => System.IO.Path.GetFileNameWithoutExtension(p) == view);
            sb.Append("== ").Append(view).Append('\n');
            var seen = new HashSet<Material>();
            foreach (var r in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.enabled) continue;
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || !seen.Add(m)) continue;
                    var sh = m.shader.name;
                    if (sh.Contains("Engine") || sh.Contains("Shield") || sh.Contains("Sprite") || sh.Contains("Beacon")) continue;
                    sb.Append("  ").Append(AssetDatabase.GetAssetPath(m)).Append(" <").Append(sh).Append(">");
                    if (m.HasProperty("_EmissionMap")) { var t = m.GetTexture("_EmissionMap"); sb.Append(" emisMap=").Append(t ? AssetDatabase.GetAssetPath(t) : "-").Append(" emisCol=").Append(m.GetColor("_EmissionColor")); }
                    if (sh.Contains("Light Overlay")) sb.Append(" base=").Append(m.GetColor("_BaseColor")).Append(" map=").Append(m.GetTexture("_BaseMap") ? m.GetTexture("_BaseMap").name : "-");
                    else if (m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap")) sb.Append(" albedo=").Append(AssetDatabase.GetAssetPath(m.GetTexture("_BaseMap")));
                    sb.Append('\n');
                }
            }
        }
        return sb.ToString();
    }
}
