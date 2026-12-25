---
category: Refactoring
status: in-progress
created: 2026-12-24
tags:
  - sdk
  - composition
  - modules
updated: 2026-12-25
---
# 04 Optional Modules And Secondary Content

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs → [[Review/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data]].

## Goal

- A new game with only factions, ships, weapons and planets starts a battle: every other feature can be off, and an off feature loads nothing.
- Later (part B): the content of those features becomes data too.

## State (2026-12-25)

- Part A built: `d42d0d234`. Compile 0 errors, 0 warnings. Related tests pass. No battle played with a feature off.
- Part B not started; waits for plan 10.
- Stays active, not in Review (2026-12-25): part B not built, the super weapons toggle gap and the parts-off battle below. Play checks are listed in [[TODOs/User_Acceptance_Queue#RTS Core SDK]].

## Decision (2026-12-25): keep the flag set, no registries

- Chosen: `BattleFeatures` stays the fixed list of optional parts (code), + `DefendPlatforms` (32), `Research` (64). A game switches parts off in one asset.
- Why: 5 of 7 parts already had a working switch; `FactionRoster` is the one place HUD, AI, saves and hints read, so an empty list there removes buttons, AI rules and purchases together.
- Avoid: module registry, mode registry, per-module installers (old steps 3–5): no caller today. Revisit in plan 08 (feature override).
- Not switches: reinforcement (humans receive ships through it), squadrons (empty rosters and hangar bays = data), tutorial (a mode).

## Implementation

- `GameFeaturesData` (`Assets/Settings/Data/Battles/GameFeaturesData.asset`, all on) ← `ProjectScope.gameFeatures` → `BattleSession.GameFeatures`.
- `BattleDefinition.LimitedTo(features)` is applied in `GameFlow.StartBattle`, `GameFlow.LoadBattle` (before the save check), `BattleAssetPreloader.Request` and at project start.
- `BattleAssetPreload`: mining and platform data, views, wrecks, placement previews load only with their feature; shot pools too. `BattlePreloadKey` holds `DefendPlatforms | MiningSites`; a super weapons toggle does not reload assets.
- Catalog tables always load (small; a game without the feature ships them empty).
- `BattleDefinition.HasCaptureSites` = capture sites + mining + platforms (players build both on a site). Used by `BattleMapLoader` and `BattleSaveValidator`.
- `StructureSpawnClearance` keeps at least 47 units without platforms: the second station is placed by the same rule.
- No research lines → the research button is hidden; the station level card stays on the unit panel.
- Side effect: Battle Simulation (`BattleFeatures.None`) no longer loads platforms and mining.

## Open

- [x] Tests on `d42d0d234` (2026-12-25), all pass: `GameFlow` 324, `Core` 249 (loading session's run); `FactionRosterTests` 13, `EnemyStructurePlacementServiceTests` 38, `BattleScopeTickOrderSnapshotTests` 3, `RealEntityCompositionTests` 53. Full `Economy`, `Capture`, `EnemyAi` categories not run.
- [x] Loading tour, build `20261225-014831-d42d0d234` (loading session, 2 tours of 2 battles per scenario): normal skirmish unchanged. First battle 715–717 ms Small, 1,084–1,108 ms Worst (before 714 / 1,103); later battles 527–549 / 907–932 (before 535 / 919). Blocking loads as before: 7 small ones during the start (4–6 ms total), 0 after the reveal.
- [ ] Battle Simulation in a player build: not checked; it now starts without platforms and mining.
- [ ] One battle with platforms, mining, superweapons, capture sites, research off in the asset: starts, plays, ends.
- [ ] User: one normal skirmish plays as before.
- [ ] Known gap: the super weapons toggle stays visible in the Skirmish and Survival setup when the game switches super weapons off; it then has no effect.
- A new feature flag must also be switched on in the asset; `GameFlowTests.ProjectScope_HasAGameFeaturesAsset_ThatKeepsEveryFeatureOn` fails otherwise.

## Facts (verified 2026-12-24, before the change)

- `Battle/Flow/Startup/BattleAssetPreload.cs`: loads 16+ catalogs for every battle, data for every `DefendPlatformType`, 3 hardcoded mining types, `ShipType.CR70 or ShipType.Providence`.
- `BattleModules` is built inline with 4 modules keyed by the closed `BattleFeatures` enum (SuperWeapons, CaptureSites, MiningSites, Economy, Fog).
- `BattleModes.Create` switches on `GameMode` (Skirmish, Survival, BattleSimulation, Tutorial); `GameMode` is named in 23 prod files and is a save-folder name.
- `BattleScope` has ~30 serialized fields for specific features. `EntityRegistrations` names `DefendPlatformType.Xq6`, `CommonMiner`.
- Secondary content enums (literal uses / files): `DefendPlatformType` 11 values (30 / 11), `MiningFacilityType` 4 (16 / 7), `SuperWeaponType` 3 (18 / 5), `ResearchType` 10 (11 / 6), `ShipAbilityId` 29 (77 / 9), `SiteFacilityType` 9.
- Catalogs from Faction Scalability Phase 1 exist: `DefendPlatformCatalog`, `MiningFacilityCatalog`, `SuperWeaponCatalog`.

## Steps, part A: modules

- [x] 1. Every optional part has a switch (platforms and research added). Changed: a flag + roster gate, not a new `IBattleModule` each.
- [x] 2. `BattleAssetPreload` loads structures by feature. The ship list (`CR70`, `Providence`) already became `ShipDefinition.PreloadView` in plan 01.
- Dropped 3. `BattleFeatures` enum → registered modules (see Decision).
- Dropped 4. `BattleModes.Create` switch → mode registry (see Decision).
- Dropped 5. `BattleScope` feature fields → module installers (see Decision).
- [x] 6. Game-level asset `GameFeaturesData` (default: all).
- [ ] 7. HUD, AI and economy tolerate an absent module: checked in source and fixed (research button, second station distance); the battle with parts off is still to play.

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
