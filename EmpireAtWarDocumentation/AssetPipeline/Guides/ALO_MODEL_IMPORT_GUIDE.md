---
type: how-to
updated: 2026-10-07
tags:
  - blender
  - unity
  - alo
  - asset-pipeline
system:
  - asset-pipeline
reviewed: 2026-10-20
---
# ALO Model Import — Blender to Unity

> [!info] Asset workflow
> This note documents import procedures and dated execution evidence. Gameplay values in recorded examples are not a maintained balance specification; see [[GameDesign/00_GameDesign]].

## Goal

- Convert an Empire at War ALO into a verified FBX and a fully registered Unity ship: visuals, gameplay data, hardpoints, hangar, placement preview, wreck, icons, faction entry and team colors.
- Use Rothana as the working example. Conversion and integration are recorded in commit `73bcb9b7`; verified on 2026-10-03. A successful FBX import alone does not complete ship integration.

## Rules

- Read [[Architecture/PROJECT_ORGANIZATION]] before creating asset folders; read [[Rules/UI_UX_GUIDELINES]] before changing UI assets and [[Rules/UI_CODE_BUILD_GUIDE]] for new UI features.
- Keep original ALO/DDS files unchanged. Work in a fresh Blender scene; preserve geometry, UVs, attachment names, hierarchy and authored hidden state.
- Use the existing Blender MCP connection and official Unity CLI/`unity mcp` bridge. Inspect live versions and command schemas; these are pinned working versions, not a claim about the latest releases.
- Use live Unity assets and code for project balance. Record source measurements as provenance and link [[GameDesign/Units_And_Factions]] for data ownership.
- Read [[AssetPipeline/Guides/ADDRESSABLES_BUNDLE_GUIDE]] before Unity registration. Preserve existing `.meta` GUIDs, Addressables group structure and unrelated user changes. Do not run automated tests without an explicit request or discard/save unrelated dirty scenes.
- Reuse existing MVP responsibilities: models own rules/state; views render and hold explicit references; existing entities/presenters coordinate components. A new ship normally needs assets and registrations, not new combat logic.

## Implementation

### 1. Inspect Blender and verify MCP

1. Check installed Blender versions, running processes and the listener at `127.0.0.1:9876`. An occupied port does not prove the correct Blender version is connected.
2. Reuse portable Blender `3.6.23` at `%LOCALAPPDATA%/AI-Tools/Blender/blender-3.6.23-windows-x64/blender.exe`. Existing Blender `4.2.16 LTS` stays installed; this ALAMO importer depends on pre-4.0 material APIs.
3. Verify enabled add-ons: `mcp-for-blender==2.1.3` / protocol `13`, and ALAMO importer commit `2b0fb0e34e4f451d2e380b042d88ad1a4c8a09b5`. Rothana used unmodified upstream add-on code.
4. On a new machine, install those compatible versions, verify the Blender download against its published checksum, install/enable the MCP add-on, then install/enable ALAMO through Blender MCP and save preferences.
5. Start with `powershell -File Tools/Blender/Start-Blender.ps1`. Verify MCP initialization, tool listing, Python execution, add-on availability and a viewport screenshot before importing.
6. Read `bpy.app.version_string` through MCP. Confirm `bpy.ops.import_mesh.alo` is registered; stop and fix the connection/add-on if it is absent.

- Canonical connection: `.codex/config.toml`; agent JSON files are mirrors. Keep localhost binding, safe mode enabled and telemetry disabled.
- Native tools may require a Codex restart after configuration changes. The checked-in SDK client can use the existing configuration immediately:

```powershell
uvx --from mcp-for-blender==2.1.3 python Tools/Blender/mcp_call.py request.json
```

```json
{"tool":"execute_blender_code","arguments":{"code":"import bpy\nprint(bpy.app.version_string)"}}
```

### 2. Audit the source and import ALO

