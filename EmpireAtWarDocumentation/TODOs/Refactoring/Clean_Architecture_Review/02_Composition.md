---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 02 Composition — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only; follow its `Module review procedure`. Read [[Architecture/VCONTAINER_LIFECYCLE]] first.
Reviewed 2026-12-02 against live source. No source edits, no tests run, no diagram generated (step 8 skipped: analysis-only write budget).

## Scope

- `Services/VContainer` (Scopes, Battle/Modes, Battle/Modules, Registrations, Lifecycle), `Services/Factory`, `Services/SceneContext`, `Services/SceneService`, `Services/Repository`.
- Also inventory every installer outside this folder: `EntityInstaller`, `EntityFeatureBindings`, `ShipInstaller`, `SpaceStationInstaller`, `MiningFacilityInstaller`, player installers.
- Measured: 60 files / 3,454 lines (VContainer 45 / 2,390; Factory 3 / 176; SceneContext 1 / 51; SceneService 4 / 253; Repository 7 / 635).

## First-pass leads (verdicts)

| Lead | Verdict | Evidence |
|---|---|---|
| Ca = 98, mostly lifecycle interfaces | **Confirmed** | 155 production files import `EmpireAtWar.Lifecycle` without any VContainer import |
| `using VContainer` in 149 files outside | **Changed** | 149 confirmed, but **75 are unused `using VContainer;`** (Zenject→VContainer migration leftovers). Real use: 74 files (table below) |
| `builder.Register` 642 lines outside vs 488 inside | **Changed** | Production only: 139 registration lines in 9 files outside; ~503 inside. 642 included tests |
| `IObjectResolver` in `HintConditionFactory`, `HintStates`, `HintTargets` | **Confirmed** | Only `TryResolve` of optional feature services; no other production `IObjectResolver` use |
| `Ship.Construct` takes `ContainerLocal<IReadOnlyList<…>>` | **Confirmed, wider** | Also `Squadron` (4), `SpaceStation`, `MiningFacility`, `DefendPlatform`, `EntityInstaller` |
| `LifecycleOrders` todo | **Answered** | `Lifecycle order audit` below |
| `SkirmishScope` 339 lines, ~80 imports, 30+ assets | **Confirmed** | 339 lines, 78 usings, 31 `[SerializeField]`; logic found (mode checks, GameObject creation, `Instantiate(MiniMapData)`, magic prefab keys) |
| Repository = infrastructure gateway | **Confirmed, one leak** | Addressables API only in `Services/Repository` + `MusicService` (loads `AssetReferenceT<AudioClip>` itself). `AssetReference` fields in 5 data assets (acceptable serialized data) |
| Battle modes/modules = good plugin pattern | **Confirmed, bypassed** | 9 `GameMode` checks inside composition + 13 runtime checks elsewhere (below) |

## Inventory

Ring: all `composition` unless noted. Verdict per user decisions C2/C3.

| Type | Kind | Lines | Purpose | Verdict |
|---|---|---|---|---|
| `IInitializable`, `ITickable`, `ILateTickable`, `IFixedTickable`, `IPostTickable`, `IOrderedDisposable`, `ILateDisposable` | interface | 7–8 each | project lifecycle contracts | **move → `Core/Lifecycle`** |
| `LifecycleOrderAttribute` | attribute | 16 | per-phase order | move → `Core/Lifecycle` |
| `LifecycleOrders` | static consts | 35 | 21 order values | move → `Core/Lifecycle`; shrink (audit) |
| `LifecycleTickGate` | class | 9 | stop ticks of one scope (`Squadron` pooling) | move → `Core/Lifecycle` (pure, used by `Squadron`) |
| `CleanupFailures` | internal class | 60 | collect teardown failures; dispose scopes | **split**: `Add/Attempt/ThrowIfAny` → `Core/Lifecycle` (used by `PopupService`); `DisposeContainer/DisposeScope(LifetimeScope)` → `Composition` extension `ScopeTeardown` |
| `OrderedLifecycleCoordinator` | class | 205 | sole VContainer entry point per scope | keep in Composition |
| `LifecycleRegistrationExtensions` | static | 16 | `RegisterLifecycle()` | keep in Composition |
| `IBattleMode`, `BattleModes` | interface + static switch | 11 + 20 | one mode's battle services | keep; `BattleModes` is the only allowed `GameMode` switch |
| `SkirmishMode`, `SurvivalMode`, `SimulationMode` | class | 31/54/31 | mode registrations | keep; `SurvivalMode` loads `SurvivalWaveData` (fine) |
| `TutorialMode` (in `Services/Tutorial/Guided`) | class | 24 | tutorial mode registrations | **move → `Composition/Battle/Modes`** (sole mode outside) |
| `IBattleModule`, `BattleModules` | interface + class | 21 + 43 | optional feature plugin | keep |
| `CaptureSitesModule`, `EconomyModule`, `FogModule`, `SuperWeaponsModule` | class | 70/89/40/53 | feature registrations | keep; `EconomyModule` creates `CheatView`/`EnemyEconomyDebugView` GameObjects (acceptable composition) |
| `NetworkBattleRegistrations` | static | 99 | offline/host/client services | keep |
| `AssetRegistrations` | static | 14 | load `typeof(T).Name` + register | rename → extension `builder.RegisterAsset<T>(assets)` |
| `BattleDataRegistrations`, `BattleNotificationRegistrations`, `HintRegistrations`, `MapRegistrations`, `ProductionAccessRegistrations`, `TooltipRegistrations`, `UiRegistrations` | static | 14–34 | per-feature registration | keep |
| `SkirmishServiceRegistrations` | static | 111 | grab-bag: audio, VFX, input, camera, selection, navigation, radar, wreck | **split by feature** (15-parameter signature) |
| `AssetLifetimeScope` | MonoBehaviour base | 49 | parent defaulting, `Assets`, owned asset release, lifecycle | keep |
| `ProjectScope` | scope | 172 | boot: Addressables init, preload, `GameData` copy, project services | keep; see `todo:review` answers |
| `LoadingScope`, `MainMenuScope`, `PlanetScope` | scope | 20/84/23 | scene/planet wiring | keep |
| `SkirmishScope` | scope | 339 | battle scope for every mode | **rename → `BattleScope`**; move logic out (Findings) |
| `EntityLifetimeScope` | scope | 48 | per-unit scope; implements `IEntityScopeRelease`, `IEntityPoolActivation` | rename → `EntityScope` |
| `EntityScopeOwnership` | class | 27 | owns/releases entity scopes (Dispose 1000) | keep |
| `HumanPlayerScope`, `AiPlayerScope` | scope | 105/85 | player wiring | keep; `RegisterPlayerServices` static used by `PlayerCoreInstallerTests` |
| `PlayerScopeBootstrap` | class | 163 | builds player scopes, AI takeover swap, hosted AI level link | keep; **add interface** for outside callers |
| `BaseFactory` | abstract class | 71 | spawns entity child scope | **convert → concrete `EntityScopeSpawner`** (composition), factories hold it |
| `PlanetFactory` | class | 78 | planet scopes (Dispose 200) | keep in Composition; add `IPlanetFactory` in `Battle/Map` |
| `UnitFactoryRegistrations` | static | 27 | per-player factories + `SecondStationLevelModel` | keep; move `SecondStation*` registration to station feature installer |
| `DynamicEntityInstaller<TEntity,TData>` | abstract `IInstaller` | 51 | common entity registrations | move → `Composition/Entities`; namespace `EmpireAtWar` root today |
| `ISceneService`, `SceneService`, `SceneType`, `SceneData` (+`ISceneModelObserver`) | platform | 14/163/10/66 | scene loading | move → `Platform/Scenes`; rename class `SceneService` → `SceneLoader` (namespace collision); delete empty `ISceneModelObserver` |
| `IAssetHandleLoader`, `AddressableHandleLoader`, `CachedAssetService`, `AssetMappingData`, `BattleAssetPreloader` | infrastructure | 10/114/141/28/54 | Addressables gateway + handle cache | move → `Platform/Assets` |
| `BattleAssetPreload` | static | 226 | battle content key lists (factions, ships, UI keys, CR70/Providence) | **move → `Battle/Flow/Startup`** (battle knowledge, not asset tech) |
| `BattleAssetWarmup` | class | 62 | paced prefab warmup after Running | move → `Battle/Flow/Startup` |

