---
category: Features
status: in-progress
created: 2026-12-01
updated: 2026-12-01
parent: TODOs/Features/Squadron_Roster_Expansion
phase: A3
---
# Naboo N-1 Squadron Import (A3)

## Goal

- Import the Naboo N-1 as a fast Republic escort fighter with light torpedoes; stop at **ready-for-B**.
- Parent: [[TODOs/Features/Squadron_Roster_Expansion]] — read its § Parallel rules (incl. Blender MCP sharing) first.

## Required reading

- [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]] (all; §1 Blender MCP, §7a helpers, hero fighter evidence).
- Blender MCP: `Tools/Blender/README.md`, `Start-Blender.ps1`, `mcp_call.py`; shared live instance, no lock — follow parent § Parallel rules → Blender MCP sharing (own scene, same-call scene switch, `libraries.write`).
- [[Architecture/PROJECT_ORGANIZATION]]; template [[TODOs/Features/ARC170_Import]] (one-torpedo-per-pass launcher).

## Source

- `D:/SteamLibrary/steamapps/workshop/content/32470/1129810972/Data/Art/Models/ReV_n1_fighter.ALO` (144,005 B, Republic at War).
- Textures: resolve from ALO material chunks in `…/1129810972/Data/Art/Textures/`.

## Target values (provisional totals)

- `SquadronType.NabooN1 = 13`; Fighter; 5 craft; price 425; level 2.
- DPS 260; hull 1,350 (270/craft); shields 250 (50/craft); fastest Republic fighter (cruise ≈ 82 / combat ≈ 93).
- Must stay weaker than ARC-170 (DPS 286, hull 2,088).
- Loadout: `NabooN1Laser` ×1 per craft + `NabooN1Torpedo` ×1 per craft (one per pass; reuse ARC-170 launcher/profile type).

## Status

- 2026-12-01: import complete → **ready-for-B**. Runtime/battle check and balance tuning remain (Phase C/D).

## Implementation

- [x] Audit ALO chunks, bones, attachments, textures; record SHA-256 of ALO/DDS.
- [x] Import and inspect; write `Tools/Blender/NabooN1/export_naboon1.py`. Decision: owned background Blender 3.6.23 process (parent § Parallel rules fallback), not the shared MCP scene `NabooN1 Source` → full isolation from other agents.
- [x] Export → blend, FBX, PNGs under `Temp/SquadronImport/NabooN1/Output/`; round trip verified.
- [x] Import art: `Assets/Art/{Models,Materials,Textures/Models}/RepublicShips/NabooN1/`; centred, ×5.0044 to 4.000 length, bow `+Z` (no yaw needed).
- [x] Build `NabooN1.prefab`, `NabooN1SquadronView.prefab` (5 members), placement prefab, model icon.
- [x] Create `NabooN1SquadronData.asset`; loadout count == mounts (5 + 5).
- [x] Strip helpers (1 `collision`, 28 tris, own prefabs only); Console clean of import/serialization errors.
- [x] Fill Registration sheet; set parent row → `ready-for-B`.

## Decision

- Team colour: none on the mesh. Matches ARC-170 / V-19: squadron hulls use URP `Unlit` and views carry no `TeamColorView`; team colour comes from the squadron marker frame. Source alpha is the `MeshGloss` chrome mask, not team paint; yellow livery ≈ 41% of the atlas.
- Donor: `ARC170SquadronView` (same consolidated laser + `FighterTorpedoHardPoint` per craft). Removed ARC-170 geometry, starboard muzzle stub and rear turret; extra fighters 5–7 deleted.
- Twin nose cannons (`MuzzleA_00/01`) → one `Laser` hardpoint at their midpoint; `MuzzleB_00` → `TorpedoLauncher`.
- Arc ±15°, `FormationSpacing` 4.5, `NavigationRadius` 18 (span 2.1 vs ARC-170 7.95); provisional.

## Important Values