1. Inventory ALO variants, separate turrets, DDS textures and any ALA animations. Choose the complete variant intentionally; do not combine a Full Armed model with duplicate separate turrets.
2. Import with `bpy.ops.import_mesh.alo(filepath=SOURCE_PATH, importAnimations=False)` for a static ship.
3. Record mesh/triangle counts, bone names and parents, attachment positions, UVs, materials, loaded image sizes, hidden flags and visible bounds.
4. Inspect the model and original binary ALO material assignments. Resolve every referenced texture; identify albedo, normal, emissive and effect textures explicitly. Verify each imported mesh's material-slot count, per-slot triangle count, shader and textures against the binary; a Blender→FBX comparison alone can preserve an importer mistake.
5. ALAMO `create_material` clears prior object material slots and uses one fixed `Material1` suffix for differing shaders sharing a texture. MC80 Independence exposed both bugs: four-slot `Hull` retained only texture 4; opaque meshes `1`/`3` inherited additive light shaders. Repair material slots and separate definitions by source shader + parameters before exporting, preserving geometry/UVs. Reference: [[AssetPipeline/Imports/MC80 Independence Import]], tooling `Tools/Blender/MC80Independence/AuditMaterials.py` and `RepairSurfaces.py`.
6. Inspect attachment and helper geometry. Names such as `LOD`, `Shield` or `Collision` are evidence to investigate, not sufficient grounds to remove a mesh.
7. For stations, resolve station XML → hardpoint XML → `Model_To_Attach` / `Attachment_Bone`. Import separate pieces when those references exist. Vanilla Rebel levels require 5 / 8 / 11 / 14 / 18 attachments; RaW Republic weapon art is embedded in its hulls. See [[AssetPipeline/Guides/SPACE_STATION_MODEL_IMPORT_GUIDE]] and [[AssetPipeline/Guides/REPUBLIC_SPACE_STATION_MODEL_IMPORT_GUIDE]].
8. Diagnose surface seams against original triangle UVs and atlas pixels. Source-equal import can retain an authored UV discontinuity. If a visual correction is requested, preserve source FBXs and document any derived-mesh UV changes; do not claim repaired display UVs are source-identical.

- Rothana source: `C:/Users/golin/Downloads/Rothana.2/Models/Rothana_Stardestroyer_Full_Armed.ALO`.
- Its importer produced 99 bones from a verified 100-bone source because it removed identity `Root`. Restore a missing root only after checking the actual source; do not add one to every model.
- `Hull_LOD_1` contains engine geometry and must remain visible. `Shield`, `Col` and `Shadow` stay in the `.blend`/FBX (source fidelity) but not in game prefabs; see step 4.
- No ALA files were supplied for Rothana. Animation conversion was not implemented or validated.

### 3. Prepare export and validate the FBX round trip

1. Convert importer `CHILD_OF` constraints into exportable bone parenting while preserving each mesh's world transform. Compare bounds and attachment positions before/after.
2. Store source visibility and shader intent as custom properties; Rothana uses `EaWHidden` and `EaWShader`.
3. Convert referenced DDS images to PNG. Keep normal maps as data and preserve transparency; create a simple Principled material representation for FBX transport.
4. Save the editable `.blend`, export FBX, then reimport it into a separate validation scene. FBX does not reproduce EaW shader behavior automatically.
5. Compare mesh/triangle counts, UVs, bone names/parents, attachment positions and visible bounds. Check rendered appearance as well as numbers.

```python
bpy.ops.export_scene.fbx(
    filepath=fbx_path, use_selection=False,
    object_types={'MESH', 'ARMATURE', 'EMPTY'},
    add_leaf_bones=False, use_armature_deform_only=False,
    bake_anim=False, use_custom_props=True,
    axis_forward='-Z', axis_up='Y',
    apply_unit_scale=True, path_mode='RELATIVE')
bpy.ops.import_scene.fbx(
    filepath=fbx_path, use_anim=False, use_custom_props=True,
    automatic_bone_orientation=False)
```

- Export from a clean source scene: `use_selection=False` includes all eligible scene objects. Keep validation copies out of subsequent exports.
- Restore authored hidden flags after the round trip. Blender may append `.001` to validation object names because scenes share a global object namespace.
- Compare imported ALO geometry against FBX geometry. The upstream importer and Unity may weld vertices; raw vertex-count equality is not the sole integrity check.
- `Tools/Blender/export_rothana.py` is **Rothana-specific**: fixed rig name, 99-bone precondition, root repair, 16-texture map and output path. Run once on a fresh matching import; adapt and review it for each different model.
- Create `Temp/BlenderConversion/Output/Textures` before that script runs. Its MCP request can use `{"tool":"execute_blender_code","code_file":"F:/Private/empire-at-war/Tools/Blender/export_rothana.py"}`.

### 4. Import Unity art and establish gameplay size

