---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 22 Tests and Editor — Refactor impact matrix

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/22_Tests_Editor]]. Analysis only, 2026-12-02, working tree at `9f1c7b852`. No tests run.

## Method

- **Confirmed (scripted):** whole-word regex over `Assets/Scripts/Tests` (483 files), `Assets/Scripts/Editor` (197), production (rest, excl. `Plugins`, `ThirdParty`). Count = files naming any old name of the group. Name-based: comments and same-named nested types inflate counts a little.
- **From reviews:** counts copied from module notes and `Q*` notes, marked "review".
- Effort: **M** mechanical (rename / using / delete stub, IDE or script) · **R** rewrite (fixture setup or assertions change).

## Type and member renames (decided unless marked)

| Change | Test files | Editor files | Prod files | Breakage | Effort |
|---|---:|---:|---:|---|---|
| `IEntity.HealthModel → IEntity.Status` (retype) | 48 `IEntity` fakes in 44 files + 10 files calling `.HealthModel` | 0 | 137 call files | fakes rename/retype property; callers retype | M (one script) |
| `IHealthModelObserver` member changes (plan 08 step 3) | 55 fakes in 54 files; 66 files name it | 0 | 49 | every fake gains/loses members | M, large |
| `IHardPointModel → IHardPointTarget` (plan 08, **not in decisions**) | 58 | 0 | 29 | rename | M |
| `CombatModifiers` → Shared (namespace move only) | 56 | 1 | 52 | `using` only | M |
| Facade renames, audit list (10 interfaces + 4 impls; **list awaits user approval**) | 36 | 0 | 122 | rename; fakes: `IShipAbilityFacade` 12, `IEntitySelectionFacade` 5, `IHealthFacade` 5 | M |
| `Faction* → Production*` (`FactionUi`, `FactionUiController`, `IFactionPresenter`, `PlayerFactionModel`, `IPlayerFactionModelObserver`, `FactionService`, `IFactionService`) | 14 | 0 | 47 | rename + **Addressables address `FactionUi`** (`BattleAssetPreload.cs:40`, `AssetGroups/Ui.asset`) | M + data |
| `RadarContact → ObstacleContact` | 11 | 0 | 13 | rename (managed type; jobs see `float3`) | M |
| `AttackData → TargetGroup` (+ `AttackDataFactory`, `IAttackDataFactory`) | 9 | 0 | 28 | rename | M |
| UI misnamed controllers (`MarqueeSelectionPresenter`, `SuperWeaponPresenter`, `MiniMapMarkerPresenter`, `UnitActionsPresenter`, `PauseMenuRouteUiController`, `CinematicCameraPresenter`, `MarkerInputController`, `TutorialSetupHintsController`) | 8 | 0 | 14 | rename; no prefab key (Q5) | M |
| `ISquadron → ISquadronFacade` | 7 (3 fakes) | 0 | 15 | rename | M |
| `ImpactEffectPresenter → ImpactEffects` | 7 | 0 | 17 | rename | M |
| `<Effect>View → <Effect>Vfx` (11 types, Q3) | 6 | 3 (`AloDerivativeBuilder`, `ShipWreckBuilder`, `UnitHelperMeshStripper`) | 28 | rename; keep `.meta` GUID; prefab names/addresses unchanged | M |
| `SkirmishScope → BattleScope` (+ per-feature registration split) | 5 | 4 | 5 | rename; split changes registration classes → `RealEntityCompositionTests` | M / R (split) |
| `BattleVictoryModel → EliminationOutcomeRule` | 4 | 0 | 6 | rename; `BattleVictoryModelTests` uses reflection | M |
| `StructureStatusIcon* → SiteStatusIcon*` (7 types) | 4 | 0 | 9 | rename; no type-name load key | M |
| `StationFacingService → SpawnFacingService` (+ `CenteredStationFacing`) | 3 (2 fakes) | 0 | 9 | rename + move to `Battle/Map` | M |
| `BattleVictoryService → BattleOutcomeService` | 3 | 0 | 3 | rename; reflection in `BattleVictoryServiceTests` | M |
| `IGameCommand → IGameFlow` | 2 (2 fakes) | 0 | 13 | rename | M |
| `SkirmishOrchestrator → BattleOrchestrator` | 2 | 0 | 7 | rename | M |
| `GameController → GameFlow` | 1 | 0 | 3 | rename | M |
| `IBaseState → IShipState` (plan 01 proposal) | 2 | 0 | 9 | rename | M |
| Health/hardpoint overlays → Ui + `*UiController` | 2 | 0 | 6 | rename + move | M |
| `IWeaponReachFacade` merged into `IUnitCombatObserverFacade` | 0 | 0 | 3 | stations implement merged facade | M |
| `ISimulationSetupPause` folded into `ISimulationLauncher` | 0 | 0 | 4 | — | M |

