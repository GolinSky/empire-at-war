---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 10 Structures — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only (2026-12-02, `main` at `fea0d9827` + working tree). No source edits, no tests run.

## Scope

- `Entities/SpaceStation`, `Entities/DefendPlatform`, `Entities/MiningFacility`, `Components/Construction`, `Services/Station`, `Entities/StructureStatusIcons`.
- Measured: 58 files / 2,436 lines (SpaceStation 22 / 672, DefendPlatform 10 / 419, MiningFacility 12 / 425, Construction 1 / 109, Station 6 / 220, StructureStatusIcons 7 / 580). No file above 200 lines.
- Also read (outside scope, structure-owned): `EntityComponentData`, `IConstructionFacade`, `IStructureKindFacade` + impl, `IStructureSaveFacade` + impl, `StructureKind`, `StructureSave`, `SecondStationLevelModel`, `TeamIncomeSource`, `Components/ViewComponents/Station/*` (4, assigned here by plan 07), `SiegeDamage`, `DynamicEntityInstaller`, `BaseFactory`.

## First-pass leads (verdicts)

| Lead | Verdict | Evidence |
|---|---|---|
| Three entities with the same shape → check duplication | **Changed** | `DefendPlatform` ↔ `MiningFacility` = true duplication (25 of 29/30 commits shared; same construction, team income, death code). `SpaceStation` = look-alike for a different actor (17 of 37 commits station-only: levels, second station, hangar). See `Entity comparison` |
| Namespaces `EmpireAtWar.SpaceStation`, `EmpireAtWar.MiningFacility` | **Confirmed, wider** | Installers only. Also `DefendPlatformInstaller` in root `EmpireAtWar`; `Services/Station` uses `EmpireAtWar.Services.Stations` (folder `Station`) |
| Observer interface inside `*Data.cs` | **Refuted** | `SpaceStationData.cs`, `DefendPlatformData.cs`, `MiningFacilityData.cs` hold one type each. `IMiningFacilityModelObserver` has its own file. [[TODOs/Refactoring/Type_File_Split_And_Placement]] list is stale for these 3 |
| `Services/Station` = production rules, Economy or here? | **Confirmed, split** | `IProductionAccess` + impls = Economy rule ("who may buy where"). `StationRegistry` = structure index (4 of 6 consumers only ask for a living station; the other 2 are production access). `HostedFactionLevel` = AI-ally rule naming `EnemyFactionModel` |
| `StructureKind` in `Services/Saves`, `Kind` in `Services/Tutorial` | **Confirmed / Refuted** | `StructureKind` is a gameplay enum read by Weapon, Ship, EnemyAi, BattleService, Saves, Networking (23 runtime + 2 Editor files). The Tutorial "`Kind`" = nested `GameTimeHintCondition.Kind`, `ReserveHintCondition.Kind`: unrelated name-scan noise |
| `SecondStationTracker`, `SecondStationLevelModel` cross into Enemy AI | **Confirmed, allowed direction** | `EnemyFactionController`, `EnemyProductionStrategy`, `AiStationLevelReplicatedState`, `AiProductionSaveSource` read the model. EnemyAi → Battle is allowed; no Battle → EnemyAi edge |
| `[Inject]` property `RootModel` on the 3 entities | **Refuted (stale)** | Removed in `e553b4642` (2026-11-06). Today: `MiningFacility.Construct(..., MiningFacilityModel rootModel)` parameter only; no `[Inject]` property in scope. [[TODOs/Refactoring/Injection_And_Guard_Conventions]] line is stale |
| Factories injected as concrete into `EnemyService`, `EnemyFactionController` | **Confirmed, wider** | 10 prod consumer files (see `Contracts`) |
| Consumers "Enemy AI 55, Economy 49, Composition 38, Persistence 34" | **Not reproduced** | Name-scan figures. Real file counts per contract below |

## Inventory

Consumers = production files naming the type (whole-word grep, declaration and own folder excluded unless noted). K keep, M move, R rename, S split, D delete.

### Entities/SpaceStation (22)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `SpaceStation` | entity (`EntityView`) | 174 | station mediator: level, radar → weapons, death | factory, installer, `PlayerFactoryLookup`, `SecondStationReinforcementPlacement`, `EnemyFactionController`, `BattleRestoreContext`, `BattleSaveValidator`, Editor 1 | K, M; see F1–F5 |
| `SpaceStationInstaller` | installer | 74 | composition | factory | K, M, ns fix |
| `SpaceStationFactory` | factory (`BaseFactory`) | 53 | spawn main/second station | 6 (Enemy 2, `PlayerService`, Reinforcement 2, `PlayerUnitFactories`) + registration | K; drop `virtual` |
| `SpaceStationData` | `Data` SO | 35 | component data, wrecks, hangar, level stats | 10 | K |
| `StationLevelStats` | struct | 18 | per-level multipliers | `SpaceStationData`, `SpaceStation` | K |
| `StationLevelWrecks` | serializable class | 18 | wreck per level | 3 | K |
| `StationHangarData` | `IHangarData` adapter | 23 | faction hangar bay | installer | K |
| `SpaceStationTooltipFacade` | `IEntityTooltipFacade` impl | 24 | tooltip | installer | K (Ui type, see F12) |
| `StationFootprintFacade` | facade impl | 33 | nav radius + hull box | installer | K |
| `StationHullObstacle` | HUD hull registration | 44 | keeps squadron icons off hull | installer | M `Ui/Hud` (as plan 05 `ShipHullObstacle`) |
| `StationDurabilityFacade` | facade impl | 13 | max hull + shields | installer | K |
| `StationLevelFacade` | facade impl | 20 | level read + event | installer | K |
| `PlayerBaseFacade`, `ProductionBaseFacade`, `SecondStationFacade` | marker impls | 6 each | role markers | installers | K |
| `IPlayerBaseFacade` | marker facade | 9 | "must keep alive" | `EntityRoles.IsPlayerBase` → **19 files in 9 features** | K, M Shared (see contradictions) |
| `IProductionBaseFacade` | marker facade | 9 | can buy units here | `SelectionContext`, `StationRegistry` | K, M Economy (audit owner) |
| `ISecondStationFacade` | marker facade | 9 | bought second station | 7 (Enemy 3, `FactionService`, Navigation, tracker) | K |
| `IStationDurabilityFacade` | facade | 9 | max durability | `EnemyStrategicContextBuilder` (2 calls) | K |
| `IStationHullFacade` | facade | 17 | hull bounds, radius, `IsHullBox` | 5 (Ship 2, Enemy, Selection, Navigation) | K |
| `IStationLevelFacade` | facade | 11 | level | 4 (Audio, Notifications 2, `BattleLossTracker`) | K |
| `SecondStationTracker` | per-player service | 61 | world → `SecondStationLevelModel.IsBuilt` | `UnitFactoryRegistrations` | M Economy with its model |