1. Confirm the correct open project with `unity status --json`; inspect available schemas before unfamiliar `unity command` operations.
2. Import FBX, textures and external materials into the type-first locations below. Explicitly remap FBX material slots to project materials.
3. Use `EmpireAtWar/Ship Lit` for opaque hull surfaces. Configure additive engine/window effects separately. Disable helper renderers first, then strip them from the prefabs (step 7).
4. Set albedo/data texture import types correctly. Rothana normals use linear normal-map import with green-channel flip to match ALAMO; verify the convention for each new model.
5. Create a geometry/attachment-only visual prefab. Center its visible bounds, verify bow `+Z` and up `+Y`, and choose gameplay length relative to existing ships.
6. Keep the gameplay root at unit scale. Fit collision, shields, ion-effect bounds, selection marker, navigation radius and hangar exit to the final visible hull; recompute vertical range with banking.

| Asset | Pattern |
| --- | --- |
| FBX | `Assets/Art/Models/<Faction>Ships/<Ship>/<Ship>.fbx` |
| Materials / textures | `Assets/Art/Materials/Models/<Faction>Ships/<Ship>/`, `Assets/Art/Textures/Models/<Faction>Ships/<Ship>/` |
| Visual / gameplay prefabs | `Assets/Prefabs/Models/Ships/<Ship>.prefab`, `<Ship>ShipView.prefab` |
| Ship / wreck data | `Assets/Settings/Data/Ship/<Ship>ShipData.asset`, `Ship/Wreck/<Ship>WreckData.asset` |
| Wreck prefab / materials | `Assets/Prefabs/Models/Wrecks/<Ship>WreckView.prefab`, `Assets/Art/Materials/Wrecks/<Ship>/` |
| Placement preview | `Assets/Prefabs/Ui/Reinforcement/<Ship>ReinforcementView.prefab` |
| Ship icon / matchups | `Assets/Art/Textures/Ui/Icons/ShipIcon/<Ship>Icon.png`, `Assets/Settings/Data/Tooltip/Matchups/<Ship>Matchups.asset` |

- Rothana's FBX import scale `0.02` produced only `9.680` units of visible length. Its visual prefab needed approximately `16.53×` scale to reach `160` units.
- Final visible size: `81.289 × 29.477 × 160.000`; banked hull range at ±15°: `-23.337 .. 23.858`; navigation radius: `95`. These are project units/choices, not canonical meters.

### 5. Build the gameplay prefab, data and hardpoints

1. Start from a compatible existing ship configuration; Rothana used Venator. Replace old geometry, hardpoints and effects, then rebuild all model-dependent references.
2. Create ship data with explicit source-backed health, shields, weapon composition and abilities. Label cost, speed, size, population, regeneration and other unsupported values as provisional.
3. Map each weapon/system to actual attachment positions. Preserve reference weapon counts even when ALO bone names differ; document the mapping.
4. Place hardpoints under the banking body pivot. Calculate muzzle/world positions correctly; imported bone rotation is not automatically Unity yaw.
5. Assign unique hardpoint IDs, health ordering, weapon profiles/arcs, fog references and hangar dependencies. A twin barrel pair need not represent two separate gameplay weapons.
6. **Hardpoints must be visible/targetable.** Bind every weapon/system hardpoint to `HealthComponent.ShipUnits`, including source `Is_Targetable=No` / `Is_Destroyable=No` entries. Current health uses `HardPointHealthBudget` + shared `HardPointHealthSettings`: set `healthOverride = 0`, normally `healthWeight = 1`; `ShipData.hardPointHealth` was removed. Verify live settings and class floors; see [[Review/Refactoring/Hardpoint_Health_From_Hull_Plan]]. Hull-only targeting needs explicit user approval.
7. Use available fighter types only with an approved substitution. Fit the launch point outside the hull and record reserves, simultaneous capacity and launch delays.

| Component | Explicit bindings to rebuild |
| --- | --- |
| Ship / movement | Opaque explosion hull renderers; body pivot; movement line renderer |
| Health / shield | ShipUnits hardpoint list; shield view/renderer; ion prefab and bounds |
| Weapons / fog | New hardpoint collections; all intended visible/effect renderers |
| Selection / team color | Selection canvas/image; intended team-colored renderer list |
| Hangar / audio | Launch point and hangar hardpoint; correct faction audio configuration |

- Rothana: `18` weapons + shield generator + engines + hangar = `21` destroyable hardpoints.
- Weapon composition: `8` DBY-827, `2` turbolasers, `4` lasers, `2` point-defense and `2` ion cannons. The exact bone mapping is in `Tools/Blender/README.md`.
- User-approved hangar: Delta-7 + A-Wing instead of the reference V-Wing/Y-Wing; each has `3` reserves and `1` active slot. Delays `4 s` initially / `8 s` between launches are project choices.
- Reusing a prefab does not prove its references fit the replacement ship. Inspect saved references for old ship GUIDs/transforms and missing scripts.

