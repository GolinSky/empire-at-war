---
category: Features
status: in-progress
created: 2026-12-01
updated: 2026-12-01
parent: TODOs/Features/Squadron_Roster_Expansion
phase: A1
---
# A-6 Squadron Import (A1)

## Goal

- Import the Republic A-6 as a cheap early-game fighter squadron; stop at **ready-for-B** (no shared registries).
- Parent: [[TODOs/Features/Squadron_Roster_Expansion]] — read its § Parallel rules (incl. Blender MCP sharing) first.

## Required reading

- [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]] (all; §1 Blender MCP, §7a helpers, hero fighter evidence).
- Blender MCP: `Tools/Blender/README.md`, `Start-Blender.ps1`, `mcp_call.py`; shared live instance, no lock — follow parent § Parallel rules → Blender MCP sharing (own scene, same-call scene switch, `libraries.write`).
- [[Architecture/PROJECT_ORGANIZATION]]; template [[TODOs/Features/V19Torrent_Import]].

## Source

- `D:/SteamLibrary/steamapps/workshop/content/32470/1129810972/Data/Art/Models/ReV_Republic_Fighter.ALO` (259,538 B, Republic at War).
- Textures: resolve from the ALO material chunks in `…/1129810972/Data/Art/Textures/`; record missing files.
- Lore specs unverified → role is a design choice.

## Target values (provisional totals)

- `SquadronType.A6 = 11` (reserved in P0); Fighter; 8 craft; price 300; level 1.
- DPS 195; hull 1,300 (≈163/craft); shields 80 (10/craft); speed ≈ V-19 (73.8 / 84.2).
- Must stay weaker than ARC-170 (DPS 286, hull 2,088).
- Loadout: one `A6Laser` mount per craft (ID from P0).

## Implementation

- [x] Audit ALO chunks, bones, attachments, textures; record SHA-256 of ALO/DDS.
- [x] Inspect the converted asset in the shared Blender scene `A6 Source`; add `Tools/Blender/A6/export_a6.py`.
- [x] Convert in an isolated Blender 3.6.23 process; save editable blend, FBX and PNGs under `Temp/SquadronImport/A6/`; verify geometry, UVs and bones.
- [x] Import A-6 art, team mask and model icon; center the visual with bow `+Z` and length 3.8.
- [x] Build the eight-member gameplay and reinforcement prefabs; bind weapons, health, flight, renderer lists and placement trigger.
- [x] Create `A6SquadronData.asset`; saved loadout equals eight mounts.
- [x] Strip collision helper from Unity prefabs; render all 16 team colors; refresh and reserialize A-6 paths; check Console.
- [x] Fill Registration sheet; A1 ready for Phase B.

## Registration sheet (for Phase B)

| Asset | Path | GUID |
|---|---|---|
| Gameplay view | `Assets/Prefabs/Models/Squadrons/A6SquadronView.prefab` | `9ff9c4144361d4146b0bef6e191fd491` |
| Squadron data | `Assets/Settings/Data/Squadron/A6SquadronData.asset` | `f147a062c16b9814e9660230a16b54c3` |
| Placement view | `Assets/Prefabs/Ui/Reinforcement/A6ReinforcementView.prefab` | `f49f3c41983ed5848831d50732be359f` |
| Model icon (moved in Phase B: `SquadronIconPrefabTests` requires the squadron icon folder) | `Assets/Art/Textures/Ui/Icons/SquadronIcon/Republic/A6Icon.png` | `f05774c2ed0650245ac553fc76a3bcc3` (sprite file ID `21300000`) |

- `SquadronType.A6 = 11`; Fighter; price 300; tech level 1; budget early fighter. Use the existing Republic roster and audio conventions during Phase B.
- `A6Laser = 181`, one mount per member at `MuzzleA_00`; eight total. Phase 0 profile yields 222.2 raw DPS. Target 195 remains in Phase C.
- Hull/shields 1,300/80 total; cruise/combat 73.84/84.24. Member length 3.8 project units, versus 4 for V-19 and ARC-170 in the conversion records.
- Formation radius 27.3464 from squadron pivot; navigation radius 28; spacing 5.
- Placement box center `(-2.5, 0, -8)`, size `(37.0423, 1.9263, 19.8)` project units. Current squadron contract uses a 64-pixel marker and omits the world ring and fighter hit colliders.

## Verification

- Republic at War XML explicitly maps `A6_Fighter` to `ReV_Republic_Fighter.ALO`. Credits: mesh/textures Warbnull; rigging z3r0x.
- Source ALO and both DDS hashes stayed unchanged. Authored TGA names resolve to shipped DDS equivalents. Albedo alpha is uniformly zero; a color-derived mask selects paint while preserving blue cockpit and engine details.
- Blender: 3 meshes, 1,066 triangles, 10 bones; FBX max geometry error 0.0000108 source units, UV error 0, bone-head error 0.00000716. Visible normal-vector error ≤0.00361.
- Unity: 1,046 visible triangles. Unity removed eight zero-area hull faces; 12 collision-helper faces remain in the FBX. Saved geometry, muzzle bindings, health/flight, placement bounds, marker, fog and team ownership verified.
- Transparent 512 × 512 icon alpha bounds `(48, 78)..(475, 456)`. All 16 palette renders were distinct; alpha coverage matched. Blue and green inspected.
- Scoped Unity readback and Console passed. Reviewed `SquadronPrefabVisualsTests`, `SquadronIconPrefabTests`, `TeamColorViewPrefabTests`, `UnitHelperMeshTests`, `UnitSpawnViewTests` and squadron composition coverage. Existing assertions fit the asset. Tests and Play Mode await the coordinator.
- Evidence: `Temp/SquadronImport/A6/SourceAudit.json`, `ConversionReport.json` and palette PNGs. Existing import guidance already covers the isolated worker and helper workflow.

## Status

- Ready for Phase B registration. Phase C holds weapon tuning and runtime verification.

## Edge Cases

- Generic name `ReV_Republic_Fighter` — confirm it is the A-6 silhouette before converting.