## Namespace moves (feature-first tree)

- 438 of 483 test files and 84 of 197 Editor files carry `using EmpireAtWar.<production>` (scripted). Average 5.7 usings per test file.
- Usings per root in tests: `Entities` 977, `Services` 594, `Components` 442, `Models` 422, `ViewComponents` 82, `Controllers` 55, `Lifecycle` 28, `Utils` 25, `Ui` 24, `Views` 22, `Ship` 22, `Mvc` 22, `Presenters` 14, `Repository` 11.
- Fully qualified production names inside test bodies: 6 sites in 4 files → compile errors, not silent.
- Tests sit in namespace `EmpireAtWar.Tests.Editor` → they resolve types in root namespace `EmpireAtWar` (8 files) without a `using`. Moving those 8 types adds usings, compile-checked.
- **Name clash:** plan 05/09 namespaces `EmpireAtWar.Battle.Entities.Ship` / `.Squadron` contain classes `Ship` / `Squadron` → `Ship` resolves to the namespace in sibling namespaces (CS0118). Today 22 test files already use namespace `EmpireAtWar.Ship`; 26 test files and 5 Editor files use aliases. Pick `Ships` / `Squadrons` as the namespace word (user already chose `Ships` for the folder) to avoid the alias churn.
- Effort: M. One wave per feature; the IDE moves the `using` lines. Expect ~450 files touched over all waves.

## Deletions

| Deleted code | Tests that exist only for it | Tests that must be rewritten |
|---|---|---|
| Dead base types `IFrameworkObject`, `IService`, `IController`, `IComponent`, `IModelObserver`, `Service`, `Id` props (`IModel`, `Controller*` stay) | none | 0 test files name the interfaces; `Id` stubs in ~31 fakes (plan 01, review) and `RecordingAudio : Service` in 4 Audio fixtures → M |
| `FleetCommandService` + 3 multipliers (Q3 B) | 8 `SetFleetCommand` sites in 7 files: `CombatModifiersTests:53`, `WeaponCadenceTests:136`, `WeaponRangeTests:57`, `WeaponTurnRateTests:163,165`, `HealthModelTests:569,762`, `SquadronHealthModelTests:146,152`, `ShipAbilityServiceTests:204` | delete those cases only (code gone); counts as a test-behaviour commit, not a move |
| `OutcomeRule` enum | — | `ModalRouteInputTests:42,53,149`, `BattleDefinitionTests:29` (asserts preset), pass-through in `BattleSetupSaveTests:84`, `RealEntityCompositionTests:1259,1264`, `SkirmishOrchestratorTests:60–85` (Q1) → M |
| `GameData` → `BattleSession` | — | 6 test files → R (construction changes) |
| `EconomyData.StartMoneyAmount` | — | `EconomyTuningTests:88` (own value); Editor `BalanceGlobalAdapter.cs:19` → M |
| Arc-tracking mode (after user accepts pursuit) | arc-only assertions in `ShipRotationKinematicsTests` (9 constructions) | `ShipNavigationServiceTests` (21 of 22 `CreateReadyComponent`; helper `:1570`), `TitanShipTests:144`, `ShipEngineHardpointTests:33` → R (switch to pursuit; Q2: ~33 call sites) |
| `MoveTo(Vector2)` | 0 test callers (`MoveTo(new Vector2` scan) | — |
| `HealthModel.OnFullyRepaired` | `HealthModelTests:726` | — |
| `MarqueeSelectionUtility` | `MarqueeSelectionUtilityTests` | — |
| `HostedProductionAccess` | — | `ProductionAccessTests` → R |
| `SkirmishFlowSubscriptions` | — | `SkirmishOrchestratorTests:31,49` → M |
| `IPauseMenuRoute`, `ISelectableView`, `TooltipLifecyclePresenter`, `EnemyService` | 0 test refs | — |
| Unused `Plan` parameters | — | 14 test calls; `ShipNavigationServiceTests:750,764`, helper `:1544` pass real contacts → R (feed via fake `IMapObstacleContactProvider`); fake `RecordingShipNavigationService:1848` |