### 6. Complete every registration

| Registration | Required result |
| --- | --- |
| `ShipType` | Unique explicit enum value; never renumber existing entries. Rothana = `7`. |
| `ShipsData` | Ship type → correct ship-data asset reference |
| `AssetMappingData` | `<Ship>ShipView` → correct gameplay prefab |
| Existing Addressables groups | Main view, wreck and placement preview in the owning faction’s `UnitViews` group. Preserve the current data owner, addresses, aliases and labels. See [[AssetPipeline/Guides/ADDRESSABLES_BUNDLE_GUIDE]]. |
| Republic `FactionsData` | Roster entry, role/description, cost, level, limits, population, icon and matchups |
| `ShipUiData.shipIconWrapper` | Ship type → correct ship sprite |
| `TooltipIconData.icons` | Correct sprite identifier/reference, including local file ID |
| `ReinforcementData.spawnShipWrapper` | Ship type → `AssetReferenceGameObject` to its own placement prefab (write `value.m_AssetGUID`); placement prefab is an Addressables entry in the same faction group as the gameplay view; address `<Ship>ReinforcementView` |
| Ship data dependencies | Wreck data, height tier, supported weapon profiles and abilities |
| `ShipIconGenerator.MAPPINGS` | New ship included for future icon regeneration |
| `ShipSfxData` `ships` + `shipVoices` | Ship type → engine/explosion/alarm and voice set. Missing keys silently fall back to generic sounds (coverage test still passes). For a hull variant, clone the donor's entries. |

- Squadron registrations (roster expansion, 2026-12-01), keyed by `SquadronType` int: `AssetMappingData` `<Name>SquadronView` + `<Name>SquadronData`; Addressables view + `<Name>ReinforcementView` → `<Faction>UnitViews`, data → `Data`, icon → `SharedIcons` (address = asset path); `<Faction>Faction.asset` `squadrons` (display/role/iconKey/price/build/level/max/capacity/icon); `ReinforcementData.spawnSquadronWrapper`; `ShipUiData.squadronIconWrapper`; `TooltipIconData.icons`; `ShipSfxData.squadrons` (clone a donor that has an entry: NTB-630, ARC-170 and Hyena have none). Matchup tooltips need only a class icon per faction in `MatchupRules.groups`. Squadron icons must live in `Assets/Art/Textures/Ui/Icons/SquadronIcon/<Faction>/<Name>Icon.png` (`SquadronIconPrefabTests`).
- Parallel import agents committing through separate index files: build each index from the current `HEAD` just before committing. An index built from an older tree silently deletes files committed meanwhile (N-1 commit `58d06900d` removed all 32 U-Wing files from `c63d97991`).
- Inspect actual loaded references after saving. A matching name is insufficient when a serialized GUID or component reference still points to the donor ship.
- Check faction UI, tooltip and in-battle ship icon consumers independently. Rothana's requested faction/roster icon is a ship sprite rendered from its actual model.

### 7. Build the separate preview, wreck and icon

- **Placement preview:** create `<Ship>ReinforcementView.prefab` with the same visible geometry, size and orientation; assign the shared `Assets/Art/Materials/Vfx/Hologram.mat` to visible slots and to `UnitSpawnView.hologramMaterial`. Only slots using that material are tinted; every listed `meshRenderers` entry must have one (`UnitSpawnViewTests`).
- Put the prefab in its faction’s `UnitViews` group and reference its GUID through `ReinforcementData`. Preserve the `<Ship>ReinforcementView` address. Fit trigger bounds and use the existing kinematic/no-gravity setup. Strip helpers (step 7a) and keep prefab root at identity; spawn height comes from ship data.
- Before rerunning a model-specific registrar, check its exact group and registry writes. For example, the legacy `Tools/Blender/Bulwark/Register.cs` would move the saved Separatist preview back to generic `View`. `Tools/Blender/Gladiator/Register.cs` shows the faction group and placement AssetReference wiring.
- **Wreck:** create dedicated wreck materials and data, using only intended visible opaque hull meshes. Preserve team-livery settings where the wreck shader uses them.
- **Icon:** render the actual model with transparent background at `512 × 512`, matching existing framing. Inspect alpha, silhouette and crop; assign the imported sprite to all three icon consumers.
- Icon and wreck generators must respect disabled helper renderers. Do not enable every renderer or regenerate unrelated ships as part of one import.

