---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 01 Foundation — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only; follows its `Phase 4 — review procedure` and `User decisions (2026-12-02)`. Reviewed 2026-12-02: 70 files read in full, references checked with Grep + Serena. No source edits, no tests run.

## Scope

- `BaseSystem/` (root, `DependencyInjection`, `Patterns`), `Utils/*`.
- `Services/Timing`, `Coroutine`, `IdGeneration`, `Layer`, `Pooling`, `Diagnostics`, `Versioning`, `Analytics`.
- 69 files / 3.9 k lines. `BaseSystem/Ui` belongs to plan 19.

## First-pass leads

- **Changed.** "Must depend on nothing above it; references Game Flow 30, Composition 15, Squadrons 9, Entity Core 9, Persistence 6." Real outward edges are 13 files (list in `Contracts → Outward references`). "Composition 15" = `EmpireAtWar.Lifecycle` namespace, which lives in `Services/VContainer/Lifecycle` but holds no VContainer type. "Squadrons 9" = one file (`PerformanceAnalyticsSampler` → `SquadronRegistry`).
- **Confirmed.** `BaseSystem/IGameCommand` names `BattleDefinition` (`Entities/Game`) and `BattleSave` (`Services/Saves`). Also 3 unused usings (`Entities.Planet`, `Entities.Map`, `Models.Players`). → plan 04.
- **Confirmed + extended.** `Model`, `Service`, `Controller`, `Data` sit in `EmpireAtWar.Mvc`. `IFrameworkObject.Id`, `Controller.Id`, `Service.Id`, `EntityView.Id`, `MonoComponent.Id` have **0 readers** (Serena: no references to `IFrameworkObject/Id`, `Controller/Id`, `EntityView/Id`, `Ship/Id`). `MonoComponent.Id` is never assigned → always `null`. Verdict per type in `Findings F2`.
- **Refuted in part.** `Controller<TModel>` users: only `GameController` and `EnemyFactionController`. `PlayerController`, `MatchRules`, `PlayerSlot` do not derive it (`MatchRules` is `static`, `PlayerSlot` is `sealed` plain).
- **Confirmed: not a visitor.** `IVisitor<T>` has 1 user: `IReinforcementVisitor : IVisitor<ISpawnShipUi>`. It is a row → list callback (`SpawnShipUi` calls `Handle(this)` on click, `OnRelease(this)` on release). Answer in `F3`.
- **Confirmed.** `Services/Timing/BattlePerformanceCapture` (753 lines, static `_instance`, file IO, spawns `git`) is developer diagnostics, not timing. So are 8 sibling files.
- **Confirmed, with detail.** Lifecycle interfaces can move to `Core` with zero `using` changes (namespace already `EmpireAtWar.Lifecycle`). See `F5`.
- **Refuted.** `PlanarGeometry.GetCircleBounds` returns `UnityEngine.Bounds`. The only project `Bounds` is `internal struct WeaponFacingSweepJob.Bounds` (nested, `Components/Weapon/WeaponFacingSweepJob.cs:94`) → cannot collide.

## Inventory

Verdict: K keep, R rename, M move, S split, D delete. Users = production files outside the type's own file (tests in brackets).

### BaseSystem

| Type | Kind | Lines | Purpose | Users | Verdict |
|---|---|---|---|---|---|
| `Controller` | abstract class | 17 (file) | base, `Id => GetType().Name` | only `Controller<T>` | D |
| `Controller<TModel>` | abstract class | — | holds `Model` | `GameController`, `EnemyFactionController` | D (inline field) |
| `IController` | interface | 6 | marker, `Id` | `EntityView` + 6 entities restate it | D |
| `IComponent` | interface | 6 | marker, `Id` | 8 component interfaces | D |
| `IService` | interface | 6 | marker, `Id` | 20 service interfaces + `BattleVictoryService` | D |
| `IFrameworkObject` | interface | 7 | `string Id` | the 3 markers | D |
| `Service` | abstract class | 7 | explicit `Id` | 24 classes (+4 test doubles) | D |
| `IModel` | interface | 6 | marker, constraint of `Controller<T>` | `GameData`, `MiniMapData`, `EnemyFactionModel`, `MiningFacilityModel` | D |
| `IModelObserver` | interface | 6 | marker | 16 observer interfaces; never read | D |
| `Model` | abstract class | 6 | pure-model marker, constraint of `MonoComponent<T>` | 30 models | K, R namespace |
| `MonoComponent<TModel>` | abstract MonoBehaviour | 25 (file) | `Model`, `SetModel`, virtual `Release` | 9 components | K, drop `Id`, S file |
| `IMonoComponent` | interface | (same file) | `Release()` for `EntityComponentLifecycle` | 15 | K, S to own file |
| `Data` | abstract ScriptableObject | 8 | marker; constraint of `DynamicEntityInstaller<,TData>` | 49 assets types (`ShipData`, `SquadronData` via `Mvc.Data`) | D (low priority) — see Open questions |
| `IAssetService` | interface | 13 | asset loading | 39 (+7) | M → `Platform/Assets` |
| `IGameCommand` | interface | 17 | start/load battle, exit | 11 (+2); 2 impls (`GameController`, `OnlineHostGameCommand`) | M → `Battle/Flow`, R |
| `EntityBindType` | enum | 8 | DI keys `ViewTransform`, `HealthData` | 20 (+3) | M → `Battle/Entities/Shared` |
| `IBaseState` | interface | 13 | ship order state | 7 ship states + `ShipStateMachine` (+2) | M → `Battle/Entities/Ship/States`, R `IShipState` |
| `IVisitor<T>` | interface | 8 | — | 1 (`IReinforcementVisitor`) | D |

