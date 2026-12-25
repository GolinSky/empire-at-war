---
category: Refactoring
status: in-progress
created: 2026-12-24
updated: 2026-12-25
tags:
  - sdk
  - package
  - architecture
  - reuse
---
# RTS Core SDK

Evidence and counts → [[TODOs/Refactoring/RTS_Core_SDK - Research]]. Small plans → `Done/Refactoring/RTS_Core_SDK/` (01–04, 06) and `TODOs/Refactoring/RTS_Core_SDK/` (05, 07–11).

## Goal

- Install the package in an empty Unity project → build a new RTS by adding content only.
- Content a new game adds: factions, ships, squadrons, weapon types, weapons, damage matrix, planets (level design).
- No package edit per game. No templates, no starter project (user, 2026-12-24).

## Target flow (new game)

1. Empty Unity project → add the package by git URL + the listed third-party packages.
2. `RTS Core → Setup Project`: layers, Addressables groups, build scenes, input, empty catalogs.
3. `Create → RTS → Faction | Ship | Squadron | Weapon Type | Weapon | Damage Type | Planet`.
4. `RTS Core → Validate Content` → Play.

## Decision

- **D1 Two layers.** Package = all gameplay code + shared prefabs, shaders, scenes. Game = content assets + project settings. (User: no templates ship.)
  - Consequence: the package is ~2,400 runtime files, not thin by size. "Thin" = holds no content and needs no per-game edit.
  - It keeps changing while Empire at War develops (EnemyAi: 225 commits in 30 days). A new game pins a version.
- **D2 Content identity = definition assets.** No content enum in the package for units, factions, weapons, weapon types, damage types, planets.
- **D3 Fixed genre rules stay code** (same for every game): `ShipClass` (12 size classes, 231 literal uses in 76 files), `HardPointType`, calibers, mounts, shot kinds (bolt, missile, beam, ion pulse), map archetype kinds (7), order types. Display names are data.
- **D4 One runtime assembly `RtsCore`** (+ `RtsCore.Editor`). Why: Combat ↔ Health ↔ Entities are one cycle; module direction stays enforced by `DependencyDirectionTests`. Avoid: many small asmdefs now.
- **D5 Source of truth stays in this repo** at `Assets/RtsCore/` (same `?path=` pattern as `ScriptUtilities`). A publish script mirrors the folder to the package repo at tagged versions. Why: daily work on Empire at War edits package code; two repos for one change is friction.
- **D6 Features are optional modules.** Platforms, mining, superweapons, capture sites, research, reinforcement, tutorial can be off for a game.
- **D7 Different behaviour for one game** → data and extension points first; else copy the feature folder out of the package into the game and register the copy (plan 08). Nothing ships as a template.
- **D8 Private package.** Vendor code and art it uses (Mirror, DOTween, MPUIKit, UI pack) are installed by each game; setup lists what is missing. Star Wars content never enters the package.

```mermaid
graph TD
    G1["Empire at War: content + game-only code (migrations, dev battles, ALO import)"] --> P
    G2["New game: content only"] --> P
    P["Package rts-core: Core, Composition, Battle, Platform, Ui, Tutorial, editor tools, shared prefabs"] --> D["VContainer, Addressables, Burst, Mirror, DOTween, script-utils"]
```

## Universal vs specific

| Package (code, same for every game) | Game (content, data only) |
|---|---|
| Entities, combat, health, hardpoints, shields, abilities library, orders, navigation, vision | Factions: roster, station, colors, music, voices, AI fleet jobs |
| Map generation: 7 archetype kinds, hazards, capture sites, zones | Ships, squadrons, stations: data + view prefab + icon + wreck |
| Economy, production, research, reinforcement, enemy AI | Weapon types (families), weapons, damage types, damage matrix |
| Networking, saves, audio/input/camera/settings services | Planets: prefab, archetype, biome, preview, seed |
| HUD, menus, tutorial framework, UI base | Balance values, tooltips text, display names |
| Editor tools: hardpoint placement, bakers, balance, simulator, validator | Art, audio, VFX skins |
| Size classes, hardpoint types, shot kinds, order types | Game-only code: save migrations, dev battles, importers |

## Blocking today (verified 2026-12-24)

- Content enums with literal uses in production code: `ShipType` 96 values (55 uses / 9 files), `SquadronType` 46 (7 / 7), `FactionType` 5 (27 / 11), `PlanetType` 57 (12 / 7), `WeaponType` ~156 (3 / 3), `WeaponFamily` 15 (14 / 5), `DamageType` 18 (13 / 11).
- Addresses built from enum names: `<ShipType>ShipView`, `<SquadronType>SquadronData|View`, `<Faction>SpaceStationView`.
- `BattleAssetPreload` loads every platform, mining and superweapon asset for every battle.
- 0 runtime asmdefs; game-only code (save migrations, dev battles, importers, defaults like Coruscant/Kamino) sits among package code.

