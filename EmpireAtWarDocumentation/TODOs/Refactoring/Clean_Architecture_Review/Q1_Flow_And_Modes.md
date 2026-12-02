---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - follow-up
---
# Q1 Flow and Modes — follow-up questions

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Reworks the open Game Flow (04) items. Source read 2026-12-02 under `Assets/Scripts`; no edits, no tests run. Applies the fixed rules: Jobs/Burst untouched, MonoBehaviour entities stay, no UI models, every wave is move-only or behaviour change. Existing names `BattleStartupSequence`, `ControlGroupAssignmentFlow`, `CinematicShotSequencer`, `ShipDestroyFlow`, `SceneActivationFlow` stay.

## Resolved by source check

### Pause menu chain
- **Path today:** `PauseMenuUi` button → `PauseMenuRouteUiController.ExitSkirmish:119` / `RestartBattle:127` / `SetMenuOpen:143` → own observer list `UpdateState(UserNotifierState):201–207` → `SkirmishOrchestrator.UpdateState(UserNotifierState):94–130` → `SetState` → `ApplyTimeScale:206–222`. Wiring: `SkirmishFlowSubscriptions.Initialize:24–28` (registered `SkirmishScope:284`).
- **Other observer:** only `MatchAnalyticsTracker:106–110`. It stores the exit reason and uses it only in `LateDispose:76–79` (scene teardown). Observer order does not matter.
- Input lock is taken by the presenter itself (`:154`), not by the event. Audio and network do not observe `UserNotifierState`.
- **The cycle is gone.** Before `c0520d8cd` (2026-10-13, Zenject → VContainer) the orchestrator was itself `INotifier<BattleState>` and took `LazyInject<IUserStateNotifier>` + `LazyInject<INotifier<BattleResult>>`. The pause menu and `BattleVictoryService` both need `INotifier<BattleState>` → cycle. The same commit moved state into `SkirmishStateModel` and added `SkirmishFlowSubscriptions`.
- Today `INotifier<BattleState>` = `SkirmishStateModel`. Ctors of `SkirmishOrchestrator:36–41`, `BattleVictoryService:44–55`, `BattleStartupSequence:37–46` name neither the pause menu nor the orchestrator → a direct call creates no cycle. `RealEntityCompositionTests` confirms it (VContainer rejects cycles at build).
- Exits that skip the event (`EndGameUiController:64` → `ExitSkirmish`, startup failure `SkirmishOrchestrator:177`, `SimulationDirector:129`) lose no analytics: after a result `_isFinished` is set; a failed startup never started a match; simulations have no tracker (`SkirmishScope:289`).

### Skirmish outcome — the reference
- **Host and client run the same detector.** `BattleVictoryService` is registered for every mode and peer (`SkirmishScope:198`). `Tick:105–128` runs while `Running`, collects ships, bases, reserves, asks `IBattleOutcomeRule`, latches the first non-`None` result (`:107`, `:122`) and notifies 7 observers. Late observers get the latched result on `AddObserver:86–96`.
- **Replicated:** only `BattleVictoryReplicatedState` (`SkirmishMode:26`): observed base ids (`Capture:25`, `Apply:30`). `FollowHost:35` is empty → the client decides its own result from replicated units.
- **Client end screen:** host result → host `Ended` → host time scale 0 → `HostMatchStateSender:22–27` sends it → client applies it while still `Running` (`ClientReplicationReceiver:56–57`). Death messages still arrive (`:68–90`); the client's own `BattleVictoryService` reaches its result → orchestrator `Ended` → end screen.
- **Reconnect:** `HostReplicatedStateSender.SendBaseline:49–55` sends every replicated state; `ReplicatedStateRegistry.Register:114–119` applies state that arrived early. A rejoined client therefore counts a base that fell before it joined.
- `OnlineMatchService.HasBegun` stays `true` after `Ended` (reset only at `:985`, `:994`) → replicated states keep flowing after the host ends; sender uses unscaled time (`HostReplicatedStateSender:33`).
- Plan 04 F8 ("pause labels disagree online") cannot happen: online HUD disables time controls (`CoreGameUiController:122`) and the menu never pauses online (`SkirmishOrchestrator:111`).

