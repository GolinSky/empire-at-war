using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
// Multiplies _BaseColor of every enabled light-overlay material in a view by a linear factor (stored colour is gamma).
public static class ScaleView
{
    public static string Main(string[] views, float[] linearFactors)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < views.Length; i++)
        {
            var path = AssetDatabase.FindAssets(views[i] + " t:Prefab").Select(AssetDatabase.GUIDToAssetPath).First(p => System.IO.Path.GetFileNameWithoutExtension(p) == views[i]);
            float stored = Mathf.Pow(linearFactors[i], 1f / 2.2f);
            var seen = new HashSet<Material>();
            foreach (var r in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.enabled) continue;
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || m.shader.name != "EmpireAtWar/Ship Light Overlay" || !seen.Add(m)) continue;
                    var c = m.GetColor("_BaseColor");
                    var n = new Color((float)System.Math.Round(c.r * stored, 3), (float)System.Math.Round(c.g * stored, 3), (float)System.Math.Round(c.b * stored, 3), c.a);
                    m.SetColor("_BaseColor", n);
                    EditorUtility.SetDirty(m);
                    sb.Append(views[i]).Append('\t').Append(m.name).Append('\t').Append(c.r.ToString("F3")).Append(" -> ").Append(n.r.ToString("F3")).Append('\n');
                }
            }
        }
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }
}
