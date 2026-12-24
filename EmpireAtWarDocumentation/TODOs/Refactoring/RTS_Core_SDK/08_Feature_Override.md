---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - modules
  - extension
---
# 08 Feature Override

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs plans 04 and 06.

## Goal

- One game changes a feature without editing the package: "copy the feature, then change it" as a procedure, not as shipped templates.

## Ladder (use the first rung that works)

| Rung | Change | How |
|---|---|---|
| 1 Data | values, rosters, matrix, archetype tuning, AI fleet jobs, difficulty | assets |
| 2 Prefab | a screen's or effect's look | `AssetMappingData` maps the key to the game's prefab (lookup checks the mapping before the raw address) |
| 3 Extension type | new ability, shot behaviour, hint condition, battle mode, save migration | subclass or implement in the game assembly; referenced by data |
| 4 Module copy | different rules for a whole feature | copy the module folder into `Assets/Game/<Feature>/`, new namespace, register the copy instead of the package module |

## Steps

- [ ] 1. List the override units for rung 4 from the dependency graph: Navigation, Vision, Enemy AI, Economy + production, Map generation, Tutorial, each HUD screen group. Combat + Health + entity mediators are one unit (one cycle; `TargetSelectionBatch` holds concrete `WeaponComponent`).
- [ ] 2. For each unit: the interfaces other modules use to reach it (already in `Facades/` folders and consumer-owned interfaces). A copy must implement the same ones.
- [ ] 3. Module list asset (plan 04 step 6) accepts a game module in place of a package module.
- [ ] 4. `Copy Feature To Game` script: copies the folder, rewrites the namespace (reuse `Tools/Refactor/feature_move.py` logic), lists every reference that still points at the package original.
- [ ] 5. Rung 3 inventory: for each extension base (`ShipAbilitySettings`, `ShotEffect`, `IHintCondition`, `IBattleMode`, save migration step) confirm a game-assembly subclass works when referenced from data (`[SerializeReference]` stores the game assembly name → fine).
- [ ] 6. Document the ladder in `Documentation~/`.

## Edge Cases

- A copied module stops receiving package fixes → record the package version it was copied from in a header comment.
- Hot-path units keep their layout rules in the copy.
- Two modules both registered for the same interface → fail at composition with a clear message.
- Rung 2 only swaps the prefab; the screen class is the package's. A different screen class = rung 4 for that screen.

## Verification

- In the proof project (plan 10): one rung-2 override (re-skinned screen) and one rung-4 override (smallest unit, e.g. Vision) with 0 package edits.
- `BattleScopeTickOrderSnapshotTests` unchanged in Empire at War.
