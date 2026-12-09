using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
// Lights-only contribution at several camera distances: mean light per hull pixel, and bloom input (sum over threshold) per hull pixel.
public static class FarNear
{
    const string SHADER = "EmpireAtWar/Ship Light Overlay";
    static float s_pull=-1; static bool s_save; public static string Main(string[] views, float[] dists, float yaw, float pitch, float pull, bool save)
    {
        s_pull=pull; s_save=save; var sb = new StringBuilder("view\tdist\thullPx\tmeanLight\tbloomIn\tlitPxShare\n");
        foreach (var view in views)
        {
            var path = AssetDatabase.FindAssets(view + " t:Prefab").Select(AssetDatabase.GUIDToAssetPath).First(p => System.IO.Path.GetFileNameWithoutExtension(p) == view);
            foreach (var d in dists)
            {
                var on = Shot(path, d, yaw, pitch, true, out var hull);
                var off = Shot(path, d, yaw, pitch, false, out _);
                double sum = 0, bloom = 0; int lit = 0, hullPx = 0;
                for (int i = 0; i < on.Length; i++)
                {
                    if (hull[i]) hullPx++;
                    float l = Mathf.Max(on[i].r - off[i].r, on[i].g - off[i].g, on[i].b - off[i].b);
                    float tot = Mathf.Max(on[i].r, on[i].g, on[i].b);
                    sum += Mathf.Max(0, l); bloom += Mathf.Max(0, tot - 0.95f); if (l > 0.05f) lit++;
                }
                sb.Append(view).Append('\t').Append(d).Append('\t').Append(hullPx).Append('\t').Append((sum / Mathf.Max(1, hullPx)).ToString("F4")).Append('\t')
                  .Append((bloom / Mathf.Max(1, hullPx)).ToString("F4")).Append('\t').Append((lit / (float)Mathf.Max(1, hullPx)).ToString("F3")).Append('\n');
            }
        }
        return sb.ToString();
    }

    static Color[] Shot(string path, float distScale, float yaw, float pitch, bool lights, out bool[] hull)
    {
        var pru = new PreviewRenderUtility();
        try
        {
            var go = pru.InstantiatePrefabInScene(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            var rs = go.GetComponentsInChildren<Renderer>();
            Bounds b = default; bool any = false;
            foreach (var r in rs)
            {
                bool isLight = r.sharedMaterials.Any(m => m && m.shader.name == SHADER);
                bool isFx = r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer || r.sharedMaterials.All(m => m && System.Text.RegularExpressions.Regex.IsMatch(m.name, "engine|exhaust|thruster|shield|glow", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
                if (isFx) { r.enabled = false; continue; }
                if (isLight) { r.enabled = lights; if (s_pull >= 0) r.sharedMaterials = r.sharedMaterials.Select(m => { var c = new Material(m); c.SetFloat("_SurfaceOffset", s_pull); return c; }).ToArray(); continue; }
                if (!lights && r.sharedMaterials.Any(m => m && m.HasProperty("_EmissionColor")))
                    r.sharedMaterials = r.sharedMaterials.Select(m => { if (!m || !m.HasProperty("_EmissionColor")) return m; var c = new Material(m); c.SetColor("_EmissionColor", Color.black); return c; }).ToArray();
                if (!any) b = r.bounds; else b.Encapsulate(r.bounds); any = true;
            }
            var cam = pru.camera;
            float radius = b.extents.magnitude;
            cam.fieldOfView = 30; cam.nearClipPlane = radius * distScale * 0.05f; cam.farClipPlane = radius * distScale * 4;
            var rot = Quaternion.Euler(pitch, yaw, 0);
            cam.transform.position = b.center - rot * Vector3.forward * radius * distScale;
            cam.transform.rotation = rot;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
            pru.lights[0].intensity = 0f; pru.lights[1].intensity = 0f;
            pru.ambientColor = new Color(0.02f, 0.02f, 0.02f);
            var rt = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            cam.targetTexture = rt;
            cam.allowHDR = true;
            cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGBAHalf, false, true);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); RenderTexture.active = prev;
            cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
            if (s_save && lights) { var png = new Texture2D(1280,720,TextureFormat.RGBA32,false); var src = tex.GetPixels(); png.SetPixels(src.Select(c => new Color(c.r/(1+c.r), c.g/(1+c.g), c.b/(1+c.b), 1)).ToArray()); System.IO.Directory.CreateDirectory("Logs/ShipLights"); System.IO.File.WriteAllBytes("Logs/ShipLights/fn_" + System.IO.Path.GetFileNameWithoutExtension(path) + "_" + distScale + "_" + s_pull + ".png", ImageConversion.EncodeToPNG(png)); Object.DestroyImmediate(png); }
            var px = tex.GetPixels(); Object.DestroyImmediate(tex);
            hull = px.Select(c => c.a > 0.01f || c.r + c.g + c.b > 0.0005f).ToArray();
            return px;
        }
        finally { pru.Cleanup(); }
    }
}