### Survival outcome today
- **Two `Lose()` writers.** `SurvivalWaveDirector.Tick:88` (host/offline only; client registers it `AsSelf`, not ticked: `SurvivalMode:42–45`). `SurvivalOutcomeRule.Evaluate:24` (every peer, through `BattleVictoryService`).
- **One `Won` writer:** `SurvivalModel.CompleteWave`, called only by the director (`SurvivalWaveDirector:122`). Clients already reach Victory only from the replicated phase: `SurvivalReplicatedState.Capture:24–29` (wave, phase, prep seconds) → `Apply:31–35` → `SurvivalModel.Restore` → rule `:25–26` returns the outcome. **A client can finish from the replicated terminal phase alone.**
- The two writers test station loss differently: director → `StationRegistry.TryGetLivingStation:59–72` (owner + not destroyed); rule → `IsBaseAlive` (`BattleVictoryService:148–150`: player base + not destroyed + `HasUnits`).
- Tests that pin the rule as a writer: `SurvivalGameplayTests.StationLossDuringPreparation_EndsSurvival:67–78`, `SurvivalCoopTests.Outcome_DefendersLoseOnlyWhenEveryHumanStationHasFallen:116–126`.

### `OutcomeRule` and simulations
- Production reads: 4, all "is simulation": `SkirmishOrchestrator:146,155`, `MatchRules:14,33`. Writers: `BattleDefinitionBuilder:14` (default `Skirmish`), `SimulationPreset:15`, `SurvivalPreset:21`. `Survival` value is never read. Not persisted: `BattleSetupSave.Rebuild` rebuilds through presets.
- **Simulation tools do not depend on it.** `Editor/BattleSimulator` (Monte Carlo, own `BattleSimulation`/`BattleResult`) has no reference. `SimulationMode`, `SimulationDirector`, `SimulationOutcomeRule` have none either.
- Test fixtures touching it: **5, not 2.**
  - `ModalRouteInputTests:42,53,149`: passes it as a ctor argument only; the simulation case depends on `Mode` via `PauseMenuRouteUiController:42`.
  - `BattleDefinitionTests:29` asserts the Skirmish preset value; `:97,108,120` pass it through.
  - `BattleSetupSaveTests:84` asserts round-trip equality.
  - `RealEntityCompositionTests:1259,1264` pass it through.
  - `SkirmishOrchestratorTests:60–63` (Skirmish cannot restart in scene) and `:66–85` (simulation restart) depend on the guard's behaviour.

### `GameMode` comparisons in production (excluding presets, builder default, `BattleResult` default)
| Site | Decides | Meaning |
|---|---|---|
| `BattleModes:13–16` | mode → `IBattleMode` | composition switch |
| `SkirmishScope:243,270,274,289` | auto-power, base minimap, markers (×4), analytics (×2) off | not a player match |
| `BattleNotificationRegistrations:19` | notifications off | not a player match |
| `HumanPlayerScope:60` / `:62` | guided tutorial / hints | tutorial / not a player match |
| `AiPlayerScope:60` / `:65` | tutorial AI / `SimulationModel` param | tutorial / simulation |
| `PauseMenuRouteUiController:42` | menu opens after end | not a player match |
| `CoreGameUiController:275,339` | battle timer hidden | not a player match |
| `EndGameUiController:53` | no end screen | not a player match |
| `FactionAnnouncementService:287` | no outcome voice | not a player match (reads `BattleResult.Mode`) |
| `MusicService:90` | faction of slot 0 | not a player match |
| `BattleAssetPreload:74` | preload all unit prefabs up front | simulation spawns fleets at once |
| `BattleAssetPreload:191,196` | mode HUD + wave data preload | mode-specific asset |
| `ControlGroupUiController:47,49` | panel offset below mode HUD | mode-specific layout |
| `EndGameUi:78`, `EndGameUiController:70` | Survival objective text | Survival rule |
| `MiningFacilityFactory:68` | Survival mining income | Survival rule |
| `BattleSaveValidator:193` | Survival save block | Survival rule |
| `LoadGameRouteUiController:53,82` | save tab per mode | save format |
| `BattleSetupSave:19–31` | tagged union | save format |
- 12 checks in 8 files mean the same thing: "simulation is a balance tool, not a match players play" (comments `SkirmishScope:288`, `HumanPlayerScope:59`). The rest are real Survival/Tutorial rules or save format.

