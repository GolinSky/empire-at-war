---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 20 Main Menu and Tutorial — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only; no source edits, no tests run. Every file in scope read 2026-12-02. Counts: whole-word grep (Serena not used). Rule IDs → [[Rules/CLEAN_ARCHITECTURE_RULES]].

## Scope

- `Entities/MainMenu` (94 files: Main, Play, SinglePlayer, Skirmish, Survival, Simulation, Online, ServerBrowser, Settings, Tutorial), `Entities/TutorialUi` (13), `Services/Tutorial` (87).
- 194 files / 11.8 k lines. Inventory → [[TODOs/Refactoring/Clean_Architecture_Review/20_Menu_Tutorial - Inventory]].

## First-pass leads (verdicts)

| Lead | Verdict | Evidence |
|---|---|---|
| Menu depends inward; 21 refs from Battle UI and Map back into it | **Changed** | Menu → Battle is data only (`FactionType`, `PlanetType`, `MapSize`, presets, `EnemyAiDifficulty`). Back-refs: HUD 5 files (`SimulationHudUiController` → `ISimulationRoute`; `PauseMenuRouteUiController` → `ISettingsRoute`; `FactionUi`, `ReinforcementUi`, `ShipAbilityBarUi` → `TutorialAnchor`/`TutorialAnchorId`), popups 4 (`PlanetSelectionPopup*` → `ISkirmishModelObserver`/`ISkirmishPresenter`; `SteamInvitePopup*` → `SteamInviteView`/`SteamInvitePresenter`), Platform 1 (`OnlineMatchService` → `SkirmishModel`), composition 7. **Map: 0** |
| `BaseSystem/Ui → Entities/MainMenu` via `UiPlacement` | **Confirmed** | `UiPlacement.cs:15–32,78–104`: 9 menu namespaces + `Entities.TutorialUi`; maps 10 scope views. Fix owner: plan 19 |
| Lobby controllers do file IO (D5, D8) | **Changed** | No file IO. Both call `JsonUtility` on the lobby setup wire format (`OnlineSkirmishLobbyUiController:251,275`; `OnlineSurvivalLobbyUiController:188,203`) and name wire type `LobbySlotEditMessage` (`:281`) |
| `SettingsRouteUiController` 453 lines, 4 `Debug.Log` | **Changed** | 452 lines; the 4 are `Debug.LogException` in `async void` catch blocks (`:95,101,237,243`). Real issues → F9 |
| `SkirmishUi` 413 | **Confirmed** | 412; holds screen rules and text (F3) |
| Menu names concrete `OnlineMatchService`, static `GraphicsUpscalerSupport`, `IHintProgressRepository` | **Confirmed** | `OnlineMatchService`: 5 controllers + `SteamPopupService`. `GraphicsUpscalerSupport`: `SettingsRouteUiController:61,75`, `SettingsDraftEditor:56–57`. Repository: `SettingsRouteUiController:305` (`ResetHints`) |
| `MainMenuOrchestrator`: second `Orchestrator` | **Confirmed, keep name** | It is the menu scene's entry point (decision batch 2). Third class: `Editor/RenderAuditOrchestrator` (static tool, not an entry point) → synthesis/plan 22 |
| Hints inject `IObjectResolver` (X5) | **Confirmed** | 6 `TryResolve`: `HintConditionFactory:95–99` (`IBuildQueueCancelObserver`, `IReinforcementPanelObserver`, `IEconomyModelObserver`, `ICaptureSiteDirectory`, battle `SurvivalModel`), `HintStates:43` (`ICaptureSiteBuildSelection`), `HintTargets:43` (`ICaptureSiteDirectory`) |
| Tutorial `Kind` is a shared domain enum | **Refuted** (batch 3) | nested `GameTimeHintCondition.Kind`, `ReserveHintCondition.Kind` |
| `HintService` 430; tutorial reaches Entity Core | **Confirmed** | 429 lines, one actor (F12). Tutorial uses `IEntityLocator` + 5 facades through `IEntity` (allowed shape) |
| `HintCheatPresenter` in runtime tree | **Confirmed** | registered only when the cheat panel exists (`HintRegistrations:14`); move with cheats (plan 11) |

## Menu structure

### Route system

- **Contract:** `IUiRoute { Open(); Close(); }` (`BaseSystem/Ui/Navigation`). One empty sub-interface per screen: `IPlayRoute`, `ISinglePlayerRoute`, `ISkirmishRoute`, `IOnlineRoute`, `IServerBrowserRoute`, `ISettingsRoute`, `ITutorialRoute`, `ILoadGameRoute` (Saves). `ISurvivalRoute` and `ISimulationRoute` repeat the members **without** deriving `IUiRoute`. Nothing resolves `IUiRoute` itself.
- **Registration:** every route controller is a singleton in `MainMenuScope` (`.AsImplementedInterfaces().AsSelf()`). Parents receive child route interfaces by constructor → a static tree:

