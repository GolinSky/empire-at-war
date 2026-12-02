---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 04 Game Flow — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only; no source edits, no tests run. Applies `User decisions (2026-12-02)` and `Decisions after batch 1`. Builds on [[TODOs/Refactoring/Clean_Architecture_Review/01_Foundation]], [[TODOs/Refactoring/Clean_Architecture_Review/02_Composition]], [[TODOs/Refactoring/Clean_Architecture_Review/03_Entity_Core]].

## Scope

- `Entities/Game`, `Entities/CoreGame`, `Entities/Loading`, `Entities/Fade`, `Entities/Menu`, `Services/BattleService`, `Services/Fade`, plus `BaseSystem/IGameCommand.cs` (moved here by plan 01).
- 79 files / 3,519 lines (`Entities/Game` 48 / 1,438; `Services/BattleService` 10 / 1,004; `Entities/CoreGame` 9 / 432; `Entities/Menu` 6 / 355; `Entities/Fade` 2 / 150; `Entities/Loading` 3 / 85; `Services/Fade` 2 / 38; `IGameCommand` 17).
- Method: every file read in full. Reference counts = `grep -rlw <Type>` over `Assets/Scripts`, split prod (outside scope, no Tests/Editor) / tests. Git: commits since 2026-09-01.

## First-pass leads

| Lead | Verdict | Evidence |
|---|---|---|
| Real use cases live here | **Confirmed** | 15 use cases below |
| `GameController : Controller<GameData>, IGameCommand` writes `Time.timeScale`, validates saves, loads scenes | **Confirmed, changed focus** | `GameController.cs:42` timeScale; `:32–38` header/mode/validator checks; `:27,43,49` `LoadScene`. Small (52 lines). Real issues: optional null validator (F4), `MatchRules.Validate` run 3× (F5), 1 of 4 timeScale writers (F8) |
| `SkirmishOrchestrator` owns `BattleState`, speed, time scale | **Changed** | Owns state + speed through `SkirmishStateModel`, but `Time.timeScale` is also written by `GameController:42`, `ClientReplicationReceiver:57`, `HostLeftBattleExit:26`; speed by `BattleRestoreStep:35` (F8). 2 orchestrators: `SkirmishOrchestrator`, `MainMenuOrchestrator` (plan 20) |
| `Entities/Game` mixes domain data, save DTOs, presets, models, 2 HUDs | **Confirmed** | 48 files: definition 13, presets 4, setup saves 4, outcome 8, survival 6, simulation 7, HUD 6 (+2 presenter ifaces), session 2 (`GameController`, `GameData`) |
| `GameMode` compared in 15 files | **Changed** | 22 prod files name a `GameMode.X` value. In scope: 6 definition/preset/save files (legitimate) + 1 runtime check (`PauseMenuRouteUiController:42`). Hidden second mode flag `OutcomeRule` (4 reads) (F6) |
| `Services/BattleService` = mode logic + factories | **Confirmed** | `PlayerFactoryLookup` + `PlayerUnitFactories` are a per-player spawn registry used by 5 features (F21) |
| `IGameCommand` → move here | **Confirmed** | 2 impls (`GameController`, `OnlineHostGameCommand`), 11 prod consumers |

## Inventory

Verdicts: K keep, R rename, M move, S split, D delete. Consumers = prod files outside scope / test files.

### `Entities/Game` — battle definition (menu → battle setup data)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `BattleDefinition` | sealed class | 48 | immutable battle setup: mode, map, players, features, victory, money, survival/simulation setup | 34 / 12 (Composition 6, Networking 4, Saves 3, Repository 3, Analytics 3) | M `Battle/Flow/Definition`; drop `Outcome` (F6); add capability flags |
| `BattleDefinitionBuilder` | sealed class | 29 | mutable builder; `Build()` validates | 0 / 2 (presets only) | M |
| `BattlePlayer` | sealed class | 31 | slot + role + feature mask + production host; role rules (`OwnsStation`, `CanProduce`…) | 15 / 6 | M |
| `PlayerRole` | enum | 11 | Human, AiOpponent, AiAlly, WaveAttacker, SimulationSide | 6 / 6 | M |
| `BattleFeatures` | flags enum | 16 | per-battle feature switches | 11 / 9 (Composition 7) | M |
| `GameMode` | enum | 11 | 4 modes; values stored in saves | 23 / 9 | M |
| `MapSpec` | sealed class | 22 | map type, planet, size, seed | 1 / 0 | M |
| `MapType` | enum | 9 | Full, Survival, Empty | 7 / 3 | M |
| `BattleVictoryCondition` | enum | 8 | fleet vs base | 11 / 18 | M |
| `OutcomeRule` | enum | 9 | Skirmish/Survival/Simulation | 1 / 2 | **D** (F6) |
| `SurvivalSettings` | sealed class | 38 | survival setup inputs | 2 / 9 | M |
| `SimulationSetup` | sealed class | 38 | AI-vs-AI setup, validated | 4 / 6 | M |
| `SimulationFleetEntry` | sealed class | 17 | unit + quantity 1–100 | 2 / 6 | M |
| `SkirmishPreset` | static | 40 | skirmish builder + `NewMapSeed` + `Default()` | 1 / 11 | M |
| `SurvivalPreset` | static | 48 | survival builder, co-op, ally, wave attacker | 3 / 9 | M |
| `SimulationPreset` | static | 24 | simulation builder | 1 / 5 | M |
| `TutorialPreset` | static | 47 | tutorial builder + `Opponent(faction)` | 1 / 1 | M |

### `Entities/Game` — setup saves (save file + network payload)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `BattleSetupSave` | `[Serializable]` | 35 | tagged union per mode; `From`/`Rebuild`/`Supports` | 7 / 5 (Saves 4, Networking 2, Tutorial 1) | M `Platform/Saves` |
| `SkirmishSetupSave` | `[Serializable]` | 36 | skirmish preset inputs | 0 / 1 | M `Platform/Saves` |
| `SurvivalSetupSave` | `[Serializable]` | 40 | survival settings | 0 / 0 | M `Platform/Saves` |
| `PlayerSlotSave` | `[Serializable]` | 32 | `PlayerSlot` fields | 0 / 0 | M `Platform/Saves` |

