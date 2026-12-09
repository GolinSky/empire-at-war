using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
public static class OverlayTex
{
    public static string Main(string[] views)
    {
        var sb = new StringBuilder(); var seen = new HashSet<string>();
        foreach (var view in views)
        {
            var path = AssetDatabase.FindAssets(view + " t:Prefab").Select(AssetDatabase.GUIDToAssetPath).First(p => System.IO.Path.GetFileNameWithoutExtension(p) == view);
            foreach (var r in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshRenderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (!r.enabled || !m || m.shader.name != "EmpireAtWar/Ship Light Overlay") continue;
                    var t = AssetDatabase.GetAssetPath(m.GetTexture("_BaseMap"));
                    if (seen.Add(view + t)) sb.Append(view).Append('\t').Append(t).Append('\t').Append(m.GetFloat("_UseTextureAlpha")).Append('\n');
                }
        }
        return sb.ToString();
    }
}
