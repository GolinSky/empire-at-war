---
category: Features
status: in-progress
created: 2026-12-01
updated: 2026-12-01
parent: TODOs/Features/Squadron_Roster_Expansion
phase: A5
---
# Droid Tri-Fighter Squadron Import (A5)

## Goal

- Import the Droid Tri-Fighter as the strongest CIS anti-squadron interceptor; stop at **ready-for-B**.
- Parent: [[TODOs/Features/Squadron_Roster_Expansion]] — read its § Parallel rules (incl. Blender MCP sharing) first.

## Required reading

- [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]] (all; §1 Blender MCP, §7a helpers, hero fighter evidence).
- Blender MCP: `Tools/Blender/README.md`, `Start-Blender.ps1`, `mcp_call.py`; shared live instance, no lock — follow parent § Parallel rules → Blender MCP sharing (own scene, same-call scene switch, `libraries.write`).
- [[Architecture/PROJECT_ORGANIZATION]]; template [[TODOs/Features/V19Torrent_Import]].

## Source

- `D:/SteamLibrary/steamapps/workshop/content/32470/1976399102/Data/Art/Models/CIS_Trifighter.alo` (1,330,624 B, Fall of the Republic).
- Textures: resolve from ALO material chunks in `…/1976399102/Data/Art/Textures/`.

## Target values (provisional totals)

- `SquadronType.TriFighter = 107`; Interceptor; 8 craft; price 500; level 2.
- DPS 340; hull 1,200 (150/craft); shields 0; speed ≈ 85 / 96.
- CIS rule: below Republic V-Wing (625, DPS 415) and TIE Interceptor (550, DPS 456) per squadron.
- Loadout: `TriFighterLaser` ×1 per craft (interceptor bolt profile).

## Implementation

- [x] Audit ALO chunks, bones, attachments, textures; record SHA-256 of ALO/DDS. 1.3 MB → check triangle count vs FPS budget ([[TODOs/Bugs/Squadron_Count_Stacking_And_FPS]]).
  - 9 bones, 8 meshes; visible hull `objObject02_LOD2` 2,998 tris (within the 1–9k fighter band; ×8 = 24k per squadron). `LOD1` 1,498 / `LOD0` 448 are lower LODs (higher number = more detail here).
  - `MuzzleA_00` nose cannon, `MuzzleA_01..03` arm tips (alDefault.fx helpers), `Collision`. One texture `CIS_Trifighter.dds` 512², alpha all 255, no normal map.
  - SHA-256: ALO `075920e9…7152`, DDS `e2f1a685…c5fcb`; unchanged after import. `Tools/Blender/TriFighter/Evidence/SourceHashes.json`.
- [x] Import into own scene `TriFighter Source` through Blender MCP and inspect; write export script.
  - MCP import failed: ALAMO `removeShadowDoubles` resolves `Collision` by global object name; A6 scene already owned one → `Collision.001` not in view layer. Own scene and objects deleted; no other scene touched.
  - Used the parent's background-process fallback instead: `Tools/Blender/TriFighter/Prepare.py` + `Convert.py` (no `export_trifighter.py`).
- [x] Export from a background Blender 3.6.23 process → blend, FBX, PNGs under `Temp/SquadronImport/TriFighter/Output/`; verify round trip.
  - Source + FBX: 9 bones (max error 3.9e-7), 8 meshes, 5,012 tris; geometry ≤ 5.3e-7, UV 0 px.
  - Visible normal error 0.0085 (≈ 0.49°) → limit 0.01 (Mankvim used 0.005).
  - Hidden LOD1/LOD0 hold duplicate triangles with opposite winding (4 / 56 tris) that FBX import merges; excluded on both sides. LOD2: no exclusions. Report: `Evidence/ConversionVerification.json`.