### `Entities/Game` — session, outcome, mode models, HUD

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `GameController` | class : `Controller<GameData>`, `IGameCommand` | 52 | start/load/exit battle → scene load | 2 / 1 | R `GameFlow`, M `Battle/Flow`, drop base |
| `GameData` | `Data` ScriptableObject + `IModel` | 34 | runtime session holder: `Battle`, `PendingBattleSave`, `PendingLoadError` | 8 / 6 | R `BattleSession` (plain class) (F3) |
| `IGameModelObserver` | interface (in `GameData.cs`) | — | 6 read-throughs of `Battle` | 7 / 2 | **D** (F23) |
| `BattleOutcome` | enum | 10 | None/PlayerVictory/EnemyVictory/Draw | 5 / 8 | M `Flow/Outcome` |
| `BattleResult` | sealed class | 53 | end-of-battle summary, local side | 7 (+7 Editor) / 6 | M `Flow/Outcome` |
| `BattleUnitLoss` | `[Serializable]` | 42 | grouped loss (save + result + network) | 4 / 2 | M `Flow/Outcome` |
| `BattleLossKind` | enum | 11 | loss category | 2 / 2 | M `Flow/Outcome` |
| `BattleVictoryModel` | `Model`, `IBattleOutcomeRule` | 134 | last-team-standing rule, observed bases | 5 / 4 | M `Flow/Outcome`; rename optional (Open q 7) |
| `IBattleOutcomeRule` | interface | 11 | mode outcome strategy | 4 / 1 | K (3 impls), M |
| `PlayerBattleState` | readonly struct | 30 | rule input per player | 0 / 5 | M `Flow/Outcome` |
| `BattleDuration` | internal static | 15 | `H:MM:SS` text | 2 (EndGameUi, CoreGameUi) + `SimulationHudUi` | M `Ui/Hud` (only UI uses it) |
| `SurvivalModel` | sealed class | 63 | wave index, phase, preparation timer | 14 / 8 | M `Flow/Survival` |
| `SurvivalPhase` | enum | 4 | phase | 7 / 4 | M `Flow/Survival` |
| `SurvivalOutcomeRule` | `IBattleOutcomeRule` | 29 | lose when every human station fell | 1 / 3 | M `Flow/Survival` (F16) |
| `SurvivalWaveData` | `Data` SO | 20 | timers, co-op scaling | 2 / 0 | M `Flow/Survival` |
| `SurvivalWaveEntry` | `[Serializable]` | 25 | unit + quantity | 2 (Tutorial) / 0 | M `Flow/Survival` |
| `SimulationModel` | sealed class | 32 | sim timer, counts, result | 4 / 1 | M `Flow/Simulation` |
| `SimulationResult` | sealed class | 17 | sim outcome stats | 0 / 0 | M `Flow/Simulation` |
| `SimulationOutcomeRule` | `IBattleOutcomeRule` | 13 | reads `SimulationModel.Result` | 1 / 0 | M `Flow/Simulation` |
| `SimulationDraft` | sealed class | 32 | setup screen draft (mutable) | 3 / 1 | M `Ui/Menu` with `SimulationSetupUiController` (plan 20) |
| `ISimulationLauncher` | interface | 8 | launch a setup | 5 / 0; 2 impls (`SimulationMenuLauncher`, `SimulationBattleLauncher`) | K, M `Flow/Simulation` |
| `ISimulationSetupPause` | interface | 8 | pause battle while setup open | 3 / 0; 1 impl | K or fold (Open q 8) |
| `SimulationHudUi` / `SimulationHudUiController` / `ISimulationHudPresenter` | MVP | 66 / 30 / 10 | AI-vs-AI HUD | registration only | M `Ui/Hud` |
| `SurvivalHudUi` / `SurvivalHudUiController` / `ISurvivalHudPresenter` | MVP | 59 / 37 / 4 | wave HUD | registration only | M `Ui/Hud` |

### `Entities/CoreGame` (namespace `EmpireAtWar.Controllers.Game`)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `SkirmishOrchestrator` | class | 224 | startup run, state/speed transitions, time scale, menu pause, restart/exit, simulation restart hooks | 2 / 2 + 3 concrete users in sim | R `BattleFlow`, M `Battle/Flow` |
| `ISkirmishFlow` | interface | 11 | pause, speed, exit for HUD | 1 (`CoreGameUiController`) / 0 | R `IBattleFlow` (boundary Ui → Flow) |
| `SkirmishStateModel` | class | 21 | `ReplayNotifier` of `BattleState` + `GameSpeed` | 17 / 15 concrete; `INotifier<BattleState>` 26 prod files | R `BattleStateModel` |
| `BattleState`, `GameSpeed` | enums | 11, 8 | battle lifecycle, speed | 39 / 22, 5 / 6 | M |
| `SkirmishFlowSubscriptions` | class | 36 | subscribes orchestrator to pause menu + result | 1 / 1 | **D** (F12) |
| `BattleStartupSequence` | class | 103 | ordered async startup (14 deps) | 1 / 0 | K name, M |
| `IBattleStartupSequence` | interface | 11 | test seam | 0 / 2 | K (test double, like plan 01 `ISlowTickService`) |
| `IBattleRevealStep` | interface | 7 | startup plugin | impl `FogOfWarSystem` | K |

