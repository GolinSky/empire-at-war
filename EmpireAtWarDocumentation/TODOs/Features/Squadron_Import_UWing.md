---
category: Features
status: in-progress
created: 2026-12-01
updated: 2026-12-01
parent: TODOs/Features/Squadron_Roster_Expansion
phase: A10 ready-for-B
---
# U-Wing Squadron Import (A10)

## Goal

- Import the U-Wing as a Rebel tank fighter (durable escort, low damage); stop at **ready-for-B**.
- Parent: [[TODOs/Features/Squadron_Roster_Expansion]] — read its § Parallel rules (incl. Blender MCP sharing) first.

## Required reading

- [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]] (all; §1 Blender MCP, §7a helpers, hero fighter evidence).
- Blender MCP: `Tools/Blender/README.md`, `Start-Blender.ps1`, `mcp_call.py`; shared live instance, no lock — follow parent § Parallel rules → Blender MCP sharing (own scene, same-call scene switch, `libraries.write`).
- [[Architecture/PROJECT_ORGANIZATION]]; template [[TODOs/Features/ARC170_Import]].

## Source

- `D:/SteamLibrary/steamapps/workshop/content/32470/1770851727/Data/Art/Models/Rebel_U_Wing.ALO` (1,356,811 B, Remake 4.0).
- Textures: `…/1770851727/Data/Art/Textures/Rebel_U_Wing.DDS`, `Rebel_U_Wing_B.DDS` (seen 2026-12-01); confirm against ALO chunks.

## Target values (provisional totals)

- `SquadronType.UWing = 307`; Fighter (user: tank fighter); 3 craft; price 550; level 2.
- DPS 180; hull 3,200 (≈1,067/craft); shields 1,000 (≈333/craft); cruise ≈ 60 / combat ≈ 68; `UnitRole.Brawler`.
- Loadout: `UWingLaser` ×1 per craft.
- No ability now; a support ability is a later user decision.

## Implementation

- [x] Audit ALO chunks, bones, attachments, textures; record SHA-256 of ALO/DDS. 1.36 MB → check triangle count vs FPS budget.
- [x] Import into own scene `UWing Source` through Blender MCP and inspect; write `Tools/Blender/UWing/export_uwing.py` → replaced by `Prepare.py` + `Convert.py` (shared `Tools/AloImport` worker, same as Z-95/Mankvim).
- [x] Export through Blender MCP from own scene (or a background Blender 3.6.23 process) → blend, FBX, PNGs under `Temp/SquadronImport/UWing/`; verify round trip.
- [x] Import art: `Assets/Art/{Models,Materials,Textures/Models}/RebellionShips/UWing/`; team mask; center, scale (larger than X-Wing), bow `+Z`; keep wings in flight pose.
- [x] Build `UWing.prefab`, `UWingSquadronView.prefab` (3 members), placement prefab, model icon.
- [x] Create `UWingSquadronData.asset`; loadout count == mounts.
- [x] Strip helpers; team palettes; refresh/reserialize own paths; Console clean.
- [x] Fill Registration sheet; set parent row → `ready-for-B`.

## Verification (2026-12-01)