### 7a. Strip helper meshes from game prefabs

- Decision: FBX/`.blend` keep collision/shadow/shield/LOD helpers; unit prefabs drop them. Why: unused mesh data in bundles, extra GameObjects per spawn (×4–8 per squadron), stale renderer lists. Avoid: deleting helpers in Blender or the FBX.
- After the view, wreck and preview prefabs exist: `Tools/Rendering/Report Helper Meshes In Unit Prefabs` → review → `Tools/Rendering/Strip Helper Meshes From Unit Prefabs`. Code: `Assets/Scripts/Editor/Rendering/UnitHelperMeshStripper.cs`.
- Candidate: renderer **disabled in the saved prefab** + name matches `collis*ion|shadow|shield|lod_?\d|col`. Visible geometry (`Hull_LOD_1`) and `*Blast*` effect meshes are never candidates.
- Removed only when the GameObject has no children, only Transform/MeshFilter/MeshRenderer, and is referenced solely by renderer lists (`TeamColorView`, `FogVisibilityComponent`, `UnitWreckView`, `UnitSpawnView`, `ExplosionVfx`, `explosionHullRenderers`); those entries are removed. Anything else → `KEEP` with reason.
- Removal is a removed-GameObject override on the nested FBX instance, recorded in the innermost owning prefab. Repeats until a pass removes nothing (parent helpers become leaves).
- Gameplay shields (`ShieldSurface` with `Shield`) are blocked automatically.
- Guard: `UnitHelperMeshTests.UnitPrefabs_ContainNoStrippableHelperMeshes`.
- 2026-10-07 baseline: 271 helpers / ~368k triangles removed from 88 committed unit prefabs; in-progress imports (Executor, MC80 Independence, Acclamator Assault, Raider Corvette) were left for their own import.
- Use a geometry-only clone for isolated preview rendering. Instantiating an uninjected gameplay prefab can invoke component cleanup/lifecycle code and create unrelated errors.

### 8. Configure and visually verify team colors

- Team recoloring needs **both** renderer ownership and material opt-in. `TeamColorView` supplies `SetShaderUserValue(ownerPaletteIndex + 1)`; `TeamColorService` supplies the `_TeamColors` palette.
- Shader user value `0` means unowned; retaining original red in an ordinary prefab preview is expected. Verify with explicit owned blue/green renders.
- Saturated red markings have hue near `0`. Ship Lit selects paint by hue range and minimum saturation, preserving neutral hull panels and source brightness.
- Rothana enables livery on `Rothana_hull_1_Base`, `Rothana_hull_3_base`, `Rothana_engines` and the three corresponding wreck materials:

| Property | Rothana value |
| --- | ---: |
| `_TeamLiveryHue` | `0` |
| `_TeamLiveryHueRange` | `0.07` |
| `_TeamLiveryMinSaturation` | `0.4` |
| `_TeamLiveryStrength` | `1` |

- Leave neutral materials and yellow hangar safety markings at strength `0`. Derive paint hue/material selection separately for each new ship.
- `TeamLiveryAnalyzer` uses a `0.5%` texture-coverage cutoff; Rothana hull-1 red coverage is approximately `0.3%`, engines `0.4%`. Automatic detection misses these valid thin markings.
- Preserve manual settings after reimport; do not blindly rerun detection across all materials. An empty/black `_TeamMaskMap` does not prevent the existing HSV livery path.
- Verify all eight palette entries, inspect at least contrasting colors, and restore any temporary global palette state after rendering.

### 9. Persist assets and record verification

1. For Unity API changes, mark modified assets dirty and call `AssetDatabase.SaveAssets()`. Structural prefab edits use `LoadPrefabContents → SaveAsPrefabAsset → UnloadPrefabContents`, then save assets.
2. After direct serialized-file edits, run `AssetDatabase.Refresh()`, `ForceReserializeAssets` with only the changed asset paths, and `SaveAssets()`.
3. Wait for imports/compilation; inspect the Console for import, serialization and compile errors. Reload saved assets and verify references, material values and prefab dimensions.
4. Record conversion counts/tolerances, screenshots, registration checks and any unresolved limitations. Never require a manual focus/save action from the user to persist the assets.
5. Run automated tests only when explicitly requested. Before any authorized scene-changing verification, inspect open scenes and preserve dirty/untitled user work.
6. Review the Git diff, include the new assets and their `.meta` files, exclude temporary conversion files and unrelated edits; commit when requested.

