---
category: Features
status: in-progress
created: 2026-12-01
updated: 2026-12-01
parent: TODOs/Features/Squadron_Roster_Expansion
phase: A7
importState: ready-for-B
---
# T-Wing Squadron Import (A7)

## Goal

- Import the T-Wing as a cheap Rebel interceptor (A-Wing alternative, bomber hunter); stop at **ready-for-B**.
- Parent: [[TODOs/Features/Squadron_Roster_Expansion]] — read its § Parallel rules (incl. Blender MCP sharing) first.

## Required reading

- [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]] (all; §1 Blender MCP, §7a helpers, hero fighter evidence).
- Blender MCP: `Tools/Blender/README.md`, `Start-Blender.ps1`, `mcp_call.py`; shared live instance, no lock — follow parent § Parallel rules → Blender MCP sharing (own scene, same-call scene switch, `libraries.write`).
- [[Architecture/PROJECT_ORGANIZATION]]; template [[TODOs/Features/V19Torrent_Import]].

## Source

- `D:/SteamLibrary/steamapps/workshop/content/32470/1770851727/Data/Art/Models/Rebel_T_Wing.ALO` (260,235 B, Remake 4.0).
- Textures: `Rebel_Twing.DDS` (albedo), `Rebel_Twing_B.DDS` (normal), 512².
- SHA-256 (unchanged after import, re-hashed 2026-12-01): ALO `131f7c98…6854674`, albedo `9b6927b8…6d5b98e`, normal `a2306f3f…e61bde5`. Full: `Tools/Blender/TWing/Evidence/SourceHashes.json`.

## Target values (provisional totals)

- `SquadronType.TWing = 304`; Interceptor; 5 craft; price 450; level 1.
- DPS 305; hull 1,100 (220/craft); shields 300 (60/craft); speed ≈ A-Wing −5% (82 / 93).
- Rule: cheaper and weaker than A-Wing (750, DPS 367).
- Loadout: `TWingLaser` ×1 per craft (interceptor bolt profile).

## Implementation

- [x] Audit ALO chunks, bones, attachments, textures; record SHA-256 of ALO/DDS.
- [x] Import and inspect; write `Tools/Blender/TWing/export_twing.py`. Used the parent-plan fallback: owned background Blender 3.6.23 (`--factory-startup`), not the shared MCP scene, so no other agent's scene was touched.
- [x] Export → blend, FBX, PNGs under `Temp/SquadronImport/TWing/Output/`; round trip verified.
- [x] Import art: `Assets/Art/{Models,Materials,Textures/Models}/RebellionShips/TWing/`; team livery; centered, length 3.8, bow `+Z`.
- [x] Build `TWing.prefab`, `TWingSquadronView.prefab` (5 members), placement prefab, model icon.
- [x] Create `TWingSquadronData.asset`; loadout count (5) == mounts (5).
- [x] Strip helpers; team palettes; refresh/reserialize own paths; Console clean (no errors from T-Wing scripts).
- [x] Fill Registration sheet; set parent row → `ready-for-B`.

## Decisions

- Source audit: 10 bones (identity `Root`, `chassis`, 3× `pe_twing` engines, `MuzzleA_00–02`, `Collision`, `Shield`); 3 meshes, 1,166 tris: `chassis` (MeshBumpColorize) visible; `Collision` (MeshCollision) and `Shield` (MeshShield) hidden helpers. No `Pe_`/`Pte_` ALOs used.
- `MeshShield.fx` treated as helper (kept in FBX/blend, removed from prefabs) → `blender_worker.HELPER_SHADERS` extended locally in `export_twing.py`.
- Team colour: albedo alpha is 0 everywhere → no authored mask. Rebel red paint (hue 0, ~4.3% texels, sat > 0.35) → Ship Lit HSV livery `_TeamLiveryHue 0 / Range 0.07 / MinSat 0.4 / Strength 1`, same as E-Wing. Albedo import `alphaSource = None`.
- Size: A-Wing 3.66, X-Wing 4.0 → T-Wing length **3.8** (visible `3.055 × 1.646 × 3.800`, FBX import scale × 0.6832).
- Bow: guns sit mid-wing (local z ≈ −0.24), so bow is checked by engine bones (z ≈ −1.85) instead of muzzle z.
- Gun: one `WeaponHardPoint` per craft at the centroid of the 3 muzzles (local `(-0.001, -0.155, -0.239)`).
- View donor `AWingSquadronView` (4 craft) → 5th fighter cloned; donor model and unreferenced `Gun2–4` removed. Data donor `AWingSquadronData`: handling kept; shield regen 0.31 keeps A-Wing regen/shield ratio (0.66/129). `roles` 0 as A-Wing.

