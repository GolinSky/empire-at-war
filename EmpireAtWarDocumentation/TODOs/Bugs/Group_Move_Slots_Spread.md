---
category: Bugs
status: in-progress
created: 2026-12-15
---
# Group Move Sends Ships Far From The Point

## Goal

- A group Move ends with every unit near the ordered point, each with room for its own hull.

## Evidence (user battle `Loading_20261215_185123`, order log)

- User: "ships go in diff location - not even near the point"; attack-move stays together.
- Move at 294.49 s: 15 ships + 18 squadrons, largest hull Mandator (radius 483) → slots in 3 rings, spacing 966; ship slots mean 1,867 / max 2,897 units from the point.
- Move at 639.51 s: 21 ships + 40 squadrons, Executor (radius 1,059) → 4 rings, spacing 2,116; mean 6,158 / max 8,489 (off the map).
- Attack-move at 598.93 s, same 21 ships: spread 906.
- Typical ship radii 20–270; squadrons 6.

## Cause

- `FormationLayout.CalculateCompactDestinations` built hexagonal rings (`BuildCompactSlots`) with **every slot spaced by 2 × the largest radius in the group**.
- Squadrons are `IMoveFacade` receivers too → each took a hull-sized slot.
- Rings hold 6, 12, 18, 24 slots → 33 units = 3 rings, 60 units = 4 rings.
- Older than 2026-12-15: a replay with the old slot cost (plain distance) gives the same spread.

## Decision

- **Chosen:** greedy disc packing. Units sorted largest first; each slot takes the free spot closest to the point among spots touching one placed disc (six around it, heading first) or two.
- Size bands: a unit joins a band while `radius × 1.5 ≥` the band's largest (`SIZE_BAND_RATIO`); a band's slots share one size, so its units are assigned by least squared distance (ships keep their order inside a band).
- The largest hull takes the point (was: the ship closest to it). `occupiedRadius` keeps the point free as before.
- **Why:** each unit keeps room for its own hull only; one huge hull no longer spaces the whole group.
- **Avoid:** uniform rings sized by the largest hull.

## Result (prototype replayed on the logged orders; `scratchpad/move/pack.py`)

| Order | Before, mean / max from the point | After |
|---|---|---|
| 294.49 s, Mandator | 1,867 / 2,897 | 513 / 663 |
| 419.81 s, Mandator | 1,411 / 1,931 | 508 / 663 |
| 639.51 s, Executor | 6,158 / 8,489 | 1,096 / 1,325 |

- Zero overlapping slot pairs in all three.
- What is left is the huge hull's own footprint: the others stand at its edge.

## Files

- `Assets/Scripts/Battle/Navigation/Formation/FormationLayout.cs` (`PackSlots`, `ConsiderSlot`, `AssignBand`, `SortBySizeDescending`; removed `BuildCompactSlots`, `FindClosestPosition`). Commit `ee38b16c0`.
- Callers with the new layout: `UnitOrderService.Compact` (move, guard, waypoint move, retreat), `EnemySpawnZoneExit`, `FormationLayout.CalculateSpacedClump` (attack-move with one row).
- Tests: `FormationModelTests` (5 added, 3 updated).

## Edge Cases

- Units of different size bands do not keep their relative order (only inside a band).
- Hulls on different height tiers could share planar space; the packing does not use heights (possible follow-up: pack per height layer → tighter group under a dreadnought).
- 60 units: about 72,000 candidate spots per order, one distance check each; not measured.

## TODO

- [x] Fix built, compiled 0 errors (2026-12-15)
- [ ] Unity tests on request: `-TestName FormationModelTests`, `UnitOrderServiceTests`
- [ ] User checks a group Move in game (with a dreadnought and squadrons in the group)