### Installers outside this folder (allowed by C2: registration code)

| File | Lines | Registrations | VContainer API |
|---|---|---|---|
| `Entities/BaseEntity/EntityFeatureBindings.cs` | 146 | 32 | `IContainerBuilder`, `Lifetime`, `Keyed`, `VContainer.Unity` |
| `Entities/BaseEntity/EntityInstaller.cs` | 29 | 4 | + `VContainer.Internal.ContainerLocal` |
| `Entities/Ship/ShipInstaller.cs` | 129 | 32 | + `Resolve` |
| `Entities/Squadron/SquadronInstaller.cs` | 91 | 29 | |
| `Entities/SpaceStation/SpaceStationInstaller.cs` | 74 | 16 | |
| `Entities/DefendPlatform/DefendPlatformInstaller.cs` | 60 | 9 | |
| `Entities/MiningFacility/MiningFacilityInstaller.cs` | 58 | 8 | |
| `Services/Tutorial/Guided/GuidedTutorialRegistrations.cs` | 24 | 5 | |
| `Services/Tutorial/Guided/TutorialMode.cs` | 24 | 4 | `IBattleMode` |

## Scope map

```
ProjectScope (root, autoRun=false, Build() after async boot)
├─ LoadingScope            (scene)
├─ MainMenuScope           (scene)
└─ SkirmishScope           (battle scene, every GameMode)
   ├─ PlanetScope ×N       (PlanetFactory, Dispose 200)
   ├─ HumanPlayerScope ×N / AiPlayerScope ×N  (PlayerScopeBootstrap, Init -300 / Dispose 300)
   │  └─ EntityLifetimeScope ×N  (BaseFactory → EntityScopeOwnership, Dispose 1000)
```

| Scope | Registers | Exposes to children (non-container) | Serialized assets | Non-wiring logic |
|---|---|---|---|---|
| `ProjectScope` | `IAssetService`, `GameData` copy, `SceneData`, coroutine host, audio mixer, settings repos (`persistentDataPath`), Steam, `OnlineMatchService`, `SceneService`, input, music, analytics | `GameData`, `AssetLoader`, `BattlePreloader` (public props; read by `SkirmishScope`, `SceneService`) | `CoroutineService`, `AudioMixer`, `UiSfxData`, `MapGenerationSettings`, `HardPointHealthSettings` | async boot, Addressables init, preload lists, `Instantiate(GameData)`, scene check → battle preload |
| `LoadingScope` | `LoadingUi`, controller, `SceneActivationFlow` | — | `LoadingUi` | none |
| `MainMenuScope` | tooltip, UI, fade, 20 menu controllers/models, `FactionCatalog` | — | `TeamColorPalette`, `InterfaceSfxData` | none |
| `SkirmishScope` | ~150 battle services; modes, modules, network, map, notifications | `Battle`, `Factions`, `Modules` (read by player scopes) | 31 fields: VFX prefabs, materials, settings, scene systems | `Battle.Mode != BattleSimulation` ×4; `new GameObject` for `HardPointOverlayView`; `Instantiate(MiniMapData)`; collider loads by `"DefendPlatformView"`/`"MiningFacilityView"`; `Parent.Container.Resolve<OnlineMatchService>()` |
| `HumanPlayerScope` | production access, player services, module player/local, reinforcement, hints/tutorial | factories (resolved by `PlayerScopeBootstrap`) | none | mode checks ×2 |
| `AiPlayerScope` | AI services (~30), factories, faction roster | factories | none | mode checks ×2; `faction + "SpaceStationView"` key |
| `PlanetScope` | `PlanetData`, `PlanetComponent`, `PlanetSuperWeaponOrigin` | `View` | 2 components | none |
| `EntityLifetimeScope` | `IEntityScopeRelease`, `IEntityPoolActivation` (transient views of itself) + installer content | — | — | none |