## Edge Cases

- For a fighter hero, verify that the flight and health arrays reference the same member, and bake its weapon loadout from the combat prefab. Validate saved ability slots against `SquadronData.Abilities`. Active timed effects save as recovery for remaining active time plus the recovery delay. Example → [[Done/Features/Han_Solo_Millennium_Falcon]].

### What I missed on Rothana and how to prevent it

| Miss or problem | Observed result | Required prevention |
| --- | --- | --- |
| Separate reinforcement mapping omitted | Placement showed Venator although the gameplay prefab was Rothana | Create/register the dedicated preview; verify the resolved `UnitSpawnView`. Ship lookup now fails for a missing key instead of silently choosing the first preview. |
| Material livery strength left at `0` | Red paint ignored team ownership despite correct renderer bindings | Inspect material livery properties and owned-color renders, including wreck materials. |
| Import scale treated as final size | Model was far too small | Measure visible gameplay bounds and fit every dependent volume after scaling. |
| Reliance on automatic paint detection | Sparse red trim was missed; yellow hangar markings could be selected | Inspect source texture regions and explicitly choose livery materials/hue. |
| Helper/LOD names taken at face value | Hidden helpers could enter icons/wrecks; real engine geometry could be removed | Inspect geometry and honor saved renderer state; strip only disabled helpers with the step 7a tool. |
| Full gameplay prefab used for an isolated render | Uninjected component cleanup produced a `WeaponComponent.Release` error | Render a geometry-only clone with appropriate layers/camera/lights; do not add production null guards to accommodate a preview. |
| Source `Is_Targetable=No` copied as hull-only targeting (Imperial Arquitens, 2026-10-06) | Empty `ShipUnits` + empty `hardPointHealth` → no hardpoints shown or targetable in battle | Always bind weapon hardpoints to `ShipUnits` with matching `hardPointHealth`; the build/verify scripts must assert `ShipUnits` count > 0. Ignore source targetability flags. |
| A working conversion script mistaken for a generic importer | Hardcoded Rothana names/counts/root repair would fail or corrupt another model | Audit each source and adapt the script; keep model-specific repairs explicit. |

### Verification limits and work still requiring validation

- Verified for Rothana: MCP operations; Blender/Unity geometry and hierarchy; saved assets/references; compile/import checks; icon/preview renders; placement mappings; team-color renders.
- No Play Mode combat verification or automated Unity test suite was run. Fire arcs, hangar launches, abilities, shields, fog/selection, reinforcement placement and death/wreck behavior still need an authorized runtime check.
- Gameplay cost/speed/scale, regeneration and hangar timing remain provisional; working references and renders do not establish balance.
- EaW animated shader effects, refraction/proxy particles and animation retargeting were not recreated. Source weapon geometry is static.
- The unified importer is under migration. `Tools/AloImport/README.md` and `capabilities.json` describe supported stages. Follow the model-specific workflow for any case outside those capabilities.

## Important Values

| Rothana evidence | Recorded value |
| --- | --- |
| Source → FBX | `13` meshes, `42,813` triangles, `100` bones |
| Blender round trip | Maximum bone displacement `0.0000511` source units; bounds delta below `0.00003` |
| Unity import | Same mesh/triangle/bone totals; UVs on every mesh; maximum bone displacement `0.00000121` Unity units before gameplay scaling |
| Gameplay geometry | `10` visible meshes; `7` opaque wreck meshes |
| Source-backed ship values | Hull `10,300`; shields `3,000`; Power to Shields + Power to Weapons |
| Project balance example | Level `5`; cost `7,500`; build `35 s`; population `8`; max count `3`; speed `6.5 units/s` |
| Output package | `C:/Users/golin/Downloads/Rothana.2-Converted/`: FBX, blend, textures, reports and preview |

## Files

- [[AssetPipeline/Guides/CIS_SPACE_STATION_MODEL_IMPORT_GUIDE]] — Republic at War CIS levels 1–5, Separatist-only routing, source normals, embedded hardpoints and station setup/rebuild.