```text
MainMenuOrchestrator → MainMenuUiController ─┬→ ISettingsRoute
                                              └→ IPlayRoute ─┬→ ISinglePlayerRoute ─┬→ ISkirmishRoute
                                                             │                      ├→ ISurvivalRoute
                                                             │                      └→ ILoadGameRoute
                                                             ├→ IOnlineRoute ─┬→ IServerBrowserRoute
                                                             │                └→ IOnline{Skirmish,Survival}LobbyScreen (by LobbyMode)
                                                             ├→ ISimulationRoute
                                                             └→ ITutorialRoute → TutorialSetupHintsController
```

- **Navigate:** `Open()` creates the view once (`CreateUi<T>`), `Show()`, `Focus()`. A child draws on top of its parent; screens stay alive when hidden. No back stack: order = creation order + `UiCancelRouter` focus list. Online screens force order with `transform.SetAsLastSibling()` in 4 places (`OnlineRouteUiController:69`, `ServerBrowserRouteUiController:55`, both lobbies `:120/:100`).
- **Cancel:** Escape → `UiCancelRouter.Dispatch` → popup layer → newest focused `UiController.TryCancel()` → `HandleCancel()` (close / answer prompt / leave-lobby confirm / close colour palette) → `CancelUnhandled`.
- **Lobby screens are not routes:** `OnlineRouteUiController.Route()` follows `OnlineMatchService.Changed` and shows `IOnlineLobbyScreen` by `LobbyMode`; leaving goes through `OnlineMatchService.LeaveLobby()`.
- `Services/UiRouting/ISkirmishUiRoute` is **battle HUD** panel routing (7 HUD controllers + `CoreGameUiController`), not menu → plan 19.

### Entry point

- `MainMenuOrchestrator.Initialize` (40 lines) opens Main; on `GameData.PendingLoadError` it opens Play → SinglePlayer → LoadGame. Only menu type that decides the first screen by design.
- Second decision point: `OnlineRouteUiController.Initialize:42–45` opens Online by itself (launch-argument join, rejoin record, host-left error). That is why online screens need `SetAsLastSibling` (comments `:68`, `:119`). Recommend: the orchestrator asks the online route (`ShowLaunchStateIfAny()`), one entry decision.
- Screens shared with battle: `SettingsRouteUiController` + editors are also registered in `SkirmishScope:217–220` (pause menu); `SimulationSetupUiController` in `SimulationMode:27`.

## MVP conformance

| Screen | View (lines) | Controller (lines) | Presenter iface | Model / observer | Deviations |
|---|---|---|---|---|---|
| Main | `MainMenuUi` 69 | `MainMenuUiController` 114 | `IMainMenuPresenter` 3 | — | consent answer via `ISettingsService` (ok); `Application.Quit` in presenter (ok) |
| Play | `PlayUi` 43 | `PlayRouteUiController` 66 | `IPlayPresenter` 5 | — | conforms |
| Single Player | `SinglePlayerUi` 41 | `SinglePlayerRouteUiController` 61 | `ISinglePlayerPresenter` 4 | — | conforms |
| Skirmish | `SkirmishUi` 412 | `SkirmishRouteUiController` 196 | `ISkirmishPresenter` 11 | `SkirmishModel` 266 / `ISkirmishModelObserver` | view: readiness/summary/start-label rules, row-state labels, occupant option→enum mapping, capacity recount via `MatchRules.GetMaxPlayers` (`:244–297`), reads `MapGenerationSettings` profile (`:236`); controller subscribes `Changed` and calls `Render` (view should own it, C5); int→enum casts in presenter |
| Tutorial setup | `SkirmishUi` (shared) | `TutorialRouteUiController` 145 | `ISkirmishPresenter` | `TutorialSetupModel` 95 | 7 of 11 intents throw `Locked()` (S3/S4, F5); model fakes 9 online members |
| Tutorial setup cards | `HintUi` (shared) | `TutorialSetupHintsController` 121 | `IHintPresenter` | — | not a screen controller (C5 list); reads `Time.unscaledTime` |
| Online Skirmish lobby | `SkirmishUi` (shared) | `OnlineSkirmishLobbyUiController` 338 | `ISkirmishPresenter` + `IOnlineSkirmishLobbyScreen` + `ISkirmishAvatarSource` | own `new SkirmishModel()` | concrete `OnlineMatchService` + `.Steam`; JSON wire format; wire type `LobbySlotEditMessage`; status text with IP list |
| Survival | `SurvivalUi` 148 | `SurvivalRouteUiController` 93 | `ISurvivalPresenter` 8 | `SurvivalModel` (menu) 52, no observer | view takes concrete model; name collides with battle `SurvivalModel` (F15) |
| Online Survival lobby | `SurvivalUi` (shared) | `OnlineSurvivalLobbyUiController` 246 | `ISurvivalPresenter` + `IOnlineSurvivalLobbyScreen` | own `new SurvivalModel()` | as Skirmish lobby; co-op map rule copied (F8) |
| Online | `OnlineUi` 113 | `OnlineRouteUiController` 186 | `IOnlinePresenter` 8 | — | concrete `OnlineMatchService`, `Steam.*`; second entry decision |
| Server browser | `ServerBrowserUi` 73 | `ServerBrowserRouteUiController` 140 | `IServerBrowserPresenter` 4 | — | concrete `OnlineMatchService` |
| Settings | `SettingsUi` 292 | `SettingsRouteUiController` 452 | `ISettingsPresenter` 31 (1:1 with controls) | `SettingsModel` 151 / `ISettingsModelObserver` | F9; view holds macOS row rule (`SettingsUi:195`) |
| Simulation setup | `SimulationSetupUi` 125 | `SimulationSetupUiController` 124 | `ISimulationSetupPresenter` 12 | `SimulationDraft` (plan 04) | presenter loads `ShipData`/`SquadronData` for class filter (`:98–105`); name lacks `Route` (guide) |
| Steam invite (popup content) | `SteamInviteView` 90 (widget) | `SteamInvitePresenter` 77 | `ISteamInvitePresenter` | — | legacy `View`/`Presenter` names; popup shell in `Entities/Popups` (plan 19) |
| Hint card (battle) | `HintUi` 193 | `HintUiController` 147 | `IHintPresenter` 2 | reads `IHintService` | turn-off persists via `ISettingsService.SetShowHints` (ok); `Debug.LogWarning` on save failure |