## Container use outside composition

149 production files (excl. `Tests`, `Editor`, this module) import VContainer. Detected by type check (MonoBehaviour ancestry) + API scan, script in session scratchpad (`vc_classify.py`).

| Class | Meaning | Count |
|---|---|---|
| (a) MonoBehaviour with `[Inject]` | allowed (C2) | 41 |
| (b) installer / registration | allowed (composition) | 9 |
| (c) pure C# **really using** VContainer | **violation C2** | 24 |
| (c′) pure C# with **unused** `using VContainer;` | dead import, delete | 75 |
| (d) lifecycle namespace only (`EmpireAtWar.Lifecycle`, no VContainer) | fine after move to Core | 155 |

- (a) includes 5 entity mediators that also take container types: `Ship`, `Squadron` (`ContainerLocal`), `SpaceStation`, `MiningFacility`, `DefendPlatform` (`ContainerLocal` + `LifetimeScope`). Allowed `[Inject]`, but `VContainer.Internal` / `LifetimeScope` parameters are not → see Contracts.

### Full list (c) — 24 files

| Uses | Files |
|---|---|
| `[Key(EntityBindType.ViewTransform)]` ctor param (12) | `Components/FogOfWar/FogVisionSource.cs`, `Components/FogOfWar/SpawnBlockerSource.cs`, `Components/Ship/Selection/ShipBattleMarker.cs`, `Components/Ship/Selection/ShipHullObstacle.cs`, `Entities/BaseEntity/EntityFacades/EntityTransformFacade.cs`, `Entities/BaseEntity/EntityFacades/StructureSaveFacade.cs`, `Entities/MiniMap/Presenter/MiniMapUnitMarkerPresenter.cs`, `Entities/Ship/Abilities/ShipAbilityFacade.cs`, `Entities/Ship/EntityFacades/ShipSaveFacade.cs`, `Services/Enemy/ShipOrderTelemetrySource.cs`, `Services/Repair/RepairSourceFacade.cs`, `Services/UnitExplosion/UnitHullScorchBlasts.cs` |
| `[Key(EntityBindType.HealthData)]` (1) | `Components/Health/Data/ResearchHealthData.cs` |
| `[Inject]` to pick one of two constructors (3) | `Components/Weapon/WeaponModel.cs` (a **model**), `Entities/Economy/Model/EconomyModel.cs` (a **model**), `Services/ShipAbilities/ShipAbilityService.cs` |
| `LifetimeScope` ctor param, passed to `BaseFactory` (5) | `Entities/Ship/ShipFactory.cs`, `Entities/Squadron/SquadronFactory.cs`, `Entities/SpaceStation/SpaceStationFactory.cs`, `Entities/MiningFacility/MiningFacilityFactory.cs`, `Entities/DefendPlatform/DefendPlatformFactory.cs` |
| `IObjectResolver.TryResolve` (3) | `Services/Tutorial/HintConditionFactory.cs`, `HintStates.cs`, `HintTargets.cs` |

- Inside this module, pure C# with VContainer outside wiring: `SceneService` (`LifetimeScope.EnqueueParent`), `PlanetFactory`, `BaseFactory`. Expected for factories that build scopes; `SceneService` is a platform service → violation.

### Code that names Composition types (nothing should)

| Consumer | Composition type | Why |
|---|---|---|
| `Services/BattleService/SimulationResetService.cs` | `PlayerScopeBootstrap` | `Dispose()` + `Initialize()` to rebuild players |
| `Services/Networking/AbandonedPlayerTakeover.cs` | `PlayerScopeBootstrap` | `ReplaceWithAi(...)` |
| `Services/SceneService/SceneService.cs` | `ProjectScope` | `BattlePreloader`, `GameData`, `EnqueueParent` |
| 5 entity factories | `EntityScopeOwnership`, `BaseFactory` | ctor pass-through |
| `Entities/Map/MapGenerationSettings.cs` | `PlanetScope` | serialized prefab dictionary type |
| `Services/BattleService/PlayerUnitFactories` → `Services/Battle` namespace | concrete factories | lookup filled by `PlayerScopeBootstrap` |
| 6 Editor tools | `EmpireAtWar.Services.VContainer` | asset builders touch scopes (Editor; allowed) |

## Lifecycle interfaces → Core (C2)

- Move to `Scripts/Core/Lifecycle/`: `IInitializable`, `ITickable`, `ILateTickable`, `IFixedTickable`, `IPostTickable`, `IOrderedDisposable`, `ILateDisposable`, `LifecycleOrderAttribute`, `LifecycleOrders`, `LifecycleTickGate`, `CleanupFailures` (failure collection part only).
- Stay in `Scripts/Composition/Lifecycle/`: `OrderedLifecycleCoordinator` (needs `VContainer.Internal.ContainerLocal` + VContainer entry points), `LifecycleRegistrationExtensions`, `ScopeTeardown` (new: `DisposeContainer`, `DisposeScope` on `LifetimeScope`).
- After the move: `Core.Lifecycle` → nothing (no VContainer, no Unity). `Composition` → `Core.Lifecycle`, VContainer, `Services.Timing.BattleSystemAttribution` (dev-only). 155 + 41 + 24 files → `Core.Lifecycle` only.
- Namespace today `EmpireAtWar.Lifecycle` already matches no folder; target `EmpireAtWar.Core.Lifecycle` = mechanical rename of ~200 `using` lines (incl. 15 test files). Can ride the Core move wave.

## Lifecycle order audit

Answer to `//todo: trying to control order is bad`: each constant encodes a real dependency. **Coordinators are per scope**, so an order only ranks callbacks of the same scope.