- [[AssetPipeline/Guides/SPACE_STATION_MODEL_IMPORT_GUIDE]] — five original Rebel station models, Rebellion-only level mapping, attachment/shield setup, rebuild commands and verification.
- `Tools/Blender/README.md` — installed versions, exact Rothana hardpoint mapping, conversion decisions and verification evidence.
- `Tools/Blender/Start-Blender.ps1`, `mcp_call.py`, `export_rothana.py` — launcher, MCP SDK fallback and model-specific exporter.
- `Assets/Prefabs/Models/Ships/Republic/View/RothanaShipView.prefab` and `Assets/Prefabs/Ui/Reinforcement/RothanaReinforcementView.prefab` — gameplay and placement examples.
- `Assets/Settings/Data/Ship/Republic/RothanaShipData.asset` — ship values and dependencies; `Assets/Settings/Data/Reinforcement/ReinforcementData.asset` — preview registry.
- `Assets/Art/Shaders/Units/ShipLitInput.hlsl`, `Assets/Scripts/Battle/Entities/Shared/Rendering/UnitRenderStateComponent.cs` (replaced `TeamColorView`, commit `81fd11c20`), `Assets/Scripts/Editor/Rendering/TeamLiveryAnalyzer.cs` — livery contract and detection limits.
- `Assets/Scripts/Editor/ShipIconGenerator.cs`, `Assets/Scripts/Editor/Rendering/ShipWreckBuilder.cs` — generators must preserve hidden-renderer state.

### Gladiator regression checks — 2026-11-01

- Selection sizing must account for the shared sprite's visible fraction (`1038 / 1254`); fit `ringSize` to visible renderer bounds × `1.15 / visibleFraction`, and center marker XZ without moving the health anchor. Verified by `HealthOverlayAnchorTests` for Gladiator.
- Replacing derived stripe GameObjects can invalidate `Ship.explosionHullRenderers`; rebuild that explicit list from current opaque hull renderers before saving. Verified by `ShipExplosionPrefabTests`; reusable example: `Tools/Blender/Gladiator/BuildLivery.cs`.

### Viscount import evidence — 2026-11-22

- `Pe_*` / `Pte_*` ALOs beside a hull are particle systems (top chunk `0x900`). ALAMO scans unknown chunks 4 bytes at a time and can misread them as meshes → freeze risk. Walk the chunk tree before importing; never feed particle ALOs to ALAMO.
- ALAMO lacks shaders such as `MeshAdditive2x.fxo` → map to `MeshAdditive.fx` before assigning `shaderList`; keep the source name as custom property `EaWSourceShader`.
- `export_isd_i.py` geometry check uses an absolute 0.001 limit; float32 spacing near 8,000 units is ~0.001. Scale the limit for very large hulls (Viscount Dreadnought: 0.005).
- Donor `BodyPivot` can carry the donor's own scale (MC80 Independence ≈ 1.81×). Reset body position/rotation/scale before instantiating a new visual, or the hull length is wrong.
- `ShipReinforcementPreviewPostprocessor` logs KeyNotFound when a new view is saved before `ReinforcementData` registration; register, then run `ShipReinforcementPreviewSync.Sync`.
- Source textures with no team alpha → inverted-alpha `_TeamMask` is all white → whole hull recolored. Check mask coverage after staging (MC80 hull masks ≈ 6–12%).
- Decision: one solid circle per hull side, `_TeamMaskStrength` 0.6; engines/hangars/dishes empty. Avoid: repeated ring stripes (user: too many stripes).
- Paint in ship space, not UV space: `Tools/Blender/Viscount/TeamMask.cs` rasterizes UV triangles, each texel takes its hull point's value (side circle radius 0.125 × hull height, centre 0.15 × height up and 0.05 × length forward, outboard faces only `|normal.x| ≥ 0.3`, 4 px seam dilation). Worn paint: ragged edge 0.1 R, value-noise chips (threshold 0.25 centre → 0.52 rim), grime keeps ≥ 0.6 paint on dark albedo. Noise in circle-local (y, z), so both sides match. Chip threshold 0.3 → 0.62 lost the circle shape; 0.16 → 0.4 read as clean paint. Works across many UV islands; mirrored halves sharing UVs stay consistent.
- Reference: [[Done/Features/Viscount_Import]], tooling `Tools/Blender/Viscount/`.

### Xyston import evidence — 2026-11-23

