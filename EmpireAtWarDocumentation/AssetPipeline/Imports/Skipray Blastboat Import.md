---
type: integration-record
updated: 2026-12-22
tags:
  - underworld
  - squadron
  - asset-pipeline
system:
  - asset-pipeline
  - units
---
# Skipray Blastboat Import

- Plan: [[TODOs/Features/Underworld_And_Black_Sun_Import]]. Tooling and rebuild order: `Tools/Blender/SkiprayBlastboat/README.md`.

## Decision

- `SquadronType.SkiprayBlastboat = 401`, Underworld, advanced bomber layer, 3 craft. Peers: B-Wing, TIE Punisher.
- Source: Forces of Corruption `UV_SKIPRAY.ALO`, mesh `UV_Skipray_LOD1` (1,576 triangles).
- No ability. `SensorJammingSettings.RequiredSubsystem` = `SensorArray`; a squadron has only fighter members → the slot would never be available. Needs new ability settings plus save, UI and balance coverage.

## Important Values

- Simulator pass 2026-12-22: shields 190 → 170 per craft. 1v1 (1,000 seeds): B-Wing 70% → 45%, TIE Punisher 97% (B-Wing beats it 95% too).
- Time for 3 squadrons to destroy a Procursator: TIE Punisher 35 s, Skipray 46 s, B-Wing 57 s.

| | Skipray | B-Wing | TIE Punisher |
|---|---:|---:|---:|
| Craft | 3 | 3 | 6 |
| Hull / shields per craft | 440 / 170 | 424 / 133 | 361 / 13 |
| Squadron hull + shields | 1,830 | 1,671 | 2,244 |
| Cruise / combat speed | 36 / 41.6 | 39.5 / 45.8 | 32.2 / 37.4 |
| Squadron damage/s, laser / ion / warheads | 75 / 115 / 194 | 86 / 194 / 150 | 77 / 0 / 271 |

- Warhead damage/s includes `WarheadDamageMultiplier` (Skipray 0.9).
- Price 775, build 17 s (user 2026-12-23: Underworld units build 10% faster; was 19), level 1 (user 2026-12-23: fighter, bomber and interceptor from level 1; was 3), max 10, capacity 1.
- Size: 25 m → 7.91 units (`Body` scale 1.967); formation spacing 6.

## Implementation

- `SkiprayLaser 411` → `MuzzleA_00`; `SkiprayIonCannon 412` → `MuzzleA_01`; `SkiprayTorpedo 413` → midpoint of `MuzzleB_00/01`. Laser bolts green by color override.
- Team color: authored mask in the source diffuse alpha → `_TeamMaskMap`.
- AI: `BomberStrike`, grade `Quality` in `UnderworldFleetJobs`.
- SFX: copy of the B-Wing entry.

## Edge Cases

- FBX meshes named `_LOD0/_LOD1` → Unity adds an `LODGroup`. Stripping one LOD leaves the group → the hull is culled and invisible, while bounds and renderer checks still pass. Remove the `LODGroup` in the art builder; confirm with a render.

## Verification

- `Verify.cs`: 37 checks passed on saved assets (bindings, loadout, registries, Addressables, no donor dependency).
- Renders checked: team colors, size beside both peers, placement preview, icon.
- Not run: Unity tests, battle simulator, in-game check.