## Small plans

| # | Plan | Depends on | Done when |
|---|---|---|---|
| 01 | [[Done/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data\|Units and factions as data]] | – | New faction, ship, squadron = assets only |
| 02 | [[Done/Refactoring/RTS_Core_SDK/02_Weapons_And_Damage_As_Data\|Weapons, weapon types, damage matrix as data]] | – | New weapon type, weapon, damage type, matrix row = assets only |
| 03 | [[Done/Refactoring/RTS_Core_SDK/03_Planets_As_Data\|Planets as data]] | – | New planet = 1 asset + 1 prefab; existing maps unchanged |
| 04 | [[Done/Refactoring/RTS_Core_SDK/04_Optional_Battle_Modules\|Optional modules and secondary content]] | 01 | A battle runs with platforms, mining, superweapons, capture sites off and unloaded |
| 05 | [[TODOs/Refactoring/RTS_Core_SDK/05_Game_Only_Code_Out\|Game-only code out]] | 01–04 | Package set names no game-only type (rule R8, 0 exceptions) |
| 06 | [[Done/Refactoring/RTS_Core_SDK/06_Package_Layout_And_Assembly\|Package layout and assembly]] | 05 | `RtsCore` compiles alone; Empire at War plays unchanged |
| 07 | [[TODOs/Refactoring/RTS_Core_SDK/07_Project_Setup_And_Validator\|Project setup, create commands, validator]] | 06 | Empty project + package → setup → validator green |
| 08 | [[TODOs/Refactoring/RTS_Core_SDK/08_Feature_Override\|Feature override]] | 04, 06 | One feature replaced in a game without a package edit |
| 09 | [[TODOs/Refactoring/RTS_Core_SDK/09_Publish_And_Versioning\|Publish and versioning]] | 06 | Tagged package repo; a project installs it by git URL |
| 10 | [[TODOs/Refactoring/RTS_Core_SDK/10_Proof_Project\|Proof project]] | 07, 09 | New faction, 2 ships, weapon type, weapon, matrix row, 2 planets → one skirmish, 0 package edits |
| 11 | [[TODOs/Refactoring/RTS_Core_SDK/11_Space_RTS_Target_Project\|Space RTS target project]] | phase 1: –; phase 2: 07 | `F:\Private\space-rts` has rules, MCP, vault, ship guidance; first Blender ship; then package + one battle map |

- Order: 01, 02, 03 in parallel → 04 → 05 → 06 → 07 → 09 → 10; 08 after 06.
- 01–04 are plain improvements to Empire at War; each can ship alone.

## Rules for every plan

- One commit = move/rename only, or one behaviour change (`AGENTS.md` → Change Safety).
- Hot paths keep layout, schedule site and call frequency; definitions are resolved to ints/flags at registration, never read per shot.
- Saves and wire: every definition carries a stable id. Empire at War seeds it from the old enum int (and enum name for `UnitRequest.Id`) → old saves keep loading.
- Wire-visible changes → `OnlineMatchService.LOBBY_PROTOCOL_VERSION` + app version bump.
- `DependencyExceptions.txt` only shrinks.
- Tests assert wiring (definition ↔ data ↔ prefab), never tuned values.

## Edge Cases

- `[SerializeReference]` data stores namespace + `asm: Assembly-CSharp` (28 entries in `ShipAbilityCatalog.asset`) → plan 06 migrates with `[MovedFrom]`, once.
- Mirror id = `typeof(T).FullName` hash (`Assets/Plugins/Mirror/Core/NetworkMessages.cs:27`) → namespace rename changes ids; assembly move alone does not.
- UPM `package.json` cannot declare git dependencies → each game's `manifest.json` lists VContainer, script-utils, BurstTriangulator; Mirror/DOTween/MPUIKit come from their own installers. Recheck the UPM rule in the Unity manual in plan 06.
- Shared prefabs reference vendor art by GUID → the new project needs the same vendor imports, or re-skins those prefabs through `AssetMappingData` (plan 08).
- A new size class, hardpoint type, shot kind or archetype kind = package code change, by design (D3).

## Route for plans 04–10 (2026-12-25)

User 2026-12-25: "complete the plan, I will check in the end". Open questions 1–5 answered with the cheapest reversible option; the user can overturn each.