### Utils

| Type | Kind | Lines | Purpose | Users | Verdict |
|---|---|---|---|---|---|
| `PlanarGeometry` | static class | 83 | XZ-plane math | 51 (+11) | K |
| `Vector2Range` | `[Serializable]` class | 26 | 2D clamp range (`Range<T>` from `ScriptUtils` package) | 25 (+21) | K, R namespace |
| `VelocitySmoothing` | static class | 25 | camera velocity | `CameraService` (+1) | M → `Platform/Camera` |
| `NumericsConversionExtensions` | static class | 35 | Unity ↔ `System.Numerics` | 8 files: Movement, Squadron, Camera, Input, saves | K |
| `NativeArrayBuffer` | internal static | 16 | grow `NativeArray` | 5, all `Components/Weapon`, `ViewComponents/Weapon` | K (generic) |
| `INotifier<T>`, `IObserver<T>` | interfaces | 10, 6 | push observer | 51 / 62 (+12) | K, R namespace |
| `ReplayNotifier<T>` | class | 48 | value + replay on subscribe | 2 (+7) | K |
| `RandomFromArray<T>` | `[Serializable]` abstract | 17 | random pick | only base of `RandomAudioClips` | merge into `RandomAudioClips` |
| `RandomAudioClips` | `[Serializable]` class | 18 | random clip | 4 Audio files (+1) | M → `Platform/Audio` |
| `SequenceExtensions.KillExt` | static | 12 | DOTween kill | `ShipMovementTweenPlayer` | K |
| `SubclassSelectorAttribute` | attribute | 11 | `[SerializeReference]` picker | `ShipAbilityDefinition` + Editor drawer | K |

### Services in scope

