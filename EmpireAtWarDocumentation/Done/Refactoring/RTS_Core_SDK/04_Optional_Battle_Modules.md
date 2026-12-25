---
category: Refactoring
status: done
created: 2026-12-24
tags:
  - sdk
  - composition
  - modules
updated: 2026-12-25
acceptance: passed
completed: 2026-12-25
---
# 04 Optional Modules And Secondary Content

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs → [[Done/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data]].

## Goal

- A new game with only factions, ships, weapons and planets starts a battle: every other feature can be off, and an off feature loads nothing.
- Later (part B): the content of those features becomes data too.

## State (2026-12-25)

- Part A built: `d42d0d234`. Compile 0 errors, 0 warnings. Related tests pass. No battle played with a feature off.
- Part B steps 8 and 9 built (2026-12-25): `a6495b24d` platforms + mining, `758765494` super weapons, `394c06f0a` research. Compile 0 errors. A dump of every row (11 platforms, 4 facilities, 8 site slots, 3 super weapons, 50 faction research rows) is identical before and after.
- Tests on `394c06f0a`, all pass: `Core` 294, `Composition` 56, `GameFlow` 326, `Economy` 192, `Capture` 155, `Abilities` 347, `EnemyAi` 1364, `Ui` 516; plus the 9 changed fixtures of other categories (207). No battle played, no player build.
- Step 10 built (2026-12-25): `588f2f444` ship abilities. Compile 0 errors. A dump of the 28 entries and of the abilities, installed parts and ability roles of every ship and squadron is identical before and after.
- Tests on `588f2f444`, all pass: `Core` 297, `Composition` 56, `Abilities` 347, `GameFlow` 326, `Ships` 815, `Squadrons` 288, `EnemyAi` 1364, `Balance` 79; plus the 7 changed fixtures of other categories (255). No battle played, no player build.
- **Done 2026-12-25.** The user played the current project and confirmed: "i checked - it worked". Acceptance passed; queue lines removed.
- Before that, in review since 2026-12-25: parts A and B are built, the super weapons toggle gap is fixed (`93d1c2bc9`), related tests pass. Only user play checks are left → [[TODOs/User_Acceptance_Queue#RTS Core SDK]].
- Reusable guidance: [[Architecture/Feature_Override_Ladder]] (what a game changes by data); `AGENTS.md` → Feature Tree (`GameFeaturesData`).

## Decision (2026-12-25): keep the flag set, no registries

- Chosen: `BattleFeatures` stays the fixed list of optional parts (code), + `DefendPlatforms` (32), `Research` (64). A game switches parts off in one asset.
- Why: 5 of 7 parts already had a working switch; `FactionRoster` is the one place HUD, AI, saves and hints read, so an empty list there removes buttons, AI rules and purchases together.
- Avoid: module registry, mode registry, per-module installers (old steps 3–5): no caller today. Revisit in plan 08 (feature override).
- Not switches: reinforcement (humans receive ships through it), squadrons (empty rosters and hangar bays = data), tutorial (a mode).

## Decision (2026-12-25): site facility slots stay an enum

- Chosen: `SiteFacilityType` (9 members) is a fixed list of gameplay slots, like `HardPointType`; not converted.
- Why: each member has its own AI and rules path a new row could not get from data. `Mining` = income, center opening, capture announcer, tutorial hint. `BattleAsteroid` = answer to an attacked, lost or opening zone. `QuadLaserSatellite` = wanted type against squadrons, `TurbolaserSatellite` = default pick, `MissileSatellite` / `MassDriverSatellite` = rich-money pick, `RepairSatellite` = one per pad group, unarmed. `None` = the site takes no facility.
- Data part: what a slot builds. Each `CaptureSiteData.facilityCosts` row has `Builds` (`StructureKind`) + `MiningFacility` or `DefendPlatform` id → a game puts its own structure into a slot without code.
- Avoid: numbers without names plus a second role enum: the role list would be the same 9 names.

## Part B: where the data lives

- `DefendPlatformCatalog.platforms` → `DefendPlatformDefinition`: id, key, data and view address, `isProductionBase`, `hasBigExplosionSound`, tooltip text without a purchase row. `basicPlatform` = spawn clearance + first preload. `FactionData.isRepairPlatform` = the platform the AI places beside armed ones.
- `MiningFacilityCatalog.facilities` → `MiningFacilityDefinition`: id, key, addresses, `purchasedAs`, `paysPoolShare`, `miniMapKind`. `basicFacility` as above.
- `SuperWeaponCatalog.superWeapons` → `SuperWeaponDefinition`: id, key, tooltip sentence, damage label. `SuperWeaponProfile`: `hidesHitExplosion`, `aiTargetsShields`. `InterfaceSfxData.superWeapons`: 3 clips per super weapon.
- `ResearchDefinition`: id, key, `rule` (`ResearchRule`: `OrbitalWeapons`, `FieldRepairs`), `isEconomy`, `aiPriority`.
- `ShipAbilityCatalog.definitions`: row key = id, `ShipAbilityDefinition.key`. `ShipAbilitySettings`: `UnitParts` (`AbilityUnitParts`, read once by the ship and squadron factories), `EndsOnCombatOrder`, `EndsOnRetreat`, `VoiceInterruptsChatter`, `GrantedRoles`. Log keys: `ShipAbilityKeys` (battle registration). Editor lookup: `EditorAbilityCatalog`. Old-save ids: `KnownAbilities` + `UnitAbilityMigration` (retired numbers 12–53 are replaced there, no longer in `AbilitySlotSave`).
- Log and request keys: `StructureKeys`, `SuperWeaponKeys` (registered with the battle data), `ResearchKeys` (project start). Editor lookups: `EditorStructureCatalog`, `EditorSuperWeaponCatalog`, `EditorResearchCatalog`.
- Known limit: three HUD icon arrays are indexed by the id: `UnitOrderFeedbackUi.superWeaponIcons`, `LargeResearchTiles.cardIcons` and `statusIcons`. A new super weapon or research line needs a sprite at its id, so ids must stay small and dense.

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
- User check (queue): Battle Simulation in a player build: not checked; it now starts without platforms and mining.
- User check (queue): One battle with platforms, mining, superweapons, capture sites, research off in the asset: starts, plays, ends.
- User check (queue): one normal skirmish plays as before.
- [x] Fixed in `93d1c2bc9` (was a known gap): the super weapons toggle stays visible in the Skirmish and Survival setup when the game switches super weapons off; it then has no effect.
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
- [x] 7. (source-checked and fixed; the play check is in the queue) HUD, AI and economy tolerate an absent module: checked in source and fixed (research button, second station distance); the battle with parts off is still to play.

## Steps, part B: secondary content as data (after plan 10 proves part A)

- [x] 8. `DefendPlatformType`, `MiningFacilityType` (`a6495b24d`), `SuperWeaponType` (`758765494`) → rows of their catalogs with stable id + key; the enums have no named members.
  - `SiteFacilityType` stays an enum (see Decision: site facility slots).
- [x] 9. `ResearchType` → `ResearchDefinition` assets (`394c06f0a`), `Assets/Settings/Data/Factions/Shared/Research/`; each faction research row references one.
- [x] 10. `ShipAbilityId` → number (row key) and text `key` on the `ShipAbilityCatalog` entry (`588f2f444`); the enum has no named members. Tests of single ids → overrides on the `ShipAbilitySettings` type.
  - New entry of an existing kind: one catalog row (free number, new key, settings), its number in the unit's `abilities`, one `ShipSfxData.abilities` row. No code.
  - New kind: `ShipAbilitySettings` subclass + `IShipAbility` in the game's assembly.
  - [x] A new kind no longer stops the Balance window (`64b1ed0b2`): its numbers and switches are listed.

## Edge Cases

- Order-0 tick order is behaviour → `BattleScopeTickOrderSnapshotTests` (Battle, Survival, Simulation) unchanged after each step; modules register at today's positions.
- A save made with a module on, loaded with it off → refuse with a clear message.
- Part B ids are saved and on the wire → stable id = old enum int; protocol bump when the payload type changes.
- Enemy AI assumes stations, zones and capture sites (53, 33 and 11 files) → with those modules off the AI needs its remaining objectives to be enough to play; check in step 7.

## Verification

- `unity recompile --json`; `Composition`, `GameFlow`, `Economy`, `Capture`, `EnemyAi` categories on user request.
- Dev battle with platforms, mining, superweapons, capture sites, research off → starts, plays, ends; preload key list contains none of their assets.
- User: one normal skirmish (all modules on) plays as before.