- Q1: namespace stays `EmpireAtWar` → no Mirror id change, no protocol bump.
- Q2: package id `com.golinsky.rts-core`; published copy = local git repo. No remote is created or pushed without the user.
- Q3: 12 size classes stay fixed. Q4: networking stays in the one assembly. Q5: hand-made levels dropped.
- **D5 changed: no move to `Assets/RtsCore/`.** Scripts stay in `Assets/Scripts`; asmdefs are added in place; game-only code moves to `Assets/Game/`; the publish script assembles the package from a folder list (GUIDs kept through `.meta`).
  - Why: a ~2,700-file move changes every path in rules, tools and tests while other sessions work in the repo; the assembly boundary gives the same guarantee.
  - Standard = package source in one folder. Revisit after plan 10.
- Order: 04 toggle gap → 05 → 06 (asmdefs) → 09 (publish script) → 07 (setup first) → 10 → 08 → 04 part B.
- Tests: related categories once at the end of each plan. Commit per step on a clean compile.

## State (2026-12-25, end of the in-repo run)

| Plan | State | Left |
|---|---|---|
| 01, 02, 03 | **Done** 2026-12-25 | user confirmed in the current project ("i checked - it worked") |
| 04 | **Done** 2026-12-25 | same confirmation; parts A and B built, capture site facility kinds stay code |
| 05 | active | `SteamPlatform` game key and app id, `EnemyAiDifficultyProfile` numbers, `UnitLabels`, editor path literals; user: old save, dev battle |
| 06 | **Done** 2026-12-25 | same confirmation |
| 07 | active | validator `8a73d16a6` and create commands `521188794` built; setup command, `Ship From Model`, package docs need a consumer project |
| 08 | active | documented in [[Architecture/Feature_Override_Ladder]]; module copy and module swap not built (no caller) |
| 09 | active | build tool `2c8354ce9` → `F:\Private\rts-core` 0.1.0; pre-publish check, tagging, upgrade guide left |
| 10 | blocked | needs a consumer project; the user's target project is off limits until he asks |
| 11 | todo | plan only; on hold by the user |