| Type | Kind | Lines | Purpose | Users | Verdict |
|---|---|---|---|---|---|
| `ISlowTickService`, `ISlowTickable`, `SlowTickService` | interface ×2, class | 9, 8, 65 | spread 1 s work across frames | FogOfWar component, MiniMap presenter (+3 with doubles) | K → `Core/Timing` |
| `TimerPoolTick` | class | 21 | ticks package `TimerPoolService` | `ProjectScope` | K → `Core/Timing` |
| `ICoroutineService`, `CoroutineService` | interface + MonoBehaviour (1 file) | 53 | coroutines | **0 consumers**; only `ProjectScope` registers it + `ProjectContext.prefab` | D |
| `IUniqueIdGenerator`, `UniqueIdGenerator` | interface + class (1 file) | 51 | authority entity ids | 5 factories, `BattleStartupSequence` comment (+1) | M → `Battle/Entities/Shared`, S file |
| `LayerKey`, `ILayerService`, `LayerService` | enum, interface + class (1 file) | 11, 120 | Unity layer map | 10 (+2): Ship, Squadron, DefendPlatform, MiningFacility, CinematicCamera, Map | K → `Core/Layers`, S file; bring `LayerData` |
| `ViewPool<TView>` | class | 75 | prefab pool | UnitExplosion, UnitWreck, GravityWell, HarmonicBomb | K → `Core/Pooling` |
| `ICrashContext`, `UnityCrashContext` | interface, class | 14, 63 | Unity crash metadata | tracker, `ProjectScope` | M → `Platform/Diagnostics` |
| `BattleCrashContextTracker` | class | 67 | feeds crash metadata | `SkirmishScope` | M → `Platform/Diagnostics` |
| `DebugConsoleService` | MonoBehaviour | 16 | spawns IngameDebugConsole | prefab only | M → `Platform/Diagnostics` |
| `DiagnosticsProbe` | static, dev player only | 24 | crash self-test | — | M → `Platform/Diagnostics` |
| `BuildInfo` | `[Serializable]` class | 53 | build stamp | MainMenu, crash, capture, Editor writer (+1) | M → `Platform/Diagnostics` |
| `IAnalyticsService` + `UgsAnalyticsService`, `DisabledAnalyticsService`, `UgsAnalyticsEvent` | interface, 3 classes | 16, 128, 38, 17 | UGS adapter + null object | Composition only | K → `Platform/Analytics` |
| `MatchStartedData`, `MatchCompletedData`, `MatchAbandonedData`, `MatchAbandonReason`, `SurvivalWaveCompletedData`, `PerformanceSampleData` | DTOs, enum | 9–43 | telemetry plain data | Analytics only | K |
| `MatchAnalyticsTracker`, `SurvivalWaveAnalytics`, `AnalyticsConsentApplier` | classes | 126, 76, 20 | battle → events | Composition | K → `Platform/Analytics` |
| `PerformanceAnalyticsSampler` | class | 125 | per-minute perf sample | Composition (+1) | S (see `F7`) |
| `FrameTimeHistogram` | class | 68 | frame-time buckets | sampler, fps history, capture | M → `Platform/Diagnostics/Performance` |
| `BattleFpsHistory` | internal class, dev only | 102 | fps CSV | sampler (+1) | M → `Platform/Diagnostics/Performance` |
| `BattlePerformanceCapture` (+ nested `CombatWorkload`) | static facade + MonoBehaviour, dev only | 753 | per-frame profiler CSV | `CombatAttackCoordinator`, `BattleMapTelemetry`, sampler, fps history, 3 Editor tools | M + S |
| `BattleBuiltinRecorders`, `BattleCaptureFrame`, `BattleHitchCapture`, `BattleInstrumentActivity`, `BattlePerformanceCaptureMetadata`, `BattlePerformanceCaptureReport`, `BattleSystemAttribution`, `BattleSystemSample` | internal classes/structs, dev only | 12–336 | capture parts | capture; `BattleSystemAttribution` also `OrderedLifecycleCoordinator` | M → `Platform/Diagnostics/Performance` |
| `BattleProfilerMarkers` | internal static | 167 | `ProfilerMarker` catalog | 20 prod files in 12 folders (+1) | K → `Core/Profiling` |

## Contracts

### Exposed (stable, keep)

- `PlanarGeometry`, `Vector2Range`, `INotifier<T>`/`IObserver<T>`, `ReplayNotifier<T>`, `ViewPool<T>`, `NumericsConversionExtensions`, `SubclassSelectorAttribute`.
- `MonoComponent<TModel>` + `IMonoComponent` ↔ `EntityComponentLifecycle` (`Entities/BaseEntity`) releases every `IMonoComponent`; `EntityFeatureBindings.cs:140` checks `component is IMonoComponent`. Both sides consistent.
- `Model` ↔ `MonoComponent<TModel> where TModel : Model`. Constraint is the only reader.
- `ISlowTickService` ↔ `FogVisibilityComponent`, `MiniMapUnitMarkerPresenter`; 2 test doubles (`MiniMapUnitMarkerVisibilityTests`, `FogDetectionEventTests`).
- `ILayerService` ↔ 4 entities + `CinematicCameraPresenter`; `LayerService(LayerData)` built from `Components/Radar/LayerData.cs`.
- `BattleProfilerMarkers` ↔ markers used in Combat, Navigation, Squadrons, Audio, Radar, Ship, EnemyAi; names read back by `BattlePerformanceCapture` recorders.
- `BattleSystemAttribution.Register/Measure` ↔ `OrderedLifecycleCoordinator` (Composition) wraps every Tick/PostTick/LateTick/FixedTick.
- `BattlePerformanceCapture.IsSampling` + `RecordCombatWorkload(CombatWorkload)` ↔ `CombatAttackCoordinator.cs:252-257`. **Two-way**: capture reads `CombatAttackCoordinator.JOB_SELECTION_THRESHOLD`, `TARGET_JOB_BATCH_SIZE`, `COLLECTED_DUE_THRESHOLD` (`BattlePerformanceCapture.cs` `CaptureMetadata`).

### Consumed: outward references (file → type → owner), must leave or invert

