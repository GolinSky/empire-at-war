using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
// Sets _EmissionMap (when texPaths[i] is not empty) and a stored _EmissionColor on a ship material and its _Wreck copy.
public static class SetEmis
{
    public static string Main(string[] names, string[] texPaths, float[] colors)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < names.Length; i++)
        {
            Texture tex = null;
            if (texPaths[i].Length > 0)
            {
                AssetDatabase.ImportAsset(texPaths[i], ImportAssetOptions.ForceUpdate);
                var imp = (TextureImporter)AssetImporter.GetAtPath(texPaths[i]);
                if (!imp.sRGBTexture || !imp.mipmapEnabled) { imp.sRGBTexture = true; imp.mipmapEnabled = true; imp.SaveAndReimport(); }
                tex = AssetDatabase.LoadAssetAtPath<Texture>(texPaths[i]);
            }
            foreach (var g in AssetDatabase.FindAssets(names[i] + " t:Material"))
            {
                var p = AssetDatabase.GUIDToAssetPath(g); var f = System.IO.Path.GetFileNameWithoutExtension(p);
                if (f != names[i] && f != names[i] + "_Wreck") continue;
                var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (tex) m.SetTexture("_EmissionMap", tex);
                m.SetColor("_EmissionColor", new Color(colors[i], colors[i], colors[i], 1));
                EditorUtility.SetDirty(m);
                sb.Append(p).Append(' ').Append(colors[i]).Append(' ').Append(m.GetTexture("_EmissionMap") ? m.GetTexture("_EmissionMap").name : "-").Append('\n');
            }
        }
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }
}
