---
type: integration-record
updated: 2026-12-22
tags:
  - squadron
  - alo
  - asset-pipeline
  - underworld
system:
  - asset-pipeline
  - units
---
# StarViper Import

- Plan: [[TODOs/Features/Underworld_And_Black_Sun_Import]]. Procedure: [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]]. Scripts and rebuild order: `Tools/Blender/StarViper/README.md`.

## Source
- Vanilla Forces of Corruption `NV_VIRAGO.ALO`, 1 hull mesh + hidden `collisionbox`, 2 muzzle bones, 256² albedo + normal.
- No animation, no engine glow mesh. Wings are open in the static mesh.

## Important Values (2026-12-22, after the simulator pass)

| Value | Implemented |
| --- | ---: |
| `SquadronType.StarViper` | 400 |
| `WeaponType.StarViperLaser` | 400 |
| Class | Interceptor |
| Craft | 5 |
| Hull / shields per craft | 235 / 80 (squadron 1,175 / 400) |
| Laser | multiplier 8, 120 damage, 88.9 DPS per craft, 444 per squadron, range 105 |
| Cruise / combat speed | 92 / 104 |
| Acceleration / turn | 36 / 135°/s |
| Price / build / level | 750 / 17 s / 1 (user 2026-12-23: Underworld units build 10% faster, was 19 s; fighter, bomber and interceptor from level 1, was 3) |
| Max count / capacity | 10 / 1 |
| Craft size (W × H × L) | 4.98 × 7.10 × 2.85 units |
| Formation spacing / navigation radius | 5.5 / 15 |

## Decision
- Class Interceptor. Why: both named peers (A-Wing, TIE Avenger) are interceptors.
- One laser per craft, no missile. Why: vanilla carries only the laser, and the A-Wing works the same way.
- `StarViperLaser` = 400, not the planned 200. Why: 200 is `StationMediumProtonTorpedo`; 197–204 are in use.
- Length 9 m → 2.85 units (ARC-170 rule: 12.71 m = 4.02 units). The 9 m figure comes from community sources.
- `UnderworldFleetJobs`: `FighterCover`, grade `Quality`, same as A-Wing and E-Wing.
- No abilities: buzz droids are not built.

## Peer check
- Squadron totals of the peers: hull 987–1,572, shields 320–500, laser DPS 324–478.
- `DuelSim.py`, 5 vs 5 squadrons: loses to A-Wing (33% wins), beats E-Wing and TIE Defender (92% each) and TIE Avenger (100%). The A-Wing beats the same three. Not gameplay evidence.
- The TIE Avenger loses to all four other advanced squadrons in this model. One StarViper hit kills one Avenger craft at laser damage multiplier 7.2 and above; at 7.0 the Avenger wins instead. Tune around this threshold.

## Simulator pass (2026-12-22)
- BattleSimulator 1v1, 1,000 seeds, distance 80: A-Wing 41%, E-Wing 48%, TIE Defender 77%, TIE Avenger 96%. Before (265 hull, ×7.6): 42 / 84 / 77 / 96%.
- Hull + shields above ~325 → the E-Wing needs a third hit and loses 86%. Keep 315.
- Laser multiplier 8 = 13% above the one-hit kill on the TIE Avenger (7.07). Every advanced peer one-hits it, so 96% is the Avenger's weakness.

## Edge Cases
- Open wings are 7.1 units tall, the tallest fighter → check readability in battle.
- Squadrons are not tinted by owner. The albedo alpha holds an unused paint mask.

## TODO
- [ ] In-game check: size, formation, green bolts, icon.
- [x] Simulator balance pass (plan Phase 5).
