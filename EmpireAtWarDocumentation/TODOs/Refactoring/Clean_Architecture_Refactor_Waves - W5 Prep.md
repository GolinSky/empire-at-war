---
category: Refactoring
status: in-progress
created: 2026-12-03
tags:
  - refactor-plan
  - prep
---
# Clean Architecture Refactor Waves — W5 Prep

Execution checklists for [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves]] `### W5 — Contracts`. Read-only recon of 2026-12-03, taken while W4 was running (W4 steps 1–14 done; EnemyAi, Ui, Tutorial, Platform and Composition not yet moved).

- **References:** symbols (`Type.Member`) are primary. Paths say "now:" and may move in W4. Exception edges are quoted as `From -> To` (short names); match them in `Tests/Editor/Core/DependencyExceptions.txt` by text, not by line number.
- **Counts:** from grep, plus Serena where stated; nothing was run. Re-check counts after W4 ends (namespace changes shift `using` counts, not call sites).
- **Per-step loop** (speed rules): edit → `AssetDatabase.Refresh()` if new `.cs` → `unity` recompile → fix → commit. Tests run once, at wave end.

## Corrections to the W5 text (live source wins)

- **W5-a:** the facades now sit in `Battle/Entities/Shared/Facades/` (namespace `EmpireAtWar.Battle.Entities`; 45 interfaces + 14 classes). `BaseEntity` no longer exists. W4 moved no facade to its feature.
- **W5-a, W5-b, W5-d, k-hangar** remove **0** exception lines. Their edges stay inside the Battle layer, and Battle/Entities → Battle/Health is allowed (R3 forbids Battle → Ui, Networking, Saves, EnemyAi, Tutorial only).
- **W5-b:**
  - `IEntity.HealthModel` is already typed `IHealthModelObserver` (an interface in `Battle/Health`). No reader holds a concrete `HealthModel`.
  - "Hot readers keep concrete types" should read: **hot readers cache a typed `IHealthModelObserver` once per target; no per-read facade lookup or cast** (Q7 P18).
  - 15 other Shared files still name `Battle.Health`, so W5-b alone does not remove Shared → Health.
  - Fakes: **50 `IEntity` fakes in 46 files**, not 48/44.
- **W5-d:**
  - `IStructureKindFacade` has no `TypeId` yet. It is **not registered on `MiningFacility`**: add it.
  - `IsPlayerBase` is the extension method `EntityRoles.IsPlayerBase` (Shared). It moves to the SpaceStations namespace, not onto the `SpaceStation` class.
- **W5-e:**
  - The marker files already sit in `Battle/Entities/Shared/Markers` (W4). Only the read interface and the hit-method move remain.
  - The minimap-mark lines need the `UnitMiniMapMarks` rewrite, and the `UserNotifierState` lines need W8-e. Both are behaviour work, so "exception list shrinks to the approved exceptions" is not reachable in W5.
- **W5-f:**
  - The text omits 11 EnemyAi lines: Combat/Rating → AI types (7), `IEnemyStationCheat` (3), `EconomyService -> EnemyFactionController` (1).
  - "Order telemetry owner" is already done at module level: `DependencyModules.txt` maps `ShipOrderTelemetry(+Source)` to Battle/Entities. Only the file and namespace move remains.
- **W5-h:**
  - `BattleClock` (now `Battle/Flow`) and `StructureKind` (now `Battle/Entities/Structures`) were already moved in W4. **Drop that clause.**
  - `BattleSaveValidator` is 530 lines, not 537.
- **W5-j:** `BattleModes.Create` also has a **Tutorial** mode (`TutorialMode`), which no snapshot covers. Module order depends on `BattleDefinition.HasFeature`.
- **W5-k:**
  - "Interdict" check: there is no `InterdictSettings`. The check is `ShipAbilityDefinition.CanPlayerCancel => canCancel && (isToggle || settings is GravityWellSettings)`.
  - Planet names: not a pure move (see W5-k).
  - "Guard rule into `HangarComponent`" conflicts with the AGENTS rule "components never inject their owning entity" (Q2 below).
  - S1 Moves puts the `IUiCancel*` move in W5-e; the waves note puts it in W5-k (same work).

## Order (minimise re-touching)

| # | Step | Why here |
|---|---|---|
| 0 | W5-j0 snapshot tests | must exist and pass on old code before any `BattleScope` edit |
| 1 | W5-a facades + locator | scripted bulk `using` pass first; later steps edit the moved files |
| 2 | W5-d loss identity | touches the facades moved in 1 |
| 3 | W5-k hangar guard | changes the `Entity` ctor (17 test files) |
| 4 | W5-b `IEntity.Status` | changes the `Entity` ctor again → same test files, right after 3 (or fold into one commit) |
| 5 | W5-i container use | edits `EntityInstaller`, `EntityFeatureBindings` and 11 `[Key]` ctors after the facade moves |
| 6 | W5-e markers, tooltips, Battle → Ui | after 1 (tooltip facades) and 4 (fighter count reads `Status`/observer) |
| 7 | W5-f Battle → EnemyAi | introduces `IPlayerScopes`, reused in 8 |
| 8 | W5-g networking interfaces | needs `IPlayerScopes` from 7 |
| 9 | W5-c `BattleSession` (+ k `ISimulationSetupPause`) | edits Flow, `SimulationMode`, `ProjectScope` |
| 10 | W5-h saves | handoff part depends on 9 |
| 11 | W5-k Interdict + planet names | independent, small |
| 12 | W5-j `BattleScope` split | last: steps 5–10 all edit `BattleScope` registrations |

## W5-j0 — Snapshot tests first (spec)

- **Placement:** add tests to the existing `BattleScopeTickOrderSnapshotTests` (category `Composition`; not Explicit, no Play Mode). This adds no new file, so no import race.
  - Tests: `SurvivalScope_OrderZeroTickAndPostTickOrderMatchSnapshot`, `SimulationScope_OrderZeroTickAndPostTickOrderMatchSnapshot`.
- **Refactor inside the fixture:** `BuildProject(BattleDefinition)` + `BuildBattle(MapLayout)`. Reuse `Callbacks<T>(coordinator, "_tickables" | "_postTickables")`, `OrderOf` and `Format` unchanged.
- **Survival definition:** `SurvivalPreset.Create(new SurvivalSettings(FactionType.Republic, FactionType.Republic, FactionType.Separatist, MapSize.Small, EnemyAiDifficulty.Medium, true)).Build()`.
  - Layout: `new SurvivalLayoutGenerator(settings, mapView.FeatureRadii).Generate(battle)`.
  - Same as `RealEntityCompositionTests` (~line 139).
- **Simulation definition:** copy `BattleAssetPreloaderTests.CreateBattle`. It takes the first ship per faction from `FactionCatalog`, then `SimulationPreset.Create(new SimulationSetup(a, b, fleetA, fleetB, 1000f, 30f, false)).Build()`.
  - Layout: `EmptyLayoutGenerator.Generate(setup, spacing, spacing)`; a literal spacing is fine (a logic input).
  - **No test builds `BattleScope` in Simulation today** → the first run may need extra EditMode setup (`SimulationDirector`, AI-scope `SimulationModel`).
- **Expected lists:** start with empty arrays, run `-TestName BattleScopeTickOrderSnapshotTests` once, paste the "Actual…" lists, rerun. Type names only; no balance values.
  - This is the one allowed mid-wave run: the snapshot must come from pre-W5 code.
- **Static prediction (not run):**
  - Survival: + `SurvivalWaveDirector` at the mode slot; − `EnemyBaseFogLift`.
  - Simulation: − module tickables (`SuperWeaponFireService`, `CaptureSitesSystem`, `CaptureSiteBuildUiController`, likely `MiniMapFogMask`), `BattleAutosave`, `EnemyBaseFogLift`, `BattleNotificationUiController`, `MarkerInputController`, `PerformanceAnalyticsSampler`; + `SimulationDirector`, `SimulationHudUiController`; PostTick loses `PlayerAutoPowerService`.