### Entities/DefendPlatform (10)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `DefendPlatform` | entity | 172 | mediator: construction, income, radar → weapons, death | factory, `EnemyFactionController`, `SiteFacilityBuilder`, `CheatWorldService`, `DefendPlatformReinforcementPlacement`, `PlayerFactoryLookup`, Saves 2 | K, M; F1–F6 |
| `DefendPlatformInstaller` | installer | 60 | composition | factory | K, ns fix, F7 |
| `DefendPlatformFactory` | factory | 49 | spawn platform | 6 + registration | K; drop `virtual` |
| `DefendPlatformData` | `Data` SO | 23 | component data, income, loadout, wreck, repair | 11 | K |
| `DefendPlatformCatalog` | `Data` SO | 19 | purchase data | 10 | K |
| `DefendPlatformType` | enum | 17 | 11 types | 35 | K |
| `DefendPlatformAssets` | static | 29 | type → data/prefab address | 5 (factory, Enemy catalog, preload, save validator, Balance) | K (data-driven later, open question 6) |
| `DefendPlatformTooltipFacade` | tooltip impl | 31 | tooltip; `BattleAsteroid` special case | installer | K |
| `IDefendPlatformTypeFacade` + impl | facade | 10 + 9 | platform type for AI | Enemy 2 | K |

### Entities/MiningFacility (12)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `MiningFacility` | entity | 154 | mediator: construction, income, death | factory, `EnemyFactionController`, `SiteFacilityBuilder`, `MiningFacilityReinforcementPlacement`, `PlayerFactoryLookup`, Saves 2 | K, M; F1–F6 |
| `MiningFacilityInstaller` | installer | 58 | composition | factory | K, ns fix |
| `MiningFacilityFactory` | factory | 75 | spawn + **mine income rule** (`GetIncome`, Survival switch) | 5 + registration | K; S income rule → Economy (F9) |
| `MiningFacilityData` | `Data` SO | 17 | component data, wreck, income | 7 | K |
| `MiningFacilityCatalog` | `Data` SO | 16 | purchase data | 8 | K |
| `MiningFacilityType` | enum | 10 | 4 types | 28 | K |
| `MiningFacilityAssets` | static | 16 | type → address | 3 | K |
| `MiningFacilityModel` | `IModel` holder | 14 | one ctor value `BaseIncome` | installer, facade, tooltip, entity | **D** (F8) |
| `IMiningFacilityModelObserver` | observer | 9 | read `BaseIncome` | tooltip only | **D** with the model |
| `IMiningFacilityFacade` | facade | 9 | `GrossIncome` | 9 (Enemy 4, Tutorial 2, Audio, Notifications) | K |
| `MiningFacilityFacade` | facade impl | 21 | gross income; takes **concrete `MiningFacility`** | installer | K, F8 |
| `MiningFacilityTooltipFacade` | tooltip impl | 26 | tooltip | installer | K |

### Components/Construction (1)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `ConstructionComponent` | `MonoBehaviour, IMonoComponent, ITickable, IConstructionFacade` | 109 | build-up progress + hologram material | entity serialized field ×2, `TeamIncomeSource` (concrete) | K, M `Battle/Entities/Structures`; F10 |

### Services/Station (6, namespace `EmpireAtWar.Services.Stations`)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `IProductionAccess` | interface | 15 | can this player buy, where | 13 prod files in 8 features (Faction UI, SuperWeapon, Audio, Enemy 6, Saves, Squadron) | K, M Economy |
| `SelfProductionAccess` | class | 42 | own base, then allied bases | `ProductionAccessRegistrations` | K, M Economy, R `ProductionAccess` |
| `HostedProductionAccess` | class | 21 | **pure wrapper**: `new SelfProductionAccess(host, …)` with `stationsOnly = false` | `ProductionAccessRegistrations`, `ProductionAccessTests` | **D** (F11) |
| `IStationRegistry` | interface (`: IService`) | 16 | living station / production base lookup | 6 prod (`SurvivalWaveDirector`, `MapObstacleContactProvider`, `SquadronLauncher`, `HintTargets`, production access ×2) | K, drop `IService` |
| `StationRegistry` | service (`: Service`) | 93 | index of station + production-base entities | `SkirmishScope` | K, M `Battle/Entities/SpaceStation` |
| `HostedFactionLevel` | class | 33 | hosted AI ally follows host station level; writes `EnemyFactionModel.CurrentLevel` | `PlayerScopeBootstrap` | M `Battle/EnemyAi` (F13) |