### `Entities/Loading`, `Entities/Fade`, `Services/Fade`, `Entities/Menu`

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `LoadingUi` / `LoadingUiController` | MVP | 24 / 43 | loading spinner + online recovery status | registration | M `Ui/Menu` |
| `SceneActivationFlow` | `ITickable` | 18 | activates the loaded scene from Loading scope | registration | M `Platform/Scenes`, R `LoadingSceneActivator` ("Flow" reserved) |
| `FadeUi` | `BaseUi` | 114 | DOTween cover/fade | 3 / 2 | M `Ui/Base` |
| `FadeUiController` | `UiController` | 36 | lazy `CreateUi<FadeUi>` | 2 / 1 | M `Ui/Base`; implements `IFadeService` |
| `FadeService` | class | 21 | forwards 3 calls to `FadeUiController` | registration only | **D** (F10) |
| `IFadeService` | interface | 17 | startup port | 1 consumer (`BattleStartupSequence`) | K, M `Battle/Flow` (port owned by policy, D2) |
| `PauseMenuRouteUiController` | `UiController` | 224 | battle pause menu presenter + `IUserStateNotifier` | 1 / 1 | R `PauseMenuUiController`, M `Ui/Hud` |
| `PauseMenuUi` / `IPauseMenuPresenter` | MVP | 93 / 14 | view + presenter port | 2 / 5 | M `Ui/Hud` |
| `IPauseMenuRoute` | empty interface | 8 | marker | 0 / 0 | **D** (F11) |
| `IUserStateNotifier`, `UserNotifierState` | interface, enum | 6, 10 | menu → flow/analytics events | 1 (`MatchAnalyticsTracker`) / 1 | **D** if Open q 2 accepted (F12) |

### `Services/BattleService` (namespace `EmpireAtWar.Services.Battle`) + `IGameCommand`

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `BattleVictoryService` | `IService`, `INotifier<BattleResult>`, `ITickable` | 225 | collects per-player state, runs rule, publishes `BattleResult` once | 1 / 3; 7 result observers | M `Flow/Outcome`; drop `IService` + `Id` (plan 01) |
| `BattleLossTracker` | class, `IBattleSaveSource` | 166 | loss counts for report, save, rejoining client | 4 (Networking 3) / 1 | M `Flow/Outcome` |
| `IBattleSurvivalSource` | interface | 7 | extra unit counts (capture sites) | 2 / 1 | K, M `Flow/Outcome` |
| `SurvivalWaveComposer` | class | 72 | wave from faction roster | 1 / 1 | M `Flow/Survival` |
| `SurvivalWaveDirector` | `ITickable` | 145 | spawn + order waves, complete wave, lose | 2 / 1 | M `Flow/Survival` |
| `SimulationDirector` | `ITickable` | 137 | spawn fleets, targeting, advance, restart | 2 / 2 | M `Flow/Simulation` |
| `SimulationTargeting` | class | 90 | nearest-enemy / attack-move orders | 1 / 1 | M `Flow/Simulation` |
| `SimulationResetService` | class | 67 | clears 15 services + rebuilds players | 1 / 0 | M + change (F1, F2) |
| `PlayerFactoryLookup` / `PlayerUnitFactories` | class / record | 67 / 28 | per-owner unit factories | 5 / 2 | M `Battle/Players` (F21, Open q 4) |
| `IGameCommand` (`BaseSystem`) | interface | 17 | start/load/exit | 11 / 2 | R `IGameFlow`, M `Battle/Flow` |

## Use cases

| Use case | Actor | Input | Output | Classes |
|---|---|---|---|---|
| UC1 Start battle | Player (menu); online host/client | `BattleDefinition` from a preset | session set, Battle scene loads | route controllers / `SimulationMenuLauncher` / `OnlineMatchService` → `IGameCommand.StartBattle` → `GameController` → `MatchRules.Validate` → `ISceneService.LoadScene` |
| UC2 Load saved battle | Player (load browser) | `BattleSave` | validated definition + pending save; scene loads | `LoadGameRouteUiController` → `GameController.LoadBattle` → `BattleSetupSave.Rebuild` → `BattleSaveValidator` |
| UC3 Build definition | Player via menu, save, network | preset inputs | validated immutable `BattleDefinition` | `*Preset`, `BattleDefinitionBuilder`, `MatchRules` |
| UC4 Battle startup | System (scene load) | definition, pending save, session | stations/restore done, fog revealed, cover lifted, `Running` | `SkirmishOrchestrator.Initialize` → `BattleStartupSequence` (`IBattleMapLoader`, `ShotPoolPrewarmer`, `BattleRestoreStep`, station spawners, squadron prewarm, `IBattleRevealStep`, `IBattleStartGate`, `IFadeService`) |
| UC5 Pause / resume | Player (HUD, pause menu) | toggle / menu open | `Paused`/`Running`, timeScale 0 / 1 / 4; online: menu never pauses | `CoreGameUiController` → `ISkirmishFlow`; `PauseMenuRouteUiController` → `UserNotifierState.InMenu` → orchestrator |
| UC6 Speed | Player | toggle | `GameSpeed.Fast` = 4× | `ToggleSpeedUp` |
| UC7 Restart battle | Player; online host only | same definition | battle reloads (online: every PC) | pause menu → `RestartBattle` → orchestrator → `IGameCommand.StartBattle` (`OnlineHostGameCommand` → `RestartMatch`) |
| UC8 Exit battle | Player; host left; startup failure | — | Main menu scene | pause menu / `HostLeftBattleExit` / startup catch → `GameController.ExitGame` |
| UC9 Evaluate outcome | System, each tick while `Running` | ship/base/reserve counts | one `BattleResult`, state `Ended` | `BattleVictoryService` + `IBattleOutcomeRule` (3 impls) → 7 observers |
| UC10 Track losses | System | entity destroyed | grouped losses for report, save, rejoin | `BattleLossTracker` |
| UC11 Survival waves | System (host) + Player ("start wave now") | phase, attacker roster | attackers spawned and sent at first living human station; win after 5 | `SurvivalWaveDirector`, `SurvivalWaveComposer`, `SurvivalWaveData`, `SurvivalModel`, `SurvivalHudUiController`, `SurvivalOutcomeRule` |
| UC12 Simulation run | Designer / tester | `SimulationSetup` | fleets spawn, auto-target, result on wipe or time limit | `SimulationDirector`, `SimulationTargeting`, `SimulationModel`, `SimulationOutcomeRule`, `SimulationHudUiController` |
| UC13 Simulation restart in scene | Designer / tester | new setup | all battle services cleared, players rebuilt, `Running` | `SimulationBattleLauncher` → `SimulationDirector.RestartAsync` → orchestrator `Begin/CompleteSimulationRestart` + `SimulationResetService` |
| UC14 Loading screen | System | async scene load | activation; online recovery text | `SceneActivationFlow`, `LoadingUiController` |
| UC15 Fade cover | System | startup | covered before first frame, fade out at end | `FadeService` → `FadeUiController` → `FadeUi` |