- **Default addition:** also snapshot `_lateTickables` for all 3 modes (Q7 P6 asks for LateTick). Initialize/Dispose and `IBattleSaveSource` order are optional (see W5-j).
- **Fixture comment:** state what stays uncovered: Tutorial mode, online host/client roles, player-only `BattleCrashContextTracker` (`#if !UNITY_EDITOR`).
- **Snapshot strings that other steps change** (update them in the same commit):
  - `"EmpireAtWar.Battle.Entities.BattleMarkerLayer"`, if W5-e changes the marker namespace.
  - `"EmpireAtWar.Services.Saves.BattleAutosave"`, changed by the W4 Platform move.

## W5-a — Facades to features; raycast lookup → Selection

- **Facades:**
  - **Move:** every facade in `Battle/Entities/Shared/Facades` goes to its owner from [[TODOs/Refactoring/Clean_Architecture_Review/S1_Consolidated_Map - Facades]]. Use `AssetDatabase.MoveAsset`; namespace = the feature root.
  - **Keep in Shared:** `IEntityTransformFacade`. `IStructureSaveFacade` and `IUnitSaveFacade` (owner "Persistence hook" unresolved) wait for W5-h.
  - **Already in features:** `ICompositeBeamFacade`, `IPlayerBaseFacade`, `IProductionBaseFacade`, `ISecondStationFacade`, `IStation{Durability,Hull,Level}Facade`, `ISquadronFacade` + hangar facades, `IMiningFacilityFacade`, `IDefendPlatformTypeFacade`, `IRepairSourceFacade`, `IEntityTooltipFacade` (deleted in W5-e).
  - **Scripted `using` pass:** 73 production + 21 test files. Largest: `IFogVisibilityFacade` → Vision 16/7, `ICombatModifiersFacade` → Combat 12/7, `INavigationFootprintFacade` → Navigation 7/6, `IUnitOrderObserverFacade` → Orders 7/0, `IMoveFacade` 6/0. 21 Orders/Abilities/Health facades need 0 additions.
  - **Risks:** none serialized (14 plain classes; no asset names a facade). Keep each installer's facade registration order unchanged (Q7: facade scan order).
- **`IEntityLocator`** (now in `EntityMediator.cs` together with `EntityLocator`):
  - Split the file: one type per file. Keep the GUID on the `EntityLocator` file.
  - Delete `TryGetEntity(Collider, out IEntity)` (0 production callers) and `TryGetEntity(RaycastHit, out IEntity)` (1 caller: `SelectionQuery.CollectHullsAt`).
  - `SelectionQuery.CollectHullsAt`: `hit.collider.GetComponentInParent<IViewEntity>()` → `_locator.TryGetEntity(viewEntity.Id, out entity)`. Add a comment marking it as the one documented `GetComponentInParent` exception. Keep `IViewEntity`/`ViewEntity` (added by `EntityInstaller.Register`).
  - Hot path: once per raycast hit per frame (`UnitHoverService.Tick`, `HealthOverlayPresenter.Tick`, `HardPointOverlayPresenter.Tick`). Same cost; no physics callbacks.
  - **Fakes to change:**
    - `CheatServiceTests.EmptyEntityLocator` (Abilities), `UnitOrderServiceTests.FakeLocator` (BattleInput): delete the 2 overloads.
    - `SelectionQueryTests.HitLocator` (BattleInput): it encodes the id in `hit.point.x` with a null collider. All 7 cases need real colliders + `ViewEntity`, or a test `IViewEntity` MonoBehaviour (`ViewEntity.Id` is set only by `[Inject] Construct`).
    - `EntityLocatorTests.TryGetEntity_ResolvesViewEntityFromChildCollider` (Core) → moves to the `SelectionQueryTests` scope.
- **Exception lines:** none.

## W5-d — Loss identity; `IsPlayerBase`

- **`IStructureKindFacade`:**
  - Add `int TypeId` (match the `StructureSaveFacade` `type` parameter type); `StructureKindFacade(StructureKind, typeId)`.
  - Register it in `MiningFacilityInstaller` too (today only `DefendPlatformInstaller` and `SpaceStationInstaller`). **Append it last** in the facade list.
  - Readers (11) are unaffected: `WeaponComponent.CanUseSiegeApproach`, the `WeaponComponent` per-shot damage tick (Q7 hot), `ShipThreatSense`, `EnemyAttackTaskForce`, `EnemyStrategicContextBuilder` ×4, `EnemyZoneObjectiveCollector` ×3.
  - Mining facilities: `SiegeDamage.IsEligibleTarget` already excludes them, and other readers compare specific kinds, so behaviour is the same. Cost: one extra facade scan on mining facilities only.
  - **Not verified:** how `CombatMatchup.TimeToDestroyTarget` treats a mining facility that now answers the kind facade. Check it in the step.
- **`BattleLossTracker.Track`:** read `IStructureKindFacade.Kind/TypeId`. Remove `Kind` and `TypeId` from the `IStructureSaveFacade` interface only.
  - `StructureSaveFacade` keeps its `_kind`/`_type` constructor parameters, so `Capture()` → `StructureSave` is unchanged (**save format frozen**).
  - `UnitSaveService`/`ReplicaEntitySpawner` read the DTO `StructureSave.Kind`; not touched.
- **`EntityRoles.IsPlayerBase`:** move it to the SpaceStations namespace/folder (extension class). 23 calls in 14 files; `using` added in 11: `AbilityTargetCoordinator`, `AutoPowerCombatSnapshot`, `CompositeBeamSettings`, `GravityWellSettings`, `IonPulseSettings`, `SuperlaserSettings`, `ShipSpawnPoints`, `BattleOutcomeService`, `UnitOrderService`, `BaseMiniMapPresenter`, `AiWorldSnapshot`. Method group used 5× in `EnemyStrategicContextBuilder`.
- **Tests:**
  - `OverkillTargetingTests` (Combat): `new StructureKindFacade(...)`.
  - `EnemyStructurePlacementServiceTests.PlatformEntity`, `EnemyUnitCommanderTests` fake (EnemyAi): add `TypeId`.
  - `BattleOutcomeServiceTests` (GameFlow): 3 `StructureSaveFacade` constructions; loss assertions now read the kind facade → register a `StructureKindFacade` on its fakes.
- **Exception lines:** none (`IStructureSaveFacade -> StructureSave/UnitHealthSave` stay until W5-h).

> [!warning] 2026-12-03 user decisions override the defaults in this note for Q2 (guard → `HangarComponent`), Q3 (rewire prefabs/assets), Q4 (factories → `Composition` behind interfaces; `WeaponModel` single ctor + registration lambda) and the wave-end run (no full suite). See the parent plan, W5. Paths in this note predate W4's final tree.

## W5-k (part) — Guard-carrier rule; `IHangarLaunchEvents` out of `Entity`

- **Today:**
  - `Entity.HandleSquadronLaunched(ISquadronFacade s) => s.Guard(this, Vector3.zero)`. Entity subscribes in `Initialize`, unsubscribes in `LateDispose`; the subscription survives pool respawn.
  - `IHangarLaunchEvents { event Action<ISquadronFacade> SquadronLaunched; }`: one implementer, `HangarComponent`, raised in its private `Launch` (reserve + extra launches).
  - Wiring: `EntityInstaller.Register` `.WithParameter<IReadOnlyList<IHangarLaunchEvents>>` via `ContainerLocal`. Hangars are registered by `ShipInstaller` (if `HangarBays.Count > 0`) and `SpaceStationInstaller` (`RegisterComponent(Bindings.Hangar)`).
