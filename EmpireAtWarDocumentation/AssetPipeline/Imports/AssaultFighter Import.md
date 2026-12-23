---
category: Imports
created: 2026-12-22
squadron: AssaultFighter
tags:
  - import
  - squadrons
---
# Assault Fighter Import

## Goal
- Black Sun Pirate Assault Fighter → Underworld cheap squadron, `SquadronType.AssaultFighter = 402`.
- Plan: [[TODOs/Features/Underworld_And_Black_Sun_Import]].

## Important Values
- 5 craft; hull 290, shields 60 each → 1,450 / 300 total (300 before the simulator pass of 2026-12-22). Speed 75 cruise, 85 combat. Handling = A-6.
- `AssaultFighterLaser = 220`: fighter laser, light, single, ×4.1 → 227.8 damage/s per squadron, range 105, red bolts (color override).
- Price 300, build 8 s (user 2026-12-23: Underworld units build 10% faster; was 9), level 1, max 10, capacity 1. No ability.
- Cheap-layer range it sits in: hull + shields 1,160–1,800, damage/s 189–290, cruise 68–90.
- BattleSimulator 1v1 wins (1,000 seeds, distance 80; no speed or arcs): T-Wing 26%, TIE Fighter 100%, Clone Z-95 47%, A-6 70%, Mankvim 60%. The peers are further apart than this among themselves (T-Wing beats three of them 99–100%).
- Size: 3.48 × 1.40 × 0.42 units; body scale 0.865 = 11 m / 12.71 m (ARC-170). Formation spacing 3, navigation radius 9.

## Decision
- Weapon id 220, not 204. Why: 204 is `HeavyQuadMassDriver`; a duplicate enum value silently picks the other weapon.
- Team color from the authored albedo alpha (13.6%) as `_TeamMaskMap`. Avoid: HSV livery on the orange stripes.
- One gun per craft at the center of both muzzles.

## Edge Cases
- Model and textures exist only in the base-game `GameData/Data` archives; the unit XML is in both games.
- `engine particles` (`alDefault.fx`, 2 triangles, no texture) is an emitter carrier → treat as a helper mesh.
- 11 m is from one unconfirmed fan wiki stat block. New length → change `BODY_SCALE` in `BuildSquadron.cs`.

## Files
- `Tools/Blender/AssaultFighter/README.md` — source, mapping, rebuild order.
- `Assets/Prefabs/Models/Squadrons/AssaultFighterSquadronView.prefab`
- `Assets/Settings/Data/Squadron/AssaultFighterSquadronData.asset`

## TODO
- Battle check.
