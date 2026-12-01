---
category: Features
status: in-progress
created: 2026-12-01
updated: 2026-12-01
parent: TODOs/Features/Squadron_Roster_Expansion
phase: A2
---
# Clone Z-95 Squadron Import (A2)

## Goal

- Import the Clone Z-95 Headhunter as a Republic all-round fighter; stop at **ready-for-B** (no shared registries).
- Parent: [[TODOs/Features/Squadron_Roster_Expansion]] — read its § Parallel rules (incl. Blender MCP sharing) first.
- Status 2026-12-01: A2 scope complete → `ready-for-B`. Plan stays active until Phase B registration, C tests/tuning and user acceptance.

## Required reading

- [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]] (all; §1 Blender MCP, §7a helpers, hero fighter evidence).
- Blender MCP: `Tools/Blender/README.md`, `Start-Blender.ps1`, `mcp_call.py`; shared live instance, no lock — follow parent § Parallel rules → Blender MCP sharing (own scene, same-call scene switch, `libraries.write`).
- [[Architecture/PROJECT_ORGANIZATION]]; templates [[TODOs/Features/ARC170_Import]], [[TODOs/Features/V19Torrent_Import]].

## Source

- `D:/SteamLibrary/steamapps/workshop/content/32470/1129810972/Data/Art/Models/REV_Z95.alo` (1,821,081 B, Republic at War). Confirmed `Space_Model_Name` of `Clone_Z95_Fighter` (`Units_space_republic_clone_z95.xml`); `ReV_z95_clone_fighter.ALO` is only the GUI model.
- Textures: `REP_Z95_Diffuse.dds`, `REP_Z95_Normal.dds`, `NV_Engines_Purple.dds` in `…/1129810972/Data/Art/Textures/`.

## Target values (provisional totals)

- `SquadronType.CloneZ95 = 12`; Fighter; 6 craft; price 375; level 1.
- DPS 245; hull 1,600 (≈267/craft); shields 150 (25/craft); speed between ARC-170 and V-19.
- Must stay weaker than ARC-170 (DPS 286, hull 2,088).
- Loadout: `CloneZ95Laser` ×1 per craft + `CloneZ95Missile` ×1 per craft (one warhead per pass, ARC-170 launcher pattern).

## Implementation

- [x] Audit ALO chunks, bones, attachments, textures; record SHA-256 of ALO/DDS. 9 bones, 10 meshes, 13,738 tris; visible 2,974 tris/craft (hull 2,878 + engine glow 96) → 17,844 per squadron, below ARC-170 class. Hashes: `Tools/Blender/CloneZ95/Evidence/SourceHashes.json`; unchanged after conversion.
- [x] Import into own scene `CloneZ95 Source` through Blender MCP and inspect (3.6.23, `import_mesh.alo` present; hull 2,878 / engine 96 tris, 8 bones after ALAMO drops identity Root); scene and its objects deleted afterwards. Scripts: `Tools/Blender/CloneZ95/Prepare.py`, `Convert.py` (replace the planned `export_clonez95.py`).
- [x] Export in a background Blender 3.6.23 process (parent § fallback) → blend, FBX, PNGs, icon under `Temp/SquadronImport/CloneZ95/Output`; round trip passed (bones max 4.4e-7, topology/UV default limits).
- [x] Import art: `Assets/Art/{Models,Materials,Textures/Models}/RepublicShips/CloneZ95/`; centered, root scale 1, bow `+Z`; member 3.921 × 0.578 × 3.600.
- [x] Build `CloneZ95.prefab`, `CloneZ95SquadronView.prefab` (6 members), `CloneZ95ReinforcementView.prefab`, model icon `CloneZ95Icon.png` (512², transparent).
- [x] Create `CloneZ95SquadronData.asset`; loadout `182 × 6` + `183 × 6` == 12 mounts.
- [x] Strip helpers (0 left; 0 missing scripts/materials); team palettes rendered (unowned/blue/green/white checked); own paths reserialized; Console clean for this work (two pre-existing `HarmonicBombTests` errors at 09:09 UTC, not from this import).
- [x] Fill Registration sheet; set parent row → `ready-for-B`.