## Constructor and signature changes

| Change | Test files constructing it (`new X(` / `AddComponent<X>`) | Other test files naming it | Breakage | Effort |
|---|---:|---:|---|---|
| `WeaponComponent` split (`WeaponTargets` / `WeaponCandidateTable`) | 7 | 7 | 60 private reflection sites (5 files) | **R** |
| `EnemyStrategicContextBuilder` split | 3 | 2 | 55 reflection sites (2 files) | **R** |
| `Squadron` split (`SquadronOrderRunner`) | 2 | ~35 | 42 reflection sites in `SquadronTargetSelectorTests` (`UpdateOrder`) | **R** |
| `EnemyFactionController` split (production / deployment) | 1 | 1 | `EnemyFactionControllerLifecycleTests` → 3 fixtures (plan 16 A) | **R** |
| `UnitOrderService` split (`FocusFireSplit`, `AttackMoveLayout`…) | 3 | 0 | ctor; 7 `IUnitOrderService` fakes unaffected if interface stays | M–R |
| `EnemySquadronCommander` (plan 16) | 2 | 1 | 43 reflection sites | R |
| `Entity` ctor (`IHangarLaunchEvents[]`, base `Entity` loses squadron knowledge) | 17 | 27 | `new Entity(…, Array.Empty<IHangarLaunchEvents>())` in 12 files (plan 09) | M |
| `SimulationResetService → IBattleResettable` entries | 0 | 0 | composition only → `RealEntityCompositionTests` | M |
| Ship factory returns `IEntity`; structure factories return `IEntity` | 1 (`ShipFactory`) | `RealEntityCompositionTests` (16 factory calls) | `CheatServiceTests`, `EnemyFactionControllerLifecycleTests`, `ReinforcementInteractionTests`, `BattleSaveServiceTests` (Q2) | R |
| Pace cluster → `Battle/Orders`, `PaceClusterTuning` ctor | — | `PaceClusterBuilderTests`, `PaceClusterTests` | one ctor arg | M |
| Loss identity: `TypeId` on `IStructureKindFacade` | — | 1 fake (`EnemyUnitCommanderTests`) | fake gains member | M |
| `HealthModel` / `IHealthModelObserver` (54 fakes) | 9 construct `HealthModel` | 57 name it | `EstimateLoss` → static helper: **no** interface change (Q3 B) | M |

## Behaviour-change waves (own plan, own tests; never with a move)