- **Change (default, see Q2):**
  - `Ship` and `SpaceStation` (the mediators) inject `IHangarComponent` (optional/list), subscribe to `SquadronLaunched` in `Initialize`, call `squadron.Guard(this, Vector3.zero)`, and unsubscribe in `LateDispose`. Keep the same lifetime as today: not in `Release`.
  - Delete the `Entity` ctor parameter, `Entity.HandleSquadronLaunched` and the `EntityInstaller` `WithParameter` line.
  - Keep `IHangarLaunchEvents` if the mediators use it, or fold the event into the hangar component interface.
- **Test edits:**
  - `Entity` ctor: 32 calls in 17 test files, 0 in production.
    - Abilities: `HarmonicBomb*`, `SuperWeapon*`.
    - BattleInput: `PlayerCommandSink*`, `ShipSelectionReuse*`.
    - Combat: `TargetSelectionCapture*` (Capture folder), `OverkillTargeting*`, `WeaponFiringReveal*`.
    - Core: `EntityOwnershipLifecycle*`. GameFlow: `BattleOutcomeService*`. Navigation: `ShipNavigationService*`. Ships: `ShipSpawnPoints*`. Squadrons: `SquadronTargetSelector*`. Vision: `VisionService*`.
    - Networking: `NetworkTickReplication*`, `VisionRevealReplication*`.
    - Ui: `HeroUiControllerLifecycle*`, `ShipDestroyFlow*`.
  - `EntityOwnershipLifecycleTests.HangarLaunch_GuardsOwningEntityAndStopsAfterFinalDisposal` + `HangarEvents` fake → rewrite against the mediator (Ships/Squadrons) and keep the "stops after final disposal" assertion.
- **Exception lines:** none. Composition: `RealEntityCompositionTests` carriers.

## W5-b — `IEntity.HealthModel → IEntity.Status`

- **New** `IEntityStatus` in `Battle/Entities/Shared`: `bool IsDestroyed`, `bool HasUnits`, `ShipClass ShipClass`, `event Action OnDestroy`. `ShipClass` already lives in Shared.
  - Then `IHealthModelObserver : IEntityStatus`; remove those 4 members from it (they are inherited). The 55 observer fakes keep compiling.
  - `IEntity.Status` is typed `IEntityStatus`; `Entity` ctor takes `IEntityStatus`. DI resolves the health component through `AsImplementedInterfaces`; verified by `Composition`.
- **Readers:** 456 references in 136 production files.
  - **Mechanical:** regex `\.HealthModel\b` → `.Status`. Exception: `Tools/BattleBuilder/SurvivalSmoke.cs:62` `Resolve<…HealthModel>`.
  - Do not whole-word replace `HealthModel`: it is also the class (`MonoComponent<HealthModel>`, `SimUnit`, `SquadronHealthModel`).
  - Members read today: `IsDestroyed` 243, `ShipClass` 63, `HasUnits` 42, `OnDestroy` 22 = 370 of 416.
- **About 37 files need the full observer** (`Hull`, `Shields`, `HardPointModels`, `GetShipUnits`, `CopyShipUnits`, `HasLiveHardPoints`, or pass it on):
  - Battle: `AbilityTargetCoordinator`, `HarmonicBombService`, `IonShotAbility`, `SustainedBeamAbility`, `SquadronPilot`, `SquadronRegistry`, `SimulationDirector`, `FieldRepairService`, `PlayerOrderInputHandler`, `TargetGroupFactory`, `Squadron`, `ClientAttackDataFactory`, `Ship.HandleEnemyAdded`, `AttackTargetState`, `WeaponComponent.CollectFacingTargets`.
  - Ui: `HealthOverlayPresenter`, `CinematicCameraPresenter`, `ShipUiController`, `ThreatNotifier`.
  - AI: `EnemyFactionController`, `EnemySiteObjectives`, `EnemySquadronCommander`, `EnemyStrategicContextBuilder`, `EnemySuperWeaponController`.
  - Net: `NetworkTickService`.
  - Plus about 18 sites that pass `IHealthModelObserver` into `TargetGroup`, `PrepareImpact` or `HealthWatch`.
  - **Route:** new `IHealthObserverFacade : IEntityFacade { IHealthModelObserver Health; }` registered by every entity installer; append it last.
  - **Hot readers** (`WeaponComponent`, `SquadronPilot`, `TargetGroup*`, `Squadron`, `AttackTargetState`, `ShipEngagement`): resolve once per target and cache in the target record (`TargetGroup` already caches it). Never `GetFacade` or cast per read (Q7 P18).
- **Tests:**
  - 50 `IEntity` fakes in 46 files: rename the property to `Status`. Full list in the recon; spans Abilities, Audio, BattleInput, Combat, Core, Economy, EnemyAi, GameFlow, Health, Map, Navigation, Networking, Simulation, Squadrons, Ui, Vision.
  - 39 `.HealthModel` reads in 10 test files: `RealEntityCompositionTests` 7, `BattleOutcomeServiceTests` 10, `EnemyUnitCommanderTests` 8, `SquadronTargetSelectorTests` 6, `PlayerOrderInputHandlerTests` 2, `AuditSharedOperationsTests` 2, and 1 each in `ShipSfxBudgetTests`, `SelectionInputTests`, `EnemyDecisionSchedulingTests`, `ShipPursuitTests`.
  - Fakes read by the ~37 files must also provide the health facade.
- **Tools:** `Tools/BattleBuilder/SurvivalSmoke.cs` 31/48/62 (casts still compile; fix 62 by hand); `Tools/Performance/ProfileCaptureGeometry.cs:33`. `Assets/Scripts/Editor`: 0.
- **Risks:** no Burst/job code. 16 touched files have `#if` blocks, but no `.HealthModel` sits inside one. No serialized use.
- **Exception lines:** none.

## W5-i — Container use in pure C#

Live: **45 R6 lines from 28 source types**. The "24 files" list misses `EntityInstaller`, `EntityFeatureBindings`, `CleanupFailures`, `SceneService`.

- **A. `[Key(EntityBindType.ViewTransform)] Transform` ctor parameter** (12 types):
  - `EntityInstaller.Register` registers `EntityTransformFacade` `.WithParameter(view.transform)` and drops its `[Key]`.
  - The other 11 inject `IEntityTransformFacade` and read `.Transform` (same object): `FogVisionSource`, `SpawnBlockerSource`, `ShipBattleMarker`, `ShipHullObstacle`, `StructureSaveFacade`, `MiniMapUnitMarkerPresenter`, `ShipAbilityFacade`, `ShipSaveFacade`, `ShipOrderTelemetrySource`, `RepairSourceFacade`, `UnitHullScorchBlasts`.
  - Keep the keyed `Transform` registration in `DynamicEntityInstaller.Install`: MonoBehaviours (`WeaponComponent`, `AudioShipComponent`, `HealthComponent`, `RadarComponent`) still use `[Key]` in `[Inject]` methods (allowed).
- **B. `ResearchHealthData` `[Key(EntityBindType.HealthData)]`:** `EntityFeatureBindings.RegisterHealth` → `Register<ResearchHealthData>().As<IHealthData>().WithParameter<IHealthData>(baseData)`; drop the keyed instance.
- **C. `[Inject]` used to choose a constructor:**
  - `ShipAbilityService` (3 vs 6 parameters): drop `[Inject]` if VContainer picks the longest constructor. **Verify against the pinned VContainer source** before the commit.
  - `EconomyModel`: register via a factory in `EconomyModule` (Composition): `new EconomyModel(data, gameModel.StartingMoney)`. Delete the `(IGameModelObserver, EconomyData)` ctor; tests already use `(data, float)`.
  - `WeaponModel`: two 1-parameter ctors → **Q4**.
