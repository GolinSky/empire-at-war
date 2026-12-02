---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - synthesis
---
# S1 Consolidated Map

Single authoritative old → new map for [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves]]. Every decision in [[TODOs/Refactoring/Clean_Architecture_Review]] is already applied; module notes `01`–`22` and `Q1`–`Q8` are reference only. Analysis only: no source, asset or config changed; no tests or Unity commands run.

- Companions: [[TODOs/Refactoring/Clean_Architecture_Review/S1_Consolidated_Map - Moves]] (A folder map, C exceptions), [[TODOs/Refactoring/Clean_Architecture_Review/S1_Consolidated_Map - Facades]] (F).
- **Corrections after this map was compiled (2026-12-02, night) — these override any row below; on any disagreement [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves]] wins:**
  - The locked-unit check is **dropped** (user: do not change current business logic). No check is added in `FactionService.TryPurchaseUnit`; W8-a does not exist.
  - All facade renames in the Facades note are **approved**, as listed: `IHealthFacade → IDamageableFacade`, `IHealthDamageFacade → IDamageObserverFacade`, and the other 12.
  - The `IWeaponReachFacade` merge into `IUnitCombatObserverFacade` is **dropped** by the user: it changes AI, repair and threat behaviour for stations. Both facades stay.
  - W8-d has 21 death-event subscriber sites, not 10 (list in the waves note).
  - `IModelObserver` stays (it is the base of `IModel`).
- Precedence applied: evening decisions (incl. ↺, Q7 vetoes) → fixed rules → user decisions + HUD audit → batch 2 → batch 1 → first user decisions → target tree. `Q1`–`Q8` recommendations count as approved, with the user's explicit exceptions (AI wing logic unchanged; second-station upgrade cap unchanged; AI does not rebuild a lost second station; second station needs main level 2 for both, from data). The locked-unit check was dropped later.
- Verification: type declarations and references re-scanned with whole-word regex over `Assets/Scripts` (production, `Tests`, `Editor`) on 2026-12-02. No Serena, no prefab GUID scan.

## Summary

| Section | Count |
|---|---|
| A Folder map | 133 source folders, 2,127 files (Moves note) |
| B Renames | 57 type renames + 1 member rename; 0 collisions; 0 `NOT FOUND` |
| C Exceptions | 94 rows (Moves note) |
| D Deletes | 46 rows (33 dead-code, 13 contract/behaviour-linked) + 14 kept on purpose |
| E Splits | 31 rows (13 decided, 12 in the wave draft only, 6 module-only) |
| F Facades | 64 interfaces + 1 class; 16 renames, all approved 2026-12-02 night; facade merge held (Facades note) |
| G Overruled proposals | 68 |
| H Unresolved | 19 |

### Wave plan check (map vs [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves]])

- **W1 "all `Id` string properties" is too broad**: 41 `string Id` declarations exist; some are real ids (hint/lesson ids are frozen, plan 20; `SpaceHazardData.Id` is serialized). Delete only the `IFrameworkObject`/`MonoComponent.Id` set (D7).
- W1 items with blockers the draft does not mention: `IVisitor<T>` is the base of `IReinforcementVisitor`; `MoveTo(Vector2)` is implemented by 2 test fakes; defense-spawn methods implemented by fakes in 2 fixtures; `SelectionType.Terrain` is still read in `SelectionSfx.cs:60`.
- Missing from W8: AI timers on `BattleClock` (Q6 default, behaviour wave); first menu screen decided only in `MainMenuOrchestrator` (Q6 Q12 B, edge-case behaviour change).
- Missing from W6: `ThreatNotifier` split and `SkirmishScreenText` (Q6 defaults, move only); `MiniMapData` + `UnitMiniMapMarks` (Q5 keeps plan 19 splits).
- Missing from W5/W7: Interdict "owner may end" → virtual property on settings (Q3); `ISimulationSetupPause` fold (decision 04); guard-carrier rule into `HangarComponent` + `IHangarLaunchEvents` removal (decision 09); `IUiCancelRouter`/`IUiCancelHandler` → `Platform/Input` (Q5); planet display names → planet data (Q6).
- W4 omits `OwnedCircle*` → `Battle/Vision` (Q2) and marker layer target; W6 lists `CaptureSitesSystem`/`ReinforcementZonesSystem` → services, a rename no decision approved (H17).

## A Folder map