- Source: 8 bones (`Root`, `Box01`, `collision`, `Object01`, `Object02`, `MuzzleA_00`, `MuzzleA_01`, `MuzzleB_00`); 4 meshes / 904 tris; 3 visible `MeshGloss.fx` meshes share `ReV_n1_fighter.dds` (512²); `collision` = `MeshCollision.fx`, hidden.
- SHA-256: ALO `65a351a3e3c9fcf78a52d72064848c94118ae09caf3835977d0d2af686e4853f`; DDS in `Tools/Blender/NabooN1/Evidence/SourceHashes.json`.
- Round trip: skeleton source error 1.19e-7, FBX 2.13e-6; all 4 meshes pass source + FBX normal/geometry checks (`Evidence/ConversionVerification.json`).
- Unity: FBX `globalScale 0.02`; albedo 256 max, CompressedLQ (ARC-170 settings). Member size `2.102 × 0.481 × 4.000`.
- Data (provisional): 5 craft, hull 270, shields 50, cruise 82, combat 93; other fields from ARC-170 donor (shield regen 0.2/1 s, range 350).
- Hardpoints per craft `n`: `Laser` id `2n` (`NabooN1Laser`) at `(0.001, -0.018, 1.388)`; `TorpedoLauncher` id `2n+1` (`NabooN1Torpedo`, `fighterIndex n`) at `(0.001, -0.165, 1.516)`.

## Registration sheet (for Phase B)

| Asset | Path | GUID |
|---|---|---|
| View | `Assets/Prefabs/Models/Squadrons/NabooN1SquadronView.prefab` | `fd0b65641c33de54c816928ee846361f` |
| Data | `Assets/Settings/Data/Squadron/NabooN1SquadronData.asset` | `02753a63f22e765419d859d01784527c` |
| Placement | `Assets/Prefabs/Ui/Reinforcement/NabooN1ReinforcementView.prefab` | `d862c56a5c75d4940b43b8d75faa5916` |
| Icon (sprite) | `Assets/Art/Textures/Ui/Icons/SquadronIcon/Republic/NabooN1Icon.png` | `fed48a27458b6314e8bfcda25253c1f1` |
| Visual | `Assets/Prefabs/Models/Squadrons/NabooN1.prefab` | `485c2e9a0f3e67d4b83a7e9cebf054c5` |
| FBX | `Assets/Art/Models/RepublicShips/NabooN1/NabooN1.fbx` | `e1f3ca3fb90946944ba07314f9e370fe` |
| Hull material | `Assets/Art/Materials/Models/RepublicShips/NabooN1/NabooN1_Hull.mat` | `5e0ccdde32ed9534a998058874852a6d` |

- Addresses: `NabooN1SquadronView`, `NabooN1SquadronData`, `NabooN1ReinforcementView` (view + placement → `RepublicUnitViews`; data → `Data`; icon → `SharedIcons`).
- Weapon IDs: `NabooN1Laser = 184`, `NabooN1Torpedo = 185`; `WeaponsData` profiles are Phase 0/C (not touched here).
- Radii: `NavigationRadius` 18, `FormationSpacing` 4.5; no per-fighter hit collider or selection component (same as ARC-170 view). Placement `BoxCollider` centre `(0, 0, -3.6)`, size `20.10 × 1.56 × 11.20`.
- Squadron marker icon already assigned on the view (`SquadronIconComponent.iconImage`).
- Not done (Phase B): `AssetMappingData`, Addressables, `FactionsData` roster, tooltip/HUD icon registries, `ReinforcementData`, SFX, AI pool.

## Files

- Tooling: `Tools/Blender/NabooN1/Prepare.py` → `export_naboon1.py` (`blender.exe --background --factory-startup --python …`) → `ImportArt.cs` → `Build.cs` → `Verify.cs` (`unity command script run --file … --entry NabooN1<Name>.Main`). All re-runnable.
- Evidence: `Tools/Blender/NabooN1/Evidence/`; staging `Temp/SquadronImport/NabooN1/` (formation render `ViewRender.png`).

## Edge Cases

- Small file (144 KB): silhouette confirmed readable at RTS zoom in a preview-scene formation render.
- Long tail spike is ~40% of the 4.0 length → body reads smaller than other 4.0-unit fighters; revisit scale at in-game acceptance if needed.

## TODO

- Phase C: tune `NabooN1Laser`/`NabooN1Torpedo` profiles and speeds; keep below ARC-170.
- Phase D: in-battle check (movement, torpedo pass, death, placement).
- Reusable guidance: no new rule beyond the existing ALO guide; the `ARC170SquadronView` clone recipe in `Build.cs` is a reusable donor pattern for later fighter imports.