- **D. Hints:** `HintConditionFactory`, `HintStates`, `HintTargets` drop `IObjectResolver.TryResolve`.
  - Inject `IReadOnlyList<T>` (empty when the feature is off) for `IBuildQueueCancelObserver`, `IReinforcementPanelObserver`, `IEconomyModelObserver`, `ICaptureSiteDirectory`, `ICaptureSiteBuildSelection`.
  - `SurvivalModel` (concrete): `.WithParameter<SurvivalModel>(r => …TryResolve…)` in `HintRegistrations` (Composition).
  - That an empty `IReadOnlyList<T>` resolves is likely (precedent: `ResearchHealthData` takes `IReadOnlyList<IFactionResearchModelObserver>`) but not proven.
  - No direct tests; covered by `RealEntityCompositionTests`.
- **`ContainerLocal` helper:** Composition extension `WithLocalList<T>()` = `.WithParameter<IReadOnlyList<T>>(r => r.Resolve<ContainerLocal<IReadOnlyList<T>>>().Value)`.
  - Mediator `Construct` methods (`Ship` 2, `Squadron` 5, `SpaceStation`, `MiningFacility`, `DefendPlatform` 1 each) then take `IReadOnlyList<T>`.
  - That method injection honours `WithParameter` is not verified → `Composition` shows it. Removes no lines (mediators are MonoBehaviours, and `EntityInstaller` keeps its lines).
- **Exception lines removed (19):**
  - `-> VContainer.KeyAttribute` from `FogVisionSource`, `SpawnBlockerSource`, `ShipBattleMarker`, `ShipHullObstacle`, `EntityTransformFacade`, `StructureSaveFacade`, `ShipAbilityFacade`, `ShipSaveFacade`, `ShipOrderTelemetrySource`, `ResearchHealthData`, `RepairSourceFacade`, `UnitHullScorchBlasts`, `MiniMapUnitMarkerPresenter` (13).
  - `-> VContainer.InjectAttribute` from `WeaponModel`, `EconomyModel`, `ShipAbilityService` (3).
  - `-> VContainer.IObjectResolver` from `HintConditionFactory`, `HintStates`, `HintTargets` (3).
- **Stay:**
  - The 5 entity factories → `LifetimeScope`/`IContainerBuilder`/`BaseFactory`/`EntityScopeOwnership`/`DynamicEntityInstaller` (20 lines) → **Q4**.
  - `EntityInstaller` (8), `EntityFeatureBindings` (5), `CleanupFailures` (2), `SceneService` (2).
- **Tests constructing changed types:**
  - Abilities: `ShipAbilityServiceTests`, `AbilityTargetCoordinatorTests`, `IonPulseTargetPriorityTests`, `ShieldAbilityMigrationTests`, `ShipAbilitySubsystemAvailabilityTests`, `ShipAbilitySymmetryTests`, `SuperWeaponTests`, `CheatServiceTests`.
  - Audio: `SuperWeaponAudioTests`.
  - EnemyAi: `EnemyShipAbilityControllerTests`.
  - Navigation: `ShipPursuitTests`.
  - Combat: `WeaponCandidateTests`, `WeaponRangeTests`, `TargetSelectionCaptureTests`.
  - Economy: `EconomyModelTests`, `EconomyTuningTests`.
  - GameFlow: `PlayerSaveTests`, `BattleOutcomeServiceTests`, `UnitSaveTests`.
  - Ships: `UnitHullScorchBlastsTests`, `ShipSpawnPointsTests`.
  - Ui: `MiniMapUnitMarkerVisibilityTests`.
  - Squadrons: `SquadronTargetSelectorTests`.
  - Vision: `RadarScanServiceTests`, `VisionServiceTests`.
  - Networking: `NetworkTickReplicationTests`.
  - Composition: `RealEntityCompositionTests`.
- **Editor:** `Editor/BattleSimulator/BattleSimulation` uses the `WeaponModel` dictionary ctor.

## W5-e — Markers, tooltips, Battle → Ui

- **Markers:**
  - Split by member. New `ISelectableMarker` (`EntityId`, `IsSquadron`, `IsShown`, `ScreenRect`, `DrawOrder`) and `ISelectableMarkers` (`Markers`). `IBattleMarker : ISelectableMarker`, `IBattleMarkerLayer : ISelectableMarkers`.
  - Move `ContainsScreenPoint` and `OverlapsMarquee` (pure rect math, `BattleMarker.cs` ~209–213) into `SelectionQuery` as private static helpers. Markers then drop `using EmpireAtWar.Battle.Orders` (`MarqueeRectangle`).
  - `SelectionQuery` ctor → `ISelectableMarkers`.
  - `UnitOrderFeedbackUiController` keeps `IBattleMarkerLayer` (needs `PlayAttackMark`; Ui → Battle allowed).
  - Registration: `SkirmishServiceRegistrations` `RegisterComponent(...).AsImplementedInterfaces().AsSelf()` exposes the new interface automatically.
  - **Keep the namespace** `EmpireAtWar.Battle.Entities`. Otherwise update the snapshot string and check the Burst inspector for `SquadronGroupingJob` (non-generic, low risk).
  - **Tests:** `SelectionQueryTests` (BattleInput; `FakeMarkerLayer`/`FakeMarker` → new interfaces; `:239,288` pin displayed-rect semantics), `BattleMarkerProjectionTests` (Squadrons; `TestLayer`), `ShipBattleMarkerAssetTests` (Ships), `SiteStatusIconPresenterTests` (Ui).
- **Tooltips** (removes 34 `*TooltipFacade -> *.Tooltip*` lines):
  - Delete `IEntityTooltipFacade` and its 5 implementations (`Ship`, `Squadron`, `SpaceStation`, `DefendPlatform`, `MiningFacility` + `TooltipFacade`) and their `Register<…>(Lifetime.Singleton).AsImplementedInterfaces()` in the 5 installers.
  - `EntityTooltipContent.Build` (Ui; callers `ShipUiController` ×2, `WorldTooltipPresenter`) builds content from: `IUnitTypeFacade.UnitTypeId` + `IUnitSheetCatalog` + `MatchupRules` (ships, squadrons); `IDefendPlatformTypeFacade.Type` + `DefendPlatformCatalog`; `IStationLevelFacade.CurrentLevel` + faction icon key (**Q3**); mining `BaseIncome` (**Q3**).
  - New `IHealthTooltipFacade : IEntityFacade { IHealthTooltipObserver Health; }`, registered for ships, squadrons, platforms and mining facilities (not stations). It replaces the cast `ShipUi.cs:94` (`_health is IHealthTooltipObserver`).
  - Squadron "Surviving fighters": read from the W5-b health facade (`HardPointModels`). Confirm it is the same object as `SquadronTooltipFacade` uses today.
  - Copy every string and stat row byte-for-byte from the deleted facades (no behaviour change).
  - **Tests:** `DefenseSatelliteContractTests.DefendPlatformTooltipFacade_ShowsPlatformTypeAsTitle` (Capture) → test the Ui builder. Check `TooltipServiceTests` and `TooltipTriggerTests` (Ui).
