---
type: engineering-reference
system:
  - architecture
  - code-style
created: 2026-12-04
verified: 2026-12-04
verification: Decided by the user 2026-12-04 (Clean Architecture W9 follow-up);
  examples checked against live source.
---
# Code Rules

Project C# rules with reasons and examples. Root `AGENTS.md` → `Code Rules` holds the one-line summary; this note is the detail. Book background (not policy): [[Rules/CLEAN_ARCHITECTURE_RULES]]. Hot paths: [[Rules/BATTLE_PERFORMANCE_GUIDELINES]] → `Refactor conditions`. Tests: [[Rules/TEST_GUIDELINES]].

## Naming (screaming architecture)

- A name states the role in the game, not the pattern (Clean Architecture ch. 21). `IGameCommand` was the game flow → `IGameFlow`.
- Avoid `Manager`, `Helper`, `Handler`, `Command` unless the class is one.
- `Orchestrator` = a scene's entry point only: `MainMenuOrchestrator`, `BattleOrchestrator`.
- `*System` = scene MonoBehaviour that owns many scene objects of one kind: `CaptureSitesSystem`, `ReinforcementZonesSystem`, `FogOfWarSystem`.
- `*Service` = plain C# class behind an interface, stateless or stateful, may tick: `VisionService`, `SlowTickService`, `CheatService`.
  - Decision 2026-12-04 (user, H17): keep the 3 `*System` names; no `*System → *Service` rename.
- No new `Director`, `Flow`, `Sequence` role names. Kept: `GameFlow`, `SimulationDirector`, `SurvivalWaveDirector`, `TutorialDirector`, `BattleStartupSequence`, `CinematicShotSequencer`, `ControlGroupAssignmentFlow`, `ShipDestroyFlow`, `SceneActivationFlow`.
- Facades: `I<Capability>Facade` + `<Capability>Facade`. `Observer` = read-only; `Replica` last for network hooks; `Save` for save hooks. No `Entity` prefix (except `IEntityTransformFacade`); no `Ship` prefix when another unit kind implements it.
- Spawned effects `<Effect>Vfx`; widgets inside a screen `XView`; screens `XUi` + `XUiController`. AI classes keep the `Enemy` prefix.
- Legacy non-UI `*View` names (`MapLayoutView`, `HazardCloudView`): do not copy; rename only when asked.

## Strings and loading

- **No magic strings.** Addressables keys, mixer parameters, shader properties, animator parameters, save keys: one `const` or `static readonly`, declared once, next to its owner. Shader/animator ids via `Shader.PropertyToID` / `Animator.StringToHash` in a `static readonly` field.
  - Example: `MusicService.SOURCE_KEY` (was `"MusicSource"` written twice); `ShipSfxService.SFX_DUCK_VOLUME_PARAMETER`; `MAIN_TEX_ID`, `OPACITY_ID`, `COLOR_ID` shader ids (2026-12-04). The other ~95 shader-property sites already used `static readonly int … = Shader.PropertyToID(...)`.
  - Not in scope: on-screen display text (`"-- FPS"`); that is UI copy, not a key.
- **Load by type; no loose `GameObject` contracts.** Addressables load prefabs only as `GameObject`; that stays inside `CachedAssetService`. Callers use `LoadComponent<T>(key)` and `BeginPreloadComponent<T>(key)`; spawn with `Object.Instantiate<T>(prefab, parent)`.
  - Avoid: `new GameObject(...)` + `AddComponent` for a screen or widget; cloning a live object and stripping its scripts (the deleted `HintElementPreviewView` did this).
  - Example: hint card previews are authored prefabs with a typed `HintPreviewView` root, referenced by `HintDefinition.preview`, spawned once with `Instantiate<T>` (`Prefabs/Ui/Tutorial/Previews/AutoPowerButtonPreview.prefab`).
  - Allowed: a factory's staging parent that keeps a spawned unit inactive until built (`BaseFactory`, `PlanetFactory`).
  - A script-only MonoBehaviour (IMGUI views, no serialized state) needs no prefab: `builder.RegisterComponentOnNewGameObject<T>(Lifetime.Scoped, nameof(T)).UnderTransform(root)`. VContainer creates it on first resolve; if nothing consumes it, add `builder.RegisterBuildCallback(r => r.Resolve<T>())`. Done 2026-12-04: `CheatView`, `EnemyEconomyDebugView`, `NetworkStatusOverlayView`, `HardPointOverlayView`.
  - Preloads are typed: `BeginPreloadComponent<T>`; a mixed batch of prefab types (deferred views + wrecks) uses `BeginPreloadPrefab(key)`. Ui screen prefabs are preloaded by `UiBattlePreload` (Battle may not name Ui types) (2026-12-04).
  - Also done: `MarqueeSelectionView`, `HealthOverlayView`, `BattleMarkerLayer`. A ticking view keeps its tick order when the registration stays at the same line (the coordinator resolves `IReadOnlyList<ITickable>` in registration order); serialized-like inputs (materials) go through `.WithParameter("name", value)` into `[Inject] Construct`.