### Entry points
- **App:** `ProjectScope.Awake:55–94` (composition root; preloads, builds). No app orchestrator exists; the rule allows at most one, so none is needed.
- **Loading scene:** `LoadingScope` → `SceneActivationFlow` (tick activates the loaded scene) + `LoadingUiController`. Name kept.
- **Menu:** `MainMenuOrchestrator` (opens main route; reopens Load Game on `PendingLoadError`). Correct under the rule.
- **Battle:** `SkirmishOrchestrator` (runs startup, owns state, speed, time scale) — the only battle entry point, used by all 4 modes.
- **Not entry points:** `SimulationDirector`, `SurvivalWaveDirector`, `TutorialDirector`. Each is an `ITickable` registered by its mode (`SimulationMode`, `SurvivalMode:42–45`, `GuidedTutorialRegistrations:21`), gated on `BattleState.Running`, never started by the orchestrator. → Drop the tentative `SimulationOrchestrator` / `SurvivalWaveOrchestrator`. Keep the existing `*Director` names (no new names with Director/Flow/Sequence).
- **`GameController`** is the app's scene-navigation service behind `IGameCommand` (start, load, exit), not an entry point. Its implementation name follows the approved `IGameFlow` → `GameFlow`; its `Controller<GameData>` base goes with `BattleSession`.

### `BattleSession` handoff (replaces runtime `GameData`)
| Field | Writers | Readers |
|---|---|---|
| `Battle` | `GameController.StartBattle:26`, `LoadBattle:39`; default `SkirmishPreset.Default()` (`GameData.cs:24`) | `ProjectScope:79`, `SceneService:125`, `SkirmishScope:138` (registers `BattleDefinition`); `IGameModelObserver` users: `MusicService:46` (project scope), `EconomyModel:35`, `PlanetAtmosphereApplier:14`, `MiningFacilityFactory:28`, `PlanetSpawner:14`, `BattleVictoryService:45`, `EnemyStrategicContextBuilder:500`, `EnemyUnitCommander:334`, `BattleMapLoader:44–45` |
| `PendingBattleSave` | set `LoadBattle:40`; cleared `StartBattle:24`, `ExitGame:48`, consumed `BattleRestoreStep:30` | `ProjectScope:79`, `SceneService:126` (preload), `MatchAnalyticsTracker:63`, `BattleMapLoader:51–52`, `BattleRestoreStep:28` |
| `PendingLoadError` | set `BattleRestoreStep:41`; cleared `StartBattle:25`, `LoadBattle:41`, `LoadGameRouteUiController:52` | `MainMenuOrchestrator:31`, `LoadGameRouteUiController:49–51` |

Invariants the replacement must keep:
1. Project lifetime: survives every scene load; `MusicService` reads `Battle` outside the battle scope.
2. `Battle` is readable before the battle scope builds (preload `SceneService:125`, `ProjectScope:79`; scope `SkirmishScope:138`).
3. Default `Battle` = `SkirmishPreset.Default()` so the Battle scene starts directly in the Editor.
4. `PendingBattleSave` is set only by load; start and exit clear it.
5. Startup order (`BattleStartupSequence.RunAsync`): map loader reads the pending save for the legacy Survival layout (`:70` → `BattleMapLoader:51–52`) → restore consumes it, nulling it **before** `Restore` so a failed restore is not retried (`:73` → `BattleRestoreStep:30`) → squadron prewarm allocates entity ids only after restored ids exist (`:85–88`).
6. `MatchAnalyticsTracker.Initialize:63` reads the pending save before startup consumes it.
7. `PendingLoadError` survives `ExitGame` (only `PendingBattleSave` is cleared there) so the menu opens Load Game with the message; the Load Game screen clears it after showing.
8. Online starts go through `StartBattle` (`OnlineMatchService:576,599,843`) → no pending save online.