- **Other Battle → Ui edges:**
  - `ShipBattleMarker -> IShipIconProvider`: move the `IShipIconProvider` declaration to `Battle/Entities/Ships` (7 files).
  - `BattleStartupSequence -> IFadeService`: move the declaration to Core or a Battle/Flow port. **`IFadeService` exists twice** (`Services/Fade`, `Ui/Base/Fade`) → resolve which is live after W4.
  - `SkirmishFlowSubscriptions`/`BattleOrchestrator -> IUserStateNotifier`/`UserNotifierState` (3 lines): default = move the enum and interface to `Battle/Flow` (pure move). This also clears the 2 R4 lines from `MatchAnalyticsTracker`. The real fix is W8-e.
  - `ReinforcementService -> Tooltip*` (8 lines): move the hazard tooltip (`ReinforcementService` drag update ~154–159) to `ReinforcementUiController`, via a new observer member on `ReinforcementModel` (hazard under the cursor). Test: `ReinforcementInteractionTests` (Economy).
  - `CaptureSite`/`CaptureSiteComponent`/`ICaptureSiteComponent -> Tooltip*`, `PlayerDisplayNames`, `CaptureSiteTooltipSource` (10) and `CaptureSitesSystem -> PlayerDisplayNames, ITooltipService` (2) → **Q3** (prefab field `tooltipHover`; W1 kept this path).
  - `BattleAssetPreload -> HardPointOverlayData, TooltipIconData, TooltipSettings, MiniMapData, ShipUiData` (5): a Ui-side preload contribution, a new type registered by Ui. Keep the preload key order. Test: `BattleAssetPreloaderTests` (Core).
  - `ReinforcementData -> SpawnShipView` (1): `[field: SerializeField] SpawnShipView ReinforcementButton`, read only by `ReinforcementUi`. Move it to a Ui data asset with an editor script that reassigns and reads back the reference. **Prefab/asset risk** → default: defer (list it in Q3).
  - `EntityInstaller -> MarkType, MiniMapUnitMarkerPresenter`, `MiningFacilityInstaller -> MarkType` (3): needs the `UnitMiniMapMarks` rewrite → keep (Q3).
  - Standing (keep): 6 `ControlGroupAssignmentFlow` lines.
- **Small moves:**
  - `IconEntry` → `Core` (plain `[Serializable]` in `FactionData`/`StationLevelData`; field names unchanged; read one asset back).
  - `IHudVisibilityObserver` namespace `EmpireAtWar.Ui.Base` → `EmpireAtWar.Core` (~9 usings).
- **`IUiCancelRouter`, `IUiCancelHandler`** (W5-k item, do it here):
  - Move from `Ui/Base` to `Platform/Input` beside `ICancelInput`. `DependencyModules.txt` already maps them → 0 lines removed (cleanup only).
  - Namespace: either keep `EmpireAtWar.Ui.Base` (0 using edits) or use `ICancelInput`'s namespace (~26 usings; scripted). Default: `ICancelInput`'s namespace.
  - `UiCancelRouter` stays in `Ui/Base` (`UiRegistrations`).
  - Tests: `UiCancelRouterTests`, `ModalRouteInputTests`, `UnitActionsUiControllerTests` (BattleInput); `MainMenuUiControllerLifecycleTests`, `PopupServiceTests`, `ServerBrowserRecoveryTests`, `ShipDestroyFlowTests` (Ui); `ShipAbilityServiceTests`, `SuperWeaponTests` (Abilities); `ReinforcementInteractionTests` (Economy).

## W5-f — Battle → EnemyAi

- **`CaptureSitesSystem -> EnemyAiTelemetry`, `ReinforcementZonesSystem -> EnemyAiTelemetry`** (`RecordZoneOwner`; only on owner change):
  - An EnemyAi-side recorder subscribes to `CaptureSitesSystem.StatusChanged` (`PreviousOwner`, `Site.PointId`, `Site.Kind`; the site index must be exposed).
  - Add `ReinforcementZonesSystem.ZoneOwnerChanged(int index, PlayerId previous, PlayerId owner, bool isMain)`. The existing `OwnershipChanged` has no arguments and skips the centre zone.
  - Register the recorder **once per battle** (battle scope), not per AI, or rows duplicate.
  - Row order inside one frame may shift against other handlers → note it for the user telemetry check.
- **`EconomyService -> EnemyAiTelemetry`** (`RecordEconomy` → `RecordEvent(…"economy"…)` every `TELEMETRY_SECONDS`, **humans included**):
  - Create a Battle-owned `_ai.csv` writer (`RecordEvent` + compact filter + `TelemetryLog`); `EnemyAiTelemetry` delegates to it.
  - Keep the `#if UNITY_EDITOR || DEVELOPMENT_BUILD` compact mode, the IO-failure stop and the 20-file prune.
  - An AI-side poller would drop human rows (behaviour change) → avoid.
- **`EconomyService -> EnemyFactionController`** (gap): `provider is ProductionService or EnemyFactionController` (station research bonus) → Battle/Economy marker interface (e.g. `IStationIncomeProvider`) on both.
- **`IShipSpawnPoints`/`ShipSpawnPoints -> PlacementThreatSnapshot`:** move `PlacementThreatSnapshot` (pure data) to `Battle/Entities/Ships/Spawning`. The S1 `AiDefenseSpawnPoints` split is **deferred** (shared private helpers → behaviour risk). Fakes compile unchanged after `using` edits: `CheatServiceTests.NoShipSpawnPoints`, `EnemyFactionControllerLifecycleTests.ForwardShipSpawnPoints`/`RallyShipSpawnPoints`, `ShipSpawnPointsTests`, `EnemyRecoveryAnchorTests`, `EnemyStructurePlacementServiceTests`.
- **`IPlayerRegistry`/`PlayerRegistry`/`CheatWorldService -> IEnemyStationCheat`** (gap): move `IEnemyStationCheat { bool ForceUpgradeStation(); }` to `Battle/Players`. Implementer `EnemyFactionController`, consumer `CheatWorldService`.
- **Combat/Rating → `EnemyFleetRating`, `UnitStrengthMark`, `HostileIntelModel`, `HostileSighting`, `AiWorldSnapshot`** (gap; 7 lines created by W4):
  - Move `UnitStrengthMark` and `EnemyFleetRating.CanReach` to Combat/Rating.
  - Move `AiWorldSnapshot` to Combat/Rating; name it in this step, no separate rename. Keep the concrete types on its hot `LivingUnits` loops (Q7).
  - Move the `ForceCompositionBuilder` overload taking `HostileIntelModel` + `Predicate<HostileSighting>` to EnemyAi.
  - Consumer outside AI: `AutoPowerCombatSnapshot`.
- **`ShipOrderTelemetry`, `ShipOrderTelemetrySource`:** file + namespace move to `Battle/Entities/Ships/Orders/Telemetry` (H9). Do not change the `IsSampleDue` signature (called every tick by `ShipOrderRunner`).
- **`SimulationResetService`** (`SimulationResetService -> TeamIntelRegistry`, `-> PlayerScopeBootstrap`):
  - Today, `ResetAsync` runs in this order:
    1. Clear abilities, harmonic bombs, repair.
    2. `PlayerScopeBootstrap.Dispose()`.
    3. `CombatAttackCoordinator.ClearPendingAttacks()`.
    4. Clear `TeamIntelRegistry`.
    5. Clear 10 pools and registries (`ShotPoolPrewarmer`, `BoltFlightBatch`, `IncomingMissileRegistry`, `UnitWreckService`, `UnitExplosionService`, `FighterExplosionPool`, `HardPointExplosionPool`, `HullScorchBlastPool`, `MuzzleBlastPool`, `ImpactVfx`).
    6. `await NextFrameAsync`.
    7. `PlayerRoster.Replace(...)`, then `players.Initialize()`.
    8. `BattleOutcomeService.Reset()`.
  - **A flat `IReadOnlyList<IBattleResettable>` changes that order** (registration order runs `SkirmishServiceRegistrations` before `BattleScope`).
  - Plan:
    - `IBattleResettable { void ResetForSimulation(); }` only on the 11 order-free clears: `TeamIntelRegistry` + the 10 in step 5. `TeamIntelRegistry` needs `.As<IBattleResettable>()`.
    - Keep explicit calls for abilities, bombs, repair → `IPlayerScopes.Dispose` → attacks → resettables → frame → rebuild → outcome reset.
    - New `IPlayerScopes` (`Rebuild`, `ReplaceWithAi`, dispose) in `Battle/Flow`; `PlayerScopeBootstrap` implements it.
  - Registered in `SimulationMode` only; consumer `SimulationDirector`.
  - Tests: `SimulationGameplayTests` (Simulation; builds `SimulationDirector` with nulls → check the ctor), `BattleOrchestratorTests` (GameFlow).