## Composition and Unity entry points

- **Composition roots register.** `LifetimeScope.Configure` and the `*Module` / `*Registrations` classes call `builder.Register…`. Creating runtime objects there is an exception to justify in a comment, not the default.
- **Unity message methods (`Awake`, `Start`, `OnEnable`, `OnDisable`, `OnDestroy`) touch only Unity-object setup and teardown**: cache own references, subscribe/unsubscribe Unity callbacks (`button.onClick`), release native resources. No `async`, no asset loading, no startup flow, no game rules.
  - Why: Unity calls `Awake` in no fixed order across objects; VContainer makes plain C# classes the entry points so flow and logic leave the MonoBehaviour (VContainer docs: "Plain C# entry point").
  - Logic → plain C# with `IInitializable` / `ITickable` / `IOrderedDisposable` (project `EmpireAtWar.Lifecycle`).
  - Strict for `Core`, `Battle` rules and services. A MonoBehaviour that only Unity can create (root scope, scene objects) starts its plain C# work from `Awake` in one line.
  - Example: `ProjectScope.Awake` only creates `ProjectAssetBootstrap` and starts it; loading moved out of the MonoBehaviour (2026-12-04).
- **Events:** C# events / `System.Action`; never `UnityEvent`. UniTask only for genuinely async work.
- **VContainer picks the constructor with the most parameters, private ones included.** Never add a longer private constructor to a container-built class; share constructor wiring through a private method (`EnemyStrategicContextBuilder.WireCollaborators`, [[Review/Refactoring/Enemy_AI_Layers_And_Group_States]] 8a).

## Time

- Gameplay timers (cooldowns, retry and search intervals, "recently damaged", decision intervals) read `BattleClock.Elapsed`: starts at 0 per battle, frozen while paused or loading, restored from saves.
- Unity `Time.time` only for: visuals and shader-synced effects (`_Time.y`), audio cue spacing, telemetry stamps read by BattleAudit, frame budgets (`realtimeSinceStartup`). `Time.deltaTime` for per-frame motion. `Time.frameCount` for per-frame caches.
- `Battle/Combat` keeps `Time.time` + `Time.frameCount` (CPU hot path; change only as its own behaviour wave).
- Converted 2026-12-04 (37 reads, 12 classes): ship states (`Idle`, `Guard`, `AttackMove`), `ShipThreatSense`, `ShipMoveComponent` repath/facing, `ShipSpawnPoints`, `SquadronLaunchSlots`, `AbilityTargetCoordinator`, `AutoPowerCombatSnapshot`, `SurvivalWaveDirector`, `ShipNavigationService` spacing time, `TeamContactService`, `VisionService` firing reveal (via `FogModule`). `VisionService` has one constructor and always receives its clock (tests pass `() => 0f`).
- Why: `Time.time` counts from app launch, runs during loading and cannot be restored → mixing it with saved or AI timestamps breaks after load (W8-l moved the whole EnemyAi).

## Errors

- `catch` names a specific exception type and states why it is safe to ignore: a comment or a log line. No empty `catch`.
  - OK: `BattleOrchestrator` `catch (OperationCanceledException)` "scene is closing".
  - Fixed 2026-12-04: `SimulationBattleLauncher.LaunchAsync`, `NetworkStatsFiles.Stop` (were empty), `ProjectScope` startup cancellation.
- Fail fast; no constructor null guards; no `?.` on mandatory dependencies (root `AGENTS.md`).

## Order