Legend: **Keep** = ordering is the honest solution (frame pipeline or ownership teardown). **Contract** = an explicit contract can remove the constant.

| Constant (value) | Scope / user | Hidden dependency | Verdict |
|---|---|---|---|
| `INPUT_LOCK_INITIALIZE` (-400) | battle / `InputLockService` | enables input action maps before startup code acquires locks in its own `Initialize` | Contract: enable maps in the constructor (or on first `Acquire`). Likely, not verified |
| `INPUT_LOCK_LATE_DISPOSE` (-2000) | battle / `InputLockService` | disables maps after every lock owner released | Keep (teardown ownership) |
| `INTERFACE_SFX_INITIALIZE` (-301) | battle / `InterfaceSfxService`, `AbilityTargetingSfx` | `Initialize` creates the `AudioSource`s; player-scope announcers built inside `PlayerScopeBootstrap.Initialize` (-300) play/subscribe immediately. Test `SuperWeaponAudioTests` pins `< PLAYER_SCOPES_INITIALIZE` | Contract: create sources in the constructor or lazily on first play → constant goes |
| `PLAYER_SCOPES_INITIALIZE` (-300) | battle / `PlayerScopeBootstrap` | child scopes build (and run their own `Initialize`) inside this call; battle-scope consumers at ≥ -200 resolve player services through `PlayerFactoryLookup` | Keep: parent builds children before parent consumers start. Real dependency, owned by composition |
| `CORE_HUD_INITIALIZE` (-200) | battle / `CoreGameUiController` | `Initialize` creates `CoreGameUi`; HUD presenters (`UnitActionsPresenter` via `IUnitActionsViewProvider`, super weapon, production menus) attach to its views at ≥ 0 | Contract: provider creates the view on first access (or the presenters ask the HUD in their own `Initialize` through a method that ensures creation). Likely, not verified whether player-scope UI (built at -300) already reads it |
| `HEALTH_INITIALIZE` (-100) | entity / `HealthComponent`, `SquadronHealthComponent` | hardpoint models are created in `Initialize`; `ShipEngineGlowSync` (comment line 39) and squadron flight read them | Contract: create hardpoint models in `HealthModel` construction / `Construct`; `Initialize` then only subscribes (AGENTS Entity Components rule) |
| `SQUADRON_FLIGHT_INITIALIZE` (-90) | entity / `SquadronFlightComponent` | after squadron health | Contract: goes with `HEALTH_INITIALIZE` |
| `ORDER_INPUT_INITIALIZE` (-100) | battle / `PlayerOrderInputHandler` | subscribes to `PointerGestures.WorldCommanded/WorldCommandPressed`, `UnitOrderInput.QueueWaypointReleased`; it is the only subscriber, so the reason is not visible | **Not verified**: ask user / remove and run `BattleInput` |
| `HUD_PRESENTERS_INITIALIZE` (100) | battle: minimap presenters, `UnitActionsPresenter`; entity: `ShipBattleMarker`, `ShipHullObstacle` | run after default-0 services create views/registries (`MiniMapUiController`, `CaptureSitesSystem`, marker layer data) | Contract per case (lazy view / constructor-created registry). Entity-scope use is a different dependency sharing one name → split or remove. Likely, not verified |
| `SHIP_SFX_TICK` (1000) | battle / `ShipSfxService`, `ShipAmbienceService` | flush sound requests after all gameplay `Tick`s of the frame | Contract: use the existing `IPostTickable` phase (runs after Tick + Update) → constant goes |
| `FIGHTER_POSE_LATE_TICK` (-2000) → `COMBAT_LATE_TICK` (-1000) → `SHIP_SFX_LATE_TICK` (1000) → `NAVIGATION_LATE_TICK` (2000) | battle | frame pipeline: fighters posed → guns fire from this frame's pose (doc on `FighterPoseBatch`) → shot sounds → navigation solves routes requested this frame | Keep. Alternative is one `BattleLateTickPipeline` calling the 4 in code order; it couples 4 features in one class (A4) — only worth it if stages grow |
| `ENTITY_SCOPES_DISPOSE` (1000) | player / `EntityScopeOwnership` | units released before the player services they use | Keep (ownership) |
| `BOLT_FLIGHT_DISPOSE`, `FIGHTER_POSE_DISPOSE` (1100) | **battle** / `BoltFlightBatch`, `FighterPoseBatch` | complete Burst jobs / native buffers before units die | Keep, but **wrong anchor**: compared to `ENTITY_SCOPES_DISPOSE` (player scope). Real neighbour in battle scope is `PLAYER_SCOPES_DISPOSE` (300). Re-anchor; fix `BoltFlightSchedulingTests`, `FighterPoseBatchTests` assertions |
| `PLAYER_SCOPES_DISPOSE` (300) | battle / `PlayerScopeBootstrap` | players before planets and battle services | Keep |
| `PLANETS_DISPOSE` (200) | battle / `PlanetFactory` | planets after units (obstacles, super weapon origins) | Keep |
| `SHIP_SFX_DISPOSE` (-1000) | battle / SFX services | last, so dying units can stop sounds via `ShipSfxHandle` | Keep |
| `CAPTURE_SITE_BUILD_UI_LATE_DISPOSE` (100) | battle / `CaptureSiteBuildUiController` | hides its UI before `PopupService` (LateDispose **literal `1`**, rule break) and UI service | Contract likely: `PopupService.LateDispose` already closes the whole stack. Not verified |

- Net: 8 of 21 constants removable by contracts (`INPUT_LOCK_INITIALIZE`, `INTERFACE_SFX_INITIALIZE`, `CORE_HUD_INITIALIZE`, `HEALTH_INITIALIZE`, `SQUADRON_FLIGHT_INITIALIZE`, `HUD_PRESENTERS_INITIALIZE`, `SHIP_SFX_TICK`, `CAPTURE_SITE_BUILD_UI_LATE_DISPOSE`); 1 unknown (`ORDER_INPUT_INITIALIZE`); 12 are honest teardown / frame-pipeline order.
- Recommended todo replacement: "Order only for ownership teardown and the late-tick frame pipeline; initialization never depends on order."