- **Standing:** `FactionDefinition -> FleetJobsData`.
- **Exception lines removed:** 15. `CaptureSitesSystem`/`ReinforcementZonesSystem`/`EconomyService -> EnemyAiTelemetry` (3), `EconomyService -> EnemyFactionController` (1), 2 `PlacementThreatSnapshot`, 3 `IEnemyStationCheat`, 5 `ForceCompositionBuilder`/`UnitCombatProfileCatalog -> …EnemyAi`, `SimulationResetService -> TeamIntelRegistry` (1). The `-> PlayerScopeBootstrap` R2 line goes with `IPlayerScopes` (+1).

## W5-g — Networking interfaces owned by Battle

- **`IBattleStartGate` + `ImmediateBattleStartGate`:**
  - Move them to `Battle/Flow`. Already module-mapped → 0 lines; folder/namespace only.
  - `HostBattleStartGate` and `ClientBattleStartGate` stay; registered in `NetworkBattleRegistrations` (None/Client/Host).
  - Consumer `BattleStartupSequence`; no fakes.
- **Player names:** `CaptureSite`/`CaptureSitesSystem -> PlayerDisplayNames` exist only for the capture tooltip → removed by W5-e, not here.
- **Match connection:** `ShipDestroyFlow -> Mirror.NetworkClient` (R5; `OnDisconnectedEvent`, `isConnected`).
  - New `IMatchConnection` in `Battle/Players` beside `IMatchSession`. Register an implementation in all 3 branches of `NetworkBattleRegistrations` (None/Host: always connected).
  - Change the `ShipDestroyFlowTests` (Ui) ctor.
- **Lobby seating:** `OnlineMatchService -> SkirmishLobbySeat`, `SkirmishLobbySnapshot`, `SkirmishModel` (R4).
  - Move seat, snapshot and `SkirmishLobbySeating` below Ui/Menu (Platform/Networking or Battle/Flow).
  - `SkirmishModel` use needs a port.
  - Snapshot = `JsonUtility` text inside `LobbyStateMessage.SetupJson`: **field names frozen** (`slots`, `planet`, `mapSize`, `victoryCondition`, `startingMoney`, `superWeapons`). The namespace move is wire-safe.
  - Tests: `SkirmishModelTests` (GameFlow), `OnlineLobbyModeTests` (Networking).
- **`ClientPlayerEconomyFeedback -> EconomyNotifier`:** Battle/Economy-owned interface `ShowReplicated(kind, request, stationLevel)` implemented by `EconomyNotifier` (both in `HumanPlayerScope`). Test: `FactionAnnouncementTests` (Audio).
- **`AbandonedPlayerTakeover -> PlayerScopeBootstrap`:** inject `IPlayerScopes` (from W5-f).
- **`NetworkStatusCheatPresenter -> NetworkStatusModel`:** disappears with the W4 Platform/cheats move. Not W5.
- **Wire:** no `*Message`, Mirror id or `*ReplicatedState` key changes (33 messages).
- **Exception lines removed:** about 6 (`ShipDestroyFlow`, 3 `OnlineMatchService`, `ClientPlayerEconomyFeedback`, `AbandonedPlayerTakeover`).

## W5-c — `GameData → BattleSession`; `IsPlayerMatch`; `OutcomeRule`

- **`GameData` today:** `Data` (ScriptableObject) + `IModel` + `IGameModelObserver`.
  - Fields: `Battle` (default `SkirmishPreset.Default()`), `PendingBattleSave`, `PendingLoadError`; 6 computed getters.
  - Asset `Assets/Settings/Data/Models/Game/GameData.asset`; Addressables `AssetGroups/Model.asset` address `GameData`; `AssetMappingData` key `GameData`.
  - `ProjectScope.Awake` runs `BeginPreload<GameData>` then `Instantiate(Load<GameData>)`; `ProjectScope.GameData` is destroyed in `OnDestroy`.
- **New `BattleSession`:** plain class, project scope, `RegisterInstance(...).AsImplementedInterfaces().AsSelf()`.
  - Same 3 fields and the same default; implements `IModel` for `GameFlow : Controller<GameData>` → `Controller<BattleSession>`.
  - Direct readers `SceneService` and `BattleScope` (`((ProjectScope)Parent).GameData`) switch to `ProjectScope.Session`.
  - **Asset removal** = Addressables work: read `AssetPipeline/Guides/ADDRESSABLES_BUNDLE_GUIDE` first. Delete the asset, the entry and the mapping key in the same commit. `ClassNameDataAssetAddressablesTests` (Core) loses its load site (OK).
- **Readers/writers to retype:** 18 production files, 76 occurrences in 26 files.
  - Writers: `GameFlow.StartBattle`/`LoadBattle`/`ExitGame`, `BattleRestoreStep.TryRestore`, `LoadGameRouteUiController`.
  - Readers: `EconomyModel` (gone after W5-i), `MiningFacilityFactory`, `BattleOutcomeService`, `MusicService`, `PlanetAtmosphereApplier`, `PlanetSpawner`, `BattleMapLoader`, `EnemyStrategicContextBuilder`, `EnemyUnitCommander`, `MatchAnalyticsTracker`, `SceneService`, `MainMenuOrchestrator`.
  - Default: keep the `IGameModelObserver` interface (rename optional) → readers change only their type name.
- **8 handoff rules: keep each where it lives:**
  1. Project lifetime: `ProjectScope` instance.
  2. Battle readable before the battle scope: `ProjectScope.Awake`, `SceneService` preload, `BattleScope` reads Parent.
  3. Default battle: the `Battle` initializer.
  4. Save set only by `GameFlow.LoadBattle`; cleared by `StartBattle` and `ExitGame`.
  5. `BattleStartupSequence.RunAsync`: map load (reads the save) → `TryRestore` (nulls the save) → prewarm.
  6. `MatchAnalyticsTracker.Initialize` reads the save before startup consumes it.
  7. `ExitGame` keeps the error; `LoadGameRouteUiController` clears it.
  8. Online starts go through `StartBattle` (`OnlineMatchService.StartBattle`, `RestartMatch`, client `_gameCommand.StartBattle`).
- **`BattleDefinition.IsPlayerMatch => Mode != GameMode.BattleSimulation`** (computed). `BattleDefinition` is not serialized: saves use `BattleSetupSave`, the wire uses `SetupJson` → format safe.
  - Replace 12 checks in 8 files: `BattleScope` ×4, `BattleNotificationRegistrations`, `HumanPlayerScope` (`&& !_isOnline` kept), `PauseMenuUiController`, `CoreGameUiController` ×2, `EndGameUiController` (reads `BattleResult.Mode`; needs `BattleDefinition`; ctor change), `FactionAnnouncementService.UpdateState` (inject `BattleDefinition`; `HumanPlayerScope`), `MusicService`.
  - Leave unchanged: `BattleAssetPreload` ×2, `ControlGroupUiController`, `AiPlayerScope` `SimulationModel`, Survival/Tutorial/save checks.
