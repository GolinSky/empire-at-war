---
category: Features
status: in-progress
created: 2026-12-01
updated: 2026-12-01
parent: TODOs/Features/Squadron_Roster_Expansion
phase: A8
---
# E-Wing Squadron Import (A8)

## Goal

- Import the E-Wing as the elite Rebel space-superiority fighter; stop at **ready-for-B**.
- Parent: [[TODOs/Features/Squadron_Roster_Expansion]] — read its § Parallel rules (incl. Blender MCP sharing) first.

## Required reading

- [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]] (all; §1 Blender MCP, §7a helpers, hero fighter evidence).
- Blender MCP: `Tools/Blender/README.md`, `Start-Blender.ps1`, `mcp_call.py`; shared live instance, no lock — follow parent § Parallel rules → Blender MCP sharing (own scene, same-call scene switch, `libraries.write`).
- [[Architecture/PROJECT_ORGANIZATION]]; template [[TODOs/Features/ARC170_Import]].

## Source

- `D:/SteamLibrary/steamapps/workshop/content/32470/1770851727/Data/Art/Models/Rebel_E_Wing.ALO` (1,091,273 B, Remake 4.0).
- Textures: resolve from ALO material chunks in `…/1770851727/Data/Art/Textures/`.

## Target values (provisional totals)

- `SquadronType.EWing = 305`; Fighter; 4 craft; price 700; level 3.
- DPS 375; hull 2,200 (550/craft); shields 700 (175/craft); cruise ≈ 84 / combat ≈ 96.
- Rule: better than X-Wing (500, DPS 289) per squadron, below TIE Defender (1,000, DPS 556).
- Loadout: `EWingLaser` ×1 per craft + `EWingTorpedo` ×1 per craft (one per pass; ARC-170 launcher pattern).

## Implementation

- [x] Audit ALO chunks, bones, attachments, textures; record SHA-256 of ALO/DDS. 1.1 MB → check triangle count vs FPS budget.
  - ALO SHA-256 `2de1ebc2…13ec`; 8 bones, 5 meshes, 3,522 tris (hull 3,272) — below X-Wing (Luke AOTR 9,099). Hashes in `Tools/Blender/EWing/README.md` + `Evidence/SourceAudit.json`.
- [x] Import into own scene `EWing Source` through Blender MCP and inspect; write `Tools/Blender/EWing/export_ewing.py`.
  - Bow `-Y`, length 4.37 source units; `MuzzleA_00` nose laser, `MuzzleB_00` torpedo under nose; `Collision`/`Shield` source-hidden. Scene deleted afterwards.
- [x] Export through Blender MCP from own scene (or a background Blender 3.6.23 process) → blend, FBX, PNGs under `Temp/SquadronImport/EWing/`; verify round trip.
  - Background process (isolation fallback). Round trip: 8 bones / 5 meshes / 3,522 tris; bone error ≤ 2.4e-7; visible normals ≤ 0.005.
- [x] Import art: `Assets/Art/{Models,Materials,Textures/Models}/RebellionShips/EWing/`; team mask; center, scale vs X-Wing, bow `+Z`.
  - Length 3.584 = live X-Wing 4.000 × 11.2/12.5. Albedo alpha is 0 everywhere (no authored mask) → hue livery on `EWing_Hull` (hue 0, range 0.07, sat 0.4, strength 1).
- [x] Build `EWing.prefab`, `EWingSquadronView.prefab` (4 members), placement prefab, model icon.
- [x] Create `EWingSquadronData.asset`; loadout count == mounts.
  - Loadout 191×4 + 192×4 == 4 lasers + 4 `FighterTorpedoHardPoint`. Hull 550 / shields 175 per craft, cruise/combat 84/96, no abilities (S-foils removed).
- [x] Strip helpers; team palettes; refresh/reserialize own paths; Console clean.
  - Helpers removed in `BuildArt.cs`; `UnitHelperMeshStripper.FindHelpers` → 0 candidates. Owned-palette renders **not** done (only unowned formation render vs X-Wing).
- [x] Fill Registration sheet; set parent row → `ready-for-B`.

## Registration sheet (for Phase B)

| Asset | Path | GUID |
|---|---|---|
| Squadron view | `Assets/Prefabs/Models/Squadrons/EWingSquadronView.prefab` | `2e40fddcbbc84994587e8e7effdb217e` |
| Geometry prefab | `Assets/Prefabs/Models/Squadrons/EWing.prefab` | `c27a65901a003b44488d483281b3b451` |
| Data | `Assets/Settings/Data/Squadron/EWingSquadronData.asset` | `3bd390083bb39474db83f358e9da696f` |
| Placement | `Assets/Prefabs/Ui/Reinforcement/EWingReinforcementView.prefab` | `48d36d03ef7873f4697a302a31b739a4` |
| Icon (sprite, 512²) | `Assets/Art/Textures/Ui/Icons/SquadronIcon/Rebellion/EWingIcon.png` | `9100f9ef3c1c14c4a93b9fb8609892e3` |

- Weapon IDs: `EWingLaser = 191` (mount Ids 0–3), `EWingTorpedo = 192` (`FighterTorpedoHardPoint` Ids 20–23, `fighterIndex` 0–3). `WeaponsData` stubs untouched; DPS 375 target still needs Phase C tuning.
- Radii: navigation radius 16, formation spacing 5 (X-Wing donor); per-craft visible size ≈ 3.11 × 1.13 × 3.58. Fighters have no hit collider field (current `FighterHardPoint`).
- Placement collider: center (-2.5, 0, -4), size (18.1, 2.32, 11.58); 12 hologram renderers.
- Selection: squadron icon only (`SquadronIconComponent`, donor `IconCanvas`), icon sprite set to `EWingIcon`.
- Phase B adds: `AssetMappingData`, Addressables (view + placement → `RebellionUnitViews`, data → `Data`, icon → `SharedIcons`), `FactionsData` entry, `ShipUiData`/`TooltipIconData` icons, `ReinforcementData.spawnSquadronWrapper[305]`, `ShipSfxData` (suggest X-Wing donor).

## Verification

- Unity readback (`Tools/Blender/EWing/Verify.cs`): 4 health/flight fighters (same list), 8 mounts, 12 injectables, 0 missing scripts/materials, no X-Wing asset dependencies; Console clean.
- Not run: tests, Play Mode, owned-palette renders, desktop texture compression screening.
- Reusable guidance: none new — follows ALO guide + Luke/Mankvim pattern; X-Wing length must be measured with `SkinnedMeshRenderer.BakeMesh` (prefab-contents skinned bounds read 400 units).