| Wave | Fixtures asserting today's behaviour | New / changed tests | User check |
|---|---|---|---|
| Survival defeat: host-only, wave runner is the only `Lose()` caller | `SurvivalGameplayTests.StationLossDuringPreparation_EndsSurvival:67–78`, `SurvivalCoopTests.Outcome_DefendersLoseOnlyWhenEveryHumanStationHasFallen:116–126` (GameFlow) | move both to the wave runner; add client-side "replicated defeat only" case | two-PC match |
| Second station needs main level 2 from data (human + AI) | `FactionUnitAvailabilityTests` (presenter unlock incl. `SecondStationLevelUnitRequest`, Economy), AI side: `EnemyProductionDecisionModelTests`, `EnemyFactionControllerLifecycleTests` (hard-coded 2; exact lines not verified) | one test: human and AI read the same data field (no literal level) | in-game unlock |
| Host rejects purchase of locked units (one check in `FactionService.TryPurchaseUnit`) | none asserts acceptance of a locked unit | new Economy test: locked unit rejected, unlocked accepted; Networking: client command for a locked unit rejected on host | online purchase |
| `Ship.OnRelease` → death event (inactive dead ship frees its slot) | `CheatServiceTests`, `EnemyFactionControllerLifecycleTests`, `ReinforcementInteractionTests`, `BattleSaveServiceTests` (Q2) | new: ship dying while inactive frees its slot | — |
| "Enemy fleet approaching" quiet period on battle time | `FactionAnnouncementTests.EnemyFleetAnnouncesFirstRevealThenRequiresAQuietPeriod:433` (Audio; file has 87 private reflection sites) | advance a fake battle clock, not real time; both copies (`ThreatNotifier.cs:25`, `FactionAnnouncementService.cs:32,275`) | Fast speed in game |
| Time scale: battle orchestrator is the single writer | name `timeScale`: `SkirmishOrchestratorTests`, `NetworkTickReplicationTests`, `RealEntityCompositionTests`, `BattlePerformanceCaptureReportTests`, `LoadingUiIsolationTests` (explicit `EditorPlayMode`) | Q1: teardown resets 1; client applies host scale | exit-to-menu, online pause |
| FleetCommand multipliers removed | 8 sites listed under Deletions | — | — |

## Categories to run per kind of change

Use the `AGENTS.md` table; this is the union per wave. `Core` = dependency test + `SerializedReferenceTests`; `Composition` = `RealEntityCompositionTests` (~60 s).

| Wave | Categories |
|---|---|
| Core / Lifecycle / `Mvc` namespace | `Core`, `Composition`, `GameFlow`, `Navigation`, `Audio` |
| Composition renames + scope split | `Composition`, `Core`, `Ui`, `Audio`, `Combat`, `Squadrons`, `BattleInput` |
| Flow renames, `OutcomeRule`, `GameData` | `GameFlow`, `Ui`, `BattleInput`, `Simulation`, `Composition` |
| Ships / Navigation moves, `Plan` params, `ObstacleContact` | `Ships`, `Navigation`, `Vision`, `Combat`, `EnemyAi`, `Abilities`, `Composition` (Navigation explicit sweep only on user request) |
| Combat (`TargetGroup`, `Vfx`, `CombatModifiers` move) | `Combat`, `Health`, `Ships`, `Squadrons`, `Abilities`, `Vision`, `Core`, `Composition`, **`Capture`** (holds `TargetSelectionCaptureTests`) |
| `IEntity.Status`, `IHealthModelObserver` | `Health`, `Abilities`, `BattleInput`, `Combat`, `EnemyAi`, `Audio`, `Economy`, `Capture`, `Core`, `Squadrons`, `Networking`, `Ui`, `GameFlow`, `Composition` → ask the user for one full EditMode run instead |
| Facade renames | `Core`, `Composition` + categories of the fakes: `Abilities`, `EnemyAi`, `BattleInput`, `Audio`, `Health` |
| Abilities namespace (`[MovedFrom]` × 24) | `Abilities`, `Squadrons`, `Ships`, `EnemyAi`, `Networking`, `Audio`, `Composition` |
| Economy `Production*` + `FactionUi` address | `Economy`, `Ui`, `BattleInput`, `EnemyAi`, `GameFlow`, `Audio`, `Core` |
| Map / Capture / `OwnedCircle*` → Vision | `Map`, `Capture`, `Vision`, `EnemyAi`, `Navigation` |
| Enemy AI moves / splits | `EnemyAi`, `Combat`, `Navigation`, `Capture`, `GameFlow`, `Economy`, `Composition` |
| Networking messages namespace (protocol 4 → 5) | `Networking`, `GameFlow`, `Capture`, `Core` |
| Saves / Settings | `GameFlow`, `Ui`, `Networking`, `Abilities` |
| UI moves / renames (Q5) | `Ui`, `BattleInput`, `Health`, `Economy`, `Abilities`, `Core` |
| `Tutorial/` top-level | no category today → compile + `Composition` + new `Tutorial` row |