- **`OutcomeRule`:** delete the enum, `BattleDefinition.Outcome` and the builder/preset writers (`BattleDefinitionBuilder.Outcome`, `SimulationPreset`, `SurvivalPreset`). Not persisted.
  - 4 reads → `Mode == GameMode.BattleSimulation`: `BattleOrchestrator.BeginSimulationRestart`, `CompleteSimulationRestart`, `MatchRules.Validate` ×2.
- **W5-k `ISimulationSetupPause` → `ISimulationLauncher`:** add `Pause()`/`Resume()` to `ISimulationLauncher`.
  - `SimulationMenuLauncher` (`MainMenuScope`) gets no-op bodies.
  - `SimulationBattleLauncher` registration → `.As<ISimulationLauncher>()`.
  - `SimulationSetupUiController` swaps `IReadOnlyList<ISimulationSetupPause>` (empty in menu) for `_launcher.Pause()/Resume()`. Same behaviour; no fakes; 0 lines.
- **Tests:**
  - Composition: `RealEntityCompositionTests` (24 uses), `BattleScopeTickOrderSnapshotTests` (both set `ProjectScope.GameData` by reflection + `Instantiate(Load<GameData>)` → set the session instead).
  - GameFlow: `GameFlowTests`, `BattleSaveServiceTests`.
  - Map: `BattleMapLoaderHazardTests` (also EditorPlayMode, Explicit: not in the standard run; note it).
  - Ui: `MainMenuUiControllerLifecycleTests`.
  - EnemyAi: `EnemyUnitCommanderTests` (4 `CreateInstance<GameData>`), `EnemyDecisionSchedulingTests.TestGameModel`.
  - OutcomeRule: `ModalRouteInputTests` (BattleInput), `BattleDefinitionTests`, `BattleSetupSaveTests`, `BattleOrchestratorTests` (GameFlow), `RealEntityCompositionTests`.
- **Exception lines:** `GameData -> BattleSave` goes. Where `BattleSession` lives decides whether an equivalent line appears → **Q1**.

## W5-h — Saves

- **Format safety (verified):** `BattleSave.ToJson/FromJson` use `JsonUtility` (field names only, no type names); no Newtonsoft/`$type` at runtime; one assembly.
  - **Moving DTO types is format-safe.** Frozen: `[SerializeField]` names, enum ints, `GameMode` names (folder `Saves/<GameMode>/<slot>.json`), slot names `autosave`/`quicksave`.
  - No `[FormerlySerializedAs]` on any DTO; no `#if` in Saves.
- **Commit 1:** golden v4 + v5 JSON fixtures (load → validate → round-trip) in `BattleSaveRepositoryTests` or a new fixture (GameFlow). No golden file exists today.
- **DTO moves**, leaves first. Every DTO names only DTOs (never `BattleSave`/`PlayerSave`) → legal at every step:
  1. `UnitHealthSave` → Battle/Health.
  2. `HangarSave` + `LaunchedSquadronSave` → `Battle/Entities/Squadrons/Hangar`.
  3. `AbilitySlotSave` → Battle/Abilities; its retired-id map stays inside the `Id` getter.
  4. `UnitOrderSave` → Battle/Orders; `Apply` moves unchanged.
  5. `UnitSave` → Battle/Entities/Shared; `StructureSave` → Battle/Entities/Structures.
  6. `CaptureSiteSave` → Battle/Map/CaptureSites; `ReinforcementZoneSave` → Battle/Map/Zones.
  7. `ResearchSave`, `UnitRequestSave` → Battle/Economy (the legacy Quasar rule stays inside).
  8. `SuperWeaponSave`, `SuperWeaponSalvoSave`, `SuperWeaponStunSave` → Battle/Abilities.
  9. `ControlGroupSave` → Battle/Orders; `SurvivalSave`, `UnitTypeSave` → Battle/Flow.
  - Stay in Saves: `BattleSave`, `BattleSaveHeader`, `BattleSaveSlot`, `CameraPoseSave`, `PlayerSave`, `BattleRestoreContext`, `BattleRestorer`, `BattleRestoreStep`, `UnitSaveService`, `IBattleSaveSource`, `IPlayerSaveSource`, `PlayerSaveRegistry`, all `*SaveSource`, repository.
  - Platform → Battle is allowed (no rule) → **0 new violations.**
- **`BattleLossTracker`** (`-> BattleRestoreContext`, `BattleSave`, `IBattleSaveSource`; 3 lines):
  - Give it its own restore method taking the two loss arrays.
  - New `BattleLossesSaveSource` adapter in Saves, registered **at the same position** (`BattleScope`, before `PlayerSaveRegistry`). Registration order = capture/restore order.
- **`BattleStartupSequence -> BattleRestoreStep`:** Flow-owned `IBattleRestoreStep { bool TryRestore(); }`.
- **Load handoff** (`IGameFlow`/`GameFlow -> BattleSave`, `BattleSaveHeader`, `BattleSaveValidator`; `BattleMapLoader -> BattleSave`; plus the W5-c line):
  - A Saves-side loader runs `IsCompatible` → `Rebuild` → `MatchRules` → mode check → `Validate` **in today's order**.
  - It hands Flow a `BattleDefinition` + a Flow-owned `IPendingBattleLoad`, implemented by `BattleSave`, exposing what `BattleMapLoader` needs (saved capture-site count).
  - Depends on W5-c → **Q1**.
- **Validator split:**
  - New `BattleSaveMigrator` (`Saves/Migrations`): 10 hardpoint consts + 3 legacy ability ids, hardpoint padding, `MigrateShipAbilities`, TIE Avenger slot drop, `HangarStockMigration.TryMigrate` (move `HangarStockMigration` into `Migrations/`).
    - It **computes only**. It returns a pending object holding the 3 lists, with `Commit(BattleSaveHeader)` = today's tail (`SetMigratedHealth`, `WithAbilities`, `WithHangar`, `FinishHangarMigration`).
  - `BattleSaveValidator.Validate(BattleSave, BattleDefinition)` keeps its signature: migrate → all checks → `pending.Commit` last.
  - `static ValidateControlGroups` stays (used by `ControlGroupSaveTests`).
  - Guards:
    - `BattleSaveServiceTests.Validator_MigratesVersion4CarrierStockOnceAndKeepsLaunchedSquadrons`: reject → `Version == 4`, reserves `{19,17}` intact → retry → migrated once.
    - `Validator_MigratesAppendedHardpointsOnce…`.
  - `BattleSaveHeader`: `CURRENT_VERSION = 5`, `IsCompatible` = 5 or 4. Unchanged.
- **Out of W5** (not in the waves text): `*ReplicatedState` moves. They derive from Platform/Networking `ReplicatedState` → moving them into Battle adds R3 violations unless the base moves first. `AiStationLevelReplicatedState` uses `EnemyFactionModel`. Keys frozen.
- **"No shared save/network capture":** `HostTickReplicator` (spawn payloads via `IUnitSaveFacade.Capture`/`IStructureSaveFacade.Capture`) and `NetworkTickService.CaptureHealth` already share DTO types. Keep those call sites as they are; no unified `Capture()` (Q7).
- **Tests:**
  - GameFlow: `BattleSaveServiceTests`, `BattleSaveRepositoryTests`, `UnitSaveTests`, `PlayerSaveTests`, `ControlGroupSaveTests`, `AutosaveScheduleTests`, `BattleOrchestratorTests`, `BattleOutcomeServiceTests`, `GameFlowTests`.
  - Abilities: `ShieldAbilityMigrationTests`, `ShipAbilityServiceTests`, `SuperWeaponTests`.
  - BattleInput: `InputLockServiceTests`, `ModalRouteInputTests`, `SelectionInputTests`, `UnitOrderServiceTests`.
  - Capture: `CaptureSiteTests`, `ReinforcementZonesSystemTests`.
  - Economy: `EconomyTuningTests`. Ui: `MainMenuUiControllerLifecycleTests`. Networking: `SuperWeaponCooldownReplicationTests`.
  - Composition: `RealEntityCompositionTests` 4 restore tests.