## Contracts

### Exposed by this module

| Contract | Consumers | Check |
|---|---|---|
| `Core.Lifecycle` interfaces | ~220 files | fine; move to Core |
| `IBattleMode`, `IBattleModule` | `BattleModes`, `SkirmishScope`, player scopes, `TutorialMode` (outside) | plugin works; bypassed (below) |
| `IAssetService` (`BaseSystem`, ns `EmpireAtWar.Mvc`) | modules, registrations, factories, services | clean: no Addressables types |
| `CachedAssetService` concrete | `SkirmishScope`, `AssetLifetimeScope`, `BattleAssetWarmup` (via `.WithParameter(assets)`) | composition-internal; fine |
| `ISceneService` | `GameController`, `LoadingUiController`, `SceneActivationFlow`, `MusicService` | fine |
| `PlayerFactoryLookup` + `PlayerUnitFactories` (in `Services/BattleService`) | `SimulationDirector`, `SurvivalWaveDirector`, `ReplicaEntitySpawner`, `UnitSaveService`, `TutorialDirector` | concrete; exposes concrete `ShipFactory`, `SpaceStationFactory`, … Consumers need only `Spawn*` methods; fine as one battle-boundary type |
| `IEntityScopeRelease`, `IEntityPoolActivation` (in `BaseEntity`) | `Ship`, `Squadron` | correct D2 inversion — reference pattern |
| `BattleAssetPreload.PlatformDataKeys()` | `Components/ViewComponents/Weapon/ShotPoolPrewarmer.cs` | Combat → Repository static; moves with `BattleAssetPreload` to `Battle/Flow` |

### Entity creation path

1. Battle code → `PlayerFactoryLookup.Spawn*(owner, …)` → that player's `ShipFactory` / `SquadronFactory` / …
2. `XFactory.Create` loads data + prefab via `IAssetService`, builds `new XInstaller(...)`.
3. `BaseFactory.Spawn` → staging object → `LifetimeScope.CreateChild<EntityLifetimeScope>` → installer + `RegisterLifecycle()` → `EntityScopeOwnership.Register` → `Build()` → activate.
4. Failure → dispose container, unregister, destroy (fail-fast, rethrow).
- Consumer needs: `PlayerFactoryLookup` (battle scope) or its own player's factory (player scope). It never sees VContainer — only the factories do, through `BaseFactory`'s `LifetimeScope` ctor parameter.

### `ContainerLocal<IReadOnlyList<T>>` (VContainer.Internal)

- **Why needed (confirmed from package source `ContainerLocalInstanceProvider`)**: collection resolution in VContainer merges parent-scope registrations; `ContainerLocal` calls `CollectFromParentScopes(..., localScopeOnly: true)`. Without it an entity would receive battle/player-scope `IMonoComponent`, facades, respawnables.
- Uses: `EntityInstaller` (3: `IEntityFacade`, `IPooledEntityEvents`, `IHangarLaunchEvents`, via `WithParameter` — already composition-side), `Ship.Construct` (2), `Squadron.Construct` (5), `SpaceStation`, `MiningFacility`, `DefendPlatform` (1 each).
- Simplest fix: copy the `EntityInstaller` pattern. Composition extension `WithLocalList<T>()` = `.WithParameter<IReadOnlyList<T>>(r => r.Resolve<ContainerLocal<IReadOnlyList<T>>>().Value)`; installers apply it on `RegisterComponent(View)`; `Construct` takes `IReadOnlyList<T>`. Likely works for `[Inject]` method parameters (VContainer passes parameters to method injection); **verify with `RealEntityCompositionTests`**.
- Structures also take `LifetimeScope` only to `Destroy(_scope.gameObject, delay)` → use `IEntityScopeRelease` like `Ship`. Confirmed.

### `IObjectResolver` in Tutorial hints

- `HintConditionFactory` resolves optional `IBuildQueueCancelObserver`, `IReinforcementPanelObserver`, `IEconomyModelObserver`, `ICaptureSiteDirectory`, `SurvivalModel`; `HintStates` → `ICaptureSiteBuildSelection`; `HintTargets` → `ICaptureSiteDirectory`. Optional because modules/modes may be off.
- Option A (project pattern, [[Architecture/VCONTAINER_LIFECYCLE]]): inject `IReadOnlyList<T>`, empty when the feature is off. No VContainer import.
- Option B: `HintRegistrations` supplies them with `.WithParameter<T>(r => r.TryResolve…)` — resolution stays in composition; hint classes take nullable params.
- Recommend A for interfaces; B for `SurvivalModel` (concrete).

### Battle modes / modules plugin

- `SkirmishScope.Configure` → `BattleModules(Battle, 4 modules)` → `ConfigureBattle` (enabled) / `ConfigureDisabled` (stand-ins) → `BattleModes.Create(Battle…).ConfigureBattle` → shared services. Player scopes call `Modules.ConfigurePlayer(runsAi)` and `ConfigureLocalPlayer`.
- Feature gate = `BattleDefinition.HasFeature` + `BattlePlayer.Has`; `runsAi` prevents client AI. Good D2/S2 shape.
- **Bypass inside composition (9)**: `SkirmishScope` ×4 (`PlayerAutoPowerService`, `BaseMiniMapPresenter`, marker set, analytics only when not simulation), `HumanPlayerScope` ×2 (tutorial / simulation hints), `AiPlayerScope` ×2 (tutorial → `DirectCombatAiState`; simulation → `SimulationModel` param), `BattleNotificationRegistrations` ×1.
- **Bypass at runtime (13 in 9 files, owned by other plans)**: `CoreGameUiController` ×2, `EndGameUiController` ×2, `EndGameUi`, `ControlGroupUiController` ×2, `PauseMenuRouteUiController`, `MiningFacilityFactory` (survival income), `FactionAnnouncementService`, `MusicService`, `LoadGameRouteUiController` ×2. Plus `BattleAssetPreload` ×3 and battle-definition/save types (legitimate: they define modes).

