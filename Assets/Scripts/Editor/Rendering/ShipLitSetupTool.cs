using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Editor.Ship;
using UnityEditor;
using UnityEngine;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;
using MiningFacilityEntity = EmpireAtWar.Battle.Entities.MiningFacilities.MiningFacility;
using SpaceStationEntity = EmpireAtWar.Battle.Entities.SpaceStations.SpaceStation;

namespace EmpireAtWar.Editor.Rendering
{
    /// <summary>
    /// Moves unit prefabs onto the EmpireAtWar/Ship Lit shader and gives them team colors.
    /// Safe to run again after adding new units: converted materials and existing views are updated in place.
    /// </summary>
    [EditorToolInfo("Maintain the current Ship Lit rendering pipeline: convert unit materials or add team-color views to unit prefabs.")]
    public static class ShipLitSetupTool
    {
        private const string CONVERT_MENU_PATH = "Tools/Empire At War/Rendering/Materials/Convert Unit Materials To Ship Lit";
        private const string TEAM_COLOR_MENU_PATH = "Tools/Empire At War/Rendering/Materials/Add Team Color Views To Unit Prefabs";
        public const string SHIP_LIT_SHADER_PATH = "Assets/Art/Shaders/Units/ShipLit.shader";
        private const string LIT_SHADER_NAME = "Universal Render Pipeline/Lit";
        private const string COMPLEX_LIT_SHADER_NAME = "Universal Render Pipeline/Complex Lit";
        private const string MESH_RENDERERS_PROPERTY = "meshRenderers";
        private const string SHIP_LIT_COPY_SUFFIX = "_ShipLit";

        private const float OPAQUE_SURFACE = 0f;

        private static readonly string[] UNIT_PREFAB_FOLDERS =
        {
            "Assets/Prefabs/Models/Ships",
            "Assets/Prefabs/Models/Stations",
            "Assets/Prefabs/Models/DefendStation",
            "Assets/Prefabs/Models/MiningFacilities"
        };

        private static readonly int BUMP_MAP_ID = Shader.PropertyToID("_BumpMap");
        private static readonly int EMISSION_COLOR_ID = Shader.PropertyToID("_EmissionColor");
        private static readonly int METALLIC_ID = Shader.PropertyToID("_Metallic");
        private static readonly int SURFACE_ID = Shader.PropertyToID("_Surface");
        private static readonly int ALPHA_CLIP_ID = Shader.PropertyToID("_AlphaClip");

        [MenuItem(CONVERT_MENU_PATH)]
        public static void ConvertUnitMaterials()
        {
            Shader shipLit = AssetDatabase.LoadAssetAtPath<Shader>(SHIP_LIT_SHADER_PATH);
            HashSet<Material> materials = CollectUnitMaterials();
            StringBuilder report = new StringBuilder("[ShipLit] Material conversion\n");
            int alreadyConverted = materials.Count(material => material.shader == shipLit);
            int converted = AutodeskUnitMaterialConversion.Convert(materials, shipLit,
                FindUnitPrefabPaths().Where(path => IsUnitRoot(AssetDatabase.LoadAssetAtPath<GameObject>(path))), report);
            foreach (Material material in materials)
            {
                string shaderName = material.shader.name;
                if (material.shader == shipLit || shaderName == AutodeskMaterialConverter.SOURCE_SHADER_NAME) continue;
                if (shaderName != LIT_SHADER_NAME && shaderName != COMPLEX_LIT_SHADER_NAME)
                {
                    report.AppendLine($"  skipped (unsupported shader {shaderName}): {AssetDatabase.GetAssetPath(material)}");
                    continue;
                }

                // Ship Lit is opaque only; transparent or cut-out parts (glass, decals) keep their shader.
                if (material.GetFloat(SURFACE_ID) != OPAQUE_SURFACE || material.GetFloat(ALPHA_CLIP_ID) > 0f)
                {
                    report.AppendLine($"  skipped (transparent/cut-out): {AssetDatabase.GetAssetPath(material)}");
                    continue;
                }

                ConvertLitMaterial(material, shipLit);
                converted++;
            }

            AssetDatabase.SaveAssets();
            report.AppendLine($"  converted {converted} materials; skipped {alreadyConverted} already Ship Lit");
            Debug.Log(report.ToString());

            // Newly converted materials need their livery hue measured before they show team colors.
            TeamLiveryAnalyzer.DetectUnitLiveries();
        }

        /// <summary>
        /// Gives a unit root a <see cref="UnitRenderStateComponent"/> listing every mesh renderer under it.
        /// Anything that rebuilds a unit prefab's hierarchy must call this before saving, or the view keeps
        /// references to renderers that no longer exist.
        /// </summary>
        /// <returns>The number of renderers the view now colors.</returns>
        public static int AssignTeamColorRenderers(GameObject root)
        {
            UnitRenderStateComponent view = root.GetComponent<UnitRenderStateComponent>();
            if (view == null)
            {
                view = root.AddComponent<UnitRenderStateComponent>();
            }

            MeshRenderer[] renderers = TeamColoredRenderers(root);
            SerializedObject serializedView = new SerializedObject(view);
            SerializedProperty rendererList = serializedView.FindProperty(MESH_RENDERERS_PROPERTY);
            rendererList.arraySize = renderers.Length;
            for (int i = 0; i < renderers.Length; i++)
            {
                rendererList.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
            }

            serializedView.ApplyModifiedPropertiesWithoutUndo();
            UnitLightsSetup.AssignLightRenderers(root, new StringBuilder());
            return renderers.Length;
        }

