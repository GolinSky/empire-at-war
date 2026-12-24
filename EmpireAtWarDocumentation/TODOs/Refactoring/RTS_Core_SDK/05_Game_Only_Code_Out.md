---
category: Refactoring
status: todo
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

- [ ] 1. Add a `Game` module list to `Tests/Editor/Core/DependencyModules.txt` + rule R8: no other module names a `Game` type. Record the first failure list here; add no exception lines.
- [ ] 2. Extension points the package owns, the game implements: save migration steps (ordered list run by the save loader), dev-battle registration, platform config, game defaults.
- [ ] 3. Move the game-only code to `Assets/Game/` (namespace `EmpireAtWar.Game.*`) through Unity. Move-only commit.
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