## Findings

| # | Rule | File | Evidence |
|---|---|---|---|
| 1 | X5, C2 | 24 files (list above) | pure C# imports VContainer for `[Key]`, `[Inject]`, `LifetimeScope`, `IObjectResolver` |
| 2 | dead code | 75 files | unused `using VContainer;` |
| 3 | X5, C2 | `Entities/Ship/Ship.cs:110,118`, `Squadron.cs:157–163`, 3 structures | `VContainer.Internal.ContainerLocal` in entity `Construct` |
| 4 | X5 (nothing uses Main) | `SimulationResetService`, `AbandonedPlayerTakeover` | depend on concrete `PlayerScopeBootstrap` and call its lifecycle methods (`Dispose()`/`Initialize()` called by hand) |
| 5 | X5, D1 | `Services/SceneService/SceneService.cs:115,133,164,208,212` | ctor takes `ProjectScope`; calls `LifetimeScope.EnqueueParent`; reads `BattlePreloader`, `GameData` |
| 6 | X5 | `Entities/Map/MapGenerationSettings.cs:19` | data asset typed on `PlanetScope` (composition type) |
| 7 | S3 / plugin bypass | `SkirmishScope.cs` ×4, player scopes ×4, `BattleNotificationRegistrations` | `Battle.Mode != GameMode.BattleSimulation` instead of a mode/module contract |
| 8 | S1, C2 (CCP) | `SkirmishScope.cs` | 58 commits since 2026-10-01 (abilities, AI, VFX, UI, research) → every actor edits one file. Acceptable for Main; conflict hotspot |
| 9 | S1, C3 | `Registrations/SkirmishServiceRegistrations.cs` | 15 parameters; audio + VFX + input + camera + selection + navigation + radar + wreck in one method |
| 10 | logic in Main | `SkirmishScope.cs:186–190, 263–264, 257–262` | builds `HardPointOverlayView` GameObject; `Instantiate(MiniMapData)`; collider keys `"DefendPlatformView"`, `"MiningFacilityView"` |
| 11 | logic in Main | `PlayerScopeBootstrap.cs:103–106` | hosted AI station level link (`HostedFactionLevel`) = faction rule inside composition. Needs two child containers → composition is the right owner; document |
| 12 | wrong folder | `Services/Repository/BattleAssetPreload.cs` | battle content rules (ship lists, `CR70`/`Providence` special case, mode keys) in the asset gateway; `ShotPoolPrewarmer` calls it |
| 13 | D5, X1 | `Services/Audio/MusicService.cs:11–12,33–35` | loads Addressables `AssetReferenceT<AudioClip>` directly, bypassing `IAssetService` (plan 21) |
| 14 | lifecycle rule | `Services/Popups/PopupService.cs:11` | `[LifecycleOrder(LateDispose = 1)]` numeric literal (VCONTAINER_LIFECYCLE forbids) |
| 15 | wrong anchor | `LifecycleOrders.BOLT_FLIGHT_DISPOSE`, `FIGHTER_POSE_DISPOSE` + 2 tests | battle-scope order compared to player-scope constant |
| 16 | F7 namespace | `DynamicEntityInstaller` (`EmpireAtWar`), `Services/VContainer/*` (`EmpireAtWar.Services.VContainer`), `Repository` (`EmpireAtWar.Repository`), `IAssetService` (`EmpireAtWar.Mvc`) | namespace ≠ folder |
| 17 | naming | `SceneService` class in namespace `…SceneService` | needs alias `SceneLoader` in `ProjectScope` |
| 18 | dead code / one type per file | `SceneService/SceneData.cs` | empty `ISceneModelObserver` declared in same file, implemented only by `SceneData` |
| 19 | C2 placement | `Services/Tutorial/Guided/TutorialMode.cs` | 1 of 4 `IBattleMode`s lives outside composition |
| 20 | models import container | `WeaponModel`, `EconomyModel` | `[Inject]` to choose a constructor; model purity rule (AGENTS: no container) |
| 21 | X5 | `SkirmishScope.cs:177` | `Parent.Container.Resolve<OnlineMatchService>()` inside `Configure` (resolve during build). Works; could be a `ProjectScope` property like `GameData` |

### `todo:review` markers in scope (phase 5 answers)

| Marker | Answer |
|---|---|
| `AssetLifetimeScope:11` `_ownedAssets` used in all inheritors? | No: only `ProjectScope` (boot cache) and `SkirmishScope` (battle cache) call `OwnAssets`. Others inherit the parent's `Assets`. Field is needed for those two |
| `AssetLifetimeScope:35` template method nobody inherits | It is not a template method; `OwnAssets` is a protected helper called by 2 inheritors. Keep |
| `ProjectScope:54` async `Awake` | Needed because the container may build only after Addressables init + preload (`autoRun = false`, `Build()` at end). Same behaviour with sync `Awake` calling `BootAsync()`; cosmetic |
| `ProjectScope:70` `"MusicSource"` magic string, `GameObject` type | Key should be a constant owned by `MusicService` (its consumer). `GameObject` is required: `CachedAssetService` caches by `(Type, key)` and `LoadComponent` → `LoadPrefab` → `Load<GameObject>`; preloading as a component type would miss the cache |
| `ProjectScope:74` why instantiate `GameData` | Runtime copy so session state (battle setup, pending save) never writes the asset. Keep the copy; move creation to a `GameData.CreateSession()`-style method or `GameController`; not a DI concern |
| `ProjectScope:85` empty `OperationCanceledException` catch | Fires only when the scope is destroyed during boot; `OnDestroy` already releases loader + assets. Correct; add a one-line comment |
| `ProjectScope:102` static `AssetRegistrations` helper | 1-line "load by type name + register as self/interfaces", used 25×. Make it an `IContainerBuilder` extension `RegisterAsset<T>(assets)` |
| `ProjectScope:147` `AssetMappingData` but `nameof` | Mapping maps a logical key → GUID; `nameof(T)` is that key. Add `BeginPreload<T>()` overload using `typeof(T).Name` (same as `RegisterShared`) |
| `ProjectScope:151` why `GameObject` | Same as `:70` — prefab cache key |