- Models confirmed: `SkirmishModel`, `SettingsModel`, `TutorialSetupModel`, menu `SurvivalModel` hold real state and have no `UnityEngine` import. `SettingsModel` is a render model of the settings draft (busy, prompt, status, choice labels) → real state; keep.
- `SimulationModel` is a **battle** type (`Entities/Game`); the menu screen state is `SimulationDraft` (plan 04 moves it to `Ui/Menu`).

## Battle setup paths

| Mode | Screen state | Rule | Builds | Start call |
|---|---|---|---|---|
| Skirmish | `SkirmishModel` | `CanStart`: ≥ 2 teams, players ≤ `MatchRules.GetMaxPlayers(MapSize)` | `SkirmishPreset.Create(...).Build()` | `IGameCommand.StartBattle` |
| Online Skirmish | lobby's own `SkirmishModel`, synced by JSON | same `CanStart`; host may force start; client toggles ready | same | `OnlineMatchService.StartSkirmish(battle, CreateMemberSlots())` |
| Survival | menu `SurvivalModel` | none in screen; `SurvivalPreset` throws for co-op on Small | `SurvivalPreset.Create(SurvivalSettings).Build()` | `IGameCommand.StartBattle` |
| Online Survival | lobby's own `SurvivalModel` | `COOP_MAP_SIZES` in controller + `SurvivalPreset` + `OnlineLineup.TryFit` (`OnlineError.SurvivalCoopNeedsLargerMap`) | same | `OnlineMatchService.TryStartSurvival` |
| Simulation (menu) | `SimulationDraft` | `SimulationDraft.CanStart` | `SimulationPreset.Create(setup).Build()` | `SimulationMenuLauncher` → `IGameCommand` |
| Simulation (in battle) | `SimulationDraft` | same | `SimulationSetup` | `SimulationBattleLauncher` → `SimulationDirector.RestartAsync` |
| Tutorial | `TutorialSetupModel` | always startable | `TutorialPreset.Create(faction, colours)` | `IGameCommand.StartBattle` |
| Load game | `LoadGameRouteUiController` (plan 18) | save validator | save | `IGameCommand`; orchestrator reopens Load on `PendingLoadError` |

- Final guard for all modes: `MatchRules.Validate` (`BattleDefinitionBuilder:25`, `GameController:23,35`).
- **Duplication check (C12, A4)** — commits since 2026-09-01:
  - Skirmish offline (10) vs online lobby (16): 3 shared commits. Shared rules already live in `SkirmishModel`, `SkirmishUi`, `SkirmishPlanetPicker`, `SkirmishSlotColors`. Occupant restore differs on purpose: offline maps Ultra Hard → Medium (`SkirmishRouteUiController:423`, commit `7cada6d6a`), online does not → look-alikes.
  - Tutorial route vs Skirmish route: 0 shared commits → look-alike.
  - Survival offline (5) vs online (11): 2 shared → look-alike.
  - Verdict: **no new shared piece.** Tiny true copies (`FactionAt`, leave-lobby popup text) not worth a type.

## Tutorial system

### What it is

- **Hint engine** (`Services/Tutorial`): authored `HintTrack` → `HintLesson[]` → `HintDefinition[]` (ScriptableObjects; ids persisted). Each step names a completion `HintConditionId`, `Requires` (state + fix step), `SkipUnless`, `TutorialAnchorId` (HUD spotlight), `HintTargetId` (world marker), input actions, demo, timing flags.
- **Conditions:** 51 classes, one battle fact each; event or polled (`IPolledHintCondition`); optional text (`IHintTextSource`) and world point (`IHintWorldTarget`). `HintConditionFactory` maps 89 ids by switch; missing optional systems → `NeverHintCondition`.
- **States/targets:** `HintStates` (19 live prerequisites), `HintTargets` (13 world targets, layout heuristics).
- **Progress:** `IHintProgressRepository` → `JsonHintProgressRepository` (project scope, `hint_progress.json`) or `TutorialHintProgress` (guided battle, memory only, raises `Changed`).
- **Card (UI):** `HintUiController` + `HintUi` (spotlight, world marker + minimap dot, drag demo, element preview, input glyphs). Anchors: `TutorialAnchor` MonoBehaviour on 13 prefabs (12 HUD + `SkirmishUi`), static `ACTIVE` list, runtime `Mark` by 3 HUD views.
- **Guided tutorial:** `GameMode.Tutorial` → `TutorialMode` (battle services), `GuidedTutorialRegistrations` (player scope: script, track, always-on visibility, memory progress, engine, `TutorialDirector`). `TutorialDirector` spawns enemy groups after lessons, orders attack-move, tops up money, speeds production.

