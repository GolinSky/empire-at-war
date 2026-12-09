using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
// For every Ship Lit material on every *ShipView prefab: which slots are set, and which sibling textures exist on disk but are not assigned.
public static class MapAudit
{
    static readonly string[] BASE_TAGS = { "_Diffuse", "_Albedo", "_COLOUR", "_Color", "_diffuse", "_BaseColor", "_D" };
    static readonly (string slot, string[] tags)[] SLOTS =
    {
        ("_BumpMap", new[] { "_Normal", "_NORMAL", "_normal", "_N", "_Nrm" }),
        ("_OcclusionMap", new[] { "_AO", "_ao", "_Occlusion" }),
        ("_MetallicGlossMap", new[] { "_Metallic", "_MetallicSmoothness", "_Spec", "_Specular" }),
        ("_EmissionMap", new[] { "_Emissive", "_Emission", "_Glow" }),
    };

    public static string Main(string filter)
    {
        var sb = new StringBuilder();
        var seen = new HashSet<Material>();
        var views = AssetDatabase.FindAssets("ShipView t:Prefab").Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith("ShipView.prefab") && (filter.Length == 0 || p.Contains(filter))).OrderBy(p => p);
        foreach (var view in views)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(view);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || m.shader.name != "EmpireAtWar/Ship Lit" || !seen.Add(m)) continue;
                    var baseTex = m.GetTexture("_BaseMap");
                    if (!baseTex) { sb.Append(Path.GetFileNameWithoutExtension(view)).Append('\t').Append(m.name).Append("\tNO_ALBEDO\n"); continue; }
                    var bp = AssetDatabase.GetAssetPath(baseTex);
                    var dir = Path.GetDirectoryName(bp).Replace('\\', '/');
                    var stem = Path.GetFileNameWithoutExtension(bp);
                    var root = stem;
                    foreach (var t in BASE_TAGS) if (stem.EndsWith(t)) { root = stem.Substring(0, stem.Length - t.Length); break; }
                    foreach (var (slot, tags) in SLOTS)
                    {
                        if (m.GetTexture(slot)) continue;
                        foreach (var t in tags)
                            foreach (var ext in new[] { ".png", ".tga", ".dds", ".jpg" })
                            {
                                var cand = dir + "/" + root + t + ext;
                                if (File.Exists(cand))
                                    sb.Append(Path.GetFileNameWithoutExtension(view)).Append('\t').Append(AssetDatabase.GetAssetPath(m)).Append("\tMISSING ").Append(slot).Append('\t').Append(cand).Append('\n');
                            }
                    }
                    var n = m.GetTexture("_BumpMap");
                    if (n && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(n)) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap)
                        sb.Append(Path.GetFileNameWithoutExtension(view)).Append('\t').Append(AssetDatabase.GetAssetPath(m)).Append("\tNORMAL_NOT_NORMALMAP\t").Append(AssetDatabase.GetAssetPath(n)).Append('\n');
                }
        }
        return sb.Length == 0 ? "none" : sb.ToString();
    }
}