| File | Type named | Owner | Removal |
|---|---|---|---|
| `BaseSystem/IGameCommand.cs` | `BattleDefinition`, `BattleSave` | plan 04, plan 18 | Move the interface to `Battle/Flow` |
| `Utils/Math/Vector2Range.cs` | namespace `EmpireAtWar.Models.SkirmishCamera` | wrong namespace | Rename namespace |
| `Services/Layer/LayerService.cs` | `LayerData` | `Components/Radar` (plan 15) | Move `LayerData` beside `LayerService` |
| `Services/IdGeneration/UniqueIdGenerator.cs` | `IMatchSession`, `IEntityLocator`, `IEntity`, `Service` | plan 03 | Move to `Battle/Entities/Shared` |
| `Services/Timing/BattlePerformanceCapture.cs` | `CombatAttackCoordinator`, `FrameTimeHistogram`, `BuildInfo` | plan 07, this plan | Move out of Core; combat pushes its thresholds (`F6`) |
| `Services/Timing/SlowTickService.cs`, `TimerPoolTick.cs` | `using VContainer;` (unused) | — | Delete the using (C2) |
| `Services/Diagnostics/BattleCrashContextTracker.cs`, `ICrashContext.cs`, `UnityCrashContext.cs` | `BattleState`, `BattleDefinition`, `GameMode`, `MapType`, `PlanetType`, `FactionType`, `ILocalPlayer`, `BattleClock`, `IEntityLocator` | plans 03, 04, 13, 14, 18 | Move to `Platform/Diagnostics` (Platform → Battle is allowed) |
| `Services/Analytics/*` (7 files) | Battle/Flow types, `ISettingsApplier`, `IShipService`, `SquadronRegistry`, `SurvivalModel`, `IUserStateNotifier` | plans 04, 05, 09, 18, 20 | Move to `Platform/Analytics` |
| `Services/Analytics/DisabledAnalyticsService.cs`, `UgsAnalyticsService.cs` | `Service` | this plan | Drop base |

- After the moves, `Core` keeps 0 references above itself. Only `Lifecycle` (moved in) and external packages (`ScriptUtils`, DOTween, Unity) remain.

### Plain data at the telemetry boundary (C4)

- Confirmed: all 6 analytics DTOs and `ICrashContext` parameters hold primitives, enums, `string`, `IReadOnlyList<FactionType>`. No live object crosses. No exception to list.
- `BattleFpsHistory(BattleDefinition)` reads a setup object, not a live entity; dev-only. Acceptable.

### Needed by plan 19 (`BaseSystem/Ui`)

- `EmpireAtWar.Lifecycle` (2 files) and `EmpireAtWar.Mvc` (`UiService.cs`, for `IAssetService`). Both resolved by `F5` and the `IAssetService` move.

## Findings

### F1 Module mixes three actors (S1, C2, P9)

- `Core` material: `BaseSystem` bases, `Utils`, `SlowTick`, `Layer`, `Pooling`, `BattleProfilerMarkers`.
- Battle feature code: `IGameCommand` (Flow), `UniqueIdGenerator` (Entities), `IBaseState` (Ship), `EntityBindType` (Entities), `IVisitor` (Reinforcement UI).
- Platform/dev tooling: `Analytics`, `Diagnostics`, `Versioning`, 9 capture files in `Timing`.
- Evidence: commit `2026-11-18 Squadron FPS: … squadron counters` touched `Services/Timing` and `Services/Analytics` together.

### F2 Empty base layer is dead weight (C10, B4, X3)

- `IFrameworkObject.Id` and every implementation: 0 readers (Serena). `MonoComponent.Id` is `{ get; }` with no setter call → always `null`, marked `// remove this`.
- `Id` forces noise: 31 test files carry `public string Id => nameof(...)` stubs; `AudioShipComponent`, `AudioDialogShipComponent`, `CameraService`, `BattleVictoryService`, `EnemyUnitCommander`, `CoroutineService` each restate it.
- `EntityView.Id` (string type name) is why `Ship` exposes `long EntityId` instead of `Id` (`Entities/Ship/Ship.cs:86,97`) → naming confusion with `IEntity.Id`.
- `IService`, `IController`, `IComponent`, `IModelObserver`: no constraint, no `is`/`as`, no `Resolve<>` on them (Grep). Pure markers → zone of uselessness (C10).
- `IModel`: only reader is the `Controller<TModel>` constraint.
- `Controller<TModel>`: 2 users; the base only stores `Model`. Legacy MVC name on non-UI code (AGENTS Architecture: "never give one a Controller name" — rename of the 2 users is plans 04/16).
- Keep: `Model` (AGENTS rule `XModel : Model`; generic constraint; hook for the C9 dependency test "types deriving `Model` import no `UnityEngine`"), `MonoComponent<TModel>`, `IMonoComponent` (real lifecycle contract).

### F3 `IVisitor<T>` — answer to `//todo:review - do we need that gof pattern` (A4, S4)