### Entities/StructureStatusIcons (7) — capture-site and relay HUD, not structure entities

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `StructureStatusIconPresenter` | `ILateTickable` HUD driver | 156 | world + minimap icons; reads `MiniMapUiController`, `BattleMarkerLayer`, camera | `SkirmishScope` | M `Ui/Hud`; R (F14) |
| `StructureStatusIconSources` | service | 129 | capture site + relay events → icon model | `SkirmishScope`, presenter | M `Ui/Hud` |
| `StructureStatusIconModel` | pure C# UI state | 116 | per-source fade timers | sources, presenter, record | M `Ui/Hud` (screen-owned state: C5 ok) |
| `StructureStatusIconRecord` | struct | 34 | one icon's state | model, presenter | M |
| `StructureStatusIconState` | enum | 9 | Captured / Destroyed / BuildAvailable | 5 | M |
| `StructureStatusIconArtwork` | serializable | 29 | sprites + **hard-coded colors** | `MiniMapData` | M |
| `StructureStatusIconView` | plain class, uGUI `Image` | 107 | one icon graphic | presenter | M; R (F14) |

## Entity comparison

| Aspect | `SpaceStation` | `DefendPlatform` | `MiningFacility` |
|---|---|---|---|
| Entity / installer / factory / data lines | 174 / 74 / 53 / 35 | 172 / 60 / 49 / 23 | 154 / 58 / 75 / 17 |
| `Construct` params | 17 | 19 | 17 |
| Shared deps (all 3) | `IHealthComponent`, `IUnitWreckService`, `IUnitExplosionService`, `IUnitRenderStateComponent`, `ContainerLocal<IReadOnlyList<IMonoComponent>>`, `LifetimeScope`, `Vector3 startPosition`, data | same | same |
| Own deps | `IVisionService`, `IBattleAreaWriter`, `IHealthUpgrade`, `IFactionLevelObserver`, `FactionType`, `PlayerId` | `IPlayerRoster`, `IPlayerRegistry`, `IFactionResearchModelObserver`, `HealthModel`, `CombatModifiers`, `float buildTime`, `ILayerService`, `PlayerId` | same as platform + `MiningFacilityModel` |
| Radar → weapon base target | yes (`HandleEnemyAdded`) | **identical copy** | — |
| Construction + team income | — | `TeamIncomeSource` + construction handler + 4 pass-through members | **identical copy** |
| Kind facade | `StructureKindFacade` (SpaceStation / SecondStation) | `StructureKindFacade` (DefendPlatform) | **none** (only `StructureSaveFacade` carries `MiningFacility`) |
| Save facade | `StructureSaveFacade`, type = `(int)FactionType` | type = `(int)DefendPlatformType` | type = `(int)MiningFacilityType` |
| Vision + spawn block | **manual** in `Initialize`/`Release` | `RegisterStructureVision` (`FogVisionSource`, `SpawnBlockerSource`) | `RegisterStructureVision` |
| Death event | `Destroyed`, raised **after** `Release(true)` | `OnRelease`, raised **inside** `Release(true)` | `OnRelease`, inside |
| Dead layer on death | **no** | `LayerKey.Dead` | `LayerKey.Dead` |
| Explosion | burst scale `0.75`, renderers swap per level | default | default |
| Wreck | per faction per level (`StationLevelWrecks`) | `Data.Wreck` optional | `Data.Wreck` optional |
| Scope end | `Destroy(_scope.gameObject, DestroyDelay)` | same | same |
| Extra features | hangar, levels, second-station track, hull box | repair (optional), production base for `GolanIII`/`Empress` (type check) | minimap mark override (`TibannaGasStation`) |

### Co-change evidence (`git log` on the 3 entity files)

- Commits: Station 37, Platform 29, Mining 30. Platform ∩ Mining **25**; Station ∩ Platform 19; Station ∩ Mining 20; all three 18.
- Platform ∩ Mining feature commits: `220aceaab` shared construction, `064bcd447` split team mining income, `e553b4642` unify income, `d97a39933` unused members. → **true duplication** (A3): construction + team income always change in both.
- All three (+ Ship) in every death/VFX commit: `363927823` wreck destroy flow, `a18a7882e` pooled explosions, `b07afa568` hull scorch, `bd243f71a` orbital hit, `7e1a736da` cinematic explosion. → death sequence co-changes (answers plan 08 F16 "co-change not measured"), but with real variants (per-level wreck, burst scale).
- Station-only: `150c8e253` second station, `4a5161f56` per-level wreck, `4f3418e9e` level armament, `98b8ceb56` level visuals, `a434704f4` hull clearance. → station = own actor (station progression design). **Do not merge `SpaceStation` with the other two** (A4, C12).
- Installers: 41 / 42 / 34 commits; each new unit feature adds one line to each. Composition look-alike, not a merge target.

### Smallest shared pieces (proposal, no framework)