### Flow

```text
HintTrack (asset) → HintService.BuildQueues (skip done ids)
  → Tick (Running/Paused, unscaled time) → PollConditions
  → PickLesson: parked-ready → onboarding (trigger met) → urgent event
  → RunLesson: SkipFinishedSteps → Resolve(requires → fix step) → WaitSilently ? Park : quiet? → Show
  → Shown event → HintUiController: card + spotlight (TutorialAnchorTracker) + world marker
  → condition IsMet → CompleteHead → Record(id) → IHintProgressRepository.Save → Closed(completed)
  → lesson done → Record(lesson id) → MinimumGapSeconds
```

### `HintService` (429) by member group

| Group | Lines | Members |
|---|---|---|
| Queues + restart | ~45 | ctor, `Restart`, `BuildQueues`, `CreateRun`, `DisposeQueues` |
| Lesson choice + pacing | ~75 | `Tick`, `StartNextLesson`, `PickLesson`, `Park`, `CanResume`, `IsQuiet`, damage hook |
| Step run + fix steps | ~110 | `RunLesson`, `SkipFinishedSteps`, `CanJudgeSkip`, `Resolve`, `CompleteHead`, `FinishLesson` |
| Card read side | ~40 | `Current`, `CurrentProgress`, `TryGetWorldTarget`, `ResolveText`, `TryGetToken`, `Dismiss`, `Show`, `CloseShown`, `HideShown` |
| Persistence | ~12 | `Record` (catches `IOException`/`UnauthorizedAccessException` — gateway exception types leak, D5 minor) |
| Nested `LessonRun`, `StepRun` | ~60 | run state |

- One actor (tutorial designer); every recent change (`61081dcd9`, `e1274ee9d`, `e4a014fba`) changed lesson rules → **keep whole**; size alone is no reason to split.

### How tutorial observes battle

- Through interfaces it does not own: `ISelectionService`, `IPlayerFactionModelObserver`, `IFactionResearchModelObserver`, `IFactionLevelObserver`, `ICameraInput`, `ISelectionInput`, `IUnitOrderService.OrderIssued`, `ILocalPlayer`, `IPlayerRoster`, `IEntityLocator` (+ `IShipAbilityFacade`, `IShipAutoPowerFacade`, `IMiningFacilityFacade`, `IMoveFacade`, `IEntityTransformFacade`), `IVisionService`, `IReinforcementModelObserver`, `ISuperWeaponModelObserver`, `IHazardService`, `IEconomyModelObserver`, `ICaptureSiteDirectory`, `ICaptureSiteBuildSelection`, `ITacticalMarkerObserver`, `IStationRegistry`, `IMapModelObserver`, `IShipAbilityTargeting`.
- Concretes: `ShipAbilityService`, `SkirmishStateModel`, `UnitActionTargetingModel`, battle `SurvivalModel`, `FactionRoster`, `FactionCatalog`, `StationLevelData`, `PlayerFactionModel` + `PlayerFactoryLookup` + `IEconomyProvider` (director).
- **HUD observers** (Ui types): `IMiniMapInputObserver` (MiniMap), `ITooltipModelObserver`, `IAutoPowerToggleObserver` (ShipUi), `IBuildQueueCancelObserver` (Faction UI), `IReinforcementPanelObserver` (Reinforcement UI). → Tutorial logic depends on `Ui/Hud`; it cannot sit in `Battle`.
- **Battle naming Tutorial:** none in battle logic (confirmed). Only composition (`BattleModes:16`, `HumanPlayerScope:60–64`, `AiPlayerScope:60` mode check) and 3 HUD views + 12 HUD prefabs (anchors).
- **Director bypasses** (for the authority synthesis): `TutorialDirector` calls `IEconomyProvider.AddMoney` and `PlayerFactionModel.Advance` directly, orders via `IUnitOrderService` (shared path). Offline only (`BattleSetupSave.Supports` refuses Tutorial) → intended.

### Anchor contract

- Owner today: `Services/Tutorial/TutorialAnchorId` (enum) + `Entities/TutorialUi/TutorialAnchor` (component). HUD views and prefabs depend on Tutorial → Ui/Hud ↔ Tutorial cycle.
- Proposed owner: UI. `TutorialAnchor`, `TutorialAnchorId`, `TutorialAnchorTracker` → `Ui/Base/Anchors` (next to `IUiHighlight`/`UiHighlight` from `Components/Ui`). Tutorial → Ui only. Keep class name, file GUID and enum values (13 prefabs, hint assets store ints).

### `IObjectResolver` replacement