- Package outside this project (read from the target's own notes 2026-12-25, not run by this session): the user's target project has package 0.1.0 installed on Unity `6000.7.1f1`, compiles, and runs menu → battle with a test corvette. Its copy is the 12:37 build plus two patches → it lacks the validator, the create commands and platforms, mining, super weapons, research and abilities as data. Its gap list (22 items) = the fix list for this repo: `TODOs/Tooling/Package_Gaps` in the target vault.
- Next for this repo: rebuild the package; fix the gap list (ship tools that load from `Assets/…`, asteroids and shield materials missing from the shared set, capture site and relay prefabs with missing models, squadron needed for an empty station bay, FSR3 on `6000.7`).

## Follow-ups found in the run (2026-12-25)

- `ScriptUtilities` assembly names (`ScriptUtils.Zenject` → `ScriptUtils.Math`, `ScriptsUtils.Layer` typo): another repo, needs the user's request (was 06 step 0).
- Create commands give out "highest id + 1": deleting the newest entry frees its number again → store a next-id counter on each catalog.
- New units from the create commands start with zero stats and price 0 and are in the roster at once.
- HUD icon arrays indexed by id: `UnitOrderFeedbackUi.superWeaponIcons`, `LargeResearchTiles.cardIcons` / `statusIcons` → move the sprite onto the catalog row.
- Closed lists a game cannot extend: `IHintCondition` (`HintConditionFactory` switch), `IBattleMode` (`GameMode` + `BattleModes.Create`), player-scope services (no game hook).
- Ability tooltip and `UnitCombatProfileCatalog` special-case known ability kinds → a game's own damage ability shows no damage and gets no combat rating.
- Validator: a faction without voice, announcer or music rows is a warning, but those lookups throw at runtime → error or fallback.
- `CaptureSiteEditorTool` does not fill the new "builds" fields when it creates a capture site asset from scratch.
- Package size 800 MB, 560 MB = 15 baked nebula textures → split optional art.
- 46 content references from shared prefabs and scenes (list in the plan 09 build report) → target-owned scenes and startup prefab, assigned by the setup command.
- Broken old tool scripts: `Tools/Blender/Xyston/BuildXyston.cs` (does not compile), Recalcitrant scripts (name a removed ability).

## Follow-ups from plans 01–03 (optional)

Not needed for "content = assets only". No owner plan yet; each is one small change.

- Hangar bays (`HangarBay.squadronType`, 54 `ShipData` + station bays) hold the squadron number → definition reference (was 01 U2c-2). The Inspector picker already shows names.
- `ShipSfxData` maps keyed by unit, weapon or family number → references (was 01 U2c-3, 02 step 6). The asset hangs on the battle scene → load it by address first.
- Faction-keyed tables → fields on `FactionDefinition`, one per commit, audio last (was 01 F7): `stationIcons`, `secondStationWrapper`, `levelWrecks`, `hangarBays`, `stationRadii`, `battleMusicData`, `voices`, `factionAnnouncers`, `factionColors`, `factionDamageScales`, `MatchupRules` icons, `FleetJobsData.faction`, `TutorialFactionUnits.faction`. Until then a new faction adds one row per table.
- `TooltipMatchupRow` has 4 icon slots (was 01 F8) → check with a sixth faction.
- Rename the typed-number types (`ShipType`, `SquadronType`, `FactionType`, `PlanetType`, `WeaponType`, `WeaponFamily`, `DamageType`) to id-style names: one Serena rename each.
- ~110 finished `Tools/Blender/*` one-off scripts name deleted unit registries; a rerun fails.

## Open questions (user)

1. Root namespace: rename `EmpireAtWar` → `RtsCore` in plan 06 (recommended; costs one protocol bump and one `[SerializeReference]` migration), or keep `EmpireAtWar` inside the package?
2. Package id and repo. Proposed: `com.golinsky.rts-core`, own private repo fed by the publish script.
3. D3: are the 12 fixed size classes acceptable for the next game, with only names changed?
4. D8: must a new game be able to drop networking (no Mirror/Steam install)? If yes, plan 06 adds a second assembly `RtsCore.Networking`.
5. Hand-made levels are dropped (planets + generated maps only). Confirm.
6. `WeaponDefinition.faction` and `scope` have values but no runtime reader: keep or delete? (from plans 01 and 02)
7. `zoneOwner` telemetry rows print `Republic` for the default faction value: keep, or print `None`? (from plan 01)

## Verification

- Per plan: `unity recompile --json` 0 errors; `DependencyDirectionTests`; the plan's categories only on user request.
- Whole SDK: plan 10.

## Progress

- 2026-12-24: plan 01 started; 9 commits (`8d0b939f8` … `4881faadb`), state and next steps in [[Done/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data#State (2026-12-25, done)]]. Short route N1–N8 finished the same day (`cfaaa3683` … `4ac6ee4e9`); all 19 test categories ran, 5 older `Health` prefab failures not from this plan; user play check open.
- 2026-12-24: plan 03 built (`125ed0260`): planet = definition asset + prefab + catalog row + gallery row. 171 generated layouts identical. Tests pass after `c07272478`; play check open.
- 2026-12-24: plan 02 built (`8fee10ef8`): weapon, family, damage type = one row each in the two existing tables (not separate assets). 153 weapon profiles and 18 damage rows identical. Tests pass after `c07272478`; play check open.
- 2026-12-25: plan 04 part A built (`d42d0d234`): one asset switches super weapons, capture sites, mining, economy, fog, platforms and research off for a whole game; platforms and mining are then not loaded. Module and mode registries dropped (no caller; revisit in plan 08). Related tests pass; battle with parts off not played. Part B waits for plan 10.
- 2026-12-25: plans 01, 02, 03 → `Review/Refactoring/RTS_Core_SDK/` (code complete, tests pass, only user play checks left → [[TODOs/User_Acceptance_Queue#RTS Core SDK]]). Plan 04 stays active: part B not built, super weapons toggle gap, parts-off battle not played; its 7 test fixtures pass.
- 2026-12-25: plan 08 documented → [[Architecture/Feature_Override_Ladder]]; data, prefab and extension types work today, module copy not built (no caller).
- Next: plan 05 (game-only code out).
- Lesson for plans 02 and 03 (same kind of work): prefer "keep the enum type as a typed number, delete members, add a catalog picker" over replacing the type in every file; decide it before the first step.

## History

- 2026-12-24 morning: first version proposed a thin package (~150–190 files) + copied templates + starter project.
- 2026-12-24: user rejected templates → package holds all gameplay code; games add content. Dropped: seam cuts for a thin core, UI base split, starter project, template exports, hand-made levels.

## Files

- [[TODOs/Refactoring/RTS_Core_SDK - Research]] — survey 2026-12-24 (5 Opus 5.6 agents, reviewed against source).
- [[TODOs/Refactoring/Faction_Scalability]] — owner of unit and faction definitions (plan 01).
- [[TODOs/Refactoring/Clean_Architecture_Review]] — feature tree and dependency test this plan builds on.
- [[Architecture/PROJECT_ORGANIZATION]], [[Architecture/Map_Generation]], [[Architecture/Map_Archetypes]].