- **Exception lines removed:**
  - Hangar 3; structure facades 4; unit facades 2 + `ShipSaveFacade` 3 + `SquadronSaveFacade` 3.
  - `BattleMapLoader -> CaptureSiteSave`; `ReinforcementZonesSystem -> ReinforcementZoneSave`.
  - `BattleLossTracker` 3; `BattleStartupSequence -> BattleRestoreStep`.
  - Handoff (`IGameFlow`, `GameFlow` ×3, `BattleMapLoader -> BattleSave`) 5.
  - ≈ 26.

## W5-k (rest)

- **Interdict "owner may end it":** add `public virtual bool OwnerMayEnd => false` on `ShipAbilitySettings`; `GravityWellSettings` overrides it to `true`.
  - `CanPlayerCancel => canCancel && (isToggle || settings is { OwnerMayEnd: true })` (null-safe).
  - A field-less property: `[SerializeReference]` catalog unaffected.
  - Test: `ShipAbilityServiceTests.Cancel_InterdictGravityWell_OwnerMayEndIt` (Abilities).
  - `ShipOrderRunner.Retreat` `TryCancel(Interdict)` stays explicit.
- **Planet display names:** today `PlanetSelectionPopupUi.GetPlanetName` (static switch, 5 names + `ToString()` fallback), called by `EndGameUi`, `SkirmishUi`, `PlanetSelectionCardView` and the popup.
  - **Default:** move the switch unchanged into a static `PlanetDisplayNames.Get(PlanetType)` beside the planet data (`Battle/Map`). No assets; same strings; `EndGameUi` keeps a static call.
  - Data-asset alternative: 57 `PlanetMapProfileEntry` rows + an `EndGameUi` ctor change → not a pure move (**Q5**).
  - Tests: `SkirmishUiPrefabTests` (Ui), `MapArchetypeGenerationTests`, `PlanetObstaclePresentationTests` (Map). No test asserts names. 0 lines.

## W5-j — `BattleScope` split

- **Shape today:**
  - `Configure` ~196 lines with 135 direct `Register*` calls and 12 helper calls: `Modules.ConfigureBattle`, `TooltipRegistrations`, `NetworkBattleRegistrations`, 3× `AssetRegistrations.RegisterShared`, `BattleModes.Create(...).ConfigureBattle`, `UiRegistrations`, `BattleNotificationRegistrations`, `BattleDataRegistrations`, `SkirmishServiceRegistrations` (15 parameters), `MapRegistrations`.
  - Mode branches: Skirmish, Survival, BattleSimulation, Tutorial.
  - Module order: enabled modules first; Simulation = `BattleFeatures.None` → all `ConfigureDisabled`.
  - Online role branches: `NetworkBattleRegistrations`, `SurvivalMode`.
  - Player-only `#if !UNITY_EDITOR` `BattleCrashContextTracker` sits between `SkirmishFlowSubscriptions` and the analytics block.
- **Ordering mechanism:** `OrderedLifecycleCoordinator.Order()` = stable `OrderBy([LifecycleOrder])` → ties follow registration order.
  - This applies to Initialize, Tick, PostTick, FixedTick, LateTick, Dispose, LateDispose **and every collection injection** (`IBattleSaveSource`, `IBattleResettable`).
- **Interleaving:** feature blocks are not contiguous (order-0 tickables of Orders, Health, Ui and Combat alternate). A regroup changes tick order.
- **Rule:**
  - Extract only **contiguous runs** into static `XRegistrations.Register(builder, …)` classes, called in today's sequence. A feature may get several entry methods.
  - Leave the `#if` block in place (review it by diff).
  - S1's "8 classes" has no names → name them per feature run (e.g. `OrdersRegistrations`, `HealthRegistrations`), placed in `Composition/Registrations`.
- **Gate:** all 3 snapshots from W5-j0 unchanged (Tick, PostTick, LateTick). Order-0 ties among `BattleClock`, `RadarScanService`, `BoltFlightBatch`, `IncomingMissileRegistry`, `ShotPoolPrewarmer`, `EnemyAiScheduler` keep their relative order.
- **Exception lines:** none (Composition).

## Wave-end run (once)

- **Categories touched:** Abilities, Audio, BattleInput, Capture, Combat, Core, Economy, EnemyAi, GameFlow, Health, Map, Navigation, Networking, Ships, Simulation, Squadrons, Ui, Vision, Composition = **every standard category except `Balance`**.
  - → Ask the user for **one full EditMode run** (W5-b text already says so). Otherwise the category list above, then `-TestName DependencyDirectionTests`.
- **Not in standard runs:** `BattleMapLoaderHazardTests` (EditorPlayMode, Explicit).
- **Exception list:** regenerate once from `Logs/DependencyCheck/DependencyExceptions.proposed.txt`.
  - Expected removal ≈ 19 (i) + ~60 (e) + 16 (f) + ~6 (g) + ~26 (h) + 1 (c) ≈ **125 of 202**, if all defaults are taken.
  - Remaining non-standing lines: factories/installers (R2/R6), minimap marks, `CleanupFailures`, `SceneService`, cinematic camera R4, `UiClickListener` R4, Tutorial/cheat lines.
- **Player-only check:** the next Jenkins player build (12 `#else` branches; `BattleCrashContextTracker`; `EconomyModule` dev block).
- **User checks** (one list at wave end):
  - One skirmish: tooltips identical for all 5 entity kinds, the hazard tooltip while dragging reinforcements, capture-site hover, carrier squadrons guard their carrier, fade at start.
  - One Battle Simulation restart.
  - One Survival wave.
  - One online session: save/load, reconnect, ship self-destruct while disconnected, lobby seats.
  - `_ai.csv` rows: zone owner rows present, economy rows for humans present.

## Open questions (default taken if no answer)

1. **Where `BattleSession` lives (W5-c/h).** A `BattleSession` in Battle/Flow holding `BattleSave` re-creates the `GameData -> BattleSave` edge under a new name. **Default:** Battle/Flow, with `PendingSave` typed as the Flow-owned `IPendingBattleLoad` (W5-h handoff), so W5-c and the W5-h handoff land as one commit. Fallback: treat the edge as a renamed line (like W3), removed by W5-h.
2. **Guard-carrier owner (W5-k).** "Into `HangarComponent`" would need the component to resolve its carrier through `IEntityLocator`. **Default:** the mediators `Ship`/`SpaceStation` subscribe and call `Guard` (AGENTS-conformant); the plan text is reworded.
3. **Battle → Ui lines that need behaviour or asset work (W5-e).** **Default:**
   - Keep the minimap-mark (3) and `ReinforcementData -> SpawnShipView` (1) lines; add a W8 item for `UnitMiniMapMarks`.
   - Capture-site hover path: route it through the world-tooltip source and delete `tooltipHover` only after the user confirms identical content; until then keep its 12 lines.
   - Station tooltip icon: faction from the owner via the player registry.
   - Mining tooltip: add `BaseIncome` to `IMiningFacilityFacade`.
4. **W5-i.** **Default:**
   - The 5 entity factories stay as listed exceptions (C6 composition-built factories).
   - `WeaponModel` keeps the dictionary ctor; the `DamageMatrixData` ctor becomes a static `WeaponModel.Create(DamageMatrixData)` (named constructor). The registration passes the dictionary via `WithParameter` if the data is in reach at registration time; otherwise keep `[Inject]` and its line.
5. **Planet names (W5-k).** **Default:** a static `PlanetDisplayNames` beside planet data; no asset field.
