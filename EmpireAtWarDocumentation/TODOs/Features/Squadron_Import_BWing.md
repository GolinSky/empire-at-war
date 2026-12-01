---
category: Features
status: in-progress
created: 2026-12-01
updated: 2026-12-01
parent: TODOs/Features/Squadron_Roster_Expansion
phase: A9
phaseStatus: ready-for-B
---
# B-Wing Squadron Import (A9)

## Goal

- Import the B-Wing as the Rebel heavy bomber / shield breaker (ion-heavy); stop at **ready-for-B**.
- Parent: [[TODOs/Features/Squadron_Roster_Expansion]] — read its § Parallel rules (incl. Blender MCP sharing) first.

## Required reading

- [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]] (all; §1 Blender MCP, §7a helpers, hero fighter evidence).
- Blender MCP: `Tools/Blender/README.md`, `Start-Blender.ps1`, `mcp_call.py`; shared live instance, no lock — follow parent § Parallel rules → Blender MCP sharing (own scene, same-call scene switch, `libraries.write`).
- [[Architecture/PROJECT_ORGANIZATION]]; template [[TODOs/Features/NTB630_Import]] (bomber + `IonShot`).

## Source

- Primary (used, audit passed): `D:/SteamLibrary/steamapps/workshop/content/32470/1770851727/Data/Art/Models/Rebel_B_Wing.ALO` (638,745 B, Remake 4.0, sha256 `cb56577712a840059ea66e075aca2267bb82674dd09239b4b3bdf8d873a15856`).
- Textures from ALO chunks: `Rv_B_Wing.dds` (`f0bef3d7…3116`), `Rv_B_Wing_n.dds` (`3825e6cd…36c6`), engine glow `PE_X-Wing.dds` (`432c8468…b7a1`); all 256×256. Hashes re-checked unchanged after conversion.
- Fallback FoC `RV_BWING.ALO` not needed.

## Target values (provisional totals)

- `SquadronType.BWing = 306`; Bomber; 3 craft; price 750; level 3.
- DPS 430 (ion largest share → `IonSpecialist`); hull 2,400 (800/craft); shields 750 (250/craft); speed ≈ Rebel Y-Wing (39.5 / 45.8).
- Ability: existing `IonShot = 9` (no new code).
- Loadout: `BWingLaser` ×1, `BWingIonCannon` ×1, `BWingTorpedo` ×1 per craft.

## Implementation

- [x] Audit ALO chunks, bones, attachments, textures; record SHA-256 of ALO/DDS. → `Tools/Blender/BWing/Evidence/SourceAudit.json`, `SourceHashes.json`. 12 meshes, 20 bones (identity `Root`), no `Pe_` particles.
- [x] Import into own scene `BWing Source` through Blender MCP and inspect; write `Tools/Blender/BWing/export_bwing.py`. Scene deleted afterwards.
- [x] Export via background Blender 3.6.23 (`export_bwing.py`) → `BWing.blend`, `BWing.fbx`, PNGs, icon under `Temp/SquadronImport/BWing/Output`; round trip verified (bones, triangles, UVs, normals) → `Evidence/ConversionVerification.json`.
- [x] Import art: `Assets/Art/{Models,Materials,Textures/Models}/RebellionShips/BWing/`; team livery; centered, scaled vs Y-Wing, bow `+Z` confirmed (all muzzles `z > 0`, engines `z < 0`).
- [x] Build `BWing.prefab`, `BWingSquadronView.prefab` (3 members), `BWingReinforcementView.prefab`, model icon `SquadronIcon/Rebellion/BWingIcon.png`.
- [x] Create `BWingSquadronData.asset` with `IonShot`; loadout 3×193 / 3×194 / 3×195 == 9 mounts.
- [x] Strip helpers; team palettes; assets saved through Unity API; Console clean (no new errors).
- [x] Fill Registration sheet; set parent row → `ready-for-B`.

## Registration sheet (for Phase B)

| Asset | Path | GUID |
|---|---|---|
| Squadron view | `Assets/Prefabs/Models/Squadrons/BWingSquadronView.prefab` | `eb56dfb1dff669c49a245b8ec0d64b08` |
| Squadron data | `Assets/Settings/Data/Squadron/BWingSquadronData.asset` | `4125de515a0fcdd4da0ac30b2485c0bf` |
| Placement view | `Assets/Prefabs/Ui/Reinforcement/BWingReinforcementView.prefab` | `047ed4938aa87cc4caf684125176b2da` |
| Icon (sprite) | `Assets/Art/Textures/Ui/Icons/SquadronIcon/Rebellion/BWingIcon.png` | `92956b3628c9a204096b6524ee1217e6` |
| Visual (nested) | `Assets/Prefabs/Models/Squadrons/BWing.prefab` | `afebfd796fe258049b960bef5852e0e5` |

- Addresses to use: `BWingSquadronView`, `BWingSquadronData`, `BWingReinforcementView` → Rebellion `UnitViews` / `Data` / `SharedIcons` per parent § Phase B.
- Weapon IDs: `BWingLaser = 193` → `MuzzleA_00` (foil-tip cannon), `BWingIonCannon = 194` → `MuzzleB_00`, `BWingTorpedo = 195` → `MuzzleC_00`. Gun IDs `0–8` (`fighter × 3 + k`). WeaponsData stubs already exist (P0).
- Data: `MemberCount 3`, `MemberHull 800`, `MemberShields 250`, `FormationSpacing 5`, `Abilities [9]`; other values copied from `YWingBomberSquadronData` (speed 39.52/45.76, `NavigationRadius 18`, `Height 11`, `ShipClass 1`).
- Sizes: craft `3.152 × 4.200 × 1.857` (W × H × D), foil 4.2 = height; formation slots `(0,0,0)`, `(±5, −0.6, −4)`. Placement collider center `(0, −0.30, −2.16)`, size `13.15 × 4.80 × 6.17`. Squadron view has no per-craft collider/selection ring (donor structure); squadron icon handles selection.
- Team colour: HSV livery hue `0`, range `0.07`, min sat `0.4`, strength `1` on `BWing_Hull.mat`; unowned/blue/red/green renders checked.

## Verification (2026-12-01)

- Blender: source → FBX `12 / 3,054 / 20` meshes/triangles/bones; helper topology restored for `Col_Wing_01/02`, `COL`, `Shield`.
- Unity readback: 3 fighters, 9 guns with correct `WeaponType`, 24 fog renderers, 12 injectables, root scale 1, no donor names/GUIDs, no missing scripts.
- Not run: tests, Play Mode, in-game check (import-agent rules). Texture compression screening not done (256² PNGs, default import).

## Edge Cases

- Ion damage scales with the Rebel faction ion multiplier; coordinator checks Ion-vs-shields in Balance editor during C.
- Vertical foil spans ±2.1 units: check banking clearance and the 3-craft formation in the Phase D battle check.
- Blender MCP safe mode rejects `bpy.data.libraries.write` → the editable blend comes from the background exporter, not the MCP scene.

## Files

- Tooling and run order: `Tools/Blender/BWing/README.md` (`Prepare.py`, `export_bwing.py`, `BuildArt.cs`, `BuildSquadron.cs`, `Inspect.cs`, `Render.cs`, `Evidence/`).
- Reusable guidance: none new beyond the parent's TODO (MeshShield helper + safe-mode `libraries.write` → candidates for the ALO guide extraction).
