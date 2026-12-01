// Read-only: imported Tri-Fighter FBX hierarchy, renderer bounds and muzzle positions in FBX-root space.
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

var root = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/SeparatistShips/TriFighter/TriFighter.fbx");
var text = new StringBuilder();
foreach (var t in root.GetComponentsInChildren<Transform>(true))
{
    var f = t.GetComponent<MeshFilter>();
    var local = root.transform.worldToLocalMatrix.MultiplyPoint3x4(t.position);
    text.AppendLine($"{t.name} parent={(t.parent ? t.parent.name : "-")} lp={t.localPosition:F4} lr={t.localEulerAngles:F1} ls={t.localScale:F3} rootPos={local:F4}"
        + (f ? $" mesh={f.sharedMesh.name} tris={f.sharedMesh.triangles.Length / 3} uv={f.sharedMesh.uv.Length == f.sharedMesh.vertexCount} mat={t.GetComponent<Renderer>().sharedMaterial.name}" : ""));
}
var hull = root.GetComponentsInChildren<MeshFilter>(true).Single(m => m.name == "objObject02_LOD2");
var b = hull.sharedMesh.bounds; Bounds w = default; bool first = true;
for (int i = 0; i < 8; i++)
{
    var p = root.transform.worldToLocalMatrix.MultiplyPoint3x4(hull.transform.localToWorldMatrix.MultiplyPoint3x4(
        b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
    if (first) { w = new Bounds(p, Vector3.zero); first = false; } else w.Encapsulate(p);
}
text.AppendLine("LOD2 root-space bounds center=" + w.center.ToString("F4") + " size=" + w.size.ToString("F4"));
return text.ToString();