## Decision

- Background Blender for conversion: the shared worker uses `wm.save_as_mainfile` and clears all objects → not safe in the shared MCP instance.
- Both source `Root` bones carry a 5.96e-8 rotation term; `Convert.py` snaps `Root` to identity within 1e-6 only, logged as `snappedRootBones`.
- No authored team mask (diffuse alpha 0). Team colour = HSV livery on maroon markings: hue `0.96`, range `0.07`, min saturation `0.2`, strength `1`. Avoid hue 0 / saturation 0.4 (Luke values): only 0.03% coverage here.
- Donor `ARC170SquadronView`: already 1 laser + 1 `FighterTorpedoHardPoint` per member. Laser on port wingtip `MuzzleA_00` (ARC-170 precedent); missile at `MuzzleB_00`. `MuzzleA_01`, `MuzzleB_01/02` unused.
- Fog renderers include the additive engine glow (ARC-170 donor list omitted its engines).

## Registration sheet (for Phase B)

| Asset | Path | GUID |
|---|---|---|
| View | `Assets/Prefabs/Models/Squadrons/CloneZ95SquadronView.prefab` | `58bef333c5f6b4946b32e9a86be3ebe4` |
| Data | `Assets/Settings/Data/Squadron/CloneZ95SquadronData.asset` | `320edc0decbd5924dbe604400547af17` |
| Placement | `Assets/Prefabs/Ui/Reinforcement/CloneZ95ReinforcementView.prefab` | `166d962adc644aa49bbc576fefa20b95` |
| Icon (Single sprite, key `606260892ae83044da4399eee92d70db:21300000`) | `Assets/Art/Textures/Ui/Icons/SquadronIcon/Republic/CloneZ95Icon.png` | `606260892ae83044da4399eee92d70db` |
| Geometry prefab | `Assets/Prefabs/Models/Squadrons/CloneZ95.prefab` | `0c7cee5cab23373408ce77b3bec3eb7e` |

- Addresses / groups (Phase B): `CloneZ95SquadronView`, `CloneZ95ReinforcementView` → `RepublicUnitViews`; `CloneZ95SquadronData` → `Data`; icon → `SharedIcons`.
- Weapon IDs: `CloneZ95Laser = 182` (laser, hardpoint IDs `2i`), `CloneZ95Missile = 183` (`FighterTorpedoHardPoint`, IDs `2i+1`, `fighterIndex = i`). WeaponsData profiles are Phase 0/C stubs; not touched here.
- Data (provisional): 6 craft; hull/shields per craft 267/25 (total 1,602/150); cruise/combat 68/77; accel 25; turn 100; bank 50; regen 0.2 per 1 s (ARC-170 copy).
- Radii: member 3.921 × 0.578 × 3.600, member radius 1.96; formation spacing 5, formation radius 15.83; navigation radius 18; selection diameter 43.97 (view has no selection component — same as donor); placement box collider 28.92 × 1.78 × 15.60.
- Audio: no Z-95 SFX entry; Phase B chooses a donor (e.g. ARC-170).

## Files

- Tooling + evidence: `Tools/Blender/CloneZ95/` (`README.md`, `Prepare.py`, `Convert.py`, `BuildArt.cs`, `BuildGameplay.cs`, `Verify.cs`, `Inspect.cs`, `Evidence/`).
- Staging (not committed): `Temp/SquadronImport/CloneZ95/Output` (blend, FBX, PNGs), `Previews/`.

## Edge Cases

- No S-foil or alternate wing states in `REV_Z95.ALO`; no ALA used. Static flight pose only.
- Placement and view bounds are offset (−2.5, 0, −6): 6-slot wedge is asymmetric (slot 5 on the left), same as other 6-member squadrons.

## TODO

- Phase B (coordinator): registrations from the sheet above.
- Phase C: weapon profiles 182/183 tuning vs DPS 245; tests; DuelSim.
- Runtime acceptance: in-battle look, firing from wingtip, one missile per pass, livery, placement. No Play Mode or tests run by A2.
- Reusable guidance: livery hue must be measured per texture (maroon 0.96 here); candidate for the parent's ALO guide extraction.