- No. It is not GoF Visitor (no double dispatch, no element hierarchy). One user, `IReinforcementVisitor`, is a row-click callback with a misleading name (`Handle`).
- Delete `IVisitor<T>` and folder `BaseSystem/Patterns/Visitor`. Plan 13/19: rename `IReinforcementVisitor` → `ISpawnShipRowHost` (`Handle` → `Select`, keep `OnRelease`), or replace with C# events per AGENTS Observer.

### F4 Feature contracts parked in BaseSystem (D1, C2)

- `IGameCommand` (Flow, 2 impls → interface justified by C6), `EntityBindType` (entity DI keys), `IBaseState` (ship states only), `IAssetService` (impl `Services/Repository/CachedAssetService`).
- `IGameCommand` — answer to `//todo: review is it good name`: no. It is not a command object; it is the game's top-level navigation port (`StartBattle`, `LoadBattle`, `ExitGame`). Proposed `IGameFlow` (see Open questions).

### F5 Lifecycle interfaces belong in Core (C2 decision, C5, F4 of main plan)

- Move to `Core/Lifecycle`: `IInitializable`, `ITickable`, `IPostTickable`, `IFixedTickable`, `ILateTickable`, `IOrderedDisposable`, `ILateDisposable`, `LifecycleOrderAttribute`, `LifecycleTickGate` (used by `Entities/Squadron/Squadron.cs`), `LifecycleOrders`.
- `LifecycleOrders` must move too: 26 feature files pass its constants to `[LifecycleOrder]`; leaving it in Composition makes features name Composition. Plan 02 owns shrinking it (user todo `LifecycleOrders.cs:3`).
- Stay in Composition (use VContainer types): `OrderedLifecycleCoordinator`, `LifecycleRegistrationExtensions`, `CleanupFailures`.
- What breaks: nothing at compile time. Namespace stays `EmpireAtWar.Lifecycle`; 285 prod + 15 test files keep their `using`. Risk is only `.meta`/GUID handling (`Risks`).

### F6 Timing ↔ Analytics ↔ Combat cycles (C4, C2)

- `Timing/BattlePerformanceCapture` → `Analytics/FrameTimeHistogram.HITCH_SECONDS`; `Analytics/BattleFpsHistory`, `PerformanceAnalyticsSampler` → `Timing/BattlePerformanceCapture` → cycle.
- `Timing/BattlePerformanceCapture` → `Components/Weapon/CombatAttackCoordinator` constants; `CombatAttackCoordinator` → `BattlePerformanceCapture.RecordCombatWorkload` → cycle.
- Fix 1: one folder `Platform/Diagnostics/Performance` for capture + `FrameTimeHistogram` + `BattleFpsHistory` → cycle becomes internal.
- Fix 2: `CombatAttackCoordinator` passes its 3 thresholds once (e.g. `BattlePerformanceCapture.SetCombatThresholds(...)` called where it already records workload), so capture names no combat type. Combat → diagnostics stays one-way.
- `BattleProfilerMarkers` has no outward type reference (only strings) → safe in `Core/Profiling`. CCP cost accepted: a new feature marker edits Core.

### F7 `PerformanceAnalyticsSampler` serves 3 actors (S1)

- Product analytics (UGS `performance_sample`), developer perf audit (`StartHitchMonitoring`/`StopHitchMonitoring`, `BattleFpsHistory`), squadron debugging (`Debug.Log("[Squadrons] …")` every 10 s via `SquadronRegistry`).
- Split: `PerformanceAnalyticsSampler` (UGS only) + dev-only `BattleHitchMonitor` (hitch window + fps history, `#if UNITY_EDITOR || DEVELOPMENT_BUILD`). Move the squadron log to plan 09 (or delete). Shared per-frame `FrameTimeHistogram` feed: A4 check — the two diverge (UGS window vs audit CSV), so separate histograms are fine.

### F8 `BattlePerformanceCapture` is oversized (S1 smell, 200-line check)

- 753 lines; one actor (developer perf), so not an SRP break, but one marker addition edits 4 parallel lists: index `const`, `_metricNames`, `_markerNames`, `StartMarkerRecorder` call (+ Python columns in `Tools/BattleAudit`). Shotgun surgery inside one file.
- Split: `BattleCaptureMetrics` (one table: name + marker per row → indexes derived), `BattleCaptureMetadataReader` (`CaptureMetadata`, `ReadGit`, `CameraResolution`), `CombatWorkload` own file.
- Static mutable state: `BattlePerformanceCapture._instance`, `_reportWrite`, all of `BattleSystemAttribution`, `BattleInstrumentActivity`. Dev-only (`#if`), compiled out of release → accepted exception (record, do not fix). Main plan says "2 static mutable holders" — this module alone has 4.
- `BattlePerformanceCaptureMetadata.cs` and `BattleProfilerMarkers.cs` lack the `#if` guard the siblings have. Harmless; note only.