## Proposal

### Target folders (approved tree)

| Old | New folder | Namespace |
|---|---|---|
| `Services/VContainer/Lifecycle/I*.cs`, `LifecycleOrderAttribute`, `LifecycleOrders`, `LifecycleTickGate` | `Core/Lifecycle/` | `EmpireAtWar.Core.Lifecycle` |
| `CleanupFailures` (Add/Attempt/ThrowIfAny) | `Core/Lifecycle/` | same |
| `OrderedLifecycleCoordinator`, `LifecycleRegistrationExtensions`, new `ScopeTeardown` | `Composition/Lifecycle/` | `EmpireAtWar.Composition` |
| `Scopes/*` | `Composition/Scopes/`, `Composition/Scopes/Players/`, `Composition/Scopes/Entities/` | `EmpireAtWar.Composition` |
| `Battle/Modes/*` + `Tutorial/Guided/TutorialMode` | `Composition/Battle/Modes/` | same |
| `Battle/Modules/*`, `NetworkBattleRegistrations` | `Composition/Battle/Modules/`, `Composition/Battle/` | same |
| `Registrations/*` | `Composition/Registrations/` | same |
| `Factory/BaseFactory`, `UnitFactoryRegistrations`, `PlanetFactory`, `SceneContext/DynamicEntityInstaller` | `Composition/Entities/` | same |
| `SceneService/*` | `Platform/Scenes/` | `EmpireAtWar.Platform.Scenes` |
| `Repository/` (loader, cache, mapping, preloader) | `Platform/Assets/` | `EmpireAtWar.Platform.Assets` |
| `BattleAssetPreload`, `BattleAssetWarmup` | `Battle/Flow/Startup/` | `EmpireAtWar.Battle.Flow` |
| `BaseSystem/IAssetService` | `Core/` | `EmpireAtWar.Core` (plan 01 owns) |
| Entity installers (`ShipInstaller`, …, `EntityFeatureBindings`, `EntityInstaller`) | stay beside their entity (C2: installers allowed) | feature namespace |

### Rename map

- `SkirmishScope → BattleScope` (hosts all 4 modes).
- `EntityLifetimeScope → EntityScope`.
- `SceneService → SceneLoader` (class; removes alias).
- `BaseFactory → EntityScopeSpawner` (concrete, injected; factories stop inheriting).
- `AssetRegistrations.RegisterShared<T>(builder, assets) → builder.RegisterAsset<T>(assets)`.
- `EntityLifetimeScope`'s `IEntityScopeRelease` pattern → also used by `SpaceStation`, `MiningFacility`, `DefendPlatform` (drop `LifetimeScope` field).

### Changes that remove VContainer from pure C# (C2)

1. Delete 75 unused `using VContainer;`. Zero risk; compile only.
2. `[Key(EntityBindType.ViewTransform)] Transform` (12 files): register the view transform as a small project type, e.g. `EntityViewTransform { Transform Value }`, unkeyed, in `DynamicEntityInstaller`; consumers take it. `[Key(HealthData)]` → `ResearchHealthData` gets its base data via `WithParameter` in `EntityFeatureBindings`. **Conflicts with AGENTS "A unit's own Transform is injected with `EntityBindType.ViewTransform`"** → open question.
3. `[Inject]` constructor choice (3): keep one public constructor; turn the second into a static factory or `internal` (tests), or register with a lambda in composition.
4. Entity factories: take `EntityScopeSpawner` (composition) whose `Spawn(prefab, pos, rot, IInstaller)` hides `LifetimeScope`; factory files lose `using VContainer.Unity`.
5. `ContainerLocal` in entities → `WithLocalList<T>()` in installers (Contracts).
6. Hints: `IReadOnlyList<T>` optional sources (Contracts).
7. `SceneService`: inject `BattleAssetPreloader` and `GameData` (register in `ProjectScope`); move `EnqueueParent` behind `ISceneScopeParent { IDisposable EnqueueAsParent(); }` implemented by `ProjectScope`. Check first whether `AssetLifetimeScope.Awake` parent defaulting already makes `EnqueueParent` redundant (likely, not verified).
8. `PlayerScopeBootstrap` consumers: add `IPlayerScopes { void Rebuild(); void ReplaceWithAi(BattlePlayer ai); }` in `Battle/Flow`; `SimulationResetService` stops calling `Dispose()`/`Initialize()` by hand.
9. `PlanetFactory`: `IPlanetFactory` in `Battle/Map` for `PlanetSpawner`; `MapGenerationSettings` prefab type stays (serialization risk) or moves with the open question.

### Mode bypass

- Add one capability to the mode contract instead of 9 `!= BattleSimulation` checks: e.g. `IBattleMode.IsPlayerMatch` (or `BattleDefinition.IsPlayerMatch`). Composition registers HUD markers, auto power, analytics, notifications UI, hints when true.
- Tutorial-specific AI (`DirectCombatAiState`) → `TutorialMode.ConfigureAiPlayer(...)` hook, or keep the one check. Choose the smaller diff in synthesis.
- Runtime UI checks (13) → owned by plans 04 / 19 / 21; same capability can feed them.

### SRP + Common Closure (C8)