### `Time.timeScale` writers and readers (production)
| Writer | Value | Why |
|---|---|---|
| `SkirmishOrchestrator:211,216,219` | 0 / 1 / 4 from `BattleState` × `GameSpeed` | pause, loading, end, speed |
| `SkirmishOrchestrator:98,139` | 1 | restart / exit before scene load |
| `GameController.LoadBattle:42` | 1 | quickload in battle (`BattleSaveActions:53`) bypasses the orchestrator |
| `ClientReplicationReceiver:57` | host scale, every `LateTick` while `Running`/`Paused` | online client follows host |
| `HostLeftBattleExit:26` | 1 | project-scope exit when the host leaves |
- Speed writer besides the orchestrator: `BattleRestoreStep:35` (`SetSpeed` from save header). Editor `ToolbarTimeScale` is editor-only; out of scope.
- Readers: `HostMatchStateSender:24,30` (sends to clients), `ShipSfxService:124,126,157,254`, `ShipAmbienceService:86` (pause = scale 0), telemetry `BattleFpsHistory:64`, `BattlePerformanceCapture:630`.
- Unscaled-time code is unaffected: loading spinner (`LoadingUi`, `unscaledDeltaTime`), fade (`FadeUi:50`, `SetUpdate(true)`), replicated-state sender. Main menu needs scale 1 on arrival; every battle exit path resets it today.

## Questions for the user

### 1. Pause menu: call the battle directly, or keep the event?
- **Today:**
  - The pause menu publishes `UserNotifierState` (InMenu, InGame, Restart, Exit) through its own observer list (`PauseMenuRouteUiController:201–222`).
  - `SkirmishFlowSubscriptions:24–28` hooks the orchestrator to it; the orchestrator decodes the enum (`SkirmishOrchestrator:94–130`).
  - Analytics listens to the same event for the exit reason (`MatchAnalyticsTracker:106–110`).
- **Why it matters:**
  - The event and helper existed to break an injection cycle that no longer exists (see Resolved). Today they are 3 extra types, an enum decoder, and a hand-written observer list.
  - Restart and exit follow two routes: the pause menu uses the event; the end screen calls `ExitSkirmish` directly.
- **Options:**
  - **A — keep.** No cost, no risk.
  - **B — delete only `SkirmishFlowSubscriptions`.** The orchestrator subscribes itself in `Initialize`, as before the migration. 1 file and 1 registration go; `SkirmishOrchestratorTests:31,49` updated. Risk: none known. Move only.
  - **C — direct calls.** The pause menu calls `ISkirmishFlow` (`SetMenuOpen(bool)`, `Restart()`, `Exit()`). The orchestrator subscribes to the battle result itself. Analytics reads the reason from one orchestrator event raised on restart/exit. Delete `UserNotifierState`, `IUserStateNotifier`, `SkirmishFlowSubscriptions`. Touches the pause presenter, orchestrator, `ISkirmishFlow`, `MatchAnalyticsTracker`, `SkirmishScope`, and the tests `SkirmishOrchestratorTests`, `ModalRouteInputTests`. Risk: analytics reason lost if the event is missed → covered by a test. No behaviour change.
- **Recommendation:** C — one route for restart and exit, and the reason for the indirection is gone.
- **Decision needed:** A, B or C?

### 2. Survival defeat: should only the host decide it?
- **Today:**
  - The wave director calls `Lose()` when no human station stands (`SurvivalWaveDirector:88`); it runs on the host and offline only.
  - The outcome rule also calls `Lose()` from inside its check, on every PC (`SurvivalOutcomeRule:24`).
  - Victory already has one writer (director, `:122`); clients reach it from the replicated phase (`SurvivalReplicatedState:24–35`).
- **Why it matters:**
  - The two writers test station loss differently (registry "not destroyed" vs base "not destroyed + has units") → host and client can disagree on the defeat moment.
  - A client that loses locally can have its phase overwritten by the next host snapshot (`SurvivalModel.Restore`); the result stays latched, but the wave HUD can show the host's phase again.