1. **Team income (Platform + Mining).** Register `TeamIncomeSource` in the installer (`.WithParameter("baseIncome", …)`), inject it into both mediators, keep `Register()`/`Release()` calls where they are (same timing). Removes `IPlayerRoster`, `IPlayerRegistry`, `IFactionResearchModelObserver` from both entities. `TeamIncomeSource` takes `IConstructionFacade` (+ `Completed` event) instead of concrete `ConstructionComponent`.
2. **Construction pass-throughs (Platform + Mining).** Delete `Construction`, `ConstructionProgress`, `IsConstructing`, `ConstructionProgressChanged` from both entities; callers (`SiteFacilityBuilder`, `EnemyFactionController._platforms`) use `IConstructionFacade`. Serialized `construction` field → `EntityBindings` field (AGENTS step 4), like `Bindings.Hangar`.
3. **Radar → base target (Station + Platform + Ship).** One `IWeaponComponent.AddBaseTarget(IEntity)` (plan 05 F3 / plan 07 own the method); mediators subscribe and forward only.
4. **Death sequence (all units).** Candidate `UnitDeathEffects` plain class in `Battle/Health` (Dead layer → explosion → wreck → `IEntityScopeRelease.Destroy(delay)`), parameters for burst scale and wreck. Owner: plan 08; decide after comparing Ship/Squadron variants. Not proposed here as a standalone change.
5. **Station vision/spawn block.** Use `EntityFeatureBindings.RegisterStructureVision` like the other two; drops `IVisionService`, `IBattleAreaWriter` from `SpaceStation`. **Behaviour delta:** blockers then end at scope dispose (`DestroyDelay`, default 0.35 s) instead of at death → needs user OK.

## Check against AGENTS "Entity Components" (Ship = plan 05 reference)

| Step | Structures today | Deviation |
|---|---|---|
| 1 Data | `SpaceStationData`/`DefendPlatformData`/`MiningFacilityData` registered as instance; `EntityComponentData` as `IRadarData, IFogVisionData, ISpawnBlockerData` (+ `IHealthData` via health binding) | Ok. `EntityComponentData` (structure-only) lives in `BaseEntity` and is named generically |
| 2 Model | none (state in `HealthModel`, level observer) | `MiningFacilityModel : IModel` holds one constant → delete (F8) |
| 3 Component | `ConstructionComponent` owns `Tick`, `Release` | `Begin` called by the entity (ok, mediator command); colors hard-coded. `StationLevelComponent` uses `Awake`/`OnDestroy`, outside `EntityComponentLifecycle` |
| 4 Registration | features via `EntityFeatureBindings`; conditional second station, repair | `construction` and `levelView` are serialized on the **entity**, not on `EntityBindings`; `GolanIII`/`Empress` production-base decided by type check in the installer (F7) |
| 5 Mediator | wires in `Initialize`, unwires in `Release`, `_componentLifecycle.Release()` guard | rules in mediators (radar → target ×2, level → stats, construction → health/modifiers ×2, team income ×2); `IController` + `Id` (dead, batch-1 decision); `VContainer.Internal.ContainerLocal` + `LifetimeScope` (plan 02) |
| 6 From outside | callers subscribe `Destroyed`/`OnRelease` on the **concrete** entity; `MiningFacilityFacade` takes concrete `MiningFacility` | F4, F8 |

## Contracts

### Exposed

| Contract | Consumers (prod files) | Both-side check | Verdict |
|---|---|---|---|
| `SpaceStationFactory.Create/CreateSecond` | `EnemyService`, `PlayerService`, `EnemyFactionController`, `SecondStationReinforcementPlacement`, `ReinforcementPlacementFactory` (pass-through), `PlayerUnitFactories`/`PlayerFactoryLookup` | callers use only `Create*` + `station.Destroyed` + `transform.position` | K concrete (C6: 1 impl); narrow return (F4) |
| `DefendPlatformFactory.Create` (4 overloads) | `EnemyFactionController`, `SiteFacilityBuilder`, `CheatWorldService`, `DefendPlatformReinforcementPlacement`, `ReinforcementPlacementFactory`, `PlayerUnitFactories` | callers use `OnRelease`, `ConstructionProgress(Changed)`, `IsConstructing`, `transform.position` | same |
| `MiningFacilityFactory.Create` (2) | `EnemyFactionController`, `SiteFacilityBuilder`, `MiningFacilityReinforcementPlacement`, `ReinforcementPlacementFactory`, `PlayerUnitFactories` | same as platform | same |
| `virtual` on `Create` (3 factories) | no subclass in prod or tests | dead | D `virtual` |
| Structure facades (14) | per audit | counts re-checked; all have external callers | K (renames: none needed) |
| `IConstructionFacade` | Networking 2, Saves 1, `HardPointOverlayPresenter` | `Restore` serves save + replica; no `Completed` | K; add `Completed` (F10) |
| `IStructureKindFacade` | Weapon 2, `ShipThreatSense`, Enemy 6 | not on Mining | K; register on Mining (F15) |
| `IStructureSaveFacade` | Networking 3, Saves 1, `BattleLossTracker` (reads `Kind`, `TypeId` for gameplay loss stats) | save hook used for gameplay | K; open question 4 |
| `IStationRegistry` | 6 | `TryGetLivingStation` 4 callers, production queries 2 (production access only) | K |
| `IProductionAccess` | 13 | 1 impl after F11; cross-feature | K (boundary) |
| `SecondStationLevelModel` (Faction folder, ns `EmpireAtWar.Models.Factions`) | Faction UI 3, `SuperWeaponPresenter`, Enemy 2, Networking 2, Saves 2, factory, installer, tracker | player progression track (buy + level) | K in Economy |
| `IsPlayerBase()` (`EntityRoles`) | 19 files / 9 features | marker read | K in Shared |

### Consumed