- Agree with plan 02 option A: inject `IReadOnlyList<T>` and take `[0]` when present; resolves empty when the feature is off. In-project precedent: `SimulationSetupUiController` takes `IReadOnlyList<ISimulationSetupPause>` and `MainMenuScope` registers none (confirmed by source).
- Six lookups: 5 interfaces + battle `SurvivalModel` (concrete; verify `IReadOnlyList<SurvivalModel>` resolves with `RealEntityCompositionTests`, or use plan 02 option B for it).
- Keeps hints data-driven (`HintConditionId` switch unchanged); removes `using VContainer` from 3 pure classes (C2).

## Contracts

| Contract | Direction | Users | Verdict |
|---|---|---|---|
| `IGameCommand` (→ `IGameFlow`, plan 04) | Menu → Flow | Skirmish, Survival, Tutorial routes, `SimulationMenuLauncher` | K |
| `OnlineMatchService` (concrete) + `.Steam`, `OnlineRole`, `OnlineError`, `LobbyMode`, `LobbyMember`, `OnlineLobby.HOST_CONNECTION_ID`, `LobbySlotEditMessage` | Menu → Platform | 5 controllers, `SteamPopupService` | allowed direction (plan 17). Remove wire type `LobbySlotEditMessage` (plan 17 plain `LobbySlotEdit`) |
| `SkirmishModel`, `SkirmishLobbySnapshot`, `SkirmishLobbySeat` | **Platform → Menu** | `OnlineMatchService:9,945–957` | reverse via `ILobbySeating` (plan 17); Menu implements |
| `ISettingsService` (`Draft`, `Saved`, apply/discard/keep/revert, `SetLobbyOccupant`, `AnswerUsageDataConsent`, `SetShowHints`) | Menu/Tutorial → Platform | settings editors 59 `Draft.*` refs, 5 others | plan 18 (see Needs) |
| `IInputBindings`, `IGraphicsOptions`, `IDisplayOptions`, `IAudioSettingsPreview`, static `GraphicsUpscalerSupport` | Menu → Platform | settings | make upscaler non-static (plan 21) |
| `ISettingsRoute` | HUD → Menu | `PauseMenuRouteUiController` | K (cross-feature) |
| `ISimulationRoute`, `ISimulationLauncher`, `ISimulationSetupPause` | HUD/Flow ↔ Menu | `SimulationHudUiController`, `SimulationMode` | K; `SimulationBattleLauncher` → Flow |
| `ISkirmishModelObserver`, `ISkirmishPresenter` | Popup → Menu | `PlanetSelectionPopup*` | move popup to `Ui/Menu/Skirmish` (plan 19) |
| `IHintService` | Card, cheats → Tutorial | 2 | K |
| `IHintProgressRepository` | Menu settings, Tutorial → gateway | 2 impls | K |
| `TutorialAnchor`, `TutorialAnchorId` | HUD → Tutorial | 3 views, 13 prefabs | M `Ui/Base/Anchors` |
| `IBattleMode` (`TutorialMode`) | Composition | `BattleModes` | M composition (plan 02) |

## Findings