## Contracts

### Exposed

| Contract | Consumers (prod) | Check |
|---|---|---|
| `IGameCommand` | MainMenu 4 (Skirmish/Survival/Tutorial routes, `SimulationMenuLauncher`), Saves 2 (`LoadGameRouteUiController`, `BattleSaveActions`), Networking 3 (`OnlineMatchService`, `HostLeftBattleExit`, `OnlineHostGameCommand` impl), `SkirmishOrchestrator` | OK. Online decorator wraps concrete `GameController` (fine: same feature pair) |
| `BattleDefinition` | 34 files | plain (C4 check below) |
| `GameData` / `IGameModelObserver` | 8 / 7 files | session state + projection; see F3, F23 |
| `INotifier<BattleState>` (`SkirmishStateModel`) | 26 files; concrete model 17 | read side OK; writers: orchestrator + `BattleRestoreStep.SetSpeed` (`internal` = public in one assembly) |
| `INotifier<BattleResult>` (`BattleVictoryService`) | `SkirmishFlowSubscriptions`, `CoreGameUiController`, `EndGameUiController`, `MatchAnalyticsTracker`, `FactionAnnouncementService`, `BattleOutcomeNotifier`, `ReinforcementService` | OK; replays final result to late observers |
| `ISkirmishFlow` | `CoreGameUiController` | OK; rename |
| `IBattleRevealStep` | impl `FogOfWarSystem` | correct D2 plugin |
| `IBattleOutcomeRule` | impls in Flow; registered by `SkirmishMode`, `SurvivalMode`, `SimulationMode`, `TutorialMode` | correct strategy |
| `IBattleSurvivalSource` | impl in `Services/CaptureSites` | correct D2 plugin |
| `ISimulationLauncher`, `ISimulationSetupPause` | `SimulationSetupUiController` | both impls live in `Entities/MainMenu/Simulation`; battle impl depends on Flow concretes (F20) |
| `IUserStateNotifier` | `SkirmishFlowSubscriptions`, `MatchAnalyticsTracker` | indirection (F12) |
| `PlayerFactoryLookup` | `SimulationDirector`, `SurvivalWaveDirector`, `UnitSaveService`, `ReplicaEntitySpawner`, `TutorialDirector` | concrete factories (plan 02 Open q 6) |
| `BattleLossTracker` | 3 Networking files (rejoin merge) | concrete; OK inside battle |

### Consumed

| Contract | Owner | Used by | Check |
|---|---|---|---|
| `ISceneService` | plan 02 | `GameController`, `LoadingUiController`, `SceneActivationFlow` | OK |
| `IMatchSession`, `IPlayerRoster`, `IPlayerRegistry`, `ILocalPlayer` | plan 03 | startup, victory, pause menu, survival HUD | OK |
| `IBattleStartGate` | `Services/Networking` (3 impls incl. offline `ImmediateBattleStartGate`) | `BattleStartupSequence` | **D2 inverted wrong**: policy consumes a port declared by the network detail (F9) |
| `BattleRestoreStep`, `BattleSaveValidator`, `BattleSave` | plan 18 | startup, `GameController`, `IGameCommand.LoadBattle` | concrete; Flow → Platform/Saves allowed by tree rules |
| `ShotPoolPrewarmer`, `IAssetService` | plan 07, 01 | startup | concrete; acceptable |
| `IEntityLocator` + 6 facades (`IUnitTypeFacade`, `IStructureSaveFacade`, `IStationLevelFacade`, `IUnitOrderObserverFacade`, `IEntityTransformFacade`, `IAbilityFacingFacade`) | plan 03 | victory, losses, directors, targeting | C4-compliant inside battle |
| `IMapModelObserver.SizeRange` | plan 14 | `SimulationDirector:61` writes `SetValue` | observer mutated (F18) |
| `MapLayoutView` (legacy View) | plan 14 | `SimulationDirector` | concrete MonoBehaviour |
| 15 concrete battle services | plans 07, 08, 11, 15 | `SimulationResetService` | F1 |
| `PlayerScopeBootstrap` | plan 02 | `SimulationResetService` | F2 |
| `CoreGameUiController.SetMode` | plan 19 | both mode HUD controllers | concrete; inside `Ui/Hud` OK |
| `ISimulationRoute` | plan 20 | `SimulationHudUiController` | HUD → menu screen; OK inside `Ui` |

### C4 plain-data check (data leaving the battle)

| Boundary | Type | Plain? | Exceptions |
|---|---|---|---|
| Menu → battle | `BattleDefinition`, `BattlePlayer`, `PlayerSlot`, `MapSpec`, `SurvivalSettings`, `SimulationSetup`, `SimulationFleetEntry` | **Yes**: ids, enums, primitives, `UnitTypeId` struct; immutable; no live refs | carries rules (`BattlePlayer.CanProduce/OwnsStation/HasDirectCombatAi`, ctor feature masking, `GetProductionHost`). Accept: definition rules, not behaviour on live objects |
| Save file | `BattleSetupSave`, `SkirmishSetupSave`, `SurvivalSetupSave`, `PlayerSlotSave`, `BattleUnitLoss` | **Yes** (`JsonUtility`, ints/enums) | `From()`/`Rebuild()` mappers live on the DTO and call presets → DTO depends on Flow. Accept (mapper next to its format) |
| Network | `BattleSetupSave` JSON in `OnlineMatchService:566,837`; `BattleUnitLoss` for rejoin | **Yes** | Simulation + Tutorial are offline only (`Supports` refuses them) |
| Telemetry / results | `BattleResult` → analytics, end screen, Editor simulator | **Yes** | — |
| D1 leak | `EnemyAiDifficulty` (`Entities.EnemyFaction.Models`) in `PlayerSlotSave`, `SurvivalSetupSave`, `SurvivalSettings`, 3 presets | — | Flow + Saves name an EnemyAi type; same root as plan 03 F11 (`PlayerSlot`) → move enum to `Battle/Players` |