| Contract | From | Note |
|---|---|---|
| `IFactionLevelObserver`, `StationLevelData`, `FactionData` catalogs, `TeamIncomeSource`, `IFactionResearchModelObserver` | Economy/Faction | Structures → Economy |
| `IHealthComponent`, `IHealthUpgrade`, `HealthModel`, `IUnitExplosionService`, `IUnitWreckService` | Health | ok |
| `IWeaponComponent`, `IAttackDataFactory`, `IRadarModelObserver`, `CombatModifiers` | Combat, Vision | ok |
| `IVisionService`, `IBattleAreaWriter` | Vision, Map | Station only (item 5 above) |
| `MapGenerationSettings.GetStationRadius`, `CaptureSiteData`, `ICaptureSiteDirectory`, `IGameModelObserver.GameMode` | Map, Flow | factories read map + mode for build time and income |
| `IBattleMarkerLayer`, `IBattleHull`, `TooltipContent`, `UnitTooltipContent`, `HealthTooltipStats`, `MarkType` | **Ui** | Battle → Ui (F12) |
| `EnemyFactionModel` | **EnemyAi** | Battle → EnemyAi (F13) |

### C4 (plain data where data leaves the battle)

- **Compliant:** `StructureSave` fields = `long id`, `int owner`, `StructureKind` (JsonUtility → int), `int type`, `Vector3`, `UnitHealthSave`, `HangarSave`, floats. Fluent `With*` setters only; no live references.
- Network spawn payload = `JsonUtility.ToJson(StructureSave)` (`HostTickReplicator:207`). Compliant.
- **Duplicated rule across Saves + Networking (A3):** capture adds construction in 2 places (`UnitSaveService:57`, `HostTickReplicator:212`); restore switch on `StructureKind` + construction + health in 2 places (`UnitSaveService:106–129, 81–86`, `ReplicaEntitySpawner:63–91`). Proposal: `StructureSaveFacade.Capture()` includes construction; one `StructureRestore` helper in Structures used by both. Owners: plans 17/18 must agree.
- `BattleRestoreContext` keeps concrete `MiningFacility`/`DefendPlatform`/`SpaceStation` dictionaries: in-battle only → fine.

## Findings

| # | Rule | File | Evidence |
|---|---|---|---|
| F1 | A3 (true duplication) | `DefendPlatform.cs:32–46,112,122,139,166–170`; `MiningFacility.cs:29–43,100,109,132,148–152` | construction pass-throughs, `TeamIncomeSource` lifecycle, construction → health/modifier handler copied; 25 shared commits |
| F2 | A3, AGENTS step 5 | `SpaceStation.cs:128–133`, `DefendPlatform.cs:159–164` (+ `Ship`) | identical radar → `AttackType.Base` rule in 3 mediators (`3078616be` moved it there) |
| F3 | consistency / likely bug | `SpaceStation.cs:148–172` | no `LayerKey.Dead` on death (Platform, Mining, Ship, Squadron do); `Destroyed` raised after release vs `OnRelease` inside. Not verified whether intentional |
| F4 | S5, S4, AGENTS "from outside" | 10 consumer files | callers hold the concrete entity for 3 things: death event (`Destroyed` / `OnRelease` — two names for one event), position, construction progress. `IEntity.HealthModel.OnDestroy` + `IEntityTransformFacade` + `IConstructionFacade` cover all three (`SecondStationTracker` already uses `HealthModel.OnDestroy`) |
| F5 | fail-fast / dead branch | `SpaceStation.cs:43–44,64,138` | `levelView` tooltip "Optional", `ApplyLevel` null-checks it, but `HullCollider => levelView.HullCollider` is required by the installer. All 4 `*SpaceStationView` prefabs set it → remove null branch + "Optional" |
| F6 | X5/C2 (plan 02) | 3 entities | `VContainer.Internal.ContainerLocal`, `LifetimeScope` used only for `Destroy(_scope.gameObject, delay)` → `IEntityScopeRelease` like `Ship` |
| F7 | S3 / checklist 10 | `DefendPlatformInstaller.cs:32`, `DefendPlatformTooltipFacade.cs:24`, `DefendPlatformFactory.cs:42`, `MiningFacilityFactory.cs:46–48` | type special cases: `GolanIII`/`Empress` = production base, `BattleAsteroid` tooltip + build time from `CaptureSiteData`, `AsteroidMiner` build time, `BattleMiner → CommonMiner` catalog lookup. Production base → data flag on `DefendPlatformData` |
| F8 | AGENTS step 2 ("no model when state lives elsewhere"), A3 | `MiningFacilityModel.cs`, `MiningFacilityFacade.cs:19`, `TeamIncomeSource.cs:19` | model = one constant; `GrossIncome` formula (`base × research multiplier`, 0 while constructing) duplicates `TeamIncomeSource`; facade takes concrete `MiningFacility` for `IsConstructing`. Fix: `TeamIncomeSource.GrossIncome`; facade wraps it; tooltip reads data/income source; delete model + observer |
| F9 | S1 (two actors), plan 02 mode bypass | `MiningFacilityFactory.cs:55–73` | economy rule (mine share of `MiningPool`, Survival defenders) inside a spawn factory; factory needs `IPlayerRoster`, `ICaptureSiteDirectory`, `IGameModelObserver` only for it → `MiningIncome` rule in `Battle/Economy` |
| F10 | S5, hard-coded data | `ConstructionComponent.cs:96–97`; `TeamIncomeSource.cs:12` | enemy hologram colors as literals; Economy class depends on concrete MonoBehaviour for `Completed` |
| F11 | dead abstraction | `HostedProductionAccess.cs` | forwards every member to `new SelfProductionAccess(host, stations, players)`; behaviour identical to the self case with `stationsOnly = false` |
| F12 | dependency rule (Battle → Ui) | `StationHullObstacle.cs` (`Components.Squadrons.Icon`), 3 tooltip facades (`Entities.Tooltip`, `Services.Tooltip`), `MiningFacilityInstaller.cs:23` (`Models.MiniMap.MarkType`) | HUD types registered from entity installers. Same pattern as plan 05 F14 → one synthesis decision |
| F13 | dependency rule (Battle → EnemyAi) | `Services/Station/HostedFactionLevel.cs:2` | writes `EnemyFactionModel.CurrentLevel`; only caller `PlayerScopeBootstrap:141` |
| F14 | wrong folder + naming (AGENTS: no `*Presenter`/`*View` outside UI MVP; F2 "Entities is not entities") | `Entities/StructureStatusIcons/*` | HUD for capture sites + relays; no structure entity involved; `StructureStatusIconPresenter` is not a `UiController`; `StructureStatusIconView` is a plain class |
| F15 | consistency | `MiningFacilityInstaller.cs:47` | Mining has no `IStructureKindFacade`; its kind exists only on the save hook. Adding it changes no rule: `SiegeDamage.IsEligibleTarget`, `ForceComposition.DamageRates`, `ShipThreatSense`, Enemy checks all exclude `MiningFacility` (code read, not run) |
| F16 | F7 namespace ≠ folder | `SpaceStationInstaller` (`EmpireAtWar.SpaceStation`), `MiningFacilityInstaller` (`EmpireAtWar.MiningFacility`), `DefendPlatformInstaller` (`EmpireAtWar`), `Services/Station` (`…Services.Stations`), `StationLevelComponent` (`EmpireAtWar.ViewComponents.Station`) | aliases `SpaceStationEntity`, `MiningFacilityEntity` needed because namespace = class name |
| F17 | dead code (batch-1 decision) | 3 entities `IController` + `Id`; `IStationRegistry : IService`; `StationRegistry : Service`; `MiningFacilityModel : IModel`; `IMiningFacilityModelObserver : IModelObserver` | delete with plan 01 wave |
| F18 | dead code | `DefendPlatform`/`MiningFacility : IIncomeProvider` (`Income`) | registered via `AsImplementedInterfaces`; no prod resolve of `IIncomeProvider` from an entity scope; only `DefendPlatformTests:55` reads `platform.Income`. Economies receive the `TeamIncomeSource`, not the entity |
| F19 | Likely redundant (not verified) | 3 entities `Initialize`: `transform.position = _startPosition` | `BaseFactory.Spawn` already sets pose and reparents with `worldPositionStays: true` |
| F20 | S4 smell | `BattleLossTracker:122` | gameplay loss stats read `IStructureSaveFacade` (save hook) for `Kind` + `TypeId` |