        /// <summary>
        /// Renderers the unit render state colors. Authoring-time collection only: the result is stored as explicit
        /// serialized references. Engine glows, alert lamps and light overlays are left out: their renderer user value
        /// carries the glow fade (ShipEngineGlowComponent), the blink (WeaponPowerBeaconComponent) or the light blink
        /// (UnitRenderStateComponent.lightRenderers, see <see cref="UnitLightsSetup"/>).
        /// </summary>
        public static MeshRenderer[] TeamColoredRenderers(GameObject root)
        {
            var lamps = new HashSet<MeshRenderer>(root.GetComponentsInChildren<WeaponPowerBeaconComponent>(true)
                .SelectMany(component => component.GetComponentsInChildren<MeshRenderer>(true)));
            return root.GetComponentsInChildren<MeshRenderer>(true)
                .Where(renderer => !ShipEngineGlowSetup.UsesEngineGlow(renderer) && !lamps.Contains(renderer) &&
                                   !UnitLightsSetup.UsesLightOverlay(renderer)).ToArray();
        }

        /// <summary>
        /// Model files keep their original materials; unit prefabs use the "<name>_ShipLit" copies made for
        /// materials that other content still shares. Builders that instantiate a model must call this so
        /// the rebuilt unit does not fall back to the unconverted material.
        /// </summary>
        public static void UseShipLitMaterialCopies(GameObject root)
        {
            Shader shipLit = AssetDatabase.LoadAssetAtPath<Shader>(SHIP_LIT_SHADER_PATH);
            foreach (MeshRenderer meshRenderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] slots = meshRenderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] == null || slots[i].shader == shipLit)
                    {
                        continue;
                    }

                    string path = AssetDatabase.GetAssetPath(slots[i]);
                    string copyPath = Path.Combine(Path.GetDirectoryName(path),
                        Path.GetFileNameWithoutExtension(path) + SHIP_LIT_COPY_SUFFIX + ".mat").Replace('\\', '/');
                    Material copy = AssetDatabase.LoadAssetAtPath<Material>(copyPath);
                    if (copy != null)
                    {
                        slots[i] = copy;
                        changed = true;
                    }
                }

                if (changed)
                {
                    meshRenderer.sharedMaterials = slots;
                }
            }
        }

        [MenuItem(TEAM_COLOR_MENU_PATH)]
        public static void AddTeamColorViews()
        {
            StringBuilder report = new StringBuilder("[ShipLit] Team color views\n");
            foreach (string path in FindUnitPrefabPaths())
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (!IsUnitRoot(root))
                    {
                        continue;
                    }

                    int rendererCount = AssignTeamColorRenderers(root);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    report.AppendLine($"  {path}: {rendererCount} renderers");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log(report.ToString());
        }

        /// <summary>
        /// URP/Lit ignores maps whose keyword is off; Ship Lit always samples them. These fix-ups keep
        /// each converted material looking the way it did under URP/Lit.
        /// </summary>
        private static void ConvertLitMaterial(Material material, Shader shipLit)
        {
            bool usesNormalMap = material.IsKeywordEnabled("_NORMALMAP");
            bool usesEmission = material.IsKeywordEnabled("_EMISSION");
            bool usesMetallicMap = material.IsKeywordEnabled("_METALLICSPECGLOSSMAP");

            material.shader = shipLit;
            material.shaderKeywords = new string[0];
            if (!usesNormalMap)
            {
                material.SetTexture(BUMP_MAP_ID, null);
            }

            if (!usesEmission)
            {
                material.SetColor(EMISSION_COLOR_ID, Color.black);
            }

            // With a metallic map URP/Lit reads metallic from the map only; Ship Lit multiplies map x value.
            if (usesMetallicMap)
            {
                material.SetFloat(METALLIC_ID, 1f);
            }

            EditorUtility.SetDirty(material);
        }

        internal static HashSet<Material> CollectUnitMaterials()
        {
            HashSet<Material> materials = new HashSet<Material>();
            foreach (string path in FindUnitPrefabPaths())
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!IsUnitRoot(prefab))
                {
                    continue;
                }

                foreach (MeshRenderer meshRenderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    foreach (Material material in meshRenderer.sharedMaterials)
                    {
                        if (material != null)
                        {
                            materials.Add(material);
                        }
                    }
                }
            }

            return materials;
        }

        private static IEnumerable<string> FindUnitPrefabPaths()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", UNIT_PREFAB_FOLDERS))
            {
                yield return AssetDatabase.GUIDToAssetPath(guid);
            }
        }

        // Placement ghosts and other helper prefabs live in the same folders; only real units get colors.
        // Squadrons are excluded: fighters use plain URP Unlit materials without team colors.
        private static bool IsUnitRoot(GameObject root)
        {
            return root.GetComponent<ShipEntity>() != null ||
                   root.GetComponent<SpaceStationEntity>() != null ||
                   root.GetComponent<DefendPlatform>() != null ||
                   root.GetComponent<MiningFacilityEntity>() != null;
        }
    }
}