- Source: ALO SHA-256 `ad6945af…5812db7` (1,356,811 B); `Rebel_U_Wing.DDS` `559973ae…127114b4e7` (1024²); `Rebel_U_Wing_B.DDS` `b31c7fae…75bb35c989` (512²). Originals unchanged. Hashes: `Tools/Blender/UWing/Evidence/SourceHashes.json`.
- ALO: 7 meshes / 4,866 tris / 23 bones. Visible: `Hull`, `Wing_1_Mesh`, `Wing_2_Mesh` (`MeshBumpColorize`). Helpers: `Collision`, `Wing_1_Coll`, `Wing_2_Coll` (`MeshCollision`), `Shield` (`MeshShield`). Proxies `Pe_U_Wing` ×4 / `P_U_Wing_PTE` ×4 are particle ALOs → not imported. `Deploy/Undeploy` ALAs not converted.
- Blender MCP check in own scene `UWing Source`: 4,862 tris / 22 bones (ALAMO drops identity Root; worker restores → 23). Scene and its objects deleted afterwards.
- Background Blender 3.6.23 conversion (`Convert.py`): skeleton source error 5.96e-7, FBX round trip passed (`Evidence/ConversionVerification.json`).
- Wings: source rest pose (swept forward); kept as flight pose.
- Unity: member 2.13 × 0.91 × 6.00 (X-Wing 4.00 long), bow `+Z`, muzzles `MuzzleA_00/01` at z +0.95 (gun at midpoint). FBX scale factor 0.5886.
- Materials: one `UWing_Hull.mat` (`EmpireAtWar/Ship Lit`), albedo + normal (green flip). No authored team alpha → HSV livery hue 0.68, range 0.06, min sat 0.25, strength 1 (blue-purple stripes ≈ 2.5% texels; yellow trim kept).
- Owned palettes 0–3 rendered → `Tools/Blender/UWing/Evidence/OwnedPalettes.png` (blue/red/green/gold correct, neutral hull kept).
- Helpers removed from `UWing.prefab` at build (only bone transforms named `Collision`/`Shield`/`*_Coll` remain, no renderers).
- View: 3 fighters, 3 `Laser` hardpoints `WeaponType 196`, flight/health/weapon lists 3, 9 fog renderers, 6 injectables, icon `UWingIcon`, no missing references. Preview: 9 renderers all `Hologram`.
- Console: no U-Wing errors (existing errors from HarmonicBomb pool test and `EWingVerify`). No tests, no Play Mode.

## Registration sheet (for Phase B)

| Asset | Path | GUID |
|---|---|---|
| View | `Assets/Prefabs/Models/Squadrons/UWingSquadronView.prefab` | `8dd509e8a19c947488aaafbb4721992a` |
| Data | `Assets/Settings/Data/Squadron/UWingSquadronData.asset` | `b31a20370c535374aa1b9da9cc54debc` |
| Placement | `Assets/Prefabs/Ui/Reinforcement/UWingReinforcementView.prefab` | `a212797067f197b41a3d9aa86f544cc2` |
| Icon | `Assets/Art/Textures/Ui/Icons/SquadronIcon/Rebellion/UWingIcon.png` | `d57ba2a9c45adf44ebecfbb9347fa1b0` |
| Visual | `Assets/Prefabs/Models/Squadrons/UWing.prefab` | `4a1faef6392286c4791c47240d551fb8` |
| FBX | `Assets/Art/Models/RebellionShips/UWing/UWing.fbx` | `962430208dc99484dab75d4d2143a983` |
| Material | `Assets/Art/Materials/Models/RebellionShips/UWing/UWing_Hull.mat` | `9d9cb00c0fe7a584788ec2420b6c6bb4` |

- `SquadronType.UWing = 307`; weapon IDs: `UWingLaser = 196` (×3, one per craft).
- Data (provisional): Fighter; 3 craft; hull 1,067 / shields 333 per craft; regen 0.66 every 2 s (A-Wing donor); cruise 60 / combat 68; accel 18; turn 90; bank 35; abilities none; roles `Brawler`.
- Radii: formation spacing 6; navigation radius 10; member radius 3; height 10 (donor). No squadron collider/selection object on the donor view. Preview `BoxCollider` 14.13 × 1.63 × 10.80.
- Donor: `AWingSquadronView` / `AWingSquadronData` / `AWingReinforcementView` (no SFoils, no abilities).
- Phase B still needs: `AssetMappingData`, Addressables (`RebellionUnitViews`, `Data`, `SharedIcons`), `FactionsData` roster (price 550, level 2), tooltip/HUD icon, `ReinforcementData`, SFX, AI pool.

## Tooling

- `Tools/Blender/UWing/Prepare.py` (audit + PNGs; `python`), `Convert.py` (`blender.exe --background --factory-startup --python`), `BuildArt.cs`, `Integrate.cs`, `RenderPalettes.cs` (`unity command script run --file … --entry …`).