- `Time.timeScale` writers in scope: **0**. Battle → `Platform/Networking`: **0**.

## SRP + Common Closure (C8)

| Group | Recent changes | One group per change? | One actor? |
|---|---|---|---|
| Station: `SpaceStation` + installer + factory + data + level stats/wrecks + `ViewComponents/Station` + level/durability facades | second station, per-level wreck, level armament, hull clearance, VFX | Yes for station progression; VFX commits cross all units | Station design (+ shared VFX) |
| Platform + Mining entities + `ConstructionComponent` + `TeamIncomeSource` | construction, team income, income research, VFX | **No**: every construction/income change edits both entities + `TeamIncomeSource` | Economy (income) + build-up (construction) → F1 pieces |
| `MiningFacilityFactory` | income pool, Survival, asteroid build time | Changes with Economy (`MiningPool`) and CaptureSites | Two (spawn, economy) → F9 |
| `Services/Station` production access | `759d43d9c` ally production, `35369ead2` AI stations only | Changes with `FactionService`, `EnemyFactionController`, `SquadronLauncher` | Economy/production rules → `Battle/Economy` |
| `StationRegistry` | registry split (`104d10a95`), production bases (`711fb9777`) | mostly alone | Structure lookup |
| `StructureStatusIcons` | capture/relay HUD | changes with CaptureSites + MiniMap | HUD → `Ui/Hud` |
| Second station: model + tracker + facade + factory `CreateSecond` | `150c8e253` | one commit for all | Station progression (economy-owned model) |

## Proposal

### Target folders and namespaces

| Target folder | Namespace | Types |
|---|---|---|
| `Battle/Entities/Structures` (new, shared by the 3) | `EmpireAtWar.Battle.Entities.Structures` | `EntityComponentData` (opt. R `StructureData`), `StructureKind` (from `Services/Saves`), `IStructureKindFacade` + `StructureKindFacade`, `IStructureSaveFacade` + `StructureSaveFacade`, `IConstructionFacade`, `ConstructionComponent`, new `StructureRestore` (if plans 17/18 agree) |
| `Battle/Entities/SpaceStation` | `EmpireAtWar.Battle.Entities.SpaceStation` | entity, installer, factory, data, `StationLevelStats`, `StationLevelWrecks`, `StationHangarData`, station facades (durability, hull, level, footprint, second-station marker), `StationRegistry` + `IStationRegistry`, `StationLevelComponent`, `StationLevelArt`, `StationMount`, `HardPointHealthObserver` (plan 07), `StationSpawner` + `IStationSpawner` (plan 03) |
| `Battle/Entities/DefendPlatform` | `EmpireAtWar.Battle.Entities.DefendPlatform` | entity, installer, factory, data, catalog, type, assets, type facade |
| `Battle/Entities/MiningFacility` | `EmpireAtWar.Battle.Entities.MiningFacility` | entity, installer, factory, data, catalog, type, assets, `IMiningFacilityFacade` + impl |
| `Battle/Entities/Shared` (plan 03) | `EmpireAtWar.Battle.Entities` | `IPlayerBaseFacade` + `PlayerBaseFacade`, `IsPlayerBase()` stays in `EntityRoles` |
| `Battle/Economy` (plan 13) | per plan 13 | `IProductionAccess`, `ProductionAccess` (ex `SelfProductionAccess`), `IProductionBaseFacade` + impl, `SecondStationLevelModel`, `SecondStationTracker`, `TeamIncomeSource`, new `MiningIncome` |
| `Battle/EnemyAi` (plan 16) | per plan 16 | `HostedFactionLevel` (composition still creates it) |
| `Ui/Hud` (plan 19) | `EmpireAtWar.Ui.Hud` | `StructureStatusIcon*` (7), `StationHullObstacle`, 3 tooltip facades if synthesis moves tooltip impls to UI |

