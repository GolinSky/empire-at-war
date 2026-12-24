---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - composition
  - modules
---
# 04 Optional Modules And Secondary Content

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs → [[TODOs/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data]].

## Goal

- A new game with only factions, ships, weapons and planets starts a battle: every other feature can be off, and an off feature loads nothing.
- Later (part B): the content of those features becomes data too.

## Facts (verified 2026-12-24)

- `Battle/Flow/Startup/BattleAssetPreload.cs`: loads 16+ catalogs for every battle, data for every `DefendPlatformType`, 3 hardcoded mining types, `ShipType.CR70 or ShipType.Providence`.
- `BattleModules` is built inline with 4 modules keyed by the closed `BattleFeatures` enum (SuperWeapons, CaptureSites, MiningSites, Economy, Fog).
- `BattleModes.Create` switches on `GameMode` (Skirmish, Survival, BattleSimulation, Tutorial); `GameMode` is named in 23 prod files and is a save-folder name.
- `BattleScope` has ~30 serialized fields for specific features. `EntityRegistrations` names `DefendPlatformType.Xq6`, `CommonMiner`.
- Secondary content enums (literal uses / files): `DefendPlatformType` 11 values (30 / 11), `MiningFacilityType` 4 (16 / 7), `SuperWeaponType` 3 (18 / 5), `ResearchType` 10 (11 / 6), `ShipAbilityId` 29 (77 / 9), `SiteFacilityType` 9.
- Catalogs from Faction Scalability Phase 1 exist: `DefendPlatformCatalog`, `MiningFacilityCatalog`, `SuperWeaponCatalog`.

## Steps, part A: modules

- [ ] 1. One `IBattleModule` per feature: registrations + preload keys + save sources + HUD screens. Features: defend platforms, mining, superweapons, capture sites, research, reinforcement, squadrons/hangars, fog, tutorial.
- [ ] 2. `BattleAssetPreload` asks the enabled modules for keys. Hardcoded unit lists → battle definition data.
- [ ] 3. `BattleFeatures` enum → the set of registered modules.
- [ ] 4. `BattleModes.Create` switch → mode registry; a mode lists its modules. `GameMode` stays as the save-folder key.
- [ ] 5. `BattleScope` feature fields → each module's installer.
- [ ] 6. A game-level asset lists which modules the game uses (default: all, as today).
- [ ] 7. HUD, AI and economy tolerate an absent module: no button, no AI rule, no income source. Find sites by turning each module off in a dev battle.

## Steps, part B: secondary content as data (after plan 10 proves part A)

- [ ] 8. `DefendPlatformType`, `MiningFacilityType`, `SuperWeaponType`, `SiteFacilityType` → entries of their catalogs with stable ids.
- [ ] 9. `ResearchType` → research definition assets.
- [ ] 10. `ShipAbilityId` → ability definition identity on the catalog entry, so a game adds an ability (`ShipAbilitySettings` subclass + `IShipAbility` in its own assembly) without a package edit. `ShipInstaller` tests of six ids → flags on the ability settings.

## Edge Cases

- Order-0 tick order is behaviour → `BattleScopeTickOrderSnapshotTests` (Battle, Survival, Simulation) unchanged after each step; modules register at today's positions.
- A save made with a module on, loaded with it off → refuse with a clear message.
- Part B ids are saved and on the wire → stable id = old enum int; protocol bump when the payload type changes.
- Enemy AI assumes stations, zones and capture sites (53, 33 and 11 files) → with those modules off the AI needs its remaining objectives to be enough to play; check in step 7.

## Verification

- `unity recompile --json`; `Composition`, `GameFlow`, `Economy`, `Capture`, `EnemyAi` categories on user request.
- Dev battle with platforms, mining, superweapons, capture sites, research off → starts, plays, ends; preload key list contains none of their assets.
- User: one normal skirmish (all modules on) plays as before.
