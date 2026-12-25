---
category: Refactoring
status: in-progress
created: 2026-12-24
tags:
  - sdk
  - package
  - boundary
---
# 05 Game-Only Code Out

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs plans 01–04 (they remove most literals; the compiler finds the rest).

## Goal

- Package code names nothing that belongs to Empire at War. Proof: dependency rule R8 with 0 exceptions, before any file moves.

## Game-only code (stays in Empire at War)

| Code | Why |
|---|---|
| `Platform/Saves/HangarStockMigration`, per-ship tables in `BattleSaveValidator` (~lines 321–460) | this game's save history |
| `Economy/Saves/ShipRequestRestore` (Rebellion + QuasarFire) | same |
| `Composition/DevBattles` (11) | scripted dev battles with named units |
| `Editor/AloImport` (23), `Editor/ShipIconGenerator`, nebula/noise/hazard builders, `Editor/CaptureSites` builders, `ShipEngineGlowSetup` material table | this game's art pipeline |
| Tutorial script content: `Guided/TutorialDirector` scripting, hint assets | this game's tutorial |
| `Tools/` (ALO, Blender, planet textures, rebalance, dock shop, Jenkins, launcher) | repo tooling |

## Hardcoded values to turn into data

- Defaults: `SkirmishPreset`, `SimulationDraft` (Republic vs Separatist), `SkirmishModel:21`, `SkirmishUi:337` (Coruscant, Kamino), `TutorialPreset`, `EndGameLossCatalog:54`, `AutoPowerCombatSnapshot.cs:131` (`CorellianCorvette` as reference hull) → one game defaults asset.
- `SteamPlatform`: `GAME_KEY = "empire-at-war"`, App ID `480` → platform config asset.
- `EnemyAiDifficultyProfile` numbers → data asset.
- `UnitLabels`, `FactionDisplayNames` → names on definitions.
- `LineupRules.MAX_TEAM_COLORS` must match `ShipLitInput.hlsl` → keep, document in the package README.

## Steps

- [x] 1. `Game` module (= `Assets/Game`) + rule R8 in `DependencyDirectionTests`: 0 violations, 0 new exceptions (rule code run through a script 2026-12-25; the fixture itself not run). R8 reads IL: inlined constants (`KnownShips.X`) are invisible to it until the package has its own asmdef.
- [ ] 2. Extension points the package owns, the game implements.
  - [x] `GameInstaller` (ScriptableObject on `ProjectScope`): `InstallProject`, `InstallMainMenu`, `InstallBattle`, `SendsAnalytics`. Game asset: `Settings/Data/Battles/EmpireAtWarInstaller`.
  - [x] `ISaveMigrationStep` run by `SaveMigrationSteps` in `Order`: ability slots, hangar stock, seller of a retired ship. Game steps: `Assets/Game/Saves`.
  - [x] Game defaults: `GameDefaultsData`.
  - [ ] Platform config (`SteamPlatform` game key, App ID).
- [x] 3. Moved to `Assets/Game/`: `DevBattles`, `Saves`, `Content` (`Known*`), `Editor` (ALO import, ship icons, squadron view prefabs, planet map previews). Spec `Tools/Refactor/specs/60_game_folder.txt`.
  - Not moved: nebula/noise/hazard builders, `Editor/CaptureSites`, `ShipEngineGlowSetup` material table, tutorial script.
- [ ] 4. Replace the hardcoded values with the assets above. One behaviour-neutral commit per group.
- [ ] 5. Editor tools: literal `"Assets/…"` paths in package tools (`Editor/Ship`, `Editor/Squadron`, `Editor/Balance`, hardpoint window) → one project settings asset. Dead paths (`NoiseTextureGenerator`, `VolumetricNebulaGenerator` → `Assets/Graphics`) reported to the user, not fixed here.
- [ ] 6. Tests: fixtures that read shipped content (~198 of 487) are game tests; logic fixtures (~289) are package tests. Tag them now (attribute or folder), move in plan 06.

## Edge Cases

- A migration extension point runs in a fixed order → `[LifecycleOrder]`-style explicit order, not registration order.
- `CheatService`/`CheatView` name content → dev tool; keep in the package only if it reads catalogs, else move.
- Step 3 moves types named in data (`[SerializeReference]`, class-name addresses) → check with the rename-safety tests before the move.

## Verification

- `unity recompile --json`; `DependencyDirectionTests` (R8 = 0); `Core`, `GameFlow` categories on user request.
- User: load an old save (migrations still run); start a dev battle.