| # | Rule | File | Evidence |
|---|---|---|---|
| F1 | D1 (Platform → Ui) | `Services/Networking/Online/OnlineMatchService.cs:9,945–957` | host seating builds menu `SkirmishModel` (plan 17 F3 agrees) |
| F2 | D1 (Core → Ui) | `BaseSystem/Ui/UiPlacement.cs:15–32,78–104` | knows 10 scope views (plan 19) |
| F3 | D8, AGENTS MVP "no rules in view" | `Entities/MainMenu/Skirmish/SkirmishUi.cs:212–306` | readiness/summary/start-label decisions, row titles/roles/options, occupant mapping, capacity recount |
| F4 | AGENTS MVP (view owns model reaction) | `SkirmishRouteUiController:378`, `TutorialRouteUiController:54`, `SurvivalRouteUiController:42`, `SettingsRouteUiController:114` | controller subscribes `model.Changed` only to call `view.Render()` |
| F5 | S3, S4 | `Tutorial/TutorialRouteUiController.cs:96–102`; `TutorialSetupModel.cs:54–61` | 7 intents throw; model fakes online fields to reuse `SkirmishUi` |
| F6 | S5, D5 | 5 online controllers | concrete `OnlineMatchService` and `.Steam` (accepted by plan 17; Platform facade) |
| F7 | D5 (format in presenter) | `OnlineSkirmishLobbyUiController:251,275,281`; `OnlineSurvivalLobbyUiController:188,203` | `JsonUtility` + wire message in presenters |
| F8 | A3 (same rule 3×) | `OnlineSurvivalLobbyUiController:30`, `SurvivalPreset:15`, `OnlineLineup` | co-op needs Medium/Large |
| F9 | S1, D8, DISPLAY_SETTINGS | `Settings/SettingsRouteUiController.cs` | `Screen.*` reads `:219–221` (DisplaySettingsApplier owns `Screen`); static event `:61`; key-conflict apply rule `:174,204`; display confirm + rollback + revert-on-dispose `:88–96,217–252,410–423`; tooltip table 45 lines; 4 `async void` |
| F10 | S1 (rules mixed with labels) | `SettingsDraftEditor`, `SettingsDisplayEditor` | 59 direct `Draft.*` writes; size/Hz normalisation rules (`SettingsDisplayEditor:97–140`) are settings rules, not presentation |
| F11 | X5, C2 | `HintConditionFactory:95–99,264`, `HintStates:43`, `HintTargets:43` | `IObjectResolver` |
| F12 | size smell only | `HintService.cs` (429), `HintConditionFactory` (23 ctor deps) | one actor → keep |
| F13 | C4 (cycle) | anchors | Ui/Hud → Tutorial (anchors) and Tutorial → Ui/Hud (5 observers) |
| F14 | AGENTS fail-fast | `MainMenuOrchestrator.cs:18–19`; `LoadGameRouteUiController:26` | optional `= null` ctor params; `null` `_playRoute` would throw only when a load error exists |
| F15 | naming collision | `Entities/MainMenu/Survival/SurvivalModel` vs `Entities/Game/SurvivalModel` | alias needed in `MainMenuScope:22` |
| F16 | AGENTS naming | `SteamInviteView`, `SteamInvitePresenter`, `HintCheatPresenter`; widgets `*RowView`, `LobbyModeSwitchView`, `SettingsPromptView`, `Hint*View` | legacy suffixes; widget rule → plan 19 |
| F17 | C6 | `IOnlineSkirmishLobbyScreen`, `IOnlineSurvivalLobbyScreen` | empty, 1 impl each, DI key only |
| F18 | consistency | `ISurvivalRoute`, `ISimulationRoute` | do not derive `IUiRoute` |
| F19 | static mutable | `TutorialAnchor.ACTIVE` | registry of enabled anchors (documented: prefabs outside DI). Accept or move into `TutorialAnchorTracker` service later |
| F20 | wrong folder | `Simulation/SimulationBattleLauncher.cs` | battle-only (plan 04 F20) |
| F21 | wrong place | `HintCheatPresenter`, `TutorialMode`, `GuidedTutorialRegistrations`, `JsonHintProgressRepository` | cheats / composition / storage in feature tree |
| F22 | test gap | `Services/Tutorial` (87 files) | no fixture tests `HintService`, conditions or `TutorialDirector`; only `UiCanvasArchitectureTests` touches `HintUi`. AGENTS category table has no row for `Services/Tutorial` |
| F23 | rejected word | `Guided/TutorialDirector` | `Director` → synthesis names it with `SimulationDirector`, `SurvivalWaveDirector` |

### SRP + Common Closure (C8)

| Group | Actors | Recent changes | One change stays in group? | Verdict |
|---|---|---|---|---|
| Skirmish setup (`SkirmishModel`, `SkirmishUi`, rows, seating, 3 controllers) | match designer, online lobby, tutorial | `SkirmishUi` 21 commits: invites, ready, avatars (online), palette (all), tutorial highlight | Mostly; online features edit the shared view | F3 split text rules; keep shared view |
| Settings (presenter, model, observer, 3 editors, view, prefab) | display/graphics, audio, input, gameplay | FPS counter, squad modifier, DLSS/FSR, consent | **No**: one new setting touches 7 files (`ISettingsPresenter`, controller, editor, model, observer, view, prefab) | accept for UI; move rules (F10) with plan 18 |
| Hint engine + conditions | tutorial designer | 15 commits; new lesson = id + factory + condition (+ anchor id + HUD view + prefab) | **No**: lesson work edits HUD views/prefabs (`7a6ba2b90`, `63980fb63`, `582ca3eef`) | anchors to UI base (F13) limits it to adding a mark |
| Online lobbies | lobby players | 16 + 11 commits, 2–3 shared | yes | keep |

## Proposal

### Placement (approved tree + one open point)

| Today | Target | Namespace |
|---|---|---|
| `Entities/MainMenu/{Main,Play,SinglePlayer,Skirmish,Survival,Online,ServerBrowser,Settings,Simulation,Tutorial}` + `MainMenuOrchestrator` | `Ui/Menu/<Screen>/`, orchestrator at `Ui/Menu/` | `EmpireAtWar.Ui.Menu.<Screen>` |
| `SimulationBattleLauncher` | `Battle/Flow/Simulation/` | `EmpireAtWar.Battle.Flow` |
| `SteamInviteView/Presenter` + `Entities/Popups/SteamInvitePopup*`, `PlanetSelectionPopup*` | `Ui/Menu/Online/Invite/`, `Ui/Menu/Skirmish/` | needs plan 19 |
| `Services/Tutorial` (engine, conditions) | **`Tutorial/Hints/`, `Tutorial/Hints/Conditions/`** | `EmpireAtWar.Tutorial.Hints` |
| `Services/Tutorial/Guided` (minus mode/registrations) | `Tutorial/Guided/` | `EmpireAtWar.Tutorial.Guided` |
| `Entities/TutorialUi` card (`HintUi*`, widgets, formatter) | `Tutorial/Card/` | `EmpireAtWar.Tutorial.Card` |
| `TutorialAnchor`, `TutorialAnchorTracker`, `TutorialAnchorId` | `Ui/Base/Anchors/` | `EmpireAtWar.Ui.Anchors` |
| `TutorialMode`, `GuidedTutorialRegistrations` | `Composition/Battle/Modes/`, `Composition/Registrations/` | composition |
| `HintCheatPresenter` | `Platform/Diagnostics/Cheats/` | plan 11 |
| `JsonHintProgressRepository` | `Platform/Saves/` (plan 18 decides) | — |