### F9 Dead code (X3, B4)

- `ICoroutineService` / `CoroutineService`: no injection site, no resolve, no test. Only `ProjectScope.cs:42,103` (`[SerializeField] CoroutineHost`) and `Assets/Resources/ProjectContext.prefab`.
- `RandomFromArray<T>`: one subclass; merge into `RandomAudioClips` (field `array` keeps its name → serialization unchanged).

### F10 Namespace ≠ folder (F7 of main plan, P9)

- `EmpireAtWar.Mvc` (BaseSystem, 193 prod files import it), `EmpireAtWar.Extensions` (`EntityBindType`), `EmpireAtWar.Models.SkirmishCamera` (`Vector2Range` in `Utils/Math`), `EmpireAtWar` root (`INotifier`, `IObserver`), `EmpireAtWar.Services.CoroutineService` (namespace = class name), `EmpireAtWar.Commands.Game` (`IGameCommand`), `EmpireAtWar.Lifecycle` (in `Services/VContainer`).
- `EmpireAtWar.IObserver<T>` shadows `System.IObserver<T>` inside `EmpireAtWar.*` — Likely, not verified as a bug; works today because namespace members win over `using System;`.

### F11 One-implementation interfaces (C6)

- Remove candidates (same feature, no test double): `ICoroutineService` (deleted with F9), `ICrashContext` (1 impl, same folder; but wraps SDK → see Open questions), `IUniqueIdGenerator` (1 impl, 5 factories in the same `Battle/Entities` feature, 0 test doubles).
- Keep: `IAnalyticsService` (2 impls), `IGameCommand` (2 impls), `ISlowTickService` (2 test doubles, 2 features), `ILayerService` (5 features), `IAssetService` (39 users across features, 7 test files).

### F12 File organization (AGENTS one type per file)

- 2 types in one file: `MonoComponent.cs` (`IMonoComponent`), `CoroutineService.cs`, `UniqueIdGenerator.cs`, `LayerService.cs`. `Controllers.cs` holds 2 (deleted by F2).

### SRP + Common Closure (C8) on real groups

| Group | Recent / likely change | Stays in group? | Actors | Verdict |
|---|---|---|---|---|
| UGS analytics (interface, 2 services, DTOs, trackers) | add event: DTO + interface + Ugs + Disabled + tracker | yes, 1 folder | product analytics | OK |
| Perf capture (9 `Timing` files + `FrameTimeHistogram` + `BattleFpsHistory`) | add marker / column | no: `Timing` + `Analytics` + `Tools/BattleAudit` | developer perf | Merge folders (F6) |
| `PerformanceAnalyticsSampler` | squadron counters (2026-11-18) | no | 3 | Split (F7) |
| Crash diagnostics | add metadata field: interface + impl + tracker | yes | ops/crash triage | OK |
| Layers | add `LayerKey`: enum + `LayerService.Register` + `LayerData` | no: `LayerData` in `Components/Radar` | rendering/physics setup | Co-locate |
| Base markers (`Mvc`) | none since 2026-10-10 | — | none | Delete (F2) |
| `SlowTick`, `PlanarGeometry`, notifiers | rare, additive | yes | shared | OK |

## Proposal

### Target tree

```
Scripts/Core/
  Model.cs, MonoComponent.cs, IMonoComponent.cs      (namespace EmpireAtWar.Core)
  Lifecycle/   IInitializable … ILateDisposable, LifecycleOrderAttribute, LifecycleOrders, LifecycleTickGate   (namespace EmpireAtWar.Lifecycle, unchanged)
  Timing/      ISlowTickService, ISlowTickable, SlowTickService, TimerPoolTick
  Layers/      LayerKey, ILayerService, LayerService, LayerData
  Pooling/     ViewPool
  Profiling/   BattleProfilerMarkers
  Math/        PlanarGeometry, Vector2Range, NumericsConversionExtensions
  Notifications/ INotifier, IObserver, ReplayNotifier
  Collections/ NativeArrayBuffer
  Attributes/  SubclassSelectorAttribute
  Tweening/    SequenceExtensions
Scripts/Platform/
  Analytics/   IAnalyticsService, UgsAnalyticsService, DisabledAnalyticsService, UgsAnalyticsEvent, DTOs, trackers, AnalyticsConsentApplier, PerformanceAnalyticsSampler
  Diagnostics/ ICrashContext?, UnityCrashContext, BattleCrashContextTracker, DebugConsoleService, DiagnosticsProbe, BuildInfo
  Diagnostics/Performance/ BattlePerformanceCapture (split), capture parts, FrameTimeHistogram, BattleFpsHistory, BattleHitchMonitor (new)
  Assets/      IAssetService (beside CachedAssetService, plan 02)
  Audio/       RandomAudioClips
  Camera/      VelocitySmoothing
Scripts/Battle/
  Flow/        IGameFlow (was IGameCommand)
  Entities/Shared/ EntityBindType, UniqueIdGenerator
  Entities/Ship/States/ IShipState (was IBaseState)
```