## Findings

| # | Rule | File | Evidence |
|---|---|---|---|
| F1 | S1, C2 (CCP) | `Services/BattleService/SimulationResetService.cs:37–64` | 17 concrete ctor deps (pools, abilities, repair, intel, victory). 5 of its 9 commits since Sept came from other actors: muzzle blast VFX, cinematic explosion VFX, repair feature, harmonic bomb, unit factories. Each new battle-wide pool edits simulation code |
| F2 | X5 | `SimulationResetService.cs:56,63` | calls `PlayerScopeBootstrap.Dispose()` / `Initialize()` by hand (confirms plan 02 #4) |
| F3 | dead data, X3 | `Entities/Game/GameData.cs`, `Settings/Data/Models/Game/GameData.asset` | `Data` ScriptableObject with **0 serialized fields**; the asset holds only a stale `models: []`. `ProjectScope:67,74,166` preloads, `Instantiate`s and destroys it to hold 3 runtime properties |
| F4 | fail-fast (AGENTS) | `GameController.cs:15,38` | `BattleSaveValidator saveValidator = null` + `if (_saveValidator != null)`. Production always registers it (`ProjectScope:108`); the default exists for `GameControllerTests` (3 of 4 ctor calls) |
| F5 | duplicated rule | `BattleDefinitionBuilder.cs:25`, `GameController.cs:23,35` | `MatchRules.Validate` runs on `Build()` and again in `StartBattle` and `LoadBattle` (after `Rebuild()` → `Build()`). Only the builder constructs `BattleDefinition` in production (1 `new BattleDefinition(` site) |
| F6 | S3, A3 | `Entities/Game/OutcomeRule.cs` | second mode flag. Read only as "is simulation": `SkirmishOrchestrator:146,155`, `MatchRules:14,33`. `OutcomeRule.Survival` is set, never read. Outcome strategy is chosen by `IBattleMode` registration, not by this enum |
| F7 | S3 | `Entities/Menu/PauseMenuRouteUiController.cs:42` | `Ended && _battle.Mode == GameMode.BattleSimulation`; same capability as `EndGameUiController:53`, `CoreGameUiController:275,339` (no end screen, no duration) |
| F8 | S1, single writer | `SkirmishOrchestrator.cs:98,139,211–219`; `GameController.cs:42`; `ClientReplicationReceiver.cs:57`; `HostLeftBattleExit.cs:26`; `BattleRestoreStep.cs:35` | 4 classes write `Time.timeScale`, 2 write speed. Likely, not verified: an online client follows host time scale while its `BattleState` stays `Running` → pause labels can disagree |
| F9 | D2, P3 | `Services/Networking/IBattleStartGate.cs` | startup (policy) consumes a port declared in Networking; offline impl `ImmediateBattleStartGate` also lives there |
| F10 | dead code | `Services/Fade/FadeService.cs`; `MainMenuScope.cs:39–42` | wrapper forwards 3 calls unchanged. Main menu registers `FadeUiController` + `FadeService` with no consumer (only `BattleStartupSequence` uses `IFadeService`) |
| F11 | C6, dead | `Entities/Menu/IPauseMenuRoute.cs` | empty marker, 0 consumers; no `IUiRoute` list is resolved in production |
| F12 | indirection | `Entities/Menu/UserNotifierState.cs`, `IUserStateNotifier.cs`, `Entities/CoreGame/SkirmishFlowSubscriptions.cs` | menu reports Restart / Exit / InMenu as an enum event; flow decodes it. Subscriptions class was added in commit `c0520d8cd` (Zenject `LazyInject` cycle). Since `SkirmishStateModel` split out, the cycle is likely gone (not verified). Presenter keeps its own observer list and `Debug.LogError`s duplicate adds |
| F13 | naming, F7/F8 (main) | `Entities/CoreGame/*`, `IPauseMenuPresenter.ExitSkirmish` | `Skirmish*` names mean "any battle" (4 modes use them). Namespaces: `EmpireAtWar.Controllers.Game` (9 files), `EmpireAtWar.Commands.Game`, `EmpireAtWar.Services.Battle` in folder `BattleService`. Folder `Entities/Menu` = battle pause menu |
| F14 | dead base types | `GameController.cs:9`, `GameData.cs:22`, `BattleVictoryService.cs:19,42` | `Controller<GameData>`, `IModel`, `IService` + `Id` — all deleted by plan 01 decision |
| F15 | dead using | `SkirmishFlowSubscriptions`, `SceneActivationFlow`, `FadeUiController`, `PauseMenuRouteUiController` | `using VContainer;` with no VContainer type (plan 02 #2 list) |
| F16 | A3 true duplicate, CQS | `SurvivalWaveDirector.cs:88`, `SurvivalOutcomeRule.cs:24` | both decide "defenders lose when no human station lives" and call `_model.Lose()`. `Evaluate` (a query) mutates the model. Director is not ticked on online clients (`SurvivalMode` registers it `AsSelf` only) → the rule may be the client path (not verified) |
| F17 | duplicated constant | `SurvivalHudUi.cs:36` | `"WAVE {wave}/5"` repeats `SurvivalModel.WAVE_COUNT` |
| F18 | read-only contract mutated | `SimulationDirector.cs:61` | `_map.SizeRange.SetValue(...)` through `IMapModelObserver` → plan 14 |
| F19 | intent hidden | `SimulationDirector.cs:67`; `SimulationBattleLauncher` Pause/Resume | toggle API used to reach an absolute state (`if (fast != wanted) ToggleSpeedUp()`) |
| F20 | wrong folder | `Entities/MainMenu/Simulation/SimulationBattleLauncher.cs` | battle-only class (registered in `SimulationMode`) depends on `SimulationDirector`, `SkirmishOrchestrator`, `SkirmishStateModel` → plan 20 |
| F21 | wrong folder | `Services/BattleService/PlayerFactoryLookup.cs`, `PlayerUnitFactories.cs` | per-owner spawn registry for Survival, Simulation, Saves, Networking, Tutorial; not flow |
| F22 | D1 | 6 files (C4 table) | definition/saves name `EnemyAiDifficulty` |
| F23 | duplicate access | `GameData.cs:11–19` | `IGameModelObserver` re-exposes 6 `Battle` fields. 6 of 7 consumers are battle-scope where `BattleDefinition` is registered (`SkirmishScope:139`). Only `MusicService` (ProjectScope) needs cross-scene access |
| F24 | S1 hotspot (accepted) | `BattleStartupSequence.cs` | 14 deps; 14 commits since Sept from network, save, perf, fog actors. It is the use case that orders entities (P6); keep explicit, no step framework |
| F25 | minor | `BattleVictoryService.cs:139–157` | two ship counts: `IShipService.Ships` (result) and `IEntityLocator` + `IsShip()` (survival). Same meaning, two sources |

### `GameMode` special cases in scope → capability

| Check | Kind | Absorbed by |
|---|---|---|
| `PauseMenuRouteUiController:42` | runtime UI | `BattleDefinition.IsPlayerMatch` (false → no end screen, menu stays after end). Same flag serves `EndGameUiController`, `CoreGameUiController` (plan 19) and plan 02's 9 composition checks |
| `SkirmishOrchestrator:146,155` (`OutcomeRule`) | guard | drop guard or `Mode == BattleSimulation`; only `SimulationDirector` calls these |
| `MatchRules:14,33` (`OutcomeRule`) | definition validation | `Mode == BattleSimulation` inside `BattleDefinitionRules` — legitimate place |
| `BattleSetupSave.Supports/From/Rebuild` | save format per mode | keep switch (tagged union). Expose `BattleDefinition.IsSaveable` for `BattleSaveActions.IsSupported` and the `TutorialMode` comment |
| `GameController.LoadBattle:36` | save validation | keep |
| presets / builder | mode definition | keep |
| `BattleResult.Mode` → `EndGameUi` | data | keep data; UI branches owned by plan 19 |

- Runtime code cannot see `IBattleMode` (composition only). Capability flags must sit on `BattleDefinition`, computed by one `switch` on `Mode`. Allowed `GameMode` switches then: `BattleModes` (composition) + `BattleDefinition` (data) + `BattleSetupSave` (format).

### SRP + Common Closure (C8)

| Group | Actors | Commits since Sept | One change stays inside? | Verdict |
|---|---|---|---|---|
| Battle flow: orchestrator + state model + subscriptions + startup | player (pause/speed), online, saves, perf | 44 (startup 14, orchestrator 12) | mostly: startup changes stay in `BattleStartupSequence` | keep; startup = accepted hotspot (F24) |
| Game navigation: `GameController` + `GameData` + `IGameCommand` | session/scene flow | 9 | yes | rename + `BattleSession` |
| Setup: definition + builder + presets + setup saves | mode designer | 9 | **no**: Tutorial (2026-11-10) touched `GameMode`, preset, `BattleSetupSave`, `BattleModes`, + runtime checks elsewhere | capability flags (S3) |
| Outcome: victory service + model + loss tracker + result | rules designer, results UI, online, fog | 28 | yes: report changes touch `BattleResult` + tracker (response model) | keep |
| Survival: model, rule, director, composer, data, HUD, preset, save | survival designer, online sync | 13 | yes (+ Networking replicated state) | keep together in `Flow/Survival` |
| Simulation: model, rule, director, targeting, reset, HUD, launchers | designer/tester | 20 | **no**: VFX, abilities, repair edit `SimulationResetService` | F1 fix |
| Pause menu | player UX, online, saves | 11 (folder 23) | yes | keep |
| Fade, Loading | UI / platform | 4, 6 | yes | keep |

## Proposal

### Target tree

```
Battle/Flow/                    EmpireAtWar.Battle.Flow
  IGameFlow, GameFlow, OnlineHostGameFlow? (plan 17 decides), BattleSession
  IBattleFlow, BattleFlow, BattleStateModel, BattleState, GameSpeed
  IBattleStartupSequence, BattleStartupSequence, IBattleRevealStep, IBattleStartGate, ImmediateBattleStartGate, IFadeService
  IBattleResettable (new), IPlayerScopes (plan 02)
  Startup/      BattleAssetPreload, BattleAssetWarmup (plan 02)
  Definition/   BattleDefinition, BattleDefinitionBuilder, BattleDefinitionRules (plan 03), BattlePlayer, PlayerRole,
                BattleFeatures, GameMode, MapSpec, MapType, BattleVictoryCondition, SurvivalSettings, SimulationSetup,
                SimulationFleetEntry, SkirmishPreset, SurvivalPreset, SimulationPreset, TutorialPreset
  Outcome/      IBattleOutcomeRule, BattleVictoryModel, BattleVictoryService, BattleLossTracker, BattleResult,
                BattleOutcome, BattleUnitLoss, BattleLossKind, PlayerBattleState, IBattleSurvivalSource
  Survival/     SurvivalModel, SurvivalPhase, SurvivalOutcomeRule, SurvivalWaveData, SurvivalWaveEntry, SurvivalWaveComposer, SurvivalWaveDirector
  Simulation/   SimulationModel, SimulationResult, SimulationOutcomeRule, SimulationDirector, SimulationTargeting,
                SimulationResetService, ISimulationLauncher, ISimulationSetupPause, SimulationBattleLauncher (from MainMenu)
Battle/Players/   PlayerFactoryLookup, PlayerUnitFactories (Open q 4)
Platform/Saves/   BattleSetupSave, SkirmishSetupSave, SurvivalSetupSave, PlayerSlotSave
Platform/Scenes/  LoadingSceneActivator (ex SceneActivationFlow)
Ui/Base/          FadeUi, FadeUiController (: IFadeService)
Ui/Hud/           PauseMenuUi, PauseMenuUiController, IPauseMenuPresenter, SimulationHudUi(+Controller, ISimulationHudPresenter),
                  SurvivalHudUi(+Controller, ISurvivalHudPresenter), BattleDuration
Ui/Menu/          LoadingUi, LoadingUiController, SimulationDraft (with SimulationSetupUiController, plan 20)
```

- `Battle/Flow` ≈ 60 files → sub-folders justified (approved rule: only when large).
- Namespaces = folder: `EmpireAtWar.Battle.Flow` (one namespace for all `Battle/Flow` sub-folders keeps `using` lines short), `EmpireAtWar.Platform.Saves`, `EmpireAtWar.Ui.Hud`, `EmpireAtWar.Ui.Base`, `EmpireAtWar.Ui.Menu`.

### Vocabulary (one word per role)

| Word | Meaning | Members |
|---|---|---|
| `Flow` | owns a lifecycle's state transitions | `GameFlow` (scenes/session), `BattleFlow` (battle state, pause, speed, time scale) |
| `Sequence` | ordered async steps run once | `BattleStartupSequence` |
| `Director` | per-mode runtime driver that spawns and orders units | `SurvivalWaveDirector`, `SimulationDirector`, `TutorialDirector` (existing) |
| `Rule` / `Model` | pure decision / pure state | `IBattleOutcomeRule` impls, `SurvivalModel`, `SimulationModel` |
| `Service` | battle-wide logic for many callers (AGENTS) | `BattleVictoryService` |
| drop | `Orchestrator`, `Controller` (non-UI), `Skirmish*` meaning "battle" | `Skirmish` prefix only for the Skirmish mode |

### Rename map

| Old | New |
|---|---|
| `IGameCommand` (`EmpireAtWar.Commands.Game`) | `IGameFlow` |
| `GameController` | `GameFlow` |
| `OnlineHostGameCommand` | `OnlineHostGameFlow` (plan 17) |
| `GameData` (SO) | `BattleSession` (plain class) |
| `SkirmishOrchestrator` | `BattleFlow` |
| `ISkirmishFlow` | `IBattleFlow` |
| `SkirmishStateModel` | `BattleStateModel` |
| `ExitSkirmish()` (flow, `IPauseMenuPresenter`) | `ExitBattle()` |
| `PauseMenuRouteUiController` | `PauseMenuUiController` |
| `SceneActivationFlow` | `LoadingSceneActivator` |
| `MatchRules.Validate` | `BattleDefinitionRules.Validate` (plan 03) |
| `MainMenuOrchestrator` | `MainMenuFlow` (plan 20, vocabulary only) |

### Changes (actor named)

1. **`BattleSession`** (session/scene flow): plain class `{ BattleDefinition Battle; BattleSave PendingSave; string PendingLoadError }` registered in `ProjectScope`. Delete `GameData.asset`, its Addressables entry, preload, `Instantiate`/`Destroy`. `MusicService` reads `BattleSession.Battle`; 6 battle-scope users of `IGameModelObserver` take `BattleDefinition`. **Disagrees with plan 02** ("keep the copy").
2. **`GameFlow`**: no base class; validator required (F4); no `MatchRules.Validate` (builder already did, F5); resets `Time.timeScale = 1` on every scene change (`StartBattle`, `LoadBattle`, `ExitGame`) → remove the copies in `BattleFlow` restart/exit and `HostLeftBattleExit`.
3. **`BattleFlow`** single in-battle writer of time scale and speed: add `SetSpeed(GameSpeed)`, `SetPaused(bool)` (absolute) for `SimulationDirector`, `SimulationBattleLauncher`, `BattleRestoreStep`; online client sets the host scale through `BattleFlow` (plan 17 decides API) (F8, F19).
4. **Pause menu → flow direct** (player UX): `PauseMenuUiController` calls `IBattleFlow.SetMenuOpen(bool)`, `Restart()`, `ExitBattle()`. `BattleFlow` subscribes to `INotifier<BattleResult>` in its own `Initialize`. `MatchAnalyticsTracker` listens to a flow event. Delete `UserNotifierState`, `IUserStateNotifier`, `SkirmishFlowSubscriptions` (Open q 2).
5. **Capabilities on `BattleDefinition`** (mode designer): `IsPlayerMatch`, `IsSaveable`; delete `OutcomeRule` + `BattleDefinition.Outcome` (F6, F7).
6. **`IBattleResettable { void ResetForSimulation(); }`** (simulation tester vs feature teams): each pool/ability/repair service implements it and registers `.AsImplementedInterfaces()`; `SimulationResetService` iterates `IReadOnlyList<IBattleResettable>` + `IPlayerScopes.Rebuild()` (plan 02). New VFX pools stop editing simulation code. C6: 15 impls.
7. **Fade**: `FadeUiController : IFadeService`; delete `FadeService` and `Services/Fade`; delete main-menu fade registrations (F10).
8. **Ports to Flow**: `IBattleStartGate` + `ImmediateBattleStartGate` → `Battle/Flow`; Host/Client gates stay in Networking (F9).
9. **Survival defeat, one owner** (survival designer): `SurvivalOutcomeRule` only reports `_model.Phase`; the director (or a small host+client `SurvivalDefeatCheck`) calls `Lose()` (Open q 6). HUD reads `SurvivalModel.WAVE_COUNT` (F17).
10. Delete: `IPauseMenuRoute`, `IGameModelObserver`, `OutcomeRule`, `FadeService`, unused `using VContainer` ×4, `IService`/`Id` on `BattleVictoryService`, `Controller<GameData>` base, `IModel` on `GameData`.

### Interfaces

| Interface | Action | Why (C6) |
|---|---|---|
| `IGameFlow` | K, R, M | 2 impls, feature boundary (menu, saves, network) |
| `IBattleFlow` | K, R; add `SetSpeed`, `SetPaused`, `SetMenuOpen`, `Restart` | boundary Ui → Flow |
| `IBattleStartupSequence` | K | test double in `SkirmishOrchestratorTests` |
| `IBattleRevealStep`, `IBattleSurvivalSource`, `IBattleOutcomeRule`, `ISimulationLauncher` | K | plugins / 2+ impls |
| `IFadeService`, `IBattleStartGate` | K, M to Flow | ports owned by policy (D2) |
| `IPauseMenuPresenter`, `ISimulationHudPresenter`, `ISurvivalHudPresenter` | K | AGENTS UI MVP |
| `ISimulationSetupPause` | K or fold | Open q 8 |
| `IBattleResettable`, `IPlayerScopes` | add | 15 impls; plan 02 |
| `IPauseMenuRoute`, `IUserStateNotifier`, `IGameModelObserver` | D | dead / indirection / duplicate |

### Affected tests (do not run; categories `GameFlow`, `Ui`, `BattleInput`, `Simulation`, `Composition`)

- `GameFlow`: `GameControllerTests`, `SkirmishOrchestratorTests`, `BattleDefinitionTests`, `BattleSetupSaveTests`, `BattleSaveServiceTests`, `BattleSaveRepositoryTests`, `BattleVictoryModelTests`, `BattleVictoryServiceTests`, `MatchSessionTests`, `OnlineBattleLifetimeTests`, `SkirmishModelTests`, `SurvivalCoopTests`, `SurvivalGameplayTests`, `PlayerSaveTests`.
- `Simulation`: `SimulationGameplayTests`. `Ui`: `FadeUiControllerTests`, `LoadingUiIsolationTests`, `SurvivalUiPrefabTests`, `EndGameUiLifecycleTests`, `UiCanvasArchitectureTests`, `MainMenuUiControllerLifecycleTests`, `HeroUiControllerLifecycleTests`, `MiniMapCombatAlertTests`, `ShipDestroyFlowTests`.
- `BattleInput`: `ModalRouteInputTests` (uses `OutcomeRule`), `PauseMenuUiPrefabTests`, `InputLockServiceTests`, `ControlGroupAssignmentFlowTests`, `BattleInputPrefabTests`, `PlayerCommandSinkTests`, `TacticalMarkerRegistryTests`, `UnitActionsPresenterTests`.
- `Core`/`Composition`: `RealEntityCompositionTests`, `BattleAssetPreloaderTests`, `SerializedReferenceTests`. Others naming scope types: `SuperWeaponTests`, `FactionAnnouncementTests`, `MenuFactionAudioTests`, `SuperWeaponAudioTests`, `EconomyTuningTests`, `EnemyDecisionSchedulingTests`, `EnemyProductionDecisionModelTests`, `EnemyUnitCommanderTests`, `BattleMapLoaderHazardTests`, `MapLayoutGeneratorTests`, `NetworkTickReplicationTests`, `TacticalMarkerNetworkingTests`, `BattleSimulator/*` (3).
- Reflection (`BindingFlags.NonPublic`, break on private renames): `BattleVictoryModelTests`, `BattleVictoryServiceTests`, `OnlineBattleLifetimeTests`, `PlayerSaveTests`, `SimulationGameplayTests`, `LoadingUiIsolationTests` → convert to public API when touched (C7).

## Risks

- `GameMode` and save DTO field names are persisted (`JsonUtility`); class/namespace moves are safe, field renames are not. `GameMode` values must never be renumbered.
- MonoBehaviour moves (`FadeUi`, `PauseMenuUi`, `LoadingUi`, `SimulationHudUi`, `SurvivalHudUi`) and SO moves (`SurvivalWaveData`) must keep `.meta` GUIDs (move through Unity).
- `GameData.asset` removal touches Addressables group `Model`, `ProjectScope` preload, `SceneService` (`_projectScope.GameData`), 2 optional `GameData = null` menu injections (plan 20).
- Deleting `SkirmishFlowSubscriptions` may expose a DI cycle → verify with `RealEntityCompositionTests` before removal.
- Time-scale centralisation changes online pause behaviour; needs an online playtest by the user.
- `IBattleResettable` adds one method to ~15 services in 5 plans; order of clears may matter (`_players.Dispose()` sits mid-list today).

## Open questions

1. `GameData` → plain `BattleSession` and delete the asset? (disagrees with plan 02 answer to `ProjectScope:74`)
2. Pause menu calls `IBattleFlow` directly and the `UserNotifierState` event chain is deleted?
3. Mode capabilities as `BattleDefinition` flags (`IsPlayerMatch`, `IsSaveable`) — the variant plan 02 offered as alternative — accepted?
4. `PlayerFactoryLookup`: move to `Battle/Players`, or merge into `IPlayerRegistry` (already per-player station spawners + squadron prewarmers)?
5. `SimulationResetService` → `IBattleResettable` list registered by each feature?
6. Survival defeat: which class owns `Lose()` on host and client?
7. Keep `BattleVictoryModel` / `BattleVictoryService` names, or `EliminationOutcomeRule` / `BattleOutcomeService`?
8. Fold `ISimulationSetupPause` into `ISimulationLauncher` (menu impl does nothing on pause)?

## todo answers

- `BaseSystem/IGameCommand.cs:10` — "`todo: review is it good name for this interface ?`" → No. It is the game navigation port (start, load, exit), not a command object. Rename `IGameFlow`, impl `GameFlow`, move to `Battle/Flow`; drop 3 unused usings. Agrees with plan 01.
- `ProjectScope.cs:74` (plan 02 owns; `GameData` is this module) — "`todo:why GameData instantiated here`" → the copy only stops runtime state writing into an asset that holds no designer data. Replace with a plain `BattleSession` created in `ProjectScope`; the `Instantiate`, preload and `Destroy` go away (F3).
- No other `todo` in scope (`grep -i todo` → 1 hit).

## Not verified

- Reference counts use `grep -w` on type names, not Serena; property names equal to type names (`GameData.GameMode`) can inflate counts slightly.
- DI cycle status after removing `SkirmishFlowSubscriptions` (F12).
- Online client `BattleState` vs host time scale mismatch (F8).
- Survival `Lose()` client path (F16).
- `IPauseMenuRoute` unused: text search only; no reflection-based route discovery checked.
- Whether `SurvivalWaveEntry` still needs `[Serializable]`.
- UML diagram not generated (needs the Unity Editor). No tests run.