→ [[TODOs/Refactoring/Clean_Architecture_Review/S1_Consolidated_Map - Moves#A Folder map]]. 133 rows; 48 folders send some types elsewhere (→ C) (e.g. `Components/ViewComponents` → Combat, Health, Abilities, Squadrons, SpaceStation, Map + 1 delete; `Components/Squadron/Icon` → `Battle/Entities/Shared/Markers`; `Services/Station`; `Services/TacticalMarkers` AI part; `Services/Timing`; `Services/VContainer`; `Entities/Game` HUD part). 2 folders deleted (`Services/Coroutine`, `Services/FleetCommand`).

## B Renames

- **57 type renames + 1 member**. Old type found in source for every row; new name free (declaration scan of `Assets/Scripts` incl. tests). Wave = rename wave; folder move follows A.
- Hazards: **UI addr** = prefab loaded by class name (`UiService.cs:24`); **prefab** = MonoBehaviour on prefabs/scenes (keep `.meta` GUID); **marker** = lifecycle profiler marker uses `Type.FullName` (Q7) → capture names change; **refl** = tests reach privates by reflection; **file** = interface declared in another type's file (split on rename). No row is a data-asset address, `[SerializeReference]` type or Mirror message.

| Old                            | New                        | Current path                                      | Wave                     | Reason                      | Source                        | Hazards                                                                                                      |
| ------------------------------ | -------------------------- | ------------------------------------------------- | ------------------------ | --------------------------- | ----------------------------- | ------------------------------------------------------------------------------------------------------------ |
| `IGameCommand`                 | `IGameFlow`                | `BaseSystem/IGameCommand.cs`                      | W2                       | role is app flow            | decision batch 2              | 2 fakes; moves to `Battle/Flow`                                                                              |
| `GameController`               | `GameFlow`                 | `Entities/Game/GameController.cs`                 | W3                       | implements `IGameFlow`      | Q1                            | base `Controller<GameData>` goes W5-c                                                                        |
| `SkirmishOrchestrator`         | `BattleOrchestrator`       | `Entities/CoreGame/SkirmishOrchestrator.cs`       | W3                       | runs every mode             | Q1 Q5 B                       | marker; `ISkirmishFlow`, `SkirmishStateModel`, `ExitSkirmish` keep names                                     |
| `SkirmishScope`                | `BattleScope`              | `Services/VContainer/Scopes/SkirmishScope.cs`     | W3                       | hosts all 4 modes           | decision batch 1              | prefab (scene `LifetimeScope`); 4 Editor files                                                               |
| `BattleVictoryModel`           | `EliminationOutcomeRule`   | `Entities/Game/BattleVictoryModel.cs`             | W3                       | names the rule it is        | decision 04                   | refl (`BattleVictoryModelTests`)                                                                             |
| `BattleVictoryService`         | `BattleOutcomeService`     | `Services/BattleService/BattleVictoryService.cs`  | W3                       | reports any outcome         | decision 04                   | marker; refl                                                                                                 |
| `AttackData`                   | `TargetGroup`              | `Components/AttackComponent/AttackData.cs`        | W3                       | code already says group     | decision 07                   | hot path: keep `sealed class` (Q7 P55)                                                                       |
| `AttackDataFactory`            | `TargetGroupFactory`       | `Components/AttackComponent/AttackDataFactory.cs` | W3                       | follows `TargetGroup`       | plan 07, impact matrix        | —                                                                                                            |
| `IAttackDataFactory`           | `ITargetGroupFactory`      | same file                                         | W3                       | follows `TargetGroup`       | plan 07, impact matrix        | file                                                                                                         |
| `RadarContact`                 | `ObstacleContact`          | `Components/Radar/RadarContact.cs`                | W3                       | obstacle data, not radar    | decision 05–06, Q2            | `readonly struct`; jobs see `float3` (Q7 P80)                                                                |
| `ISquadron`                    | `ISquadronFacade`          | `Entities/Squadron/ISquadron.cs`                  | W3                       | facade without suffix       | decision 01–03                | 3 fakes                                                                                                      |
| `StationFacingService`         | `SpawnFacingService`       | `Services/StationFacing/StationFacingService.cs`  | W3                       | never rotates a station     | Q2 Q5 B                       | 2 fakes; 4 mode registrations                                                                                |
| `IStationFacingService`        | `ISpawnFacing`             | same file                                         | W3                       | same                        | Q2 Q5 B                       | file                                                                                                         |
| `CenteredStationFacing`        | `CenteredSpawnFacing`      | `Services/StationFacing/CenteredStationFacing.cs` | W3                       | same                        | Q2 Q5 B                       | —                                                                                                            |
| `StructureStatusIconArtwork`   | `SiteStatusIconArtwork`    | `Entities/StructureStatusIcons/`                  | W3                       | icons are site/relay status | decision 09–10, Q5            | —                                                                                                            |
| `StructureStatusIconModel`     | `SiteStatusIconModel`      | same folder                                       | W3                       | same                        | same                          | —                                                                                                            |
| `StructureStatusIconPresenter` | `SiteStatusIconPresenter`  | same folder                                       | W3                       | same                        | same                          | marker; keeps `Presenter` (UI, Q5 Stay)                                                                      |
| `StructureStatusIconRecord`    | `SiteStatusIconRecord`     | same folder                                       | W3                       | same                        | same                          | —                                                                                                            |
| `StructureStatusIconSources`   | `SiteStatusIconSources`    | same folder                                       | W3                       | same                        | same                          | —                                                                                                            |
| `StructureStatusIconState`     | `SiteStatusIconState`      | same folder                                       | W3                       | same                        | same                          | enum: keep values                                                                                            |
| `StructureStatusIconView`      | `SiteStatusIconView`       | same folder                                       | W3                       | same                        | same                          | —                                                                                                            |
| `FactionUi`                    | `ProductionUi`             | `Entities/Faction/Ui/FactionUi.cs`                | W3                       | screen shows production     | decision 13–15                | **UI addr**: `BattleAssetPreload.cs:40` + `AssetGroups/Ui.asset` in the same commit; prefab                  |
| `FactionUiController`          | `ProductionUiController`   | `Entities/Faction/Ui/FactionUiController.cs`      | W3                       | same                        | decision 13–15, impact matrix | marker                                                                                                       |
| `IFactionPresenter`            | `IProductionPresenter`     | `Entities/Faction/Ui/IFactionPresenter.cs`        | W3                       | same                        | same                          | —                                                                                                            |
| `PlayerFactionModel`           | `ProductionModel`          | `Entities/Faction/Model/PlayerFactionModel.cs`    | W3                       | owns production queue       | decision 13–15                | —                                                                                                            |
| `IPlayerFactionModelObserver`  | `IProductionModelObserver` | same file                                         | W3                       | same                        | impact matrix                 | file                                                                                                         |
| `FactionService`               | `ProductionService`        | `Services/Faction/FactionService.cs`              | W3                       | owns purchases              | decision 13–15                | marker (no W8-a check: dropped)                                                                                 |
| `IFactionService`              | `IProductionService`       | same file                                         | W3                       | same                        | impact matrix                 | file                                                                                                         |
| `MuzzleFlashView`              | `MuzzleFlashVfx`           | `Components/ViewComponents/Weapon/`               | W3                       | spawned effect, not UI      | Q3                            | prefab                                                                                                       |
| `ImpactEffectView`             | `ImpactVfx`                | `Components/ViewComponents/Weapon/`               | W3                       | same                        | Q3                            | prefab                                                                                                       |
| `IImpactEffectView`            | `IImpactVfx`               | `Components/Weapon/IImpactEffectView.cs`          | W3                       | same                        | Q3                            | —                                                                                                            |
| `IonPulseView`                 | `IonPulseVfx`              | `Components/ViewComponents/Weapon/`               | W3                       | same                        | Q3                            | prefab                                                                                                       |
| `IIonPulseView`                | `IIonPulseVfx`             | `Components/ViewComponents/Weapon/`               | W3                       | same                        | Q3                            | —                                                                                                            |
| `HarmonicBombView`             | `HarmonicBombVfx`          | `Components/ViewComponents/Weapon/`               | W3                       | same                        | Q3                            | prefab                                                                                                       |
| `GravityWellView`              | `GravityWellRingVfx`       | `Components/ViewComponents/Weapon/`               | W3                       | same                        | Q3                            | prefab                                                                                                       |
| `ShockwaveView`                | `ShockwaveVfx`             | `Components/ViewComponents/Health/`               | W3                       | same                        | Q3                            | prefab                                                                                                       |
| `UnitExplosionView`            | `UnitExplosionVfx`         | `Components/ViewComponents/Health/`               | W3                       | same                        | Q3                            | prefab; Editor tools (3)                                                                                     |
| `UnitWreckView`                | `UnitWreckVfx`             | `Components/ViewComponents/Wreck/`                | W3                       | same                        | Q3                            | prefab (113 wreck prefabs); keep prefab names/addresses                                                      |
| `IonStunView`                  | `IonStunFieldVfx`          | `Components/ViewComponents/Health/`               | W3                       | same                        | Q3                            | prefab                                                                                                       |
| `ImpactEffectPresenter`        | `ImpactEffects`            | `Components/Weapon/ImpactEffectPresenter.cs`      | W3                       | no `Presenter` outside UI   | Q3                            | 17 prod, 7 test files                                                                                        |
| `MarqueeSelectionPresenter`    | `MarqueeDragInput`         | `Components/Selection/Marquee/`                   | W3                       | input class, not presenter  | Q5                            | marker (interface name: H4)                                                                                  |
| `SuperWeaponPresenter`         | `SuperWeaponUiController`  | `Entities/SuperWeapon/Controller/`                | W3                       | `UiController` naming rule  | Q5, Q6 Q16 A                  | marker; no prefab key                                                                                        |
| `MiniMapMarkerPresenter`       | `MiniMapTacticalMarks`     | `Entities/TacticalMarkers/`                       | W3                       | non-UI `Presenter`          | Q5                            | marker                                                                                                       |
| `UnitActionsPresenter`         | `UnitActionsUiController`  | `Entities/UnitActions/Controller/`                | W3                       | `UiController` naming rule  | Q5, Q6 Q16 A                  | marker; `UnitActionsPresenterTests`                                                                          |
| `PauseMenuRouteUiController`   | `PauseMenuUiController`    | `Entities/Menu/`                                  | W3                       | routing unchanged           | Q5                            | marker                                                                                                       |
| `ShipAbilityBarUi`             | `ShipAbilityBarView`       | `Entities/ShipUi/`                                | W3                       | widget, not screen          | Q6 Q17 B                      | prefab                                                                                                       |
| `ShipAbilityButtonUi`          | `ShipAbilityButtonView`    | `Entities/ShipUi/`                                | W3                       | same                        | Q6 Q17 B                      | prefab                                                                                                       |
| `ShipAutoPowerButtonUi`        | `ShipAutoPowerButtonView`  | `Entities/ShipUi/`                                | W3                       | same                        | Q6 Q17 B                      | prefab                                                                                                       |
| `ShipDestroyMenuUi`            | `ShipDestroyMenuView`      | `Entities/ShipUi/`                                | W3                       | same                        | Q6 Q17 B                      | prefab                                                                                                       |
| `ShipSelectionGroupUi`         | `ShipSelectionGroupView`   | `Entities/ShipUi/`                                | W3                       | same                        | Q6 Q17 B                      | prefab                                                                                                       |
| `ShipStateUi`                  | `ShipStateView`            | `Entities/ShipUi/`                                | W3                       | same                        | Q6 Q17 B                      | prefab                                                                                                       |
| `FactionUnitUi`                | `FactionUnitView`          | `Entities/Faction/Ui/`                            | W3                       | same                        | Q6 Q17 B                      | prefab                                                                                                       |
| `HeroIconUi`                   | `HeroIconView`             | `Entities/Heroes/`                                | W3                       | same                        | Q6 Q17 B                      | prefab                                                                                                       |
| `SimulationFleetRowUi`         | `SimulationFleetRowView`   | `Entities/MainMenu/Simulation/`                   | W3                       | same                        | Q6 Q17 B                      | prefab                                                                                                       |
| `SpawnShipUi`                  | `SpawnShipView`            | `Entities/Reinforcement/`                         | W3                       | same                        | Q6 Q17 B                      | prefab                                                                                                       |
| `EndGameLossRow`               | `EndGameLossRowView`       | `Entities/EndGameUi/`                             | W3                       | same                        | Q6 Q17 B                      | prefab                                                                                                       |
| `TooltipIconEntry`             | `IconEntry`                | `Entities/Tooltip/TooltipIconEntry.cs`            | W3 (move to `Core` W5-e) | Battle data stops naming Ui | Q5 Battle → Ui table, plan 13 | `[Serializable]` field type in `FactionData`, `StationLevelData`: field names unchanged; read back one asset |
| member `IEntity.HealthModel`   | `IEntity.Status` (retype)  | `Entities/BaseEntity/IEntity`                     | W5-b                     | remove Shared → Health      | decision 01–03, 08            | 48 fakes; hot readers keep concrete types (Q7 P18); full EditMode run on user request                        |
|                                |                            |                                                   |                          |                             |                               |                                                                                                              |

## C Exceptions

→ [[TODOs/Refactoring/Clean_Architecture_Review/S1_Consolidated_Map - Moves#C Exceptions to the folder map]]. 94 rows: 5 route/kinematics types → Navigation while `ShipMoveComponent` stays in Ships; pace cluster → Orders; `CombatModifiers` → `Battle/Entities/Shared`; force rating (8 types) → `Battle/Combat/Rating`; `BattleClock`, `StructureKind` out of Saves; `IHardPointHoverObserver` → Orders; `PlayerDisplayNames` → `Ui/Hud/Shared`; `OwnedCircle*` → Vision; `SpawnBlockerSource` → `Map/Areas`; `HostedFactionLevel` stays in Composition; tutorial anchors → `Ui/Base/Anchors`; Q5's 21 Ui moves and the types it keeps in Battle; marker layer → `Battle/Entities/Shared/Markers`.

## D Deletes

- **46 rows.** Counts = files naming the symbol (whole word), excluding the declaring file; "decl" = only its own file. Wave W1 unless linked to a contract or behaviour wave. Every W1 row still needs the Serena 0-reference check the wave draft asks for.

### D1 Dead code (W1)

| # | Type / member | Path | Evidence (note) | Re-check 2026-12-02 (prod / tests / Editor) | Blockers |
|---|---|---|---|---|---|
| 1 | `IFrameworkObject` | `BaseSystem/IFrameworkObject.cs` | batch 1 | 4 / 0 / 0 (bases of 4 dead types) | delete with rows 2–6 |
| 2 | `IService` | `BaseSystem/IService.cs` | batch 1 | 21 / 0 / 0 (base lists only) | drop from 21 base lists |
| 3 | `IController` | `BaseSystem/IController.cs` | batch 1 | 7 / 0 / 0 | `Controller` (kept) derives it → drop the base |
| 4 | `IComponent` | `BaseSystem/IComponent.cs` | batch 1 | 8 / 0 / 0 | drop from 8 interfaces |
| 5 | `IModelObserver` | `BaseSystem/IModelObserver.cs` | batch 1 | 15 / 0 / 0 | `IModel` (kept) names it → drop the base |
| 6 | `Service` | `BaseSystem/Service.cs` | batch 1 | 23 / 5 / 0 | `RecordingAudio : Service` in 4 Audio fixtures + `SuperWeaponTests` |
| 7 | `Id` members that exist for `IFrameworkObject` / `MonoComponent.Id` | many | batch 1, plan 01 | 41 `string Id` declarations total — **not all dead** | list each by Serena; exclude real ids (hint/lesson ids, saves) |
| 8 | `IVisitor<T>` | `BaseSystem/Patterns/Visitor/IVisitor.cs` | plan 01 F3 (todo answer) | 1 / 0 / 0 | `IReinforcementVisitor` derives it |
| 9 | `ICoroutineService`, `CoroutineService` | `Services/Coroutine/CoroutineService.cs` | plan 01 | 0; `CoroutineService` 1 (`ProjectScope` ×2) / 0 / 0 | remove component from `Assets/Resources/ProjectContext.prefab` via Unity |
| 10 | `FleetCommandService` + `CombatModifiers.SetFleetCommand` + 6 `FLEET_COMMAND_*` constants + hull/shield/vision multiplier members it alone drives | `Services/FleetCommand/`, `Components/CombatModifiers/CombatModifiers.cs` | decisions 05–06, Q3 Q4 | service 0 / 0 / 0; `SetFleetCommand` decl only + 8 test sites (Q3 list) | test cases deleted in a test-only commit; Q7 P52 (multiplier getters are per-hit) |
| 11 | `IPauseMenuRoute` | `Entities/Menu/IPauseMenuRoute.cs` | batch 2 | 1 (implementer) / 0 / 0 | drop base |
| 12 | `ISelectableView` | `Components/ViewComponents/Selection/` | batch 2 | 0 / 0 / 0 | — |
| 13 | `IPlayerService` | `Services/Player/PlayerService.cs` | plan 03 | 0 / 0 / 0 | file split |
| 14 | `IMoveFacade.MoveTo(Vector2)` + impls (`ShipOrderFacade:60`, `SquadronOrderFacade:34`, `ShipOrderRunner:209`, `Squadron:321`) + `ICameraService` fields in `ShipOrderRunner`, `Squadron` | `Entities/BaseEntity/EntityFacades/IMoveFacade.cs` | batch 2, plans 05, 09 | 0 callers; 2 test fakes implement it (`PlayerOrderInputHandlerTests:910`, `UnitActionsPresenterTests:377`) | update fakes (Editor hit is `Painter2D.MoveTo`, unrelated) |
| 15 | `IShipSpawnPoints.TryGetDefenseSpawnPosition`, `TryGetBestDefenseSpawnPosition` | `Services/ShipSpawning/` | batch 2, plan 05 | 0 prod callers; fakes in `CheatServiceTests`, `EnemyFactionControllerLifecycleTests` | update fakes; `GetHullRadius` shares its name with other methods → Serena check |
| 16 | `EconomyData.StartMoneyAmount` + `EconomyModel(EconomyData)` ctor | `Entities/Economy/Model/` | decision Q4 Q9, plan 13 | 0 runtime; test-only ctor `EconomyModel.cs:30`; tests 1 (`EconomyTuningTests:88`); Editor 1 (`BalanceGlobalAdapter.cs:19`) | asset field dropped: reserialize `EconomyData` |
| 17 | `HealthModel.OnFullyRepaired` | `Components/Health/HealthModel.cs` | batch 2 | own file only / 1 (`HealthModelTests:726`) / 0 | delete test case |
| 18 | `IHealthComponent.Equal` + `HealthComponent.Equal`, `SquadronHealthComponent.Equal` | `Components/Health/` | batch 2, plan 09 | decl + 2 impls; test fakes implement it | update fakes |
| 19 | `MarqueeSelectionUtility` | `Components/Selection/Marquee/` | plan 12 | 0 / 1 (own fixture) / 0 | delete fixture |
| 20 | `SpawnType` | `Services/Reinforcement/SpawnType.cs` | plan 13 | 0 / 0 / 0 | — |
| 21 | `IEnemyService` | `Services/Enemy/EnemyService.cs` | plan 16B | 0 / 0 / 0 | class `EnemyService` stays (its deletion not decided) |
| 22 | `IEnemyAiDebugInfo.DecisionChanged` | `Services/Enemy/EnemyUnitCommander.cs:33,187,757` | plan 16B | decl + raise; 0 subscribers | — |
| 23 | `TeamAiPictureRegistry.RefreshAll`, `TeamAiPicture.SetRepresentativePlayer` | `Services/Enemy/` | plan 16B | decl only | — |
| 24 | `EnemyCaptureObjective.HostileStrength` getter | `Services/Enemy/EnemyCaptureObjective.cs` | plan 16B | 0 prod reads / 4 reads in `EnemyUnitCommanderTests` | rewrite those asserts |
| 25 | `AutoPowerCombatSnapshot.Decide` | `Services/ShipAbilities/AutoPowerCombatSnapshot.cs:102` | plan 11 (Serena) | 0 / 1 (`RealEntityCompositionTests:676`) | update test |
| 26 | `FogOfWarSystem.mapCenter` | `Services/FogOfWar/FogOfWarSystem.cs` | plan 15 | write-only (2 lines, own file) | serialized? check before delete |
| 27 | `IFactionService.ChangeSelection`, `CloseSelection` + impls | `Services/Faction/FactionService.cs` | plan 13 | 0 prod callers (`ShipUiController` hits are its own members) / 1 (`SelectionInputTests:233`) | update test |
| 28 | `IPlayerFactionModelObserver.IsUniqueReserved` | `Entities/Faction/Model/PlayerFactionModel.cs` | plan 13 | 0 prod / 2 (`RealEntityCompositionTests:408`, `PlayerSaveTests:88`) | update tests |
| 29 | `SpaceHazardData.Id` | `Entities/Map/Hazards/SpaceHazardData.cs` | plan 14 | 0 readers (incl. `SpaceHazardUiBuilder`) | `[field: SerializeField]` → reserialize hazard assets |
| 30 | `FactionAnnouncerSet.MiningLost`, `InterfaceSfxData.AbilityActivated`, `ShipVoiceSet.Damage` | `Services/Audio/` | plan 21 | decl only (the `AbilityActivated` hits in `AudioShipComponent`/`ShipSfxData` are a different member) | serialized data dropped → reserialize the 2–3 assets |
| 31 | `KeyframeChunker.Split(IReadOnlyList)` 1-arg overload | `Services/Networking/KeyframeChunker.cs:15` | plan 17 | 0 prod (host uses the 2-arg overload) / 1 (`NetworkTickReplicationTests:110`) | update test |
| 32 | `[Squadrons]` diagnostics log | `Services/Analytics/PerformanceAnalyticsSampler.cs:101` | decision 01–03 | — | then `SquadronRegistry.GetLivingCount`/`GetLivingCraftCount` lose their only prod reader; `AuditSharedOperationsTests` reads counts |
| 33 | 75 unused `using VContainer;` | 75 files | plan 02 | 147 production files import VContainer today; unused set not re-checked | compile only |

- Not W1, noted: `SelectionType.Terrain` (plan 12 "dead") is still compared in `SelectionSfx.cs:60` → remove the comparison first, or keep. `IRepairSourceFacade.TargetsChanged` (plan 08) has test subscribers (`RepairServiceTests`, `EnemyStructurePlacementServiceTests`). `CaptureSite` tooltip path (plan 14 F2; draft W1): not re-checked here. Test helper `EnemyRecoveryPolicyStub` has 0 users (Q6) — test-only delete.

### D2 Contract- or behaviour-linked deletes

| # | Type / member | Path | Wave | Evidence | Re-check (prod / tests) | Blockers |
|---|---|---|---|---|---|---|
| 34 | `GameData` (+ `GameData.asset`, Addressables entry, preload, `Instantiate`) | `Entities/Game/GameData.cs` | W5-c | decision 04, Q1 Q6 A | 9 / 6 | 8 handoff rules (Q1); `RealEntityCompositionTests` 24 uses |
| 35 | `IGameModelObserver` | `Entities/Game/GameData.cs` | W5-c | plan 04, Q1 | 8 / 2 | readers take `BattleSession` / `BattleDefinition` |
| 36 | `OutcomeRule` + `BattleDefinition.Outcome` | `Entities/Game/OutcomeRule.cs` | W5-c | decision Q1 | 6 / 2 (Q1: 5 fixtures touch it) | 4 reads → `Mode == BattleSimulation`; simulation behaviour kept |
| 37 | `ISimulationSetupPause` (fold into `ISimulationLauncher`) | `Entities/Game/ISimulationSetupPause.cs` | W5-c | decision 04 | 3 / 0 | — |
| 38 | `IWeaponReachFacade` (merge) | `Entities/BaseEntity/EntityFacades/` | W5-a | decision 01–03 | 2 / 0 | stations implement `IUnitCombatObserverFacade` |
| 39 | `IEntityTooltipFacade` + `ShipTooltipFacade`, `SquadronTooltipFacade`, `SpaceStationTooltipFacade`, `DefendPlatformTooltipFacade`, `MiningFacilityTooltipFacade` | `Entities/Tooltip/`, entity folders | W5-e | Q6 Q11 B | 6 / 0 | +1 health-tooltip facade (shield recovery) |
| 40 | `UserNotifierState`, `IUserStateNotifier`, `SkirmishFlowSubscriptions` | `Entities/Menu/`, `Entities/CoreGame/` | W8-e | Q1 (pause calls battle directly; one orchestrator event for analytics) | 4 / 1; 3 / 1; 1 / 1 | `MatchAnalyticsTracker` moves to the kept event |
| 41 | `IHangarLaunchEvents` + hangar list in `Entity`, `EntityInstaller` | `Components/Hangar/IHangarLaunchEvents.cs` | W5 (not in draft) | decision 09–10 (guard rule in `HangarComponent`) | 3 / 12 (`new Entity(…, Array.Empty<IHangarLaunchEvents>())`) | `Entity` ctor change in 17 test files |
| 42 | `IEnemyStationCheat` | `Entities/EnemyFaction/Controllers/` | W6 | plan 16A (with controller split) | 3 / 0 | cheat keeps working everywhere (user) |
| 43 | `IStructureSaveFacade.Kind`, `.TypeId` (interface only) | `Entities/BaseEntity/EntityFacades/` | W5-d | Q2 Q7 B | — | `BattleLossTracker` reads `IStructureKindFacade.TypeId` |
| 44 | `Ship.OnRelease` | `Entities/Ship/Ship.cs` | W8-d | Q2 Q2 | — | small behaviour change (inactive dead ship frees slot) |
| 45 | Arc-tracking motion mode (`usePursuitFollower`, `UsesPursuit`, ~150 lines in `ShipMovementTweenPlayer`) | `Components/Ship/Movement/` | W8-k | Q2 Q6 C | ~33 test call sites | only after the user accepts the pursuit trial |
| 46 | `SimulationResetService` body → `IBattleResettable` entries | `Services/BattleService/SimulationResetService.cs` | W5-f | decision 04 | — | replaced, not removed outright |

### D3 Kept on purpose (do not delete)

`IModel` · `Controller` · `Controller<TModel>` · `Data` · `Model` · `MonoComponent<TModel>` · `IMonoComponent` · all `IShipAbilityFacade` members · `ReplicaHealthFacade` + `ClientAttackDataFactory` · `LargeResearchTiles` · `ICrashContext` · `IUniqueIdGenerator` · `IViewEntity`/`ViewEntity` · `ISelectionSubject` + selection profiler probes · `EnemyEconomyDebugView` (Q6).

## E Splits

- **31 rows.** Basis: **dec** = decision or Q recommendation · **wave** = in W6 draft only, from a module note · **mod** = module note only (not scheduled; needs approval). Wave W6 unless stated. Each W6 step: test-only commit converting reflection tests first (default 6), then the split.

| Class (lines) | Result (≈ lines, owner folder) | Wave | Basis | Q7 conditions | Tests to convert first |
|---|---|---|---|---|---|
| `WeaponComponent` (1,372) | `WeaponComponent` + `WeaponTargets` + `WeaponCandidateTable` + `WeaponReach` + `WeaponDamage` (`Battle/Combat`, `internal sealed`) | W6 | dec (fixed rules, Q7) | P47 (1)–(7): batch reads managed `int[]`/`byte[]` directly, one prepare per weapon per batch, contiguous groups, no slot between `BeginPositionRead` and `Refresh`, `WeaponReach` disposes solver buffers, coordinator keeps `QueueTargetSelection(WeaponComponent, WeaponHardPoint)`, no per-frame allocation; P48: no interfaces on the batch path | 60 private reflection sites in 5 files (`WeaponCandidateTests`, `CombatAttackCoordinatorSelectionTests`, …); 7 construct it |
| `Squadron` (924) | `Squadron` (~300) + `SquadronOrderRunner` (~330) + `SquadronPace` (~160) (`Battle/Entities/Squadrons/Orders`) | W6 | wave (plan 09) | P63: keep `Tick` order and scheduler caps; `UpdateOrder` as cached delegate; events per order only; `Despawn` completes the pose batch | 42 reflection sites in `SquadronTargetSelectorTests` |
| `ShipOrderRunner` (704) | runner (~420) + `ShipOrderPace` + `ShipEngagement.FindReplacement`/`FireRangePoint`; `IShipMovementDiagnostics` injected | W6 | wave (plan 05) | P30: helpers built once in `Construct`; diagnostics only under `#if UNITY_EDITOR \|\| DEVELOPMENT_BUILD`; update BattleAudit reflection paths. **No stall-bearing merge** (fixed rules) | 17 `NonPublic` test files in Ships/Navigation |
| `EnemyFactionController` (1,148) | `EnemyProductionService` (380) + `EnemyDeploymentService` (430) + `EnemyDeploymentRules` (90) + 90 lines into `EnemyStructurePlacementService` (`Battle/EnemyAi/Production`) | W6 | dec (todo answer, Q6 Q15 C names) | P92: one Tick entry; new classes are plain, not new tickables. Q4: AI keeps own purchase code, caps, no rebuild, wing logic unchanged | `EnemyFactionControllerLifecycleTests` → 3 fixtures |
| `EnemyStrategicContextBuilder` (4,028) | `EnemyStrategicContext`, `EnemyFleetSituation`, `EnemyTeamRequestPlanner`, `EnemyPoolZoneBuilder`, `EnemyTargetFinder`, `EnemyCapturePlanner`, `EnemyRouteSafety`, `EnemyStrikeSituation`, `EnemyLocalFightBuilder`, `EnemyNearbyForces`, assembler (~550) | W6 | wave (plan 16B) | P97: cached predicate delegates stay with their scratch fields; lent-collection contract; no interfaces between pieces; no new capturing lambdas; order of issued orders kept; `Time.frameCount` stamps kept (P96) | 55 reflection sites in 2 files; 3 construct |
| `EnemyProductionStrategy` (1,970) | `EnemyPurchaseRules` (~120), `EnemyShipPicker` (~400), `EnemyWingPicker` (~150), `EnemyStructurePicker` (~250), `EnemyResearchPicker` (~90), `EnemyFleetPlanPicker` (~200), `EnemyProductionPlanner` (~630) | W6 | wave (plan 16B) | P97 | `EnemyProductionDecisionModelTests` (fakes) |
| `EnemyTaskForceExecutor` (1,541) | `EnemyDefenseOrders`, `EnemyCaptureOrders`, `EnemyStrikeOrders`, `EnemyBodyCohesion`, `EnemyTaskForceCommander` + `TaskForceMemory` | W6 | wave (plan 16B) | P97; shared per-ship memory is the main risk | `EnemyUnitCommanderTests` |
| `EnemySquadronCommander` (1,354) | `EnemyWingGroupPlanner`, `EnemyWingRaidPlanner`, `EnemyWingEscortPlanner`, `EnemyWingPatrol`, `EnemySquadronCommander` (~350) | W6 | wave (plan 16B) | P97; **Q4: wing business logic unchanged** (structure only) | 43 reflection sites |
| `UnitOrderService` (707) | + `FocusFireSplit`, `OrderPaceClusters`, `AttackMoveLayout` (nested class today) (`Battle/Orders`) | W6 | wave (plan 12) | P73: reuse scratch lists; no extra pass; no LINQ | 3 construct; 7 `IUnitOrderService` fakes unaffected |
| `CaptureSitesSystem` (403) | + `CaptureSiteBuildSelection` (`Battle/Map/CaptureSites`) | W6 | dec (Q5) | — | `CaptureSiteBuildUiTests`, `CaptureSiteTests` |
| `ReinforcementService` (454) | `ReinforcementDragPlacement` + `ReinforcementDeployment` (both `Battle/Economy/Reinforcement`); hazard tooltip → `ReinforcementUiController` | W6 | dec (Q5, "optional") | keep `IsTrySpawning`/`CanDeployPreview` reachable for `OrderCursorService` | `ReinforcementInteractionTests`, `PlayerCoreInstallerTests`, `RealEntityCompositionTests` |
| `MarkerInputController` | `TacticalMarkerTargetPicker` (`Battle/Orders/TacticalMarkers`) + `MarkerRadialUiController` (`Ui/Hud/Orders`) | W6 | dec (Q5) | — | `PointerGesturesTests` |
| `IBattleMarker`, `IBattleMarkerLayer` | picking part → `ISelectableMarker`, `ISelectableMarkers` (Selection); hit methods → `SelectionQuery` | W5-e | dec (Q5) | `[BurstCompile]` discovery check after marker namespace move | `SelectionQueryTests`, `BattleMarkerProjectionTests` |
| `OnlineMatchService` (1,023) | `OnlineTransport` (120), `LobbyHost` (180), `LobbyClient` (150), `OnlineBattleLauncher` (130), `ReconnectHost` (120), `ReconnectClient` (150), facade (150) (`Platform/Networking`) | W6 | wave (plan 17) | — | 20 reflection fixtures (plan 17) |
| `SkirmishScope` → `BattleScope` | per-feature registration classes (8, `Composition/Registrations`) | W5-j | dec (batch 1) | P6: dump battle-scope Tick/PostTick/LateTick order before/after; must be identical | `RealEntityCompositionTests` |
| `SimulationResetService` (67) | feature `IBattleResettable` entries + `IPlayerScopes.Rebuild()` | W5-f | dec (04) | — | `SimulationGameplayTests` |
| `HangarComponent` (279) | `HangarComponent` (~190) + `HangarAirWing` (~90); guard rule in `Launch` | W6 | dec (guard rule) + wave (`HangarAirWing`) | P10/P63 respawn: pooled squadrons respawn through `Initialize` | `HangarModelTests` (reflection) |
| `MiniMapData` (96) | `MiniMapData` (asset) + `MiniMapModel` (runtime) | W6 | dec (Q5 keeps plan 19) | — | `MiniMapUiLifecycleTests` |
| `MiniMapUnitMarkerPresenter` | battle-wide `UnitMiniMapMarks` | W6 | dec (Q5 keeps plan 19; Q5 calls it a behaviour wave) | respawn re-adds via `EntityAdded` (Q6) | `MiniMapUnitMarkerVisibilityTests` |
| `ThreatNotifier` (204) | `StructureAttackNotifier`, `UnitLossNotifier`, `EnemyContactNotifier` | W6 (missing in draft) | dec (Q6 default) | — | `BattleNotificationFeedTests` |
| `SkirmishUi` (412) | + static `SkirmishScreenText` (~90) | W6 (missing in draft) | dec (Q6 default) | — | `SkirmishUiPrefabTests` |
| `BattleSaveValidator` (537) | `BattleSaveMigrator` + validator | W5-h | wave (plan 18) | rejected save keeps its data; v5 loads v4 | `BattleSaveServiceTests` |
| `ShipSpawnPoints` (350) | zone-based `ShipSpawnPoints` + AI threat search (`AiDefenseSpawnPoints`, name H15) | W5-f | wave (plans 05, 16B) | — | `ShipSpawnPointsTests`, `CheatServiceTests` fakes |
| `SettingsRouteUiController` (452) | + `DisplayChangeConfirmation` (~110) + static `SettingsTooltips` (~45) | W6 | wave (plan 20) | — | `DisplayConfirmationCountdownTests` |
| `PerformanceAnalyticsSampler` (125) | UGS sampler + `BattleHitchMonitor` | W6 | wave (plan 01) | P5 Safe | — |
| `ShipNavigationService` (659) | + `ShipDestinationSearch` + `NavigationContactFilter`; `IShipNavigationService` + `INavigationReachability` | after Unit_Behaviour 4a-2/4b/4c | mod (plan 06) | P42 shared scratch, 4-plan/2 ms budget; P40 same `Vector3[]` identity | `ShipNavigationServiceTests` |
| `HealthComponent` (327) | + `HardPointTargets` | — | mod (plan 08) | P59 / P10 generations advance | `HealthModelTests` |
| `ShipAbilityService` (500) | + `ShipAbilityTargetPicker` (~130) | — | mod (plan 11) | — | `ShipAbilityServiceTests` |
| `SelectionService` (491) | + `WorldSelectionInput` | — | mod (plan 12; decision text names `WorldSelectionInput`) | P74 Safe | `SelectionInputTests` |
| `FactionAnnouncementService` (335) | `FactionAnnouncer` + `EconomyAnnouncer` + `BattlefieldAnnouncer` | — | mod (plan 21) | — | `FactionAnnouncementTests` (87 reflection sites) |
| `BattlePerformanceCapture` (753), `CoreGameUiController` (422), `ShipUiController` (459), `ShipMoveComponent` (786), `EnemyFactionModel`, `EntityFeatureBindings` | plan 01 (4 parts), plan 19 `HudRoutes`, plan 19 `ShipSelectionTooltips`, plan 05 `ShipFacingSolver`, plan 16A (flags → `EnemyProductionStatus`), plan 03 (6 binding classes) | — | mod | `EntityFeatureBindings`: P21 keep hot facade positions | per module note |

## F Facades

→ [[TODOs/Refactoring/Clean_Architecture_Review/S1_Consolidated_Map - Facades]]. 64 interfaces + 1 class. 16 renames proposed (11 interfaces, 5 classes); approved only `ISquadron → ISquadronFacade` and the `IWeaponReachFacade` merge (plus the tooltip-facade deletion from Q6). The rest needs the user's approval before W3.

## G Overruled proposals

- **68 rows.** None of these is in the map. "Note" = where the stale proposal lives.

| # | Proposal | Note | Overruled by |
|---|---|---|---|
| 1 | Blanket move of feature HUD panels to `Ui/Hud/<Feature>`, 26 folders | 08, 09, 10, 11, 13, 19 | Q5 (11 folders, 21 owner moves) |
| 2 | Marker layer + icons → `Ui/Hud/BattleMarkers`; `ISquadronMarker` port | 09, 12 | Q5 Q1 B (`Battle/Entities/Shared/Markers`) |
| 3 | `ShipBattleMarker`, `ShipHullObstacle`, `StationHullObstacle` → `Ui/Hud` | 05, 10 | Q5 Stay |
| 4 | `SpawnAreaOverlay`, `ReinforcementFacing`, deploy input, `ReinforcementDragPlacement` → `Ui/Hud/Reinforcement` | 05, 13 | Q5 Stay (Battle) |
| 5 | `ReinforcementDeployInput` → `Platform/Input` | 12 | Q5 Stay with Reinforcement |
| 6 | Delete `IReinforcementService` once both halves sit in `Ui/Hud` | 13 | Q5 (both halves stay in Battle) |
| 7 | `CaptureSiteBuildSelection` in `Ui/Hud/CaptureSites` | 14 | Q5 (split inside Battle) |
| 8 | `OrderCursorService`/`OrderCursor` → `Ui/Hud/OrderFeedback`; delete `IOrderCursorService` | 12 | Q5 Stay (Orders) |
| 9 | Marquee types → `Ui/Hud/Selection` as `MarqueeSelectionUiController`/`MarqueeSelectionUi`; delete `IMarqueeSelectionPresenter` | 12 | Q5 (rename to `MarqueeDragInput` only) |
| 10 | `ControlGroupAssignmentFlow` → `Ui/Hud/ControlGroups` | 12, 19 | Q5 Q2 A (stays, listed exception) |
| 11 | `MarkerInputController → MarkerRadialUiController` whole | 12 | Q5 split |
| 12 | Cinematic camera → `Ui/Hud/CinematicCamera` | 12 | decision 11–12 (outside HUD) |
| 13 | Child panels `*View → *Ui` (`UnitActionsUi`, `SuperWeaponsUi`, …) | 11, 12 | Q5, Q6 Q17 B |
| 14 | `Ui/Hud/SuperWeapons` folder | 11 | Q5 (`Ui/Hud/Economy`) |
| 15 | `SuperWeaponTooltipContent` extraction | 11 | Q5 (no split; use catalog `DisplayName`) |
| 16 | `ProductionTutorialMarks`, `ProductionTooltips` extraction from `FactionUi` | 13 | Q5 (no extraction) |
| 17 | `FactionUnitUi → ProductionCardUi`, `FactionTypeFilterButton → ProductionClassFilterButton`, `ShipBuildUi* → BuildQueueUi*`, `SpawnShipUi → ReinforcementCardUi`, `IReinforcementVisitor → IReinforcementCardHost` | 13 | Q5 Stay (tree); Q6 Q17 B (`…View`) |
| 18 | `StructureStatusIconPresenter → …Overlay`, `…View → …Widget` | 10 | decision 09–10 + Q5 (`SiteStatusIcon*` prefix only) |
| 19 | `PlayerDisplayNames` → `Battle/Players` | 17 | Q5 (`Ui/Hud/Shared`) |
| 20 | Ui/Hud folder names `MiniMap`, `EndGame`, `CaptureSites`, `UnitActions`, … | 12, 14, 19 | Q5 folder table |
| 21 | `IEntityLocator` replaces the ship roster | 05 | Q2 ↺ (keep `IShipService`, trim) |
| 22 | `ShipMoveComponent` → `Battle/Navigation/Movement` | 06 | decision Q2 (5 types only) |
| 23 | Delete `Modifiers`/`Health` from `IShipAbilityFacade` (and "remove duplicate members") | 03, 11; decision 11–12 | Q3 ↺ (keep all members) |
| 24 | Shared death-effects helper (`UnitDeathEffects`, `MonoComponent`) | 08, 10; decision 07–08 | Q3 ↺ (per-entity code) |
| 25 | `EndsOn` settings flag for ability cancellation | 11 | Q3 (explicit calls stay) |
| 26 | AI wing orders through `IUnitOrderService` | 16B | Q4 (user, twice) |
| 27 | AI buys through the human production path (`ProductionModel`) | 13 §3.4, 16A | Q4 (own purchase code; shared rule class only) |
| 28 | Unify human second-station upgrade cap with AI | 13 (R9–R11) | Q4 (no change; document) |
| 29 | AI rebuilds a lost second station | 13 | Q4 (no change) |
| 30 | `PurchaseLimits` removing R9–R11 differences | 13 §3.1 | Q4 (intended differences stay outside) |
| 31 | `Enemy* → Ai*` rename, folder `Battle/Ai` | 16B, 16A | Q6 Q14 A |
| 32 | Standalone AI vocabulary rename wave (~40 classes: `EnemyZoneAllocator → …Model`, `EnemyUnitCommander → EnemyFleetCommander`, …) | 16A §4, 16B | Q6 Q15 C (only split/new classes) |
| 33 | `EnemyAiDifficulty → AiDifficulty` | 16A | Q6 Q14 A (prefix kept) |
| 34 | `MainMenuOrchestrator → MainMenuFlow` | 04 | batch 2 naming; Q6 |
| 35 | `SimulationOrchestrator`, `SurvivalWaveOrchestrator` | decision 04 (tentative) | Q1 (keep `*Director`) |
| 36 | `SkirmishOrchestrator → BattleFlow`; `ISkirmishFlow → IBattleFlow`; `SkirmishStateModel → BattleStateModel`; `ExitSkirmish → ExitBattle` | 04 | Q1 Q5 B (class only → `BattleOrchestrator`) |
| 37 | `ShipDestroyFlow → ShipDestroyConfirmation`; `SceneActivationFlow → LoadingSceneActivator`; `ControlGroupAssignmentFlow → ControlGroupAssignment`; `CinematicShotSequencer → CinematicShotPicker` | 19, 04, 12 | decision 04 (keep these names) |
| 38 | Plan 04 vocabulary (`Flow`/`Sequence`/`Director` as role words, drop `Orchestrator`) | 04 | batch 2 naming rule |
| 39 | Delete `IModel`, `Controller`, `Controller<TModel>` | 01; batch 1 | batch 2 + fixed rules |
| 40 | Delete `Data` base | 01 | batch 1 (keep) |
| 41 | One `Capture()`/`Restore()` shared by save and network | 10, 14 F8, 18 F7 | Q7 P106 (reject) |
| 42 | `IWeaponTargeting` / `IWeaponReach` on the target-selection batch path | 07 F17 | Q7 P48 (reject) |
| 43 | `BattleLateTickPipeline` | 02 | Q7 P13 (keep 4 constants) |
| 44 | Rebuild radar targets from the locator each scan | 15 | Q7 P83 (queue fix) |
| 45 | Unify the 3 stall-bearing copies (`StallBearing`) | 05 F7 | fixed rules (behaviour change, not a cleanup) |
| 46 | `EstimateLoss` merged into / shares formula with `HealthModel.ApplyDamage` | 07 F5 | Q3 (move unchanged into a static class) |
| 47 | Remove `ReplicaHealthFacade`, `ClientAttackDataFactory` | 17 | Q3 (changes client `HasTarget`) |
| 48 | `ICombatModifiersObserver` read-only interface | 07 | Q3; Q7 P54 |
| 49 | `CombatModifiers` → `Battle/Combat/Modifiers`; rename `UnitModifiers` | 03, 07 | Q3 (pure move to Shared) |
| 50 | Move `*Message` namespaces with folder moves (`Online/Messages → Lobby/Messages`) | 17 | Q6 wire rule (W8-j only) |
| 51 | Station death timing: Dead layer, vision, spawn-block order | 10 F3 | user (deferred until after refactor) |
| 52 | Cheat panel dev-only registration; super-weapon cooldown default off | 11 F15, F16 | user (cheats everywhere for now) |
| 53 | Telemetry/CSV dev-only build gates | 11 F8, 17, 18 | user (keep; toggles in W8-i) |
| 54 | `FormationPoint → PlanarPoint` (+ `PlanarPointConversion`, move to `Core`) | 06 | decision 05–06 (keep name) |
| 55 | `PaceCluster*` → Navigation | decision 01–03 | Q2 ↺ (Orders) |
| 56 | Pending save split out of `BattleSession` (`PendingBattleLoad`, `IBattleRestore`, `BattleSaveLoader`) | 18 | Q1 Q6 A |
| 57 | Keep the `GameData` ScriptableObject | 02 | decision 04 (`BattleSession`) |
| 58 | Remove `ISelectionSubject`; remove selection profiler probes (incl. CPU win W5) | 12 F15; Q7 W5 | decision 11–12 (keep) |
| 59 | `RadarContact` stays in Radar | 06 | decision 05–06 (`ObstacleContact`) |
| 60 | `MatchupRules.GetPreference` → EnemyAi | 03 | Q6 default |
| 61 | `HostedFactionLevel` → EnemyAi | 10 | decision 09–10 (Composition) |
| 62 | `IsPlayerBase()` in Shared | 10 | decision 09–10 (SpaceStation) |
| 63 | Guard-carrier rule in `Ship`/`SpaceStation` mediators | 03 F3 | decision 09–10 (`HangarComponent`) |
| 64 | Delete `IViewEntity`/`ViewEntity`; serialized collider list on prefabs | 03 F4 | batch 1 raycast decision |
| 65 | `[Key(EntityBindType.ViewTransform)]` → `EntityViewTransform` type | 02 | decision 01–03 (keep, C2 exception) |
| 66 | `FactionDefinition.fleetJobs` → AI asset | 13 F3, 16A | Q4 (stays) |
| 67 | Delete `LargeResearchTiles` | 13 | Q4 (keep until user picks layout) |
| 68 | Voice/announcer channel split; plan 08 effect names (`UnitExplosionEffect`, …); `StationFacingService` in `Map/Areas`; `OwnedCircle*` in `Map/Areas` | 21, 08, 14, 06 | Q6 default; Q3 `Vfx`; Q2 B; Q2 B |

## H Unresolved

- **19 rows.** Default = what an implementer does unless the user says otherwise.

| # | Item | Position 1 | Position 2 | Default |
|---|---|---|---|---|
| H1 | Overlay renames `HealthOverlayPresenter → HealthOverlayUiController`, `HardPointOverlayPresenter → HardPointOverlayUiController`, `HealthOverlayView → HealthOverlayUi`, `HardPointOverlayView → HardPointOverlayUi` | decision 07–08: `*Ui`/`*UiController` | Q5: they derive neither `UiController` nor `BaseUi`, no prefab → check first | move only in W4; ask the user with this list before W3 |
| H2 | `CinematicCameraPresenter` name + home | plan 12: `CinematicCameraMode` in `Ui/Hud` (home overruled) | Q6 Q16: one of 5 misnamed `UiController` subclasses; camera stays outside HUD | rename `CinematicCameraMode`, folder `Platform/Camera/Cinematic`; R4 exception while it derives `UiController` |
| H3 | `TutorialSetupHintsController` new name | Q6 Q16 A rule (`XUiController`) | no note names it | `TutorialSetupHintsUiController` (name free) |
| H4 | Interface `IMarqueeSelectionPresenter` | Q5 renames the class only | — | `IMarqueeDragInput` (free) |
| H5 | `OnlineHostGameCommand` | plans 04, 17: `OnlineHostGameFlow` with `IGameFlow` | not in decisions | rename with `IGameFlow` (name free) |
| H6 | `ClientAttackDataFactory` under the `TargetGroup` rename | kept (Q3) | factory family renamed | rename with the family in W3 |
| H7 | Namespace depth | one namespace per feature (plans 04, 05, 07, 08, 13, 16A, wave draft) | per sub-folder (plans 14, 15, 19, 20, 17, 16B) | Battle: one per feature; Ui/Tutorial/Platform: per folder as their owner plans |
| H8 | Structure folder/namespace vs class `SpaceStation`, `DefendPlatform`, `MiningFacility` (CS0118, as for `Ship`) | plan 10: alias | user chose plural `Ships` | plural `SpaceStations`, `DefendPlatforms`, `MiningFacilities` |
| H9 | Ship order telemetry owner | plans 05, 16B: `Ships/Orders/Telemetry` | plan 01: Diagnostics | Ships (row formatting); file sink in `Platform/Diagnostics` |
| H10 | Network diagnostics home | plan 17: `Platform/Networking/Diagnostics` | plan 01: `Platform/Diagnostics` | plan 17 (Mirror/Steam-specific) |
| H11 | Cheats home (`Entities/Cheats`, `Services/Cheats`, `HintCheatPresenter`) | plan 11: `Platform/Diagnostics/Cheats` + `RangeDebug` | spec: `Battle/Abilities` (verify) | plan 11 folders; registration unchanged (no `#if`, user); renames `CheatView → CheatsUi` etc. need approval |
| H12 | Small placement conflicts | plan 01/02: `ViewPool` → `Core/Pooling`; `EntityBindType`, `UniqueIdGenerator` → `Battle/Entities/Shared`; `SceneService` → `Platform/Scenes`; `IAssetService` → `Platform/Assets` | spec: Combat; Core; Composition; plan 02 says Core | module notes (01, 02) |
| H13 | `CombatModifierHandle`, `CombatStatModifier`, `ResearchCombatModifier` | Q3 names only `CombatModifiers` | plan 07: one `Modifiers/` folder | whole folder → Shared |
| H14 | `EstimateLoss` static class name | Q3: "static class beside `HealthModel`" | no name given | implementer picks a free name in `Battle/Health`; no interface change |
| H15 | New AI class names: prefix and role words (`AiDefenseSpawnPoints`; `…Picker`, `…Orders`, `…Situation`, `…Safety`, `…Cohesion`) | plans 05, 16B | Q6 Q14 A keeps `Enemy*`; Q6 Q15 merged word list lacks these words | `Enemy` prefix; confirm role words per split at W6 |
| H16 | Static method marker `BattleNotificationFeed:174` | plan 19: keep `private static` | user marker: move it; Q8 says the rule is still open (127 vs 470 moves) | approved Q6 rule (keep private static) |
| H17 | `CaptureSitesSystem → CaptureSiteService`, `ReinforcementZonesSystem → ReinforcementZoneService` (plain classes), `IReinforcementZonesSystem → IReinforcementZoneQueries` | plan 14; wave draft W6 | no decision | skip until approved |
| H18 | `AllyAiMarker*` count | spec: 3 files | source: 4 types (`…Decision` too) | all 4 → EnemyAi |
| H19 | Module proposals with no decision (not overruled, not in the map) | `IBaseState → IShipState`; `IHardPointModel → IHardPointTarget`, `HardPointAdapter → HardPointTarget`, `ShieldComponent → ShieldVisuals`; `UnitActionId → UnitOrderAction`, `UnitActionTargetingModel → PendingOrder`; `EntityLifetimeScope → EntityScope`, `SceneService → SceneLoader`, `BaseFactory → EntityScopeSpawner`; `PlayerService → StationSpawner`, `MatchRules` split; `FogOfWarSystem → FogOfWarRenderer` + 4 vision renames; `MapLayoutView → BattleMapBuilder` + 5 map `*View` renames; `FormationModel → FormationLayout`, `BattleFormationModel → SurroundFormation`; `MiniMap` presenter renames (`BaseMiniMapPresenter → StationMiniMapMarks`, …); `ITooltipClock → IUiClock`; `WeaponHardPoint.WeaponPresenter → HitResolver`; `IonPulseModel → IonPulseWave`; `FactionAnnouncementService` split; `FadeService` delete; `HostedProductionAccess` delete; `MiningFacilityModel` delete; C6 removals (`IObstacleBoundsSource`, `IMapObstacleContactSource`, `IHardPointOverlayLayout`, `IHardPointsSource`, `IRadarScanService`, `IMiniMapOverlaySource`, `IMiniMapPositionConvector`, `IUnitSheetCatalog`, `ISpawnShipUi`, `IReinforcementPool`); `StationIncomeSource`; `IShipAbilityFacade` slots split | — | skip; list them to the user as a separate approval batch |

## Not verified

- No Serena reference checks; all counts are whole-word text matches (comments and same-named members inflate them). Every W1 delete still needs the Serena 0-reference check.
- No prefab/asset GUID scan for deleted MonoBehaviours/ScriptableObjects (`CoroutineService` prefab component taken from plan 01).
- "75 unused `using VContainer`" not re-checked (147 production files import it today).
- Unused-ness of `FogOfWarSystem.mapCenter` serialization, `GetHullRadius` overloads, `ShipVoiceSet.Damage` readers through properties not traced.
- Burst `[BurstCompile]` discovery after marker/route namespace moves: compile-time check needed (Q5, Q7).
- Profiler-marker impact of renames inferred from Q7 (`<Type.FullName>.<Phase>()`), not checked in a capture.
- Q5's "48 kept in Battle" is reproduced as 46 listed types + split pieces; the exact Q5 tally was not re-derived.
- Line counts of split classes from `wc -l` on 2026-12-02; result sizes copied from module notes.
- Reusable guidance: none extracted; the facade-naming rule, P/I/G HUD rule and "picking contract follows its consumer" go to `AGENTS.md` in W9 after approval.