- `Platform/Diagnostics` is not in the approved tree; it holds crash, build stamp and perf tooling. Alternative: put it under `Platform/Analytics`. See Open questions.

### Rename map

| Old | New |
|---|---|
| namespace `EmpireAtWar.Mvc` | `EmpireAtWar.Core` |
| namespace `EmpireAtWar.Utils`, `.Utils.Random`, root `EmpireAtWar` (notifiers), `.Models.SkirmishCamera` (`Vector2Range`) | `EmpireAtWar.Core` (one namespace for all of Core except `Lifecycle`) |
| namespace `EmpireAtWar.Extensions` (`EntityBindType`) | `EmpireAtWar.Battle.Entities` (plan 03 decides final) |
| `IGameCommand` (`EmpireAtWar.Commands.Game`) | `IGameFlow` |
| `IBaseState` (`EmpireAtWar.Patterns.StateMachine`) | `IShipState` |
| `Services.Timing` capture files | `EmpireAtWar.Platform.Diagnostics` |
| `Services.Analytics` | `EmpireAtWar.Platform.Analytics` |

- `Utils.Random` → `Core`: removes the `System.Random` clash that forces `System.Random` qualification in `RandomFromArray`.

### Deletes

- `IFrameworkObject`, `IService`, `IController`, `IComponent`, `Service`, `Controller`, `Controller<TModel>`, `IModel`, `IModelObserver`, `MonoComponent.Id`, `IVisitor<T>`, `ICoroutineService`, `CoroutineService`, `RandomFromArray<T>` (merged).
- Order: delete `Controller<TModel>` first (`GameController`, `EnemyFactionController` get `private readonly X _model;`), then `IModel`. Removing interface members never breaks implementers; leftover `public string Id` members become dead and can go in the same wave.
- `CoroutineService`: remove `ProjectScope` field + registration and the component on `Assets/Resources/ProjectContext.prefab` through Unity tooling.

### Splits (actor named)

- `PerformanceAnalyticsSampler` → UGS sampler (product analytics) + `BattleHitchMonitor` (developer perf); squadron log → plan 09 (squadron debugging) or delete.
- `BattlePerformanceCapture` → capture host + `BattleCaptureMetrics` + `BattleCaptureMetadataReader` + `CombatWorkload` (one actor; size + shotgun-surgery fix).
- One-type-per-file splits: `IMonoComponent`, `ICoroutineService` (deleted), `IUniqueIdGenerator`, `ILayerService`.

### Interfaces

- Delete: markers above; `IVisitor<T>`; `IUniqueIdGenerator` (C6, optional); `ICrashContext` (C6, optional).
- Move: `IGameCommand` → `Battle/Flow`; `IAssetService` → `Platform/Assets`; lifecycle interfaces → `Core/Lifecycle`.
- Add: none.

### Dependency test seed (C9)

- Rule: files under `Core/` import no `EmpireAtWar.*` namespace except `EmpireAtWar.Core` and `EmpireAtWar.Lifecycle`. Initial exceptions after this wave: none expected.
- Rule: types deriving `Model` import no `UnityEngine` (main plan: 4 known exceptions `RadarModel`, `MapModel`, `HullTarget`, `IHardPointModel`).

### Affected tests (do not run; review when executed)