- [x] Import art: `Assets/Art/{Models,Materials,Textures/Models}/SeparatistShips/TriFighter/`; team mask; center, scale vs Vulture, bow `+Z`.
  - Vulture importer settings (FBX scale 0.02, external remaps; texture/icon platform settings). Materials `TriFighter_Hull`, `_MuzzleFlashHelper`, `_Collision` (copies of Vulture's).
  - Visual normalized to project fighter length 4: `2.434 × 2.131 × 4.000` (Vulture `2.42 × 1.04 × 4`), centered, bow `+Z` (nose cannon), top arm `+Y`.
  - Team mask: none. Squadron hulls use the plain hull shader (Vulture, TIE Interceptor); ownership shows on the icon frame.
- [x] Build `TriFighter.prefab`, `TriFighterSquadronView.prefab` (8 members), placement prefab, model icon.
  - Unity's importer adds a `LODGroup` from `_LOD0/1/2` names with 448-tri LOD0 as the close level → would cull the real hull up close. Removed in `TriFighter.prefab`.
  - View cloned from `VultureSquadronView`: 8 fighters, one gun each, fog = 8 hulls, 16 injectables, world icon `TriFighterIcon`.
  - Placement cloned from `VultureReinforcementView`: 8 hologram craft, `UnitSpawnView.meshRenderers` = 8.
  - Icon: transparent 512², Blender render of the converted model, framed like `VultureIcon`.
- [x] Create `TriFighterSquadronData.asset`; loadout count == mounts.
  - Donor TIE Interceptor flight profile. 8 craft, hull 150, shields 0, cruise/combat 85/96, spacing 3, nav radius 15, `ShipClass.Interceptor`, roles `AntiStrikecraft | Dps` (provisional). Loadout `TriFighterLaser (187) × 8` == 8 mounts.
- [x] Strip helpers; team palettes; refresh/reserialize own paths; Console clean.
  - `UnitHelperMeshStripper.Strip` on the three TriFighter prefabs only: removed Collision, LOD0, LOD1 (1,958 tris); final report 0 strippable. Muzzle meshes stay as disabled renderers.
  - Refresh + `ForceReserializeAssets` on own 10 paths + `SaveAssets`. Console: no TriFighter errors (errors present come from other sessions: SpaceStation/HarmonicBomb edit-mode `Destroy`, E-Wing render).
  - `Verify.cs`: 29 checks passed → `Evidence/UnityReadback.txt`. Open scene `MainMenuScene` untouched (clean).
- [x] Fill Registration sheet; set parent row → `ready-for-B`.
- [x] Phase B registration, Phase C tests/tuning (coordinator, 2026-12-01).
- [ ] User battle check → [[TODOs/User_Acceptance_Queue]].

## Registration sheet (for Phase B)

| Asset | Path | GUID | Address |
|---|---|---|---|
| Squadron view | `Assets/Prefabs/Models/Squadrons/TriFighterSquadronView.prefab` | `ba2705bf65ee2194ba1c61af8f13ba74` | `TriFighterSquadronView` → `SeparatistUnitViews` |
| Squadron data | `Assets/Settings/Data/Squadron/TriFighterSquadronData.asset` | `293b42ac55da04142b89c5c3b8091706` | `TriFighterSquadronData` → `Data` |
| Placement | `Assets/Prefabs/Ui/Reinforcement/TriFighterReinforcementView.prefab` | `ea946fe60f3f4ec48a1bb203a2a0e22e` | `TriFighterReinforcementView` → `SeparatistUnitViews` |
| Icon (sprite) | `Assets/Art/Textures/Ui/Icons/SquadronIcon/Separatist/TriFighterIcon.png` | `38a69a6c0e25f524f853338e8cc67368` | `SharedIcons` |
| Visual (nested) | `Assets/Prefabs/Models/Squadrons/TriFighter.prefab` | `dee372d74740d3e4ab42587947b486dd` | none (nested in view/placement) |

- Weapon IDs: `TriFighterLaser = 187` (one per craft, 8 mounts). `WeaponsData` profile stays the Phase 0 stub; DPS 340 is tuned in C.
- Radii: `NavigationRadius 15`, `FormationSpacing 3`, `Height 11`. No fighter colliders or selection ring (icon selection). Placement `BoxCollider` center `(-1.50, 0, -4.80)`, size `(23.44, 2.86, 13.60)`.
- Visual: `2.434 × 2.131 × 4.000`; nose gun `(0, -0.32, 1.76)`.
- Not set here: roster price 500 / level 2 / build time / population, matchups, tooltip/HUD icon entries, SFX (Vulture set is the nearest), AI pool, carrier slot.
- Tooling: `Tools/Blender/TriFighter/README.md`.

## Edge Cases

- Candidate for the CIS carrier interceptor slot; coordinator decides in Phase B.
- Shared Blender MCP: ALAMO import breaks when another scene owns an object named `Collision` (global name lookup). Use the background process for any model with a `Collision` mesh.
- `_LODn` mesh names → Unity auto-`LODGroup` with LOD0 as the closest level. Mankvim (`hull_LOD0/1`) may have the same issue; check its visual prefab.
- Roles flags are provisional; recompute with the AI role roster when the CIS interceptor class is final.