- Prefer contracts that need no order: an owner calls its parts explicitly, or data/events carry the dependency.
- When order is unavoidable (pooled entity scopes, job batches, late-tick pipeline), declare it: `[LifecycleOrder(...)]` with a named constant in `LifecycleOrders` on the project lifecycle interfaces (`EmpireAtWar.Lifecycle`, built for pooled VContainer scopes).
- Never rely on registration order silently. Order-0 ties still run in registration order today; `BattleScopeTickOrderSnapshotTests` pins them until each is made explicit or order-free.

## Design

- **No speculative patterns.** A pattern, base hook, interface or null object needs a current caller. Deleted examples: `IVisitor<T>`, empty `AssetLifetimeScope` hooks.
- **Interfaces:** at a feature boundary, or when 2+ implementations exist. Inside a feature a concrete class is fine.
  - A test fake counts as an implementation only when the real class cannot run in an EditMode test (Unity scene objects, files, network, Steam, wall-clock time) — Humble Object (ch. 23).
- **The consumer owns the interface** (DIP ch. 11 + ISP ch. 10): the interface sits in the module that calls it and has only the members it needs; the provider implements it.
  - Example: `ISelectableMarker`, `ISelectableMarkers` live in `Battle/Orders/Selection`; `IBattleMarkerLayer` (create, attach, register) extends them in `Battle/Entities/Shared/Markers` (2026-12-04).
- **Same actor → same feature folder (CCP, ch. 13); classes stay separate.** MVP's View/Presenter/Model and an entity's components answer to one actor but are not merged. Never merge look-alikes that serve different actors; name the actor before proposing a merge (SRP ch. 7).
- **A state (or team answer) class owns its feature:** rules, gates, exit rule, orders and the facts other layers read. Other layers never compare the state enum; the machine only switches ([[Review/Refactoring/Enemy_AI_Layers_And_Group_States]] steps 4–5).
- **Plain data leaves the battle.** Save files, network messages, telemetry, menu → battle setup carry primitives, enums, `long` entity ids and Unity value types. Never `IEntity`, models or components. Inside the battle `IEntity` + facades stay.
- **Growing content lives in data.** Closed sets stay enums (`BattleState`, `HardPointType`). Lists that grow with content (ships, squadrons, factions) → ScriptableObject definitions for new code. Existing `ShipType` (81), `SquadronType` (41), `FactionType` move only inside [[TODOs/Refactoring/Faction_Scalability]] Phase 2/3: their ints are saved, their names are save folders and Addressables key parts → needs a save migration and a protocol bump.

## Conventions

- One top-level type per file, file named after the type. No `*Contracts.cs` groups.
  - Exception (user, 2026-12-04): a generic and a non-generic type with the same name share the file named after the non-generic type: `Core/Controllers.cs` (`Controller`, `Controller<TModel>`), `Battle/Economy/Production/Requests/UnitRequest.cs` (`UnitRequest`, `UnitRequest<TKey>`). Why: a filename cannot carry `<T>`; the pair changes together.
- Static methods: `private static` pure helpers are fine in instance classes. `public static` only for named constructors (`Create`, `From`, `Parse`, `ShipRoutePiece.Line`) and `internal` test hooks. The same helper body in 2+ classes → one shared static helper or extension method.
- Enums: one mapping per enum (the data catalog if one exists, else one `XLabels` / `XAssets` class: `BattleOpponentLabels`, `ShipAssets`). Parallel enums use one explicit map, never offset arithmetic.
- Member order: consts → static readonly → `[SerializeField]` (Header groups kept) → injected readonly → mutable state → events → properties → constructor / `Construct` → lifecycle → public → private. A private helper may sit below its first caller. Apply to files you touch.
- Braces on every body, one-line `if`/`else`/loops included. Apply to files you touch until the W0-e formatting commit lands.

## Tests

- Tests use the public API. Reflection into private state only for state-corruption safety tests ([[Rules/RUNTIME_STATE_SAFETY]]).
  - Why: reflection tests break on private renames/splits with behaviour unchanged (W5–W7 converted them before each split), describe structure instead of behaviour, and can set states the code never reaches.
  - Existing reflection tests (~133 files) convert when their class is refactored; no mass rewrite.

## Edge Cases

- Unity's own entry MonoBehaviours (root `LifetimeScope`) need one fire-and-forget async step before any container exists → keep it a private method with a stated reason, never `async void Awake` itself.
- `Time.time` and `BattleClock` agree within one uninterrupted battle; they differ after loading a save, across battle loading time and on restart.