- **Options:**
  - **A — keep both writers.** No cost.
  - **B — host only.** The director is the only `Lose()` caller; the rule only reads the phase. Clients end on the replicated Lost phase, as they already do for Victory. Safe because: the client's `BattleVictoryService` still runs (`SkirmishScope:198`); replicated state keeps sending after the host ends (`HasBegun` stays true, unscaled timer); rejoining clients get the phase in the baseline. Cost: `SurvivalOutcomeRule` (−1 line), 2 tests move from the rule to the director (`SurvivalGameplayTests:67–78`, `SurvivalCoopTests:116–126`). Effect: client defeat screen up to 0.5 s + latency later. **Behaviour change**; needs a two-PC check.
  - **C — rule only, every PC.** The director stops calling `Lose()`; each PC decides from its replicated stations. Keeps the client-local timing, but the host phase still depends on the rule running on the host. Cost: same 2 tests. **Behaviour change.**
- **Recommendation:** B — matches your expectation and the existing Victory path; one station test decides defeat.
- **Decision needed:** A, B or C?

### 3. Simulation-only switches: name the reason once?
- **Today:**
  - 12 checks in 8 files ask `Mode == BattleSimulation` and all mean "balance tool, not a player match": analytics, notifications, markers, hints, end screen, timer, announcer, music faction (table above).
  - Each new screen or service that should stay off in simulations needs another check.
  - Survival and Tutorial checks are real mode rules and are not part of this question.
- **Why it matters:** low today. The meaning is written 12 times; a new mode (Tutorial on 2026-11-10 touched mode checks in several files) must review each.
- **Options:**
  - **A — keep.** No cost.
  - **B — mode-owned registration.** Each `IBattleMode` registers its extra services. Removes the 5 composition sites in `SkirmishScope` and `BattleNotificationRegistrations`. Does **not** reach the 6 runtime UI/audio checks (runtime cannot see `IBattleMode`) or `HumanPlayerScope:62` (no per-player hook today; needs a new `IBattleMode` method). Move only, but wide registration churn.
  - **C — one flag `BattleDefinition.IsPlayerMatch`** (false for simulation, computed from `Mode`). Replaces all 12 "not a player match" checks; Survival/Tutorial/save-format checks and `AiPlayerScope:65` (simulation wiring) stay. `FactionAnnouncementService:287` reads the result's mode → reads the flag from `BattleDefinition` instead. 9 files, no prefab, tests unchanged except those building `BattleDefinition` by hand. No behaviour change.
- **Recommendation:** C — one name for one reason, covers runtime and composition, no new types.
- **Decision needed:** A, B or C?

### 4. `OutcomeRule`: keep the enum or use the mode?
- **Today:**
  - `BattleDefinition.Outcome` is set by presets beside `Mode`; only "is simulation" is ever read (`SkirmishOrchestrator:146,155`, `MatchRules:14,33`).
  - A definition with `Mode = Skirmish` and `Outcome = Simulation` can be built; nothing prevents it.
  - Simulation tools and modes do not read it (see Resolved).
- **Why it matters:** small. Two fields say the same thing and can drift; 5 test fixtures pass an extra argument.
- **Options:**
  - **A — keep.** No cost.
  - **B — replace with one flag** `IsSimulation` set by `SimulationPreset`. Same drift risk as today with a smaller type. Fixtures: swap the argument. No behaviour change.
  - **C — derive from `Mode == GameMode.BattleSimulation`** and delete the enum. The 4 reads switch to `Mode`. Simulation behaviour preserved: the restart guard still passes only simulations (`SkirmishOrchestratorTests:60–85` unchanged); `MatchRules` still demands two opposing `SimulationSide` players. Fixtures: `ModalRouteInputTests` and `RealEntityCompositionTests`/`BattleDefinitionTests` drop the argument; `BattleDefinitionTests:29` and `BattleSetupSaveTests:84` assert `Mode` instead. No behaviour change for any preset-built battle.
- **Recommendation:** C — the mode already carries the fact; tests and tools keep their simulation behaviour.
- **Decision needed:** A, B or C?