| Group | Actors | Recent changes | Stays in group? | Verdict |
|---|---|---|---|---|
| `SkirmishScope` + `SkirmishServiceRegistrations` + `MapRegistrations` + `BattleDataRegistrations` | every feature team (combat VFX, AI, abilities, UI, audio) | 58 + 16 commits since 2026-10-01 | No: each feature change also edits Main | Split by feature: `AudioRegistrations`, `CombatVfxRegistrations`, `InputRegistrations`, `SelectionRegistrations`, `NavigationRegistrations`, `AbilityRegistrations`, `MiniMapRegistrations`, `SaveRegistrations` (static, Composition/Registrations). Feature change → 1 feature file + its registration file |
| Battle modules (`EconomyModule`, …) | one feature each | `EconomyModule` 8 commits | Yes | reference shape |
| Player scopes + `PlayerScopeBootstrap` | AI team, economy, online takeover | 12 / 14 | mostly | keep; extract AI registrations into `EnemyAiRegistrations` if plan 16 splits AI |
| `ProjectScope` + Repository | platform (boot, assets, settings, online) | 18 | yes | keep |
| `BattleAssetPreload` + `BattleAssetWarmup` | battle startup / perf | — | no: changes with unit rosters, not asset tech | move to `Battle/Flow` |

### Dependency-direction test (C9 sketch)

- `Tests/Editor/Core/DependencyDirectionTests.cs`, `[Category("Core")]`, EditMode, no Play Mode.
- Method: reflection over `Assembly-CSharp` (type checks) + text scan of `using` lines (namespace checks).
- Rules:
  1. `EmpireAtWar.Core.*` references no `EmpireAtWar.Battle|Ui|Platform|Composition` and no `VContainer*`.
  2. No type outside `EmpireAtWar.Composition` (and `Tests`, `Editor`) references a `EmpireAtWar.Composition` type (fields, ctor/method params, base types).
  3. `VContainer.Internal` only in `EmpireAtWar.Composition`.
  4. A non-`MonoBehaviour` type outside Composition has no `InjectAttribute` / `KeyAttribute` on ctor, method or parameter, and no parameter of type `IObjectResolver`, `LifetimeScope`, `ContainerLocal<>`. Installers (`IInstaller` implementers, static classes with `IContainerBuilder` params) exempt.
  5. `UnityEngine.AddressableAssets` / `ResourceManagement` APIs only in `EmpireAtWar.Platform.Assets`; `AssetReference*` serialized fields in data assets exempt.
- Exceptions: `Tests/Editor/Core/DependencyExceptions.cs` — static list of `(rule, type)`; test also **fails on a stale exception** so the list shrinks each wave.
- Starting exceptions from this review: 24 (c) files, 5 entity mediators, 3 Composition consumers (Findings 4–6), `MusicService`.

### Affected tests (list only, not run)

- Core: `LifecycleContractTests`, `VContainerCompositionTests`, `PostTickLifecycleTests`, `RealEntityCompositionTests` (Composition category), `EntityFactoryLifecycleTests`, `PlayerCoreInstallerTests`, `AddressableHandleLoaderTests`, `BattleAssetPreloaderTests`, `CachedAssetServiceTests`, `SceneDataTests`, `SerializedReferenceTests`.
- Order assertions: `SuperWeaponAudioTests`, `BoltFlightSchedulingTests`, `FighterPoseBatchTests`.
- Others naming composition types: `GameControllerTests`, `BattleSaveServiceTests`, `BattleDefinitionTests`, `PlanetObstaclePresentationTests`, `MusicReplacementAssetTests`, `UnitHighlightSettingsTests`, `ShipBattleMarkerAssetTests`, `HeroUiControllerLifecycleTests`, `LoadingUiIsolationTests`, `UnitActionsPrefabTests`.
- Namespace rename `EmpireAtWar.Lifecycle` → 15 test files.
- Categories per wave: `Core`, `Composition`, plus feature category of each touched consumer (`Ui`, `Audio`, `Combat`, `Squadrons`, `BattleInput`).

## Risks

- `ContainerLocal` → `WithParameter` on `RegisterComponent` method injection: likely supported, not verified; wrong lists = silent extra components → must run `RealEntityCompositionTests`.
- Removing init orders changes startup timing; each removal needs its feature category + `VContainerCompositionTests`.
- `MapGenerationSettings` field type change (`PlanetScope` → other) can break serialized prefab references; reserialize + `SerializedReferenceTests`.
- Namespace moves touch ~250 files; do as a mechanical wave with no behaviour change.
- `SceneService.EnqueueParent` removal: scene scope parenting timing; verify in-game (user) — agents do not enter Play Mode.
- VContainer upgrade still depends on `ContainerLocal` + `DisposeCore` behaviour (`CleanupFailures` comment); keeping both in Composition limits the blast radius.

## Open questions

1. `[Key(EntityBindType.ViewTransform)]`: keep as an accepted exception to C2 (12 files), or replace with a small `EntityViewTransform` type? AGENTS currently prescribes the key.
2. `ORDER_INPUT_INITIALIZE` (-100): what broke without it? No other subscriber of those events is visible.
3. Mode capability: one `IsPlayerMatch` flag on the mode/definition, or move each conditional registration into the 3 non-simulation modes?
4. Lifecycle namespace: rename to `EmpireAtWar.Core.Lifecycle` now (≈250 usings) or keep `EmpireAtWar.Lifecycle` and only move files?
5. `SkirmishScope` split: per-feature static registration classes (proposal) acceptable, or keep one Main file?
6. `PlayerFactoryLookup` exposes concrete factories through `PlayerUnitFactories`; keep concrete (C6: one implementation each) — confirm.

## Likely, not verified

- `SceneService`'s `EnqueueParent` is redundant with `AssetLifetimeScope.Awake` parent defaulting.
- Player-scope UI built at -300 does not read `CoreGameUi` views before -200.
- `HUD_PRESENTERS_INITIALIZE` reasons for entity-scope `ShipBattleMarker` / `ShipHullObstacle`.
- `CAPTURE_SITE_BUILD_UI_LATE_DISPOSE` can go because `PopupService` closes its whole stack.