## Verification (2026-12-01)

- Blender → FBX round trip: 10 bones; geometry error ≤ 5.6e-7; UV error 0; normal vector error ≤ 9.4e-6. Evidence: `Tools/Blender/TWing/Evidence/ConversionVerification.json`.
- Saved-asset read-back (`Tools/Blender/TWing/Inspect.cs`): 5 craft, 5 guns `TWingLaser` ids 0–4; health/flight/weapons/fog bindings 5 each; injectables 10; hull 1,100; shields 300; speed 82/93; class 7 (Interceptor); 0 missing materials/references; no A-Wing dependency in view or preview.
- Renders (`Temp/SquadronImport/TWing/Previews/`): unowned red, blue and green team livery correct; 5-craft formation; hologram placement.
- Not run: tests, Play Mode (per parallel rules).

## Open (Phase B/C)

- **DPS mismatch:** `TWingLaser` (190) stub profile gives 91.85 DPS/craft → total **459**; target 305 → ~61 DPS/craft. `WeaponsData` is coordinator-owned (Phase C).
- Price/level/population/icon/matchups → `FactionsData` (Phase B).
- No `ShipSfxData`/tooltip/HUD icon wiring yet (Phase B).

## Registration sheet (for Phase B)

| Asset | Path | GUID |
|---|---|---|
| Gameplay view | `Assets/Prefabs/Models/Squadrons/TWingSquadronView.prefab` | `ea92c9398cc44b94cb76b10ece2a8e2b` |
| Model prefab | `Assets/Prefabs/Models/Squadrons/TWing.prefab` | `c8ab35045c33bb045b33765d708e4d44` |
| Placement | `Assets/Prefabs/Ui/Reinforcement/TWingReinforcementView.prefab` | `1e4818a0954cc714794e8fde5a90197d` |
| Data | `Assets/Settings/Data/Squadron/TWingSquadronData.asset` | `6c552a2c2a74c5849ba5c35e7607694f` |
| Icon (sprite) | `Assets/Art/Textures/Ui/Icons/SquadronIcon/Rebellion/TWingIcon.png` | `ac633e48f5fc82c438aabe7ffbd0d14e` |
| FBX | `Assets/Art/Models/RebellionShips/TWing/TWing.fbx` | `da878a1fd9ea50544a1efcd1f5b74492` |
| Hull material | `Assets/Art/Materials/Models/RebellionShips/TWing/TWing_Hull.mat` | `cd8353e3b0d8d9a40abebcef455ed0bb` |

- Addresses: `TWingSquadronView`, `TWingSquadronData`, `TWingReinforcementView`; faction group Rebellion `UnitViews`.
- Weapon IDs: `TWingLaser = 190` (×1 per craft, 5 total).
- Radii: `NavigationRadius` 9; `FormationSpacing` 3; craft visible size `3.055 × 1.646 × 3.800`.
- Collider/selection: view has no per-fighter colliders or selection component (same as A-Wing donor); placement `BoxCollider` center `(0, 0, -2.40)`, size `(15.06, 2.37, 8.60)`.

## Files

- Tools: `Tools/Blender/TWing/Prepare.py` → `export_twing.py` (background Blender) → `BuildArt.cs` → `Integrate.cs` → `Inspect.cs`; evidence in `Tools/Blender/TWing/Evidence/`.
- Staging (not committed): `Temp/SquadronImport/TWing/`.