- Capture/analytics: `Core/BattlePerformanceCaptureReportTests` (uses `BattleFpsHistory.EnsureSchema`), `Core/BattleSystemAttributionTests`, `Core/BuildInfoTests`.
- Timing/ids/layers: `Core/SlowTickServiceTests`, `Core/UniqueIdGeneratorTests`, `BattleInput/CinemaCameraLayerTests`, `EnemyAi/EnemyStructurePlacementServiceTests`, `Ui/MiniMapUnitMarkerVisibilityTests`, `Vision/FogDetectionEventTests`.
- Lifecycle/bases: `Core/EntityComponentLifecycleTests`, `Core/EntityFactoryLifecycleTests`, `Core/RealEntityCompositionTests` (`Composition`), `Core/PostTickLifecycleTests`, `Core/VContainerCompositionTests`.
- Flow: `GameFlow/SkirmishOrchestratorTests`, `GameFlow/BattleSaveServiceTests` (`IGameCommand` stubs), `GameFlow/GameControllerTests`.
- States: `Navigation/ShipPursuitTests`, `Navigation/ShipStopTests` (`IBaseState`).
- Utils: `Navigation/VelocitySmoothingTests`, `Audio/FactionAnnouncementTests` (`RandomAudioClips`), 11 files on `PlanarGeometry`, 21 on `Vector2Range`, 7 on `ReplayNotifier`.
- `Service` base: `Abilities/SuperWeaponTests`, `Audio/MenuFactionAudioTests`, `Audio/MusicServiceTests`, `Audio/ShipSfxBudgetTests` (`RecordingAudio : Service`).
- 22 test files `using EmpireAtWar.Mvc`; 31 test files carry dead `Id` stubs.
- Categories: `Core`, `Composition`, `GameFlow`, `Navigation`, `Audio`, `Ui`, `Vision`, `BattleInput`, `EnemyAi`, `Abilities`.

## Risks

- **Namespace rename `EmpireAtWar.Mvc` → `EmpireAtWar.Core`** touches 193 prod + 22 test files. Mechanical; do it in a dedicated wave with Serena/IDE rename, not by hand.
- **Unity serialization.** `Vector2Range`, `RandomAudioClips`, `BuildInfo` are `[Serializable]` plain classes: field data survives a namespace move. Likely, not verified: none is used under `[SerializeReference]` (that stores the type name). Grep `SerializeReference` before moving.
- **MonoBehaviour / ScriptableObject moves** (`MonoComponent` subclasses, `Data` subclasses, `DebugConsoleService`, `CoroutineService`) must move with `.meta` (Unity `AssetDatabase.MoveAsset`) to keep script GUIDs.
- **Deleting `Data`** changes the base of 49 ScriptableObject classes. Assets reference the concrete script GUID → data survives. Likely, not verified: no asset or code loads by `Data` type (`Resources.LoadAll<Data>`, `FindAssets("t:Data")`). Grep found no `<Data>` usage in production code.
- **`LifecycleOrders` in Core** names feature phases (`HEALTH_INITIALIZE` …). Accepted CCP cost until plan 02 removes order control.
- **`Platform` → `Battle` dependency** from trackers. The approved rules only forbid `Battle` → `Platform/Networking`; confirm `Platform` may name `Battle` value types.

## Open questions

1. `Data` base: delete (49 classes switch to `ScriptableObject`; name clashes with many `Data` properties) or keep as a marker? Recommendation: delete, low priority.
2. Name for `IGameCommand`: `IGameFlow` (recommended), `IBattleLauncher`, or `IGameNavigator`?
3. Where do crash reporting, `BuildInfo` and perf capture live: new `Platform/Diagnostics` (recommended) or inside `Platform/Analytics`?
4. `ICrashContext`, `IUniqueIdGenerator`: delete per C6 (1 impl, no test double) or keep? `ICrashContext` wraps the Unity crash SDK (D5), which argues for keeping it.
5. Squadron `[Squadrons]` log every 10 s in `PerformanceAnalyticsSampler`: still needed? If yes → plan 09; if no → delete.
6. Rename `INotifier`/`IObserver` to stop shadowing `System.IObserver<T>` (62 files)? Recommendation: no, only move namespace.

## User `todo:review` answers in this module

- `BaseSystem/Patterns/Visitor/IVisitor.cs:3` "do we need that gof pattern" → no; delete (`F3`).
- `BaseSystem/IGameCommand.cs:10` "is it good name" → no; `IGameFlow` + move to `Battle/Flow` (`F4`).
- `Services/Analytics/BattleFpsHistory.cs` (2×) "why static method in non static class" → normal C#: `EnsureSchema` and `Quote` use no instance state, so `static` is correct; no helper class needed. Real issue: `Quote` is duplicated in `BattlePerformanceCaptureReport.cs` → one `internal static` CSV helper once both sit in `Diagnostics/Performance`.
- `Services/Analytics/DisabledAnalyticsService.cs` "empty blank class" → this is the Null Object pattern; standard and correct. Alternatives (optional injection, `?.` calls, `#if` at call sites) are worse and break the fail-fast rule. It is also the 2nd implementation that justifies `IAnalyticsService` (C6). Keep; drop the `: Service` base.

## Not verified

- No UML diagram generated (procedure step 8): needs a running Unity Editor; deferred to synthesis.
- `SerializeReference` / `t:Data` asset searches (Risks) not run.
- History of change per group limited to `git log -5` per folder.
