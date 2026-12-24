using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Editor
{
    [EditorToolInfo("Audit battle rendering and instancing. Use during a representative battle for meaningful results.")]
    public static class BattleInstancingAudit
    {
        private const string MENU_PATH = "Tools/Empire At War/Diagnostics/Performance/Audit Battle Instancing";
        private const string SHIP_FOLDER = "Assets/Prefabs/Models/Ships";
        private const string DEFEND_PLATFORM_FOLDER = "Assets/Prefabs/Models/DefendStation";
        private const string MINING_FACILITY_FOLDER = "Assets/Prefabs/Models/MiningFacilities";
        private const string STATION_FOLDER = "Assets/Prefabs/Models/Stations";
        private const string PROJECTILE_FOLDER = "Assets/Prefabs/Vfx";
        private const string REPORT_PATH = "Library/BattleInstancingAudit.tsv";
        private const string SRP_COMPATIBLE = "Compatible";
        private const string ACTIVE_SUBSHADER_METHOD = "GetShaderActiveSubshaderIndex";
        private const string SRP_CODE_METHOD = "GetSRPBatcherCompatibilityCode";
        private const string SRP_REASON_METHOD = "GetSRPBatcherCompatibilityIssueReason";

        [MenuItem(MENU_PATH)]
        public static void Run()
        {
            var report = new StringBuilder();
            report.AppendLine("Prefab\tRenderer\tType\tMesh\tSubmesh\tMaterial\tShader\tMaterial instancing\tParticle mode\tBlocker\tRepeated renderer references\tSRP Batcher compatibility\tStatic candidate\tInstanced draw evidence");
            var rows = new List<string>();
            var groups = new Dictionary<string, int>();
            var srpStatusByShader = new Dictionary<string, string>();
            AppendFolder(SHIP_FOLDER, null, rows, groups, srpStatusByShader);
            AppendFolder(DEFEND_PLATFORM_FOLDER, null, rows, groups, srpStatusByShader);
            AppendFolder(MINING_FACILITY_FOLDER, null, rows, groups, srpStatusByShader);
            AppendFolder(STATION_FOLDER, null, rows, groups, srpStatusByShader);
            AppendFolder(PROJECTILE_FOLDER, "Projectile", rows, groups, srpStatusByShader);

            foreach (string row in rows)
            {
                string[] fields = row.Split('\t');
                string key = fields[2] + "\t" + fields[3] + "\t" + fields[4] + "\t" + fields[5];
                bool srpCompatible = srpStatusByShader.TryGetValue(fields[6], out string shaderStatus)
                    && shaderStatus == SRP_COMPATIBLE;
                string srpStatus = shaderStatus == null
                    ? "No shader"
                    : srpCompatible
                        ? "Shader compatible; a runtime MaterialPropertyBlock still drops the renderer out of the batcher"
                        : shaderStatus;
                bool candidate = fields[2] == "MeshRenderer" && fields[3] != "None"
                    && fields[5] != "None" && srpCompatible
                    && !fields[5].StartsWith("Packages/") && fields[9] == "None";
                string candidateStatus = candidate ? "Possible when unit is repeated; needs scoped comparison" : "No verified candidate";
                string drawEvidence = fields[2] == "MeshRenderer"
                    ? "Not captured; verify Draw Mesh (Instanced) in Frame Debugger"
                    : "Not applicable to repeated Mesh Renderer instancing";
                report.Append(row).Append('\t').Append(groups[key]).Append('\t').Append(srpStatus)
                    .Append('\t').Append(candidateStatus).Append('\t').AppendLine(drawEvidence);
            }

            string path = Path.GetFullPath(REPORT_PATH);
            File.WriteAllText(path, report.ToString());
            Debug.Log($"Battle instancing audit: {rows.Count} renderer/material rows written to {path}. Repetition is prefab-reference evidence only; no instanced draws or speedup are claimed.");
        }

        private static void AppendFolder(string folder, string nameFilter, List<string> rows, Dictionary<string, int> groups,
            Dictionary<string, string> srpStatusByShader)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (nameFilter != null && !Path.GetFileNameWithoutExtension(path).Contains(nameFilter))
                {
                    continue;
                }

                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (Path.GetFileNameWithoutExtension(path) == "LaserProjectile")
                {
                    foreach (MonoBehaviour component in prefab.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if (component == null)
                        {
                            continue;
                        }

                        SerializedProperty laserMaterial = new SerializedObject(component).FindProperty("laserMaterial");
                        if (laserMaterial == null)
                        {
                            continue;
                        }

                        Material material = laserMaterial.objectReferenceValue as Material;
                        RecordSrpStatus(material, srpStatusByShader);
                        string identity = GetAssetIdentity(material);
                        string key = "Runtime LineRenderer\tNone\tN/A\t" + identity;
                        groups.TryGetValue(key, out int count);
                        groups[key] = count + 1;
                        rows.Add(string.Join("\t", path, component.name, "Runtime LineRenderer", "None", "N/A", identity,
                            material == null || material.shader == null ? "None" : material.shader.name,
                            material != null && material.enableInstancing ? "Enabled" : "Disabled", "N/A",
                            "LineRenderer is created at runtime; material-checkbox mesh instancing is inapplicable"));
                    }
                }

                foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true))
                {
                    Mesh mesh = null;
                    string particleMode = "N/A";
                    string blocker = "None";
                    if (renderer is MeshRenderer)
                    {
                        MeshFilter filter = renderer.GetComponent<MeshFilter>();
                        mesh = filter != null ? filter.sharedMesh : null;
                        if (mesh == null)
                        {
                            blocker = "Missing shared mesh";
                        }
                    }
                    else if (renderer is SkinnedMeshRenderer skinned)
                    {
                        mesh = skinned.sharedMesh;
                        blocker = "Skinned Mesh Renderer is not a material-checkbox instancing candidate";
                    }
                    else if (renderer is ParticleSystemRenderer particle)
                    {
                        particleMode = particle.renderMode.ToString();
                        mesh = particle.renderMode == ParticleSystemRenderMode.Mesh ? particle.mesh : null;
                        blocker = particle.renderMode == ParticleSystemRenderMode.Mesh
                            ? "Mesh particle shader/variant and actual draws require inspection"
                            : "Particle renderer is not in Mesh mode";
                    }
                    else
                    {
                        blocker = "Renderer type is not a repeated Mesh Renderer candidate";
                    }

                    Material[] materials = renderer.sharedMaterials;
                    for (int submesh = 0; submesh < materials.Length; submesh++)
                    {
                        Material material = materials[submesh];
                        RecordSrpStatus(material, srpStatusByShader);
                        string meshIdentity = GetAssetIdentity(mesh);
                        string materialIdentity = GetAssetIdentity(material);
                        string actualSubmesh = mesh == null || mesh.subMeshCount == 0
                            ? "N/A" : Mathf.Min(submesh, mesh.subMeshCount - 1).ToString();
                        string key = renderer.GetType().Name + "\t" + meshIdentity + "\t" + actualSubmesh + "\t" + materialIdentity;
                        groups.TryGetValue(key, out int count);
                        groups[key] = count + 1;
                        string materialBlocker = material == null ? "Missing shared material"
                            : material.shader == null || !material.shader.isSupported ? "Missing or unsupported shader"
                            : renderer.name.StartsWith("Shield") || path.EndsWith("ReinforcementView.prefab")
                                ? "Runtime material instances require separate sharing review"
                                : blocker;
                        rows.Add(string.Join("\t", path, renderer.name, renderer.GetType().Name,
                            meshIdentity, actualSubmesh, materialIdentity,
                            material == null || material.shader == null ? "None" : material.shader.name,
                            material != null && material.enableInstancing ? "Enabled" : "Disabled",
                            particleMode, materialBlocker));
                    }
                }
            }
        }

        private static void RecordSrpStatus(Material material, Dictionary<string, string> srpStatusByShader)
        {
            if (material == null || material.shader == null || srpStatusByShader.ContainsKey(material.shader.name))
            {
                return;
            }

            srpStatusByShader[material.shader.name] = GetSrpBatcherStatus(material.shader);
        }

        // Unity has no public SRP Batcher compatibility API; these are the internal calls the Shader Inspector uses.
        private static string GetSrpBatcherStatus(Shader shader)
        {
            int subShader = (int)InvokeShaderUtil(ACTIVE_SUBSHADER_METHOD, shader);
            int code = (int)InvokeShaderUtil(SRP_CODE_METHOD, shader, subShader);
            return code == 0
                ? SRP_COMPATIBLE
                : "Not compatible: " + (string)InvokeShaderUtil(SRP_REASON_METHOD, shader, subShader, code);
        }

        private static object InvokeShaderUtil(string methodName, params object[] arguments)
        {
            MethodInfo method = typeof(ShaderUtil).GetMethod(methodName, BindingFlags.Static | BindingFlags.NonPublic);
            if (method == null)
            {
                throw new MissingMethodException($"Internal ShaderUtil.{methodName} is gone in this Unity version; update {nameof(BattleInstancingAudit)}.");
            }

            return method.Invoke(null, arguments);
        }

        private static string GetAssetIdentity(UnityEngine.Object asset)
        {
            if (asset == null)
            {
                return "None";
            }

            if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long localId))
            {
                return AssetDatabase.GetAssetPath(asset) + ":" + asset.name + " [" + guid + "/" + localId + "]";
            }

            return asset.name + " [not an asset]";
        }
    }
}