- **Recommendation: `Tutorial/` as its own top-level feature.** Why: separate actor (tutorial designer); it depends on `Battle`, `Ui/Hud` observers and `Platform/Settings`; nothing depends on it except `Composition` and the menu's tutorial setup (`Ui/Menu/Tutorial` → `Tutorial/Card`). In `Battle` it would break "Battle names no Ui" (5 HUD observers); in `Ui/Hud` 4 k lines of rules would hide among panels. Direction: `Composition → Tutorial → {Ui, Battle, Platform}`. Avoid: `Ui/Tutorial` only if the user keeps the tree closed (fallback, same contents).

### Rename map

| Old | New | Why |
|---|---|---|
| `Entities.MainMenu.Survival.SurvivalModel` | `SurvivalSetupModel` | F15 |
| `HintCheatPresenter` | `HintCheatsController` | F16, plan 11 |
| `SimulationSetupUiController` | `SimulationSetupRouteUiController` (optional) | guide route naming |
| `TutorialDirector` | synthesis (with other mode runners) | F23 |
| `SteamInviteView`, `SteamInvitePresenter`, widget `*View` | per plan 19 widget rule | F16 |
| `MainMenuOrchestrator` | **keep** | entry point (contradicts plan 04's `MainMenuFlow`) |

### Splits (actor named)

1. `SkirmishUi` → add pure static `SkirmishScreenText` (match designer + lobby): readiness, summary, start label, `CreateRowState` text from `ISkirmishModelObserver`; view copies. ~90 lines move; testable without Unity.
2. `SettingsRouteUiController` → `DisplayChangeConfirmation` (display/platform actor: countdown, Keep/Revert, rollback on failure, revert on dispose, ~110 lines) + static `SettingsTooltips` (~45). Screen text from `IDisplayOptions`. Key-conflict check → settings apply (plan 18). Presenter ≈ 250.
3. `SettingsDraftEditor`/`SettingsDisplayEditor` → normalisation rules into Platform/Settings when plan 18 removes shared `Draft` (user todo "share behaviour").
4. Online lobbies → `SkirmishLobbySnapshot.ToJson/FromJson`, `SurvivalLobbySnapshot.ToJson/FromJson`; `SkirmishLobbySeating` becomes the `ILobbySeating` implementation (plan 17).

### Interfaces

- **Delete:** `IOnlineSkirmishLobbyScreen`, `IOnlineSurvivalLobbyScreen` (inject concrete controllers into `OnlineRouteUiController`; keep `IOnlineLobbyScreen`, 2 impls).
- **Keep:** `ISkirmishPresenter` (3 impls), `ISkirmishModelObserver` (2), `ISurvivalPresenter` (2), `IHintPresenter` (2), `IHintVisibility` (2), `IHintProgressRepository` (2), condition interfaces, `ISettingsRoute`, `ISimulationRoute`, `ILoadGameRoute`, `IHintService`.
- **Open (Q4):** 7 menu-internal route interfaces with 1 impl (`IPlayRoute`, `ISinglePlayerRoute`, `ISkirmishRoute`, `ISurvivalRoute`, `IOnlineRoute`, `IServerBrowserRoute`, `ITutorialRoute`); 6 have a test fake.
- **Add:** none in scope; `ILobbySeating` is plan 17's.
- Align `ISurvivalRoute`, `ISimulationRoute` to `: IUiRoute` (no behaviour change).

### Dead code

- None found with 0 callers (grep). `IUiRoute` has no direct consumer but is the base of 10 route interfaces (plan 19).

### Prefab / asset impact

- Serialized field names unchanged in every proposal. Moves are namespace + folder only; MonoBehaviour/ScriptableObject references are GUID-based → keep `.meta` (move with Unity tooling).
- Persisted ints: `HintConditionId`, `HintStateId`, `HintTargetId`, `TutorialAnchorId`, `HintDemo` (hint assets), `SkirmishSlotOccupant` (settings lobby choices), snapshot fields (wire JSON). Never renumber.
- Hint progress JSON (`done` ids) and lesson/step `id` strings frozen.

### Tests affected (not run)

- `Ui`: `MainMenuUiControllerLifecycleTests`, `SkirmishUiPrefabTests`, `SurvivalUiPrefabTests`, `SettingsUiPrefabTests`, `SettingsDraftEditorTests`, `DisplayConfirmationCountdownTests`, `OnlineRecoveryUiTests`, `ServerBrowserRecoveryTests`, `PlanetSelectionTests`, `PopupServiceTests`, `SteamInviteUiPrefabTests`, `TooltipPrefabTests`, `UiCanvasArchitectureTests`, `SliderInteractionTests`.
- `GameFlow`: `SkirmishModelTests`, `BattleDefinitionTests`, `BattleSetupSaveTests`, `BattleSaveServiceTests`. `Networking`: `OnlineLobbyModeTests`. `BattleInput`: `ModalRouteInputTests`, `BattleInputPrefabTests`. `Simulation`: `SimulationGameplayTests`. `Audio`: `MenuFactionAudioTests`, `MusicReplacementAssetTests`. `Composition`: `RealEntityCompositionTests`. `Core`: `SerializedReferenceTests`, `BuildInfoTests`. `Abilities`: `ShipAbilityServiceTests`, `CheatPresenterTests`. `EnemyAi`: `AllyAiMarkerDecisionTests`.
- Reflection (`BindingFlags.NonPublic`) in scope-related fixtures: `OnlineLobbyModeTests`, `PopupServiceTests`, `ServerBrowserRecoveryTests`, `UiCanvasArchitectureTests`, `RealEntityCompositionTests`, `SimulationGameplayTests`, `CheatPresenterTests`, `ShipAbilityServiceTests`, `BattleInputPrefabTests` → break on private renames (C7).
- New: add a `Tutorial` category row to the AGENTS table when hint tests are added (F22).

## Needs from parallel plans

- **Plan 19:** naming rule `XUiController` vs `IXPresenter`, widget suffix (`*View` children), `UiPlacement` fix, owner of `IUiRoute`, popups placement (`PlanetSelectionPopup*`, `SteamInvitePopup*` → menu folders), where `Ui/Base/Anchors` sits.
- **Plan 18:** whether `ISettingsService.Draft/Saved` stay public (59 editor writes depend on it); where key-conflict validation and display confirmation live; placement of `JsonHintProgressRepository`.
- **Plan 17:** `ILobbySeating` signature, plain `LobbySlotEdit` replacing `LobbySlotEditMessage`.

## Risks

- `OnlineMatchService` seating rewrite touches the lobby race fixes in [[Architecture/Online_Skirmish_Lobby]]; keep `SynchronizeSkirmishSetup` order (seat → serialize → broadcast).
- Shared screens across scopes: settings (`MainMenuScope` + `SkirmishScope`), simulation setup (`MainMenuScope` + `SimulationMode`) — moves must update both registrations.
- `TutorialAnchor` move: 13 prefabs; a lost GUID silently drops anchors (no test). Add a prefab test before moving.
- Hint assets reference enums by int; reordering any hint enum breaks authored lessons without an error.
- No tests guard the hint engine → refactor waves on `Services/Tutorial` need tests first (F22).

## Open questions

1. Approve `Tutorial/` as a top-level feature (or keep it under `Ui/`)?
2. `MainMenuOrchestrator` keeps its name (decision batch 2) — confirm plan 04's `MainMenuFlow` is dropped.
3. Should the online launch decisions move into `MainMenuOrchestrator` (one entry decision) or stay in `OnlineRouteUiController`?
4. Delete the 7 menu-internal one-implementation route interfaces (C6) or keep them as navigation handles (tests fake 6)?
5. `SkirmishScreenText` as a static helper used by the view — acceptable under C5 ("no UI models"), or keep rules in the view?

## todo answers

- No `todo` / `todo:review` comment inside the three scope folders (`grep -rniE "//\s*todo"` → 0).
- Touching scope, owned elsewhere: `Services/VContainer/Scopes/ProjectScope.cs:147,151` (plan 02) — preload keys `nameof(MainMenuUi)` etc. Answer from this module: `MainMenuUi` is a prefab key = view type name (UI guide §2, `typeof(TUi).Name`), so `nameof` is the correct key source; `GameObject` is the loaded asset type because the view component lives on a prefab — a typed `BeginPreload<MainMenuUi>` needs `IAssetService` component loading support (plan 02 decides).
- `Services/Settings/ISettingsService.cs:17–18` "share behaviour" (plan 18): this module is the main consumer — 59 `Draft.*` writes in `SettingsDraftEditor`/`SettingsDisplayEditor`, 1 in `KeyBindingEditor`, `Saved.*` in 5 files. Behaviour API would need ~25 setters or a draft-editing service; recommend moving the editors' rules into Platform/Settings and keeping only label building in the menu.
- `BaseSystem/IGameCommand.cs:10` "is it good name" → plan 04, decided `IGameFlow`; 4 menu callers rename only.

## Possible defects (code read only, not reproduced)

- `OnlineRouteUiController.Initialize:42–45` and `MainMenuOrchestrator.Initialize` can both open screens at launch (pending load error + online error/recovery); order depends on lifecycle registration → sibling-order patches. Low.
- `LocalUnitOwnedHintCondition.Poll:29` resets `IsMet = false`, breaking the `IHintCondition` "latches" contract; as a trigger or completion it can un-meet. Low; check intent.
- `SettingsRouteUiController` subscribes a **static** event in its constructor (`:61`); a scope that throws before `LateDispose` leaks the handler. Low.

## Not verified

- Serena reference counts (grep only); interface counts may include comments.
- `IReadOnlyList<SurvivalModel>` resolution for a concrete registration (VContainer).
- That every `HintConditionId` used by assets is handled (factory switch covers all 89 values by reading code; assets not scanned).
- Prefab Inspector wiring for `TutorialAnchor` (`visibility` CanvasGroup set) on all 13 prefabs.
- No diagram generated (needs the Unity Editor; procedure step 8).
