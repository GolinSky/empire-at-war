using System;
using System.Collections.Generic;
using System.IO;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Ui.Hud.ShipSelection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace EmpireAtWar.Editor
{
    [EditorToolInfo("Regenerate ship icons and update ship UI data and faction definitions.")]
    public static class ShipIconGenerator
    {
        private const string PREFAB_FOLDER = "Assets/Prefabs/Models/Ships";
        private const string ICON_OUTPUT_FOLDER = "Assets/Art/Textures/Ui/Icons/ShipIcon";
        private const string SHIP_UI_MODEL_PATH = "Assets/Settings/Data/Models/ShipUi/ShipUiData.asset";

        private const int ICON_RESOLUTION = 512;
        private const int ICON_RENDER_LAYER = 31; // Dedicated layer to isolate ship from scene environment

        private static readonly List<ShipMappingInfo> MAPPINGS = new List<ShipMappingInfo>
        {
            new ShipMappingInfo { ShipType = KnownShips.ENDURANCE, PrefabName = "Rebellion/EnduranceShipView.prefab", IconFileName = "EnduranceIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.VENATOR, PrefabName = "Republic/VenatorShipView.prefab", IconFileName = "VenatorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.RESOLUTE, PrefabName = "Republic/ResoluteShipView.prefab", IconFileName = "ResoluteIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.ACCLAMATOR, PrefabName = "Republic/AcclamatorShipView.prefab", IconFileName = "AcclamatorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.ARQUITENS, PrefabName = "Republic/ArquitensShipView.prefab", IconFileName = "ArquitensIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.PRAETOR, PrefabName = "Republic/View/PraetorShipView.prefab", IconFileName = "Republic/PraetorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.HEAVY_DREADNOUGHT, PrefabName = "Republic/HeavyDreadnoughtShipView.prefab", IconFileName = "HeavyDreadnoughtIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.ROTHANA, PrefabName = "Republic/RothanaShipView.prefab", IconFileName = "RothanaIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.MANDATOR, PrefabName = "Republic/MandatorShipView.prefab", IconFileName = "MandatorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.IMPERATOR, PrefabName = "Republic/ImperatorShipView.prefab", IconFileName = "ImperatorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.STEALTH_CORVETTE, PrefabName = "Republic/StealthCorvetteShipView.prefab", IconFileName = "StealthCorvetteIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.PROVIDENCE, PrefabName = "Separatist/ProvidenceShipView.prefab", IconFileName = "ProvidenceIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.INVINCIBLE, PrefabName = "Separatist/InvincibleShipView.prefab", IconFileName = "InvincibleIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.PELESET, PrefabName = "Separatist/PelesetShipView.prefab", IconFileName = "PelesetIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.RECALCITRANT, PrefabName = "Separatist/RecalcitrantShipView.prefab", IconFileName = "RecalcitrantIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.WAVECREST, PrefabName = "Separatist/WavecrestShipView.prefab", IconFileName = "WavecrestIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.LUPUS, PrefabName = "Separatist/View/LupusShipView.prefab", IconFileName = "Separatist/LupusIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.BULWARK, PrefabName = "Separatist/BulwarkShipView.prefab", IconFileName = "BulwarkIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.BULWARK_II, PrefabName = "Separatist/View/BulwarkIIShipView.prefab", IconFileName = "Separatist/BulwarkIIIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.DIAMOND, PrefabName = "Separatist/View/DiamondShipView.prefab", IconFileName = "Separatist/DiamondIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.RECUSANT, PrefabName = "Separatist/RecusantShipView.prefab", IconFileName = "RecusantIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.MUNIFICENT, PrefabName = "Separatist/MunificentShipView.prefab", IconFileName = "MunificentIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.LUCREHULK, PrefabName = "Separatist/LucrehulkShipView.prefab", IconFileName = "LucrehulkIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.MALEVOLENCE, PrefabName = "Separatist/MalevolenceShipView.prefab", IconFileName = "MalevolenceIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.CAPTOR, PrefabName = "Separatist/CaptorShipView.prefab", IconFileName = "CaptorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.PATROL_FRIGATE, PrefabName = "Separatist/PatrolFrigateShipView.prefab", IconFileName = "PatrolFrigateIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.C9979, PrefabName = "Separatist/C9979ShipView.prefab", IconFileName = "C9979Icon.png" },
            new ShipMappingInfo { ShipType = KnownShips.DISPATCHER, PrefabName = "Separatist/DispatcherShipView.prefab", IconFileName = "DispatcherIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.VICTORY, PrefabName = "Empire/VictoryShipView.prefab", IconFileName = "VictoryIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.VICTORY_I, PrefabName = "Empire/VictoryIShipView.prefab", IconFileName = "Victory1Icon.png" },
            new ShipMappingInfo { ShipType = KnownShips.VICTORY_II, PrefabName = "Empire/VictoryIIShipView.prefab", IconFileName = "Victory2Icon.png" },
            new ShipMappingInfo { ShipType = KnownShips.ARQUITENS_IMPERIAL_CRUISER, PrefabName = "Empire/ArquitensImperialCruiserShipView.prefab", IconFileName = "ArquitensImperialCruiserIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.RAIDER_CORVETTE, PrefabName = "Empire/RaiderCorvetteShipView.prefab", IconFileName = "RaiderCorvetteIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.TARTAN, PrefabName = "Empire/TartanShipView.prefab", IconFileName = "TartanIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.ACCLAMATOR_ASSAULT, PrefabName = "Empire/AcclamatorAssaultShipView.prefab", IconFileName = "AcclamatorAssaultIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.ISDI, PrefabName = "Empire/ISDIShipView.prefab", IconFileName = "ISD1Icon.png" },
            new ShipMappingInfo { ShipType = KnownShips.ISDII, PrefabName = "Empire/ISDIIShipView.prefab", IconFileName = "ISD2Icon.png" },
            new ShipMappingInfo { ShipType = KnownShips.CHIMAERA, PrefabName = "Empire/View/ChimaeraShipView.prefab", IconFileName = "Empire/ChimaeraIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.DEVASTATOR, PrefabName = "Empire/View/DevastatorShipView.prefab", IconFileName = "Empire/DevastatorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.INTERDICTOR_STAR_DESTROYER, PrefabName = "Empire/View/InterdictorStarDestroyerShipView.prefab", IconFileName = "Empire/InterdictorStarDestroyerIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.XYSTON, PrefabName = "Empire/View/XystonShipView.prefab", IconFileName = "Empire/XystonIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.RESURGENT, PrefabName = "Empire/View/ResurgentShipView.prefab", IconFileName = "Empire/ResurgentIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.TECTOR, PrefabName = "Empire/TectorShipView.prefab", IconFileName = "TectorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.IMPERIAL_VENATOR, PrefabName = "Empire/ImperialVenatorShipView.prefab", IconFileName = "ImperialVenatorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.TITAN, PrefabName = "Empire/TitanShipView.prefab", IconFileName = "TitanIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.EXECUTOR, PrefabName = "Empire/ExecutorShipView.prefab", IconFileName = "ExecutorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.ALLEGIANCE, PrefabName = "Empire/AllegianceShipView.prefab", IconFileName = "AllegianceIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.NEBULON_B, PrefabName = "Rebellion/NebulonBShipView.prefab", IconFileName = "NebulonBIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.CORELLIAN_CORVETTE, PrefabName = "Rebellion/CorellianCorvetteShipView.prefab", IconFileName = "CorellianCorvetteIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.CR70, PrefabName = "Republic/CR70ShipView.prefab", IconFileName = "CR70Icon.png" },
            new ShipMappingInfo { ShipType = KnownShips.PELTA, PrefabName = "Republic/PeltaShipView.prefab", IconFileName = "PeltaIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.CARRACK, PrefabName = "Republic/CarrackShipView.prefab", IconFileName = "CarrackIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.CENTAX, PrefabName = "Republic/CentaxShipView.prefab", IconFileName = "CentaxIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.SECUTOR, PrefabName = "Republic/View/SecutorShipView.prefab", IconFileName = "Republic/SecutorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.MON_CAL_CRUISER, PrefabName = "Rebellion/MonCalCruiserShipView.prefab", IconFileName = "MonCalCruiserIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.HOME_ONE, PrefabName = "Rebellion/HomeOneShipView.prefab", IconFileName = "HomeOneIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.MC75_PROFUNDITY, PrefabName = "Rebellion/MC75ProfundityShipView.prefab", IconFileName = "MC75ProfundityIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.MC80_INDEPENDENCE, PrefabName = "Rebellion/MC80IndependenceShipView.prefab", IconFileName = "MC80IndependenceIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.MC80_JUSTICE, PrefabName = "Rebellion/View/MC80JusticeShipView.prefab", IconFileName = "Rebellion/MC80JusticeIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.MC80_FREEDOM, PrefabName = "Rebellion/View/MC80FreedomShipView.prefab", IconFileName = "Rebellion/MC80FreedomIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.CORELLIAN_BATTLECRUISER, PrefabName = "Rebellion/CorellianBattlecruiserShipView.prefab", IconFileName = "CorellianBattlecruiserIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.BOTHAN_ASSAULT_CRUISER, PrefabName = "Rebellion/BothanAssaultCruiserShipView.prefab", IconFileName = "BothanAssaultCruiserIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.DAUNTLESS, PrefabName = "Rebellion/DauntlessShipView.prefab", IconFileName = "DauntlessIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.MC50, PrefabName = "Rebellion/MC50ShipView.prefab", IconFileName = "MC50Icon.png" },
            new ShipMappingInfo { ShipType = KnownShips.CD273, PrefabName = "Rebellion/CD273ShipView.prefab", IconFileName = "CD273Icon.png" },
            new ShipMappingInfo { ShipType = KnownShips.NEBULA, PrefabName = "Rebellion/NebulaShipView.prefab", IconFileName = "NebulaIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.QUASAR_FIRE, PrefabName = "Empire/View/QuasarFireShipView.prefab", IconFileName = "QuasarFireIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.LIBERATOR, PrefabName = "Rebellion/LiberatorShipView.prefab", IconFileName = "LiberatorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.PROCURSATOR, PrefabName = "Empire/ProcursatorShipView.prefab", IconFileName = "ProcursatorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.GLADIATOR, PrefabName = "Empire/View/GladiatorShipView.prefab", IconFileName = "GladiatorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.MC30C, PrefabName = "Rebellion/MC30cShipView.prefab", IconFileName = "MC30cIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.ASSAULT_FRIGATE_MK_II, PrefabName = "Rebellion/AssaultFrigateMkIIShipView.prefab", IconFileName = "AssaultFrigateMkIIIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.VISCOUNT_PROTOTYPE, PrefabName = "Rebellion/View/ViscountPrototypeShipView.prefab", IconFileName = "Rebellion/ViscountPrototypeIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.VISCOUNT_DREADNOUGHT, PrefabName = "Rebellion/View/ViscountDreadnoughtShipView.prefab", IconFileName = "Rebellion/ViscountDreadnoughtIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.SUNDERED_HEART, PrefabName = "Rebellion/View/SunderedHeartShipView.prefab", IconFileName = "Rebellion/SunderedHeartIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.CRUSADER, PrefabName = "Underworld/View/CrusaderShipView.prefab", IconFileName = "Underworld/CrusaderIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.KELDABE, PrefabName = "Underworld/View/KeldabeShipView.prefab", IconFileName = "Underworld/KeldabeIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.VENGEANCE, PrefabName = "Underworld/View/VengeanceShipView.prefab", IconFileName = "Underworld/VengeanceIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.AGGRESSOR, PrefabName = "Underworld/View/AggressorShipView.prefab", IconFileName = "Underworld/AggressorIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.MERCILESS, PrefabName = "Underworld/View/MercilessShipView.prefab", IconFileName = "Underworld/MercilessIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.KANDOSII, PrefabName = "Underworld/View/KandosiiShipView.prefab", IconFileName = "Underworld/KandosiiIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.TAGGE_BATTLECRUISER, PrefabName = "Underworld/View/TaggeBattlecruiserShipView.prefab", IconFileName = "Underworld/TaggeBattlecruiserIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.DORBULLA, PrefabName = "Underworld/View/DorbullaShipView.prefab", IconFileName = "Underworld/DorbullaIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.QUNAALAC, PrefabName = "Underworld/View/QunaalacShipView.prefab", IconFileName = "Underworld/QunaalacIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.BLOODSTAR, PrefabName = "Underworld/View/BloodstarShipView.prefab", IconFileName = "Underworld/BloodstarIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.INTERCEPTOR_IV, PrefabName = "Underworld/View/InterceptorIVShipView.prefab", IconFileName = "Underworld/InterceptorIVIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.INTERCEPTOR_FRIGATE, PrefabName = "Pirate/View/InterceptorFrigateShipView.prefab", IconFileName = "Pirate/InterceptorFrigateIcon.png" },
            new ShipMappingInfo { ShipType = KnownShips.IPV1, PrefabName = "Pirate/View/IPV1ShipView.prefab", IconFileName = "Pirate/IPV1Icon.png" },
            new ShipMappingInfo { ShipType = KnownShips.MANDALORIAN_KELDABE, PrefabName = "Pirate/View/MandalorianKeldabeShipView.prefab", IconFileName = "Pirate/MandalorianKeldabeIcon.png" },
        };

        [MenuItem("Tools/Empire At War/Rendering/Icons/Generate Ship Icons")]
        public static void GenerateAllShipIcons()
        {
            if (!Directory.Exists(ICON_OUTPUT_FOLDER))
            {
                Directory.CreateDirectory(ICON_OUTPUT_FOLDER);
            }

            // Inspect scene references ScreenShotBlueprintCamera & VenatorShipView
            GameObject refCamGo = null;
            GameObject refVenatorGo = null;

            foreach (GameObject go in UnityEngine.Object.FindObjectsByType<GameObject>())
            {
                if (go.name.Contains("ScreenShotBlueprintCamera")) refCamGo = go;
                if (go.name.Contains("VenatorShipView")) refVenatorGo = go;
            }

            // Default fallback rotation & FOV matching user's blueprint camera setup
            Quaternion refCamRot = Quaternion.Euler(40.76f, 125.00f, 0.00f);
            float fov = 60f;

            if (refCamGo != null)
            {
                Camera blueprintCam = refCamGo.GetComponent<Camera>();
                if (blueprintCam != null)
                {
                    fov = blueprintCam.fieldOfView;
                }
                refCamRot = refCamGo.transform.rotation;
            }

            // Disable scene blueprint references before rendering real screenshots
            List<GameObject> disabledRefs = new List<GameObject>();
            if (refCamGo != null && refCamGo.activeSelf) { refCamGo.SetActive(false); disabledRefs.Add(refCamGo); }
            if (refVenatorGo != null && refVenatorGo.activeSelf) { refVenatorGo.SetActive(false); disabledRefs.Add(refVenatorGo); }

            Vector3 camForward = refCamRot * Vector3.forward;

            // Save ambient light settings to restore after rendering
            AmbientMode originalAmbientMode = RenderSettings.ambientMode;
            Color originalAmbientLight = RenderSettings.ambientLight;
            Color originalSkyColor = RenderSettings.ambientSkyColor;

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.48f, 0.50f, 0.55f, 1.0f);

            // Create temporary camera and lights setup at isolated offscreen location
            Vector3 offscreenPos = new Vector3(5000f, 5000f, 5000f);
            GameObject setupRoot = new GameObject("IconGen_SetupRoot");
            setupRoot.transform.position = offscreenPos;

            // Key light (main directional light matching blueprint camera angle)
            GameObject keyLightGo = new GameObject("KeyLight");
            keyLightGo.transform.SetParent(setupRoot.transform);
            keyLightGo.transform.position = offscreenPos;
            Light keyLight = keyLightGo.AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.color = new Color(1.0f, 0.98f, 0.94f);
            keyLight.intensity = 1.4f;
            keyLight.cullingMask = 1 << ICON_RENDER_LAYER;
            keyLightGo.transform.rotation = Quaternion.Euler(45f, 35f, 0f);

            // Fill light (softer directional light from opposite side)
            GameObject fillLightGo = new GameObject("FillLight");
            fillLightGo.transform.SetParent(setupRoot.transform);
            fillLightGo.transform.position = offscreenPos;
            Light fillLight = fillLightGo.AddComponent<Light>();
            fillLight.type = LightType.Directional;
            fillLight.color = new Color(0.75f, 0.85f, 1.0f);
            fillLight.intensity = 0.7f;
            fillLight.cullingMask = 1 << ICON_RENDER_LAYER;
            fillLightGo.transform.rotation = Quaternion.Euler(-15f, -135f, 0f);

            // Camera setup - Perspective mode matching blueprint camera
            GameObject camGo = new GameObject("IconCam");
            camGo.transform.SetParent(setupRoot.transform);
            camGo.transform.position = offscreenPos;
            Camera cam = camGo.AddComponent<Camera>();
            cam.cullingMask = 1 << ICON_RENDER_LAYER;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f); // Transparent background
            cam.orthographic = false; // Perspective mode matching blueprint camera
            cam.fieldOfView = fov;
            cam.aspect = 1.0f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 2000f;

            SetLayerRecursively(setupRoot, ICON_RENDER_LAYER);

            RenderTexture renderTexture = RenderTexture.GetTemporary(ICON_RESOLUTION, ICON_RESOLUTION, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = renderTexture;

            Dictionary<ShipMappingInfo, byte[]> renderedBytesMap = new Dictionary<ShipMappingInfo, byte[]>();

            try
            {
                foreach (ShipMappingInfo mapping in MAPPINGS)
                {
                    string prefabPath = Path.Combine(PREFAB_FOLDER, mapping.PrefabName).Replace('\\', '/');
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    if (prefab == null)
                    {
                        Debug.LogError($"[ShipIconGenerator] Could not load prefab at: {prefabPath}");
                        continue;
                    }

                    GameObject shipInstance = UnityEngine.Object.Instantiate(prefab, offscreenPos, Quaternion.identity, setupRoot.transform);
                    shipInstance.transform.localPosition = Vector3.zero;
                    shipInstance.transform.localRotation = Quaternion.identity;

                    SetLayerRecursively(shipInstance, ICON_RENDER_LAYER);

                    Renderer[] allRenderers = shipInstance.GetComponentsInChildren<Renderer>(true);
                    List<Renderer> validShipRenderers = new List<Renderer>();

                    // Strictly filter renderers: keep solid 3D ship meshes (MeshRenderer / SkinnedMeshRenderer).
                    // Ignore empty zero-extent mesh outliers (such as empty point nodes in HeavyDreadnought).
                    // Disable LineRenderers (selection rings), ParticleSystems (VFX/engine flares), and Shield bubble meshes.
                    foreach (Renderer r in allRenderers)
                    {
                        bool isMesh = (r is MeshRenderer || r is SkinnedMeshRenderer);
                        string objName = r.gameObject.name.ToLower();
                        string matName = r.sharedMaterial != null ? r.sharedMaterial.name.ToLower() : "";

                        bool isShield = objName.Contains("shield") || (objName == "sphere" && matName.Contains("shield"));
                        bool isNonShipRenderer = !isMesh ||
                                                 objName.Contains("vfx") ||
                                                 objName.Contains("line") ||
                                                 objName.Contains("selected") ||
                                                 objName.Contains("indicator") ||
                                                 matName.Contains("linerender") ||
                                                 matName.Contains("vfx");

                        bool isEmptyOutlier = r.bounds.extents.sqrMagnitude < 0.01f;

                        if (r.enabled && isMesh && !isShield && !isNonShipRenderer && !isEmptyOutlier)
                        {
                            r.enabled = true;
                            validShipRenderers.Add(r);
                        }
                        else
                        {
                            r.enabled = false;
                        }
                    }

                    if (validShipRenderers.Count == 0)
                    {
                        Debug.LogWarning($"[ShipIconGenerator] No valid ship mesh renderers found in prefab {mapping.PrefabName}");
                        UnityEngine.Object.DestroyImmediate(shipInstance);
                        continue;
                    }

                    // Calculate combined bounds of valid ship mesh renderers only
                    Bounds bounds = validShipRenderers[0].bounds;
                    for (int i = 1; i < validShipRenderers.Count; i++)
                    {
                        bounds.Encapsulate(validShipRenderers[i].bounds);
                    }

                    // Solve camera distance aimed directly at bounds.center so the ship is DEAD-CENTERED and fills 85% of icon frame with 7.5% margin
                    float solvedCamDistance = SolveDeadCenteredFittingDistance(cam, bounds, camForward, refCamRot, 0.075f);

                    camGo.transform.position = bounds.center - camForward * solvedCamDistance;
                    camGo.transform.rotation = refCamRot;

                    // Render camera
                    cam.Render();

                    // Read pixels into Texture2D
                    RenderTexture.active = renderTexture;
                    Texture2D tex = new Texture2D(ICON_RESOLUTION, ICON_RESOLUTION, TextureFormat.RGBA32, false);
                    tex.ReadPixels(new Rect(0, 0, ICON_RESOLUTION, ICON_RESOLUTION), 0, 0);
                    tex.Apply();
                    RenderTexture.active = null;

                    renderedBytesMap[mapping] = tex.EncodeToPNG();
                    UnityEngine.Object.DestroyImmediate(tex);
                    UnityEngine.Object.DestroyImmediate(shipInstance);
                }

                // Phase 1: Write all PNG files to disk using FileShare.ReadWrite stream to prevent Win32 IO 1224 locks
                AssetDatabase.StartAssetEditing();
                try
                {
                    foreach (var kvp in renderedBytesMap)
                    {
                        string iconPath = Path.Combine(ICON_OUTPUT_FOLDER, kvp.Key.IconFileName).Replace('\\', '/');
                        SafeWriteAllBytes(iconPath, kvp.Value);
                    }
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }

                // Phase 2: Refresh asset database and configure texture importers
                AssetDatabase.Refresh();

                Dictionary<ShipType, Sprite> generatedSprites = new Dictionary<ShipType, Sprite>();
                foreach (var kvp in renderedBytesMap)
                {
                    string iconPath = Path.Combine(ICON_OUTPUT_FOLDER, kvp.Key.IconFileName).Replace('\\', '/');
                    TextureImporter importer = AssetImporter.GetAtPath(iconPath) as TextureImporter;
                    if (importer != null)
                    {
                        importer.textureType = TextureImporterType.Sprite;
                        importer.spriteImportMode = SpriteImportMode.Single;
                        importer.alphaIsTransparency = true;
                        importer.mipmapEnabled = false;
                        importer.filterMode = FilterMode.Bilinear;
                        importer.SaveAndReimport();
                    }

                    Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
                    if (sprite != null)
                    {
                        generatedSprites[kvp.Key.ShipType] = sprite;
                    }
                }

                UpdateUnitDefinitions(generatedSprites);
                UpdateShipUiData(generatedSprites);
                UpdateFactionDefinitions(generatedSprites);
                Debug.Log("[ShipIconGenerator] Successfully generated dead-centered 85%-fill blueprint ship icons and updated ShipUiData & faction definitions!");
            }
            finally
            {
                RenderTexture.active = null;
                cam.targetTexture = null;
                RenderTexture.ReleaseTemporary(renderTexture);

                RenderSettings.ambientMode = originalAmbientMode;
                RenderSettings.ambientLight = originalAmbientLight;
                RenderSettings.ambientSkyColor = originalSkyColor;

                UnityEngine.Object.DestroyImmediate(setupRoot);

                // Restore scene reference objects
                foreach (GameObject go in disabledRefs)
                {
                    if (go != null) go.SetActive(true);
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }
        }

        private static void SafeWriteAllBytes(string relativePath, byte[] bytes)
        {
            string fullPath = Path.GetFullPath(relativePath);
            using (FileStream fs = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }
        }

        private static float SolveDeadCenteredFittingDistance(Camera cam, Bounds bounds, Vector3 camForward, Quaternion camRot, float targetMargin)
        {
            Vector3 center = bounds.center;
            Vector3 extents = bounds.extents;
            Vector3[] corners = new Vector3[8]
            {
                center + new Vector3(-extents.x, -extents.y, -extents.z),
                center + new Vector3(-extents.x, -extents.y,  extents.z),
                center + new Vector3(-extents.x,  extents.y, -extents.z),
                center + new Vector3(-extents.x,  extents.y,  extents.z),
                center + new Vector3( extents.x, -extents.y, -extents.z),
                center + new Vector3( extents.x, -extents.y,  extents.z),
                center + new Vector3( extents.x,  extents.y, -extents.z),
                center + new Vector3( extents.x,  extents.y,  extents.z),
            };

            float minAllowedVp = targetMargin;
            float maxAllowedVp = 1.0f - targetMargin;

            float low = 0.1f;
            float high = 1000f;
            float bestD = 50f;

            cam.transform.rotation = camRot;

            for (int iter = 0; iter < 30; iter++)
            {
                float midD = (low + high) * 0.5f;
                cam.transform.position = center - camForward * midD;

                bool fits = true;
                foreach (Vector3 c in corners)
                {
                    Vector3 vp = cam.WorldToViewportPoint(c);
                    if (vp.z <= 0.1f || vp.x < minAllowedVp || vp.x > maxAllowedVp || vp.y < minAllowedVp || vp.y > maxAllowedVp)
                    {
                        fits = false;
                        break;
                    }
                }

                if (fits)
                {
                    bestD = midD;
                    high = midD; // Try closer for tighter centered fit
                }
                else
                {
                    low = midD; // Move further away to fit all corners inside margin
                }
            }

            return bestD;
        }

        private static void SetLayerRecursively(GameObject obj, int layer)
        {
            if (obj == null) return;
            obj.layer = layer;
            foreach (Transform child in obj.transform)
            {
                if (child != null)
                {
                    SetLayerRecursively(child.gameObject, layer);
                }
            }
        }

        private static void UpdateShipUiData(Dictionary<ShipType, Sprite> generatedSprites)
        {
            ShipUiData modelAsset = AssetDatabase.LoadAssetAtPath<ShipUiData>(SHIP_UI_MODEL_PATH);
            if (modelAsset == null)
            {
                Debug.LogError($"[ShipIconGenerator] Could not load ShipUiData at {SHIP_UI_MODEL_PATH}");
                return;
            }

            SerializedObject serializedModel = new SerializedObject(modelAsset);
            SerializedProperty wrapperProp = serializedModel.FindProperty("shipIconWrapper");
            if (wrapperProp == null)
            {
                Debug.LogError("[ShipIconGenerator] Could not find shipIconWrapper property in ShipUiData");
                return;
            }

            SerializedProperty keyValueArray = wrapperProp.FindPropertyRelative("keyValue");
            if (keyValueArray == null)
            {
                Debug.LogError("[ShipIconGenerator] Could not find keyValue array property in shipIconWrapper");
                return;
            }

            foreach (var kvp in generatedSprites)
            {
                int shipTypeKey = (int)kvp.Key;
                Sprite sprite = kvp.Value;

                bool found = false;
                for (int i = 0; i < keyValueArray.arraySize; i++)
                {
                    SerializedProperty element = keyValueArray.GetArrayElementAtIndex(i);
                    SerializedProperty keyProp = element.FindPropertyRelative("key");
                    if (keyProp.intValue == shipTypeKey)
                    {
                        SerializedProperty valProp = element.FindPropertyRelative("value");
                        valProp.objectReferenceValue = sprite;
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    int newIndex = keyValueArray.arraySize;
                    keyValueArray.InsertArrayElementAtIndex(newIndex);
                    SerializedProperty element = keyValueArray.GetArrayElementAtIndex(newIndex);
                    element.FindPropertyRelative("key").intValue = shipTypeKey;
                    element.FindPropertyRelative("value").objectReferenceValue = sprite;
                }
            }

            serializedModel.ApplyModifiedProperties();
            EditorUtility.SetDirty(modelAsset);
        }

        // Runs first: a ship without a definition throws here, before any registry changes.
        private static void UpdateUnitDefinitions(Dictionary<ShipType, Sprite> generatedSprites)
        {
            UnitCatalog units = EditorUnitCatalog.Load();
            foreach (KeyValuePair<ShipType, Sprite> generated in generatedSprites)
            {
                SerializedObject definition = new SerializedObject(units.GetShip(generated.Key));
                definition.FindProperty("icon").objectReferenceValue = generated.Value;
                definition.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void UpdateFactionDefinitions(Dictionary<ShipType, Sprite> generatedSprites)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(FactionDefinition)))
            {
                FactionDefinition faction =
                    AssetDatabase.LoadAssetAtPath<FactionDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                SerializedObject serializedFaction = new SerializedObject(faction);
                SerializedProperty shipRoster = serializedFaction.FindProperty("shipRoster");

                for (int j = 0; j < shipRoster.arraySize; j++)
                {
                    SerializedProperty row = shipRoster.GetArrayElementAtIndex(j);
                    ShipDefinition ship = (ShipDefinition)row.FindPropertyRelative("unit").objectReferenceValue;

                    if (generatedSprites.TryGetValue(ship.TypeId.ShipType, out Sprite sprite))
                    {
                        row.FindPropertyRelative("data.<Icon>k__BackingField").objectReferenceValue = sprite;
                    }
                }

                serializedFaction.ApplyModifiedProperties();
                EditorUtility.SetDirty(faction);
            }
        }

        private class ShipMappingInfo
        {
            public string PrefabName;
            public string IconFileName;

            public ShipType ShipType;
        }
    }
}