- Namespace collision: `…Entities.SpaceStation` vs class `SpaceStation` → same choice as plan 05 open question 1 (alias or plural folder). Recommend alias, as for Ship.

### Rename map

| Old | New | Why |
|---|---|---|
| `SelfProductionAccess` | `ProductionAccess` | only impl after `HostedProductionAccess` deletion |
| `DefendPlatform.OnRelease`, `MiningFacility.OnRelease`, `SpaceStation.Destroyed` | `Destroyed` (all) — or drop for `HealthModel.OnDestroy` (open question 1) | one event, fires only on death |
| `StructureStatusIconPresenter` | `StructureStatusIconOverlay` (pending synthesis HUD naming) | not a `UiController`; AGENTS forbids `Presenter` outside UI MVP |
| `StructureStatusIconView` | `StructureStatusIconWidget` (pending synthesis) | plain graphic class |
| `StructureStatusIcon*` prefix | optional `SiteStatusIcon*` | icons are capture-site/relay status, not structures |
| `EntityComponentData` | optional `StructureData` | structure-only; serialized as plain `[Serializable]` field → rename safe for data, AGENTS text must change |
| serialized field `levelView` | keep | renaming needs `FormerlySerializedAs`; no gain |

- New names checked with Grep: `ProductionAccess` (class), `StructureRestore`, `MiningIncome`, `StructureStatusIconOverlay`, `StructureStatusIconWidget`, `UnitDeathEffects` → 0 existing type declarations (2026-12-02).

### Splits, merges, deletes (actor named)

1. Platform + Mining (actor: economy/build-up design): shared pieces 1–2 above. No base class; both mediators keep their wiring.
2. Station + Platform + Ship (actor: combat design): radar → `AddBaseTarget` (plan 05/07).
3. All units (actor: VFX/death presentation): `UnitDeathEffects` candidate → plan 08 decides.
4. `MiningFacilityFactory` (actors: spawn vs economy): extract `MiningIncome` (Economy).
5. `StationRegistry` stays one class (93 lines, one actor). No split.
6. Delete: `HostedProductionAccess`; `MiningFacilityModel` + `IMiningFacilityModelObserver`; `IIncomeProvider` on 2 entities; `virtual` on 3 factories; `IController`/`Id`/`IService`/`Service`/`IModel`/`IModelObserver` bases; `levelView` null branch.
7. Add: `IConstructionFacade.Completed`; `StructureKindFacade` on Mining; data flag `DefendPlatformData.IsProductionBase` (replaces `GolanIII`/`Empress` check; asset edit on 2 data assets).

### Interfaces (C6)

- Keep (boundary): all 14 structure facades, `IConstructionFacade`, `IStationRegistry`, `IProductionAccess`.
- Delete: `IMiningFacilityModelObserver` (1 impl, 1 consumer inside feature).
- No factory interfaces: one impl each; consumers in other features keep the concrete factory (C6 allows concrete across a boundary only with an interface → **exception to record**: factories are composition-built creators; plan 02 keeps `PlayerUnitFactories` concrete too). Narrow the **return type** instead (F4, open question 1).

### Order of work (for synthesis)

1. Dead code + namespaces: F11, F17, F18, `virtual`, F5. Compile only.
2. Moves: `Battle/Entities/{Structures,SpaceStation,DefendPlatform,MiningFacility}`, `StructureKind` out of Saves, `Services/Station` dispersal, `StructureStatusIcons` → `Ui/Hud`. Unity-aware moves for `ConstructionComponent`, `StationLevelComponent`, `StationLevelArt`, `StationMount`, entity classes, SOs.
3. Behaviour-neutral: shared pieces 1–2, F8, F9, F15, event rename.
4. Behaviour-touching (user OK + in-game check): station Dead layer (F3), station structure vision (item 5), F7 data flag.

### Affected test fixtures (list only, not run)