### 5. Rename the battle entry point `SkirmishOrchestrator` → `BattleOrchestrator`?
- **Today:**
  - `SkirmishOrchestrator` runs every battle mode (Skirmish, Survival, Simulation, Tutorial).
  - It is the battle scene's only entry point, so "Orchestrator" is correct under the rule; "Skirmish" is not.
  - Users: `SkirmishScope:283–284`, `SimulationDirector`, `SimulationBattleLauncher`, `SkirmishOrchestratorTests`.
- **Why it matters:** readers assume Skirmish-only code. No bug.
- **Options:**
  - **A — keep.** No cost.
  - **B — rename the class only.** ~5 files, no prefab, no serialized name. `ISkirmishFlow`, `SkirmishStateModel`, `ExitSkirmish` stay (separate decision). Move only.
- **Recommendation:** B — cheap, and it is the one current name that is wrong under the entry-point rule.
- **Decision needed:** yes or no?

### 6. Where does the pending save live after `GameData` goes?
- **Today:**
  - `GameController` writes `Battle`, `PendingBattleSave` and `PendingLoadError` together (`:24–26`, `:39–41`, `:48`).
  - Readers span flow, map, analytics, saves and menu (table above).
- **Why it matters:** plan 04 puts all three in `BattleSession`; plan 18 splits the save into a Saves-owned `PendingBattleLoad` plus `IBattleRestore`. Both cannot ship.
- **Options:**
  - **A — one `BattleSession { Battle, PendingSave, PendingLoadError }`** in project scope. One handoff, same fields as today. Readers swap `GameData` → `BattleSession` (~13 files). Move only.
  - **B — split** (plan 18). `BattleSession` holds `Battle`; `PendingBattleLoad` holds the save and error; startup asks `IBattleRestore.HasPendingSave`. +2 types; map loader, analytics, preload and menu change readers. Move only, but more types and the 8 invariants above span two owners.
- **Recommendation:** A — the three fields always change together in one class today.
- **Decision needed:** A or B?

### 7. Which class is the single time-scale writer?
- **Today:** 4 classes write `Time.timeScale` (table above). You decided on one entry point; the owner is still open.
- **Why it matters:** a scale left at 0 freezes the next scene; today 3 separate resets guard the exits (orchestrator, `LoadBattle`, host-left).
- **Options:**
  - **A — keep 4 writers.** Works today; contradicts your decision.
  - **B — battle orchestrator only.** It keeps `ApplyTimeScale`, resets to 1 in `LateDispose` (covers quickload and host-left exits, which bypass it today), and applies the host scale through a new `FollowHostTimeScale(float)` called by `ClientReplicationReceiver`. Removes `GameController:42`, `HostLeftBattleExit:26`, orchestrator `:98,139`. Readers keep reading `Time.timeScale`. No new type. Behaviour-neutral if `LateDispose` runs before the menu starts (see Still unknown); online needs a two-PC check.
  - **C — project-scope time service** (`Pause()`, `Run(GameSpeed)`, `Reset()`, `FollowHost(float)`, `Changed` for `HostMatchStateSender`). All 4 writers call it. +1 type; works across scenes without relying on teardown order. Behaviour-neutral.
- **Recommendation:** B — every scale value already comes from state and speed the orchestrator owns; no new type.
- **Decision needed:** A, B or C?

## Still unknown
- **Can a station be not destroyed while `HealthModel.HasUnits` is false?** Decides whether the director and rule station tests agree (Q2). Establish: read `HealthModel` + station hardpoint death path, or an EditMode test that kills all hardpoints.
- **Does battle-scope `LateDispose` run before the main menu scope starts on every exit path?** Needed for Q7 B. Establish: composition test that exits to menu and checks `Time.timeScale` at `MainMenuOrchestrator.Initialize`.
- **Does a replica death set `IsDestroyed` at once while the client scale is 0?** Skirmish client end after the host ends assumes it. Establish: read `IReplicaDeathFacade.Die` path or a networking EditMode test.
- Any change to Q2 or Q7 needs a two-PC online check by the user; source reading cannot confirm network timing.