- `Model_To_Attach` bones can carry a rest pitch (Xyston `HP_Cannon_Attach` 15°) meant for runtime turret aim. Check the unit's `_Show` ALO for the display pose; Xyston barrel sits level → set attachment `localRotation = Inverse(bone.localRotation) * convention`.
- Duplicate ALO bone names get Blender `.001` suffixes after FBX round trip (e.g. `pe_imperial_star_destroyer_large`); look them up by prefix.
- Same-mod ISD-family hulls reuse the ISD I Remake parts: clone `ISDIPart*` from `ISDI.prefab` onto the same bone names with the same local TRS and ISD I geometry scale. Reference: [[Done/Features/Xyston_Import]], `Tools/Blender/Xyston/`.

### Resurgent import evidence — 2026-11-23

- Donor view root can carry its own scale: `ISDIIShipView` root is `0.933`. Spawning keeps root scale → the copied ship came out 6.7% short (285.75 instead of 306.16). Reset `root.localScale = Vector3.one` after copying a donor view; verify length on the saved view's world-space renderer bounds.
- Remake Reforged `Model_To_Attach` turrets use the ISD I Remake attachment basis: turret FBX under the hull bone, `localPosition 0`, `localRotation Euler(90,0,0)`, `localScale 0.01` (both FBXs at `globalScale 0.02`). Verified by turret size vs hull and hull-vertex gap.
- Turret copies (`_01`…`_18`) are byte-identical → hash them and convert one FBX per unique model.
- A missing normal (`W_PLANETCLOUDS_NONE_B.dds`) must become `None` in both the REPAIR block and the exporter's `normal =` line, or the exporter throws `KeyError`.
- Team colour: check albedo hue before choosing livery. `MeshBumpColorize` with alpha 0 everywhere and grey albedo (mean saturation 0.02–0.13) → no hue livery and no mask is possible.
- Adding a ship to a faction class with fewer than 3 ships makes `ShipRoleRoster.ClassMates` switch from all-faction to own-faction medians. Re-check Fast/Slow/Brawler/Fragile flags on the class mates (Resurgent removed `Slow` from Allegiance and Titan).
- Texture compression: staged PNGs import at the 2048 ceiling with unscreened default compression. Screen them with the desktop gates (`Tools/DesktopAssetCompression/DesktopCompressionResurgent.cs` pattern, [[TODOs/Optimization/Desktop_Asset_Compression_Plan]]): normals DXT5 → BC7, colour DXT1/DXT5 → BC7, failures uncompressed.
- Reference: [[Done/Features/Resurgent_Import]], tooling `Tools/Blender/Resurgent/`.

### Lucrehulk replacement evidence — 2026-12-05

- In-place model swap pattern (keeps ship identity, data, hardpoint ids/arcs/bindings, prefab GUIDs): new `Body` under the view root, move project parts (shield, engine glow discs) from the old body with world transforms, instantiate the visual, rebind `bodyTransform`, delete the old body. Tooling: `Tools/Blender/LucrehulkReplacement/`.
- Weapon re-seating: unique nearest source socket (turret mounts + embedded cannon bones), greedy by distance → stays mirror-symmetric and on its side, so arcs stay valid.
- Old prefabs can hold misplaced systems (Lucrehulk `Engines` sat at the bow); map systems to source bones explicitly.
- `ShipWreckBuilder.Build` moves the wreck's Addressables entry to the generic `View` group → move it back to the faction `<Faction>UnitViews` group (same address) and diff both group files.
- `HealthComponent.ionFieldBounds` no longer exists; older build scripts that set it throw.
- Mod textures: a hull may bind another faction's livery (AotR Lucrehulk → Black Sun `bs_*`). Check sibling albedos with the same UV layout (`Consortium_*` = CIS blue) and swap in the audit, recording the source name.
- Wrong source check: `Neutral_CIS_Lucrehulk_Coreship.alo` is only the core sphere; confirm the model against the current hull shape before converting.

### Hero fighter import evidence — 2026-11-16

- FBX normalization: multiply imported root scale by target/measured length; do not replace the root scale. Remake Vader FBX root scale 100 caused a 100× undersized prefab when overwritten. Verify the saved formation alongside existing fighters.
- Mixed hero squads: `SquadronData.LeaderHull > 0` enables first-member hull/shields; remaining members use `MemberHull/MemberShields`. Consumers use `TotalHull/TotalShields`; regeneration counts shielded living members.
- Escort replenishment: restore dead member health through `SetHealth` (new target generation), restore view and flight slot, clear trails; preserve wounded survivors. Require living leader and at least one dead escort.
- Vader provenance/conversion/material/muzzle decisions: `Tools/Blender/DarthVader/README.md` and `Evidence/`; implementation record [[Done/Features/DarthVader_Squadron_Import]].
