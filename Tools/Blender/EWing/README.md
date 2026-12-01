# E-Wing squadron art (A8)

- Source: Remake Workshop `1770851727`, `Data/Art/Models/Rebel_E_Wing.ALO` (1,091,273 B), SHA-256 `2de1ebc239d4a28538d506e74fb5d52518a9b531ea6f8e69af1040a4214c13ec`. Original ALO/DDS unchanged.
- Textures: `Rebel_EWing.DDS` (512², `b9fa53d9…300e`), `Rebel_EWing_B.DDS` (256² normal, `2e95db10…d94c`), `PE_X-Wing.dds` (128² engine glow, `432c8468…b7a1`).
- 8 bones, 5 meshes / 3,522 triangles: `Hull` 3,272 (`MeshBumpColorize`), `Engine_00/01` 36 each (`MeshAdditive`), helpers `Collision` 130 and `Shield` 48 (source-hidden). Helpers stay in the FBX/blend, not in prefabs.
- Weapon bones: `MuzzleA_00` (laser, nose) → `EWingLaser = 191`; `MuzzleB_00` (under nose) → `EWingTorpedo = 192` (`FighterTorpedoHardPoint`, one torpedo per pass). One of each per craft.
- Source bow `-Y`, up `+Z`; FBX `-Z` forward / `Y` up; Unity bow `+Z` (asserted in `BuildSquadron.cs`).

## Run order

1. `python Tools/Blender/EWing/Prepare.py` → audit + lossless PNGs in `Temp/SquadronImport/EWing/Output`.
2. Inspection: Blender MCP, own scene `EWing Source` (deleted afterwards).
3. `blender.exe --background --factory-startup --python Tools/Blender/EWing/export_ewing.py` (portable 3.6.23) → blend, FBX, icon, `Evidence/ConversionVerification.json`.
4. `unity command script run --file Tools/Blender/EWing/BuildArt.cs --entry EWingArt.Apply --json` → art folders, materials, `EWing.prefab`, icon.
5. `unity command script run --file Tools/Blender/EWing/BuildSquadron.cs --entry EWingSquadron.Apply --json` → `EWingSquadronView`, `EWingReinforcementView`, `EWingSquadronData` (X-Wing donor).
6. `unity command script run --file Tools/Blender/EWing/Verify.cs --entry EWingVerify.Run --json` → readback + `Temp/SquadronImport/EWing/Previews/Formation.png`.

## Values

- Visual length `3.584` = live X-Wing `4.000` × 11.2 / 12.5 (canon lengths). Root scale factor `0.821`; visible size ≈ `3.11 × 1.13 × 3.58`.
- 4 members, formation spacing `5`, navigation radius `16` (X-Wing donor). Per craft hull `550`, shields `175`; cruise/combat `84/96`. No abilities (no S-foils).
- Team colour: albedo alpha is 0 everywhere (no authored mask) → hue livery on `EWing_Hull` (hue 0, range 0.07, min sat 0.4, strength 1) for the red markings. Engine glow keeps source colour.
- Registration (AssetMappingData, Addressables, FactionsData, WeaponsData tuning, HUD/tooltip icons, SFX) is Phase B, not done here.

## Verification (2026-12-01)

- Blender round trip: 8 bones, 5 meshes, 3,522 triangles; bone error ≤ 2.4e-7; visible normals within 0.005.
- Unity readback: 4 health/flight fighters (same list), 8 mounts, 12 injectables, loadout == mounts, 0 missing scripts/materials, 0 helper candidates, no X-Wing asset dependencies. Console clean.
- Not run: tests, Play Mode, owned-palette renders, texture compression screening.