- `Ships`: `DefendPlatformTests` (`platform.Income`, F18), `EmpressDefensePlatformCombatTests`, `ShipAssetIntegrityTests`, `ShipSpawnPointsTests`.
- `Economy`: `ProductionAccessTests` (constructs `HostedProductionAccess`), `FactionServiceStationLossTests`, `FactionUnitAvailabilityTests`, `PlayerFactionProductionTests`, `EconomyTuningTests`, `ReinforcementPreviewRotationTests`.
- `Composition`: `RealEntityCompositionTests` (resolves all 3 factories, 16 calls).
- `EnemyAi`: `EnemyUnitCommanderTests` (fake implements `IStructureKindFacade`, `IDefendPlatformTypeFacade`), `EnemyStructurePlacementServiceTests` (`PlatformEntity` fake), `EnemyFactionControllerLifecycleTests`, `EnemyDecisionSchedulingTests`, `EnemyProductionDecisionModelTests`, `EnemyRecoveryAnchorTests`, `EnemyRepairPlatformRuleTests`, `EnemyStrengthRatingTests`, `EnemyTaskForceSelectionModelTests`, `EnemyUnitLimitModelTests`.
- `Ui`: `StructureStatusIconModelTests`, `StructureStatusIconPresenterTests`, `StructureStatusIconSourcesTests`, `StructureStatusIconViewTests`, `StationLevelComponentTests`, `EndGameLossCatalogTests`, `TeamColorViewPrefabTests`, `UiCanvasArchitectureTests`.
- `GameFlow`: `BattleSaveRepositoryTests`, `BattleVictoryServiceTests`, `PlayerSaveTests`. `Combat`: `OverkillTargetingTests` (`StructureKind` 15 uses). `Simulation`: `BattleSimulationTests`.
- Others naming scope types: `Abilities` (`AbilityTargetCoordinatorTests`, `CheatPresenterTests`, `IonPulseTargetPriorityTests`, `SuperWeaponTests`, `SuperlaserTargetRuleTests`), `Audio` (`FactionAnnouncementTests`, `FactionAudioDomainEventTests`), `BattleInput` (5), `Capture` (`DefenseSatelliteContractTests`), `Core` (`AssetMappingContextMenuTests`, `AuditSharedOperationsTests`, `BattleAssetPreloaderTests`, `PlayerCoreInstallerTests`), `Health` (`UnitWreckAssetDependencyTests`), `Map` (`StationAreaClearanceTests`), `Navigation` (`ShipNavigationServiceTests`, `ShipPursuitTests`), `Squadrons` (`SquadronLauncherTests`), `Balance` (`BalanceInventoryTests`).
- Categories: `Ships`, `Economy`, `Composition`, `EnemyAi`, `Ui`, `GameFlow`, `Combat`, `Simulation`, `Abilities`, `Audio`, `BattleInput`, `Capture`, `Core`, `Health`, `Map`, `Navigation`, `Squadrons`, `Balance`.
- **Gap in AGENTS test table:** `Components/Construction`, `Services/Station`, `Entities/StructureStatusIcons` map to no category. Proposed: Construction + Station → `Economy`/`Ships` by owner after the move; StructureStatusIcons → `Ui`.

## Risks

- `ConstructionComponent`, `StationLevelComponent`, `StationLevelArt`, `StationMount`, 3 entity MonoBehaviours, 6 SOs: move `.cs` + `.meta` with Unity tooling; class renames break prefab script GUID only if file/class names diverge.
- Moving `construction` from the entity to `EntityBindings` changes serialized data on every platform and mining prefab (11 platform + 3 mining view prefabs; not counted exactly) → Editor migration script + prefab test.
- `StructureKind` namespace move: JsonUtility stores enum as int → save files unaffected (Likely; not run).
- Event rename / return narrowing touches `EnemyFactionController` (1,149 lines, plan 16 also splits it): sequence after plan 16.
- Shared piece 5 and F3 change timing (vision/spawn block during `DestroyDelay`; dead-layer clicks/targeting during explosion) → user in-game check.
- `DefendPlatformData.IsProductionBase` flag must be set on `AotrGolanIIIDefensePlatformData` and `AotrEmpressDefensePlatformData` in the same change, or Golan/Empress stop being production bases.

## Open questions

1. Factory return type: keep concrete entities with one `Destroyed` event (smaller change), or return `IEntity` and use `HealthModel.OnDestroy` + facades (removes concrete structure types from EnemyAi, Capture, Reinforcement, Cheats)? Same question as plan 05 Q5 for `ShipFactory`.
2. `SpaceStation` has no Dead layer on death and stops vision/spawn block at death, unlike platforms and mines. Intended?
3. `IsPlayerBase()` (19 files, 9 features): plan 03 moves it to `SpaceStation`; this review recommends Shared to avoid 9 features depending on the station feature. Which?
4. `BattleLossTracker` reads `IStructureSaveFacade.Kind/TypeId`. Accept, or add `TypeId` to `IStructureKindFacade` (all 3 kinds) and keep the save facade for save/replica only?
5. `StructureStatusIcons`: rename to `SiteStatusIcon*` (icons describe capture sites and relays)?
6. `DefendPlatformAssets`/`MiningFacilityAssets` type → address switches: move addresses into the catalogs ([[TODOs/Refactoring/Faction_Scalability]] direction) or keep?
7. Accept concrete factories across feature boundaries as a recorded C6 exception (composition-built creators)?

## todo answers

- `grep -rniE "todo|fixme|hack"` over the 6 folders → **0 hits** (2026-12-02). Nothing to answer.

## Contradictions with earlier plans

- Plan 03 places `IsPlayerBase()` in `Battle/Entities/SpaceStation` → this review: Shared (open question 3).
- Plan 02 F11 keeps `HostedFactionLevel` logic in composition → this review: class belongs to EnemyAi (it mutates `EnemyFactionModel`); composition only creates it.
- Plan 08 F16 "co-change not measured" → measured here: 18 commits touch all three structure mediators; 5 death/VFX commits touched all units.
- Plan 03 audit: `IStructureKindFacade` "Station, Platform; not Mining" — confirmed; this review proposes adding Mining (F15).
- [[TODOs/Refactoring/Type_File_Split_And_Placement]] and [[TODOs/Refactoring/Injection_And_Guard_Conventions]] list structure leads that no longer exist (observer-in-data, `RootModel`). Not edited here.

## Not verified

- Serena not used; all reference counts are whole-word grep file counts, with call sites read by hand for factories, `StructureKind`, `IStructureKindFacade`, `IProductionAccess`, `IStationRegistry`.
- F3 intent, F19 redundancy, F15 "no behaviour change" (code reading only).
- Prefab counts for the `EntityBindings` migration risk.
- Diagram step (needs the Unity Editor) not done.
