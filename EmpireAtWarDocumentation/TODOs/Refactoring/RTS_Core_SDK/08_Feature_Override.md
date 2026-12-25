---
category: Refactoring
status: in-progress
created: 2026-12-24
updated: 2026-12-25
tags:
  - sdk
  - modules
  - extension
---
# 08 Feature Override

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs plans 04 and 06. Reference → [[Architecture/Feature_Override_Ladder]].

## Goal

- One game changes a feature without editing the package: "copy the feature, then change it" as a procedure, not as shipped templates.

## State (2026-12-25)

- Rungs 1–3 checked against source and documented. Rung 4 is a design note; nothing built for it.
- Fixed: the Balance window accepts a game's own ability kind (`64b1ed0b2`). Compile 0 errors; `Balance` 80/80 pass.
- Checked: ability, shot effect, save step, installer, outcome rule and screen subclass compile in an assembly named `EmpireAtWar.Game` against public `RtsCore` members. VContainer gives a single dependency the last registration (run in the Editor). No battle played with an override.
- Stays active: steps 3 and 4 and the rung-4 proof are open.

## Ladder (use the first rung that works)

| Rung | Change | How |
|---|---|---|
| 1 Data | values, rosters, matrix, archetype tuning, AI fleet jobs | assets (AI difficulty is code: `EnemyAiDifficultyProfile`) |
| 2 Prefab | a screen's look, any asset loaded by key | `AssetMappingData` maps the key to the game's prefab (lookup checks the mapping before the raw address) |
| 3 Extension type | new ability, shot effect, save migration, battle service | subclass or implement in the game assembly; referenced by data or `GameInstaller`. Hint conditions and battle modes: not yet |
| 4 Module copy | different rules for a whole feature | not built: copy the module folder into `Assets/Game/<Feature>/`, new namespace, register the copy instead of the package module |

## Steps

- [ ] 1. List the override units for rung 4 from the dependency graph: Navigation, Vision, Enemy AI, Economy + production, Map generation, Tutorial, each HUD screen group. Combat + Health + entity mediators are one unit (one cycle; `TargetSelectionBatch` holds concrete `WeaponComponent`).
  - [x] The two smallest: Vision (35 files), Tutorial (94 files).
- [ ] 2. For each unit: the interfaces other modules use to reach it (already in `Facades/` folders and consumer-owned interfaces). A copy must implement the same ones.
  - [x] Vision and Tutorial, with blockers → [[Architecture/Feature_Override_Ladder#Rung 4: module copy (design note, not built)]].
- [ ] 3. Module list asset (plan 04 step 6) accepts a game module in place of a package module. **Not built:** no caller, and no second project to prove a swapped module in.
- [ ] 4. `Copy Feature To Game` script: copies the folder, rewrites the namespace (reuse `Tools/Refactor/feature_move.py` logic), lists every reference that still points at the package original. **Not built:** same reason; it is useless before step 3.
- [x] 5. Rung 3 inventory: `ShipAbilitySettings`, `ShotEffect`, `ISaveMigrationStep`, `GameInstaller` work. `IHintCondition` and `IBattleMode` do not (closed enum + switch); larger than a small fix, so reported and not built.
- [x] 6. Document the ladder → [[Architecture/Feature_Override_Ladder]] (vault, not `Documentation~/`).

## Edge Cases

- A copied module stops receiving package fixes → record the package version it was copied from in a header comment.
- Hot-path units keep their layout rules in the copy.
- Two registrations of one interface do not fail: the last one wins for a single dependency, and both stay in lists and tick. A module swap must leave the package module out.
- Rung 2 swaps the prefab. The screen class is the package's or a subclass of an unsealed one; another class or presenter = rung 4 for that screen.

## Verification

- Open, needs a second game: one rung-2 override (re-skinned screen) and one rung-4 override (smallest unit) with 0 package edits.
- `BattleScopeTickOrderSnapshotTests` unchanged in Empire at War.
