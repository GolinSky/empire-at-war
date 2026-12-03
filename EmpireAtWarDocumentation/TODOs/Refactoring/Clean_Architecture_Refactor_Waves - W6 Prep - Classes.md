---
category: Refactoring
status: in-progress
created: 2026-12-03
tags:
  - refactor-plan
  - prep
---
# W6 Prep — per-class split designs

Companion of [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W6 Prep]] (rules, order, flags, tests, BattleAudit). Symbols first; "loc" = current location, may move in W4. Sizes `wc -l` 2026-12-03. Numbers in `( )` = step order.

## (1) `PerformanceAnalyticsSampler` — 109 lines, loc `Services/Analytics/`

- Groups: UGS sample (`_frames` `FrameTimeHistogram`, `RecordSample`, `SAMPLE_WINDOW_SECONDS`, `UpdateState`); dev hitch/fps (`_history` `BattleFpsHistory`, `BattlePerformanceCapture.Start/StopHitchMonitoring`, `TryObserveHitchFrame`), all under `#if UNITY_EDITOR || DEVELOPMENT_BUILD`.
- New: `BattleHitchMonitor` (`internal sealed`, whole class inside `#if`), built in the sampler ctor from `BattleDefinition`. Members: `Initialize()`, `Begin(string matchId)` (= `ResetCollectionBaseline` + `StartHitchMonitoring`), `Stop()`, `bool ObserveFrame(float seconds, float worstSeconds)` (= `TryObserveHitchFrame` gate + `_history.ObserveFrame(seconds > worst)`), `WriteWindow(sample, frames)`. Loc target `Platform/Diagnostics/Performance` (plan 01).
- Sampler keeps: one `ITickable`, `IInitializable`, `ILateDisposable`, `IObserver<BattleState>`; calls the monitor at the exact current points. Registration (`BattleScope`, `Register<PerformanceAnalyticsSampler>…AsImplementedInterfaces()`) unchanged.
- Keep: one histogram (the monitor reads `_frames.WorstSeconds`, it does not own one); gate order `seconds <= 0` → hitch gate → history → `_frames.Add` → window check; `LateDispose` order `RemoveObserver` → `Stop` → `RecordSample`.
- Tests: none reflect it. Snapshot entry (31st) unchanged. Category `Core` (`BattlePerformanceCaptureReportTests` touches the capture side).
- Q7 P5 Safe. Gain ~30 lines; if the user prefers, skip.

## (2) `ThreatNotifier` — 202 lines, loc `Services/BattleNotifications/` (W4 → `Ui/Hud/Notifications`)

- Not tickable (`IInitializable`, `ILateDisposable`). Registered in `BattleNotificationRegistrations` (`Register<ThreatNotifier>…AsImplementedInterfaces()`). No direct test (`BattleNotificationFeedTests` tests the feed only).
- New, each `sealed`, same ctor style, each with one `Dictionary<IEntity, …>` and no nested class (plan 19 / Q6):
  - `StructureAttackNotifier(IBattleNotifications, IEntityLocator, ILocalPlayer)`: `WatchStructure`, `HandleStationHealthChanged`, `CRITICAL_HULL`, `CRITICAL_REARM_HULL`, per-entity `(IDamageObserverFacade, Action, IHealthModelObserver?, Action?, bool armed)`.
  - `UnitLossNotifier(IBattleNotifications, IEntityLocator, ILocalPlayer, FactionCatalog)`: `WatchLoss`, `PostLoss` (high-value rule stays here; merge with `MapNotifier` is W7).
  - `EnemyContactNotifier(IBattleNotifications, IEntityLocator, ILocalPlayer, StationLevelData, PlayerDisplayNames)`: enemy station `LevelUpgraded`, fog `VisibilityChanged`, `_visibleEnemies`, `_fleetQuietSince`, `FLEET_QUIET_PERIOD`, `Time.unscaledTime` kept (clock change is W8-g).
- Registration: replace the one line with 3 at the same spot, in the order StructureAttack → UnitLoss → EnemyContact. `Initialize` runs in registration order, so `EntityAdded` handlers stay adjacent and per entity the facade subscriptions keep today's order (damage → hull → destroy → level → fog).
- Behaviour checks: own station that is also a unit: `OnValueChanged` subscribed before `OnDestroy` (today `subscription.Health ??=` shared one ref; now two refs to the same observer, same order). `HandleEntityRemoved` → `HandleVisibilityChanged(entity,false)` stays in `EnemyContactNotifier` and runs for every removed entity (not only subscribed ones), as today.
- Initial pass: each notifier iterates `_entities.Entities` itself; per entity subscription order unchanged; notification posts happen only on events, so the pass order does not change output.
- Category `Ui`.

## (3) `SkirmishUi` → static `SkirmishScreenText` — 411 lines, loc `Entities/MainMenu/Skirmish/`

- `SkirmishUi : BaseUi` on `SkirmishUi.prefab`; serialized fields untouched.
- Move (pure text/state rules, ~90 lines) into `internal static class SkirmishScreenText` (same folder): readiness text, match summary, `IsReady(model)`, start label (`RenderStartButton` text part), `CreateRowState` text/option parts, constants `HUMAN_OCCUPANT_LABEL`, `KICK_OPTION_LABEL`, `AI_OCCUPANT_OPTIONS`, `ONLINE_AI_OCCUPANT_OPTIONS`, `VACANT_OPTION_INDEX` (if `HandleOccupantChanged` needs it, keep a reference).
  - Inputs: `ISkirmishModelObserver`, `capacity` (`MatchRules.GetMaxPlayers`), `_lobbyStatus`, `_offlineStartLabel`, avatar `Texture2D` (lookup via `_avatars.TryGetAvatar` stays in the view, passed in).
- View keeps all widget writes, colours (`readinessIndicator`), interactable flags, palette/planet logic.
- `internal static` (convention: no `public static` beyond named constructors). Q6: "move only; no model added".
- Tests: `SkirmishUiPrefabTests` (`Ui`) uses `GetComponent<SkirmishUi>()` + rendering; no reflection hit on moved members found. Optional new pure test later (not needed in W6).

## (4) `SettingsRouteUiController` — 451 lines, loc `Entities/MainMenu/Settings/`

- `UiController, ISettingsRoute, ISettingsPresenter, ITickable, ILateDisposable`. Registered in **both** `BattleScope` and `MainMenuScope` (`…AsImplementedInterfaces().AsSelf()`); 23rd order-0 battle tick.
- New `DisplayChangeConfirmation` (`internal sealed`, built in the ctor; ~90 lines): owns `DisplayConfirmationCountdown` (existing, keep), `StartDisplayCountdown`, `UpdateDisplayCountdown`, `RestoreDisplayOnDispose`, and the Revert/Keep bodies. Deps `ISettingsService`, `SettingsModel`, `SettingsDraftEditor`, plus a callback for `ChoosePromptAction(Revert)` or the presenter passes itself as an `Action`.
  - Caution: `RunOperationAsync` (busy flag, `_activeOperation`, rollback on failure) is shared by Apply, Discard, Monitor and Revert. Keep it in the presenter; the confirmation calls back through one cached delegate built in the ctor. If that callback makes the piece a thin shell, keep only countdown start/update/dispose in it.
- New `internal static class SettingsTooltips` (~45): the `(string)key switch` texts as `Describe(string key, SettingsModel model)` and the key-binding text as `DescribeBinding(KeyBindingRowState row, bool isReset)`. `HandleTooltipHover` keeps the `_tooltips.Show(...)` calls and lambdas (same closures).
- Presenter keeps `Tick()` → `if (awaiting && !busy) _confirmation.Update()`; class name and registrations unchanged.
- Out of W6: `IDisplayOptions` screen text, key-conflict check → settings apply (plan 20).
- Tests: `DisplayConfirmationCountdownTests` unchanged (type kept). `MainMenuUiControllerLifecycleTests`, `SettingsUiPrefabTests`, `SliderInteractionTests` (`Ui`) — re-read for reflection on `_displayCountdown`/`StartDisplayCountdown` at execution (none found by grep for the controller name).

## (5) `HangarComponent` → `HangarAirWing` — 277 lines, loc `Battle/Entities/Squadrons/Hangar/`

- `MonoComponent<HangarModel>` implementing `IHangarFacade`, `IHangarLaunchEvents`, `IHangarSaveFacade`, `IHangarAirWingFacade` + lifecycle. Registered by `RegisterComponent(Bindings.Hangar)` in `ShipInstaller` (only when `Data.HangarBays.Count > 0`) and `SpaceStationInstaller`.
- Groups: launching (`Tick`, `Launch`×2, `LaunchFromBay`, `TryLaunchReplacement`, `TryLaunchImmediately`, `Can*`, `PendingLaunchCount`, `SquadronLaunched`); bay ↔ hardpoint health (`TrackHangarHealth`, `OnHangarHealthChanged`, `_hangarUnits`); air wing + save (`_launched`, `Track`, `LaunchedCount`, `GetLaunched`, `Capture`, `Restore`); telemetry (`RecordHangar`, `RecordOperationalChange`).
- New `HangarAirWing` (`sealed`, ~90): implements `IHangarAirWingFacade`, `IHangarSaveFacade`; members above + `Release()`. Ctor `(HangarModel, IHangarData, PlayerId owner, long entityId)`.
- DI: in both installers, `builder.Register<HangarAirWing>(Lifetime.Singleton).AsSelf().AsImplementedInterfaces()` right after the hangar, inside the same condition; `Construct` gains `HangarAirWing`. Facade list gets one entry after the hangar (not per-frame reads; P21 positions of hot facades unchanged). Serena check at execution: nothing casts these facades to `HangarComponent`.
- Keep: `Release` order `RecordHangar("hangarReleased")` → hardpoint unsubscribes → `Model.Shutdown()` → `_airWing.Release()`; `LaunchFromBay` order `Launch` (raises `SquadronLaunched`) → `Track` → telemetry; `Track`'s self-removing `Released` handler verbatim; `Restore` still throws on a missing squadron.
- Tests: `HangarModelTests` (`:39`, `:85`) invoke `Construct` with `object[]` → add `new HangarAirWing(model, data, owner, 0L)`. `RealEntityCompositionTests` covers registration. `ShipPrefabCharacterizationTests` unaffected.
- Q7 P10/P63: pooled squadrons respawn through `Initialize`; air-wing state survives as today. Needs W5-k first.

## (6) `UnitOrderService` — 700 lines, loc `Battle/Orders/`

- Not tickable. Registered in `BattleScope` (`…AsImplementedInterfaces().AsSelf()`); neighbour `PaceClusterMergeService` (12th tick) untouched.
- New (`internal sealed`, built in the ctor from the same 6 params; ctor only assigns):
  - `FocusFireSplit(IFocusFireSlots)`: `Split(receivers, target, overflow)` = `SplitFocusFire`; `AttackerOffsets` (private static); scratch `_slotCandidates`, `_overflowIds`.
  - `OrderPaceClusters(UnitOrderSettings, IMapObstacleContactProvider, PaceClusterMergeService)`: `ForMove`, `ForAttack`, `ForAttackMove` (3 bodies unchanged), `BuildClusters`, `IsSegmentClear`, cached `_isSegmentClear` (assigned in ctor), `_nextOrderId`, 3 scratch lists. Read `_settings.PaceTuning` lazily inside `BuildClusters` (`UnitHighlightSettingsTests` passes null settings).
  - `AttackMoveLayout`: `Slots(entities, commands, point)` = `TryReuse` ?? `Rows` → `Remember` → `HoldUnitsPastTheirSlot` (memory stores slots before units are held); today's nested record becomes private `AttackMoveLayout.Memory`; `ATTACK_MOVE_SLOT_REUSE_DISTANCE`.
- Stays: 14 `Issue*`, `PublishReplicaFeedback`, `OrderIssued`/`AttackIssued`, `Publish`, `Collect<T>`, `ById`, `Compact`, `AttackOffsets`, `IssueOverflow`, `TryGetRetreatPoint`, `IssueAttack(...)`. `IsAlive` copied privately per piece (W7 merges).
- Keep: `_nextOrderId` increments only with ≥2 candidates (early returns in `CreateMoveClusters`/`CreateAttackMoveClusters` and the `<2` check in `BuildClusters`); `AttackIssued` after `Publish`.
- Callers: none (`HostCombatEventSender`, `ClientCombatEventReceiver` keep the concrete type). Tests: constructions `UnitOrderServiceTests.CreateService`, `UnitHighlightSettingsTests:40`, `EnemyUnitCommanderTests:~3601` unchanged; no reflection; 7 `IUnitOrderService` fakes unaffected.
- Q7 P73: reuse scratch, no new lambdas/LINQ, no extra pass. Categories `BattleInput`, `EnemyAi`.

## (7) `CaptureSitesSystem` → `CaptureSiteBuildSelection` — 398 lines, loc `Battle/Map/CaptureSites/`

- MonoBehaviour; 2nd order-0 tick, followed by `CaptureSiteBuildUiController`. No rename (H17).
- Moves: `_selectedSite`, `SelectedSite`, `SelectionScreenPosition`, `CanAfford`, `SelectionChanged` (`= delegate {}`), `HandleWorldClicked`, `ClearSelection`, `TryCancel`, `BuildSelected`, `IsSelectable`; interfaces `ICaptureSiteBuildSelection`, `IUiCancelHandler`.
- New `CaptureSiteBuildSelection : ICaptureSiteBuildSelection, IUiCancelHandler` (plain `sealed`, `Battle/Map/CaptureSites`, Q5). Ctor `(ICameraService, IPointerGestures, IUiCancelRouter, ILocalPlayer, IPlayerCommandSink, IPlayerRegistry)`. `Attach(IReadOnlyList<CaptureSite>)` subscribes `WorldClicked`; `Detach()`; `ClearIfSelected(CaptureSite)`; `ClearIfUnselectable()`.
- System `Construct` drops `ICameraService`, `IPointerGestures`, `IUiCancelRouter`, `IPlayerCommandSink`, gains `CaptureSiteBuildSelection`; keeps `ILocalPlayer`, `IPlayerRegistry`. Hooks at today's positions: `Initialize` first line `Attach(_sites)`; `ClearSites` → `ClearSelection()`; `TryStartConstruction` → `ClearIfSelected(site)` before `StartConstruction` and `ConstructionStarted`; end of `Tick` → `ClearIfUnselectable()`; `LateDispose` → `Detach` + `Unfocus` where today's unsubscribe sits. The selection never ticks or self-clears.
- Registration: `CaptureSitesModule.ConfigureBattle`: `Register<CaptureSiteBuildSelection>(Singleton).As<ICaptureSiteBuildSelection>().AsSelf()` before `RegisterComponent(_sites)`; **not** in `ConfigureDisabled` (`HintStates` `TryResolve` keeps today's result). `RegisterComponent(_sites).AsImplementedInterfaces()` stops exposing the two interfaces; nobody resolves `IUiCancelHandler` (router uses `Focus(this)`).
- Callers: `CaptureSiteBuildUiController`, `HintStates` (interface, no change); `CaptureSitesReplicatedState`, `RealEntityCompositionTests` (system, no change).
- Tests: `CaptureSiteTests.CreateSystem` (`Capture`, `Networking`) sets `_data`, `_playerRoster`, `_sites`, `_playerRegistry` by reflection and calls private `TryStartConstruction` → also set `_buildSelection = new CaptureSiteBuildSelection(null, …)`.
- Dependency exceptions: 3 lines stay on the system; none new. Categories `Capture`, `Networking`, `Ui`.

## (8) `ShipOrderRunner` — 692 lines, loc `Battle/Entities/Ships/Orders/`

- `public sealed` plain; `ShipInstaller.RegisterOrders` `.WithParameter(Owner)`; ctor 18 params (`telemetrySource` under `#if`). Only class that changes ship state (AGENTS) — stays so.
- Groups: orders/state (`MoveTo`, `Attack`, `AttackHardPoint`, `AttackMoveTo`, `Guard`, `MoveAlong`, `Hunt`, `Retreat`, `CastAbility`, `Stop`, `Issue`, `StartOrder`, `CompleteOrder`, `TryRefreshAttackSlot`, ability facing, replica); pace (~110: `JoinPace`, `LeavePace`, `UpdatePace`, `IsPacedOrder`, `IsPacingActive`, `SamplePaceGeometry`, `_pace`, `_paceMember`, `_stragglerTimer`, `_stuckTimer`, `_hasPaceMoved`); kill replacement (~70: `MayReplaceWith`, `FindReplacement`, `HasOpenCandidate`, `RemoveFullCandidates`, `GetFightApproach`×2, `_ownCandidates`, `_teamCandidates`); read API; dev telemetry (~80, `#if`).
- New `ShipOrderPace` (`sealed`, ~110), built in the runner ctor `new ShipOrderPace(movement, orders)`: `IsJoined`, `Cluster`, `Join(PaceCluster)`, `Leave()`, `Update(dt, bool isPacingActive)`. `IsPacingActive()` stays (reads states); call `if (_pace.IsJoined) _pace.Update(dt, IsPacingActive())` so it is evaluated as often as today. `Leave` resets the 3 timers even with no cluster.
- New pure static `ShipEngagement.FireRangePoint(position, fight, range)` from `GetFightApproach(Vector3, ShipClass)`. Do **not** switch `AttackMoveState.CloseIn` to it (formula merge).
- Keep `FindReplacement` in the runner (default; open question). `IShipMovementDiagnostics` param optional (15 named-arg test calls: `ShipPursuitTests` ×14, `ShipStopTests` ×1).
- Keep: `Tick` order `_orderAge` → ability-facing early-out → state tick → telemetry drains → `CompleteOrder` → pace → sample; `Release` order telemetry → facing off → pending ability cleared → `LeavePace` → `_orders.Clear` → attack-move exit; telemetry `group=` uses `_pace.Cluster`.
- Tests: no reflection on the runner; ctor unchanged. `ShipPursuitTests` covers `PaceCluster`. BattleAudit path `Ship._orders._stateMachine.CurrentState` unchanged.
- Q7 P30: helpers built once in the ctor; diagnostics only under `#if`. Categories `Ships`, `Navigation`.

## (9) `Squadron` → `SquadronOrderRunner` + `SquadronPace` — 904 lines, loc `Battle/Entities/Squadrons/`

- `EntityView, ISquadronFacade, IInitializable, ITickable`; mediator; `Construct` 33 params.
- Groups: mediator/lifecycle (`Construct`, `Initialize`, `LateDispose`, `Stow`, `Despawn`, `Respawn`, `Tick`, `Release`, `Handle*`, events `Released`, `Respawned`, `Despawned`); orders (commands `MoveTo`, `Attack`, `AttackMoveTo`×2, `Guard`, `MoveAlong`, `Hunt`, `Retreat`, `Stop`, `CastAbility`, `ApplyReplicaOrder`; logic `UpdateOrder`, `BreakOffBeyondLeash`, `CoverStrike`, `UpdateAbilityCast`, `UpdateHunt`, `DefendArea`, `ResumeCourse`, `EscortGuarded`, `Engage`, `Disengage`; state `_orders`, `_engaged`, `_pendingAbility*`, `_huntRetargetTimer`, `_targetSearchTimer`, `_guardedRadius`, `_hasReachedAttackMovePoint`, `_coverAnchor`, `_coverRadius`); pace (`JoinPace`, `LeavePace`, `ResumeEscortedCourse`, `EscortShip`, `UpdatePace`, `IsPacedOrder`, `SamplePaceGeometry`, `PaceSpeed`, `_pace`, `_paceMember`, `_stragglerTimer`, `_isEscorting`); audio/telemetry.
- New `SquadronOrderRunner` (`sealed`, ~330, `Battle/Entities/Squadrons/Orders`): orders group; owns `SquadronPace`. Ctor deps `UnitOrderModel`, `SquadronPilot`, `SquadronTargetSelector`, `IFocusFireClaim`, `ShipAbilityService`, `IAbilityCasterFacade`, `IWeaponComponent`, `ITargetGroupFactory`, `IRadarComponent`, `ISquadronFlightComponent`, `UnitOrderSettings`, `SquadronData`, `CombatModifiers`, `IMatchSession`. Events `MoveOrdered(Vector3)`, `AttackOrdered(Vector3)` raised exactly where `PlayMoveAudio` / `audioDialog.HandleAttack` run today. `Start()`, `RetireLostTargets()`, internal `UpdateOrder(float)`, `Release()`; `Engaged`, `Revision`, `PaceSpeed`.
- New `SquadronPace` (`sealed`, ~160, owned by the runner). Not merged with `ShipOrderPace`.
- `Squadron` keeps (~300): mediator, lifecycle, audio, telemetry, `HandleEnemyAdded`, `ApplyReplicaOrder` (set → `Stop` rule → move audio).
- DI: `SquadronInstaller` `Register<SquadronOrderRunner>(Singleton)` beside `SquadronTargetSelector`; not an `IEntityFacade` (facade order unchanged, P21). `Construct` swaps ~10 params for the runner.
- Callers: `SquadronOrderFacade` — default: still calls `Squadron`, which forwards (open question). `ISquadronFacade.IsEngaging`/`IdleLeashRadius` (read by `EnemySquadronCommander`) forward.
- Tests (same commit): `SquadronTargetSelectorTests` (42 reflection sites) sets `_orders`, `_focusFire`, `_pilot`, `_weapon`, `_orderSettings`, `_targetSelector`, `_radar`, `_attackDataFactory`, `_engaged`, `_coverAnchor`, `_coverRadius`, `Data` on `Squadron` and invokes `UpdateOrder` (`:257`, `:503`) → build `new SquadronOrderRunner(...)` with stubs, call `runner.UpdateOrder(1f)`, read `runner.Engaged`; `EngageForTest` keeps one reflection on the runner's `_engaged`. Tests calling `squadron.Tick` (`:540ff`, `IconAnchor_*` `:574–580`) also set `_runner`.
- Q7 P63: `Tick` order retire lost targets → replica `Steer` → `_pilot.Tick` → pace → `_flight.Step` → `_icon.AdvanceAnchor` → engine sfx; scheduler caps unchanged; `UpdateOrder` registered as a cached `Action<float>` built once in `Construct`, at the same point in `Initialize`; `Despawn` still `_poseBatch.CompletePlacement()` before `SetTicking(false)`.
- Keep: `Initialize` order subscriptions → escort/loiter → `_replicaAnchor.Reset()` → one `Random.Range` → scheduler `Register` → start telemetry; command side-effect order `Replace` → audio → `Disengage`/`Engage` → `FlyTo` → `JoinPace`; respawn does not reset `_huntRetargetTimer`, `_hasReachedAttackMovePoint`, cover fields. Categories `Squadrons`, `EnemyAi`.

## (10) `ReinforcementService` — 447 lines, loc `Battle/Economy/Reinforcement/` (also declares `IReinforcementService`)

- Player scope (LateTick), registered in `HumanPlayerScope.RegisterPlayerServices`; not in the battle snapshot.
- New `ReinforcementDeployment : IReinforcementPool, IReinforcementCommandHandler, IInitializable, ILateDisposable` — ctor `(ReinforcementModel, ReinforcementPlacementFactory, PlayerSlot, IPlayerRegistry, PlayerCommandHandlers)`; `Add`, `Deploy`, `TryFindReserve`, registry/handler registration; owns all 3 events `ReinforcementDeployed`, `CapacityRejected`, `PlacementRejected` + `internal ReportCapacityRejected()`/`ReportPlacementRejected()` (both actors raise them today; one owner keeps subscriber order).
- New `ReinforcementDragPlacement : IReinforcementService, ILateTickable, IInitializable, ILateDisposable, IObserver<BattleResult>, IUiCancelHandler` — today's drag ctor params + `ReinforcementDeployment`; `TrySpawnReinforcement`, `LateTick`, `TryCancel`, `CancelPlacement`, `Interrupt`, `UpdateFacing`, `IsPinPlaceable`, `GetFacingRotation`, `GetAutoYaw`, `GetSlotPosition`, `DestroyPreviews`, `IsPlacementCapacityBlocked`, `UpdateState`, hazard tooltip; fields `_previews`, `_placement`, `_placementLock`, `_facing`, `_isPinned`, `_aimAnchor`, `_previewRotation`, `_slotSpacing`, `_currentRequest`, `_hasBattleEnded`, `_tooltips`.
- `IReinforcementService` → own file.
- Registration: two lines at the old spot, deployment first (`…AsImplementedInterfaces().AsSelf()` each). Initialize order = reserve/handler register → `PrimaryReleased +=` → `AddObserver` (same as today). LateDispose is reverse: drag `CancelPlacement` still before unregister.
- Callers → `ReinforcementDeployment`: `FactionAnnouncementService`, `EconomyNotifier`, `HostPlayerEconomyFeedback` (events); `PlayerReserveReplicatedState`, `ReinforcementSaveSource` (`Add`). Unchanged: `ProductionService` (`IReinforcementPool`), `ReinforcementUiController` (`IReinforcementService`), `OrderCursorService`.
- Tests: `ReinforcementInteractionTests` (2 ctor calls, 17 positional args; reflection `_previews`, `_placementLock`, `_deployInput`, `_placement`, `UpdateFacing`, `Interrupt`) → `typeof(ReinforcementDragPlacement)`, new arity, `null` deployment (paths never reach a rejection). `RealEntityCompositionTests:~874` → resolve `ReinforcementDeployment`. No edit: `PlayerCoreInstallerTests`, `FactionAnnouncementTests`, `SuperWeaponCooldownReplicationTests`.
- Exceptions: 8 R3 tooltip lines retarget to the drag class unless W5-e removed them. Plan 13 asks a multiplayer smoke (online deploy path). Categories `Economy`, `BattleInput`, `Audio`, `Ui`, `Networking`, `GameFlow`, `Core`.

## (11) `EnemyFactionController` — 1,139 lines, loc `Battle/EnemyAi/Controllers/` (moved in W4)

- Implements `IEnemyPurchaseProcessor`, `IEnemyStationCheat`, `IInitializable`, `ILateDisposable`, `IIncomeProvider`, `ITickable`; ticks every frame; ctor 22 params. Registered in `EconomyModule.ConfigureAi` `.AsImplementedInterfaces().AsSelf()` → `AiPlayerScope` (not pinned by any tick-order test).
- New:
  - `EnemyProductionService`: takes all 6 interfaces; purchase, `CanQueue` + queue queries, `ForceUpgradeStation`, `Tick`/`Advance`/`AdvanceBuilds`, reinforcement budget, income, `Initialize`/`LateDispose`/`CancelPendingBuilds`, `RestorePendingBuild`, today's Model writes. Calls `_deployment.Execute` from the queue via a cached delegate built in the ctor; calls `_deployment.DropHeldReinforcement()` from `Tick`.
  - `EnemyDeploymentService` (plain, no lifecycle): `Execute` (= `ExecuteBuild`, try/catch + `Battle.Enemy.Build` marker), `Build` all branches incl. level/research completion, `DeployDefenseWave`, spawn-position search, forward spawn, `CanDeployByCapacity` + capacity waiter, capital refunds, `Track`, `ReleaseUnit`, `TryGetStructurePosition`, `Adopt*`, `BuiltSquadrons`; state: defense flags, ally-siege builds, landings, capacity holds, landed ships, anchors, drop point.
  - `EnemyDeploymentRules` (`internal static`, pure): 12 constants + wave-size/capacity arithmetic.
  - `EnemyBuildQueue`: today `new` in the controller → register once in the AI scope, inject into both (or build in the production service and pass to deployment; prefer the latter if it avoids a registration).
- Registration: replace the controller line at the same position; deployment (+ queue if registered) `AsSelf` only.
- Callers: `EconomyService` `provider is ProductionService or EnemyFactionController` → `… or EnemyProductionService`; `AiProductionSaveSource` injects both; `IEnemyStationCheat` users unchanged (S1 D row 42: cheat keeps working).
- Tests: `EnemyFactionControllerLifecycleTests` (44 tests; 23 named-arg ctor calls → one private `CreateProduction(...)` helper with the same param names; reflection only on catalog `_profiles`/data backing fields → unchanged; fixture name kept). `RealEntityCompositionTests` 3× `Resolve<EnemyFactionController>` → `EnemyProductionService`.
- Keep `Tick` order setters → budget → drop held → station telemetry → `AdvanceBuilds`; telemetry row order; `[EnemyAI:Production]` strings; existing LINQ untouched (removal is a free CPU win, not W6). Lifecycle marker name changes (record).
- Not in W6: wing setters → `EnemySquadronCommander`, income source split, cheat removal, factories → `EnemyStructurePlacementService` (timing/contract changes). Q7 P92: one Tick entry; pieces are not tickables.

## (12) `EnemyProductionStrategy` — 1,964 lines, loc `Services/Enemy/`

- Driven by `EnemyService` (`Start`, `Dispose`, `Tick`) and the AI scheduler; read by `EnemyDefenseSnapshotBuilder`, `EnemySiteConstructionController`.
- New (`internal sealed`, built in the ctor): `EnemyPurchaseRules` (`CanReserve`, `IsAvailable`, `IsAffordable`, `GetData`, `CountReserved*`), `EnemyShipPicker` (ships, critical, counter, surplus; owns counter scratch), `EnemyWingPicker`, `EnemyStructurePicker` (miners, platform tiers, second station, ally siege), `EnemyResearchPicker`, `EnemyFleetPlanPicker` (job weights, plan saving, `FleetUnitStatus`; `RaiseCounterJobWeights` reuses the ship picker's scratch). The ladder stays in the owner (plan name `EnemyProductionPlanner`; keep today's name in W6).
- Shared mutable `_capacityBlocked`, saving fields, `_lastShipLossAt` stay in the owner and are passed as arguments, never copied.
- Ctor (22 params) and public statics `SelectShipReserve`, `FitsAfterOneLoss`, the 3 constants stay on the owner → `EnemyProductionDecisionModelTests` (13 constructions with fakes, no reflection) unchanged.
- Risk: ladder order is the behaviour → verbatim moves; `EnemyAI.Production.Evaluate` marker and per-purchase log stay in place.

## (13) `EnemyTaskForceExecutor` — 1,539 lines, loc `Services/Enemy/`

- Registered in the AI scope **and** `new` per task group in `EnemyShipTaskGroupPlanner`; static `GetStrikeLimit` used by `EnemyStrikeCycleAssessor`.
- New: `EnemyTaskForceMemory` (plan `TaskForceMemory`; every per-ship/per-state field `Execute` resets or `ForgetShip` touches, + `ActionReason`, `HoldsAtGatherPoint`, `IsAssemblingCapture`), `EnemyDefenseOrders`, `EnemyCaptureOrders`, `EnemyStrikeOrders` (attack/hunt, overflow, carrier stand-off, battle slots), `EnemyBodyCohesion`. Executor stays the dispatcher (keep name).
- Ctor `(IUnitOrderService, IFocusFireSlots)` and `GetStrikeLimit` unchanged → 59 + 1 test constructions unchanged; no reflection.
- Risk: shared memory; each `Clear`/`RemoveWhere` stays in the same order inside `Execute`; `ApplyStrikeCycle` before the state branch; no new lambdas.

## (14) `EnemySquadronCommander` — 1,348 lines, loc `Services/Enemy/`

- Contract: `Decide()` = `AssessThreats → CollectCaptureTargets → UpdateGroups → AssignRaiders → AssignEscorts → AssignCaptureTargets`, then orders over a copy of `_squadrons.Keys`. Dictionary iteration order is behaviour: never copy/rebuild `_squadrons`.
- New: `EnemyWingGroupPlanner`, `EnemyWingRaidPlanner` (+ bomber hold), `EnemyWingEscortPlanner`, `EnemyWingPatrol` (patrol, beacon, scout); **`EnemyWingAssignments`** (not in plan) holds the tables `IssueOrder`/`Release` read: `_squadrons`, `_raids`, `_escorts`, `_scout`, `_captureAssignments`, `_bomberHolds`, `_bomberStrikes`, `_patrolWing`, …. Commander (~350) keeps lifecycle, `Track`, `IssueOrder`, `Release`. Ctor unchanged.
- Tests: `EnemyUnitCommanderTests` reflects 19 commander privates (`_outerGroups`, `UpdateGroups`, `AssignRaiders`, `IssueOrder`, …) → make moved members `internal`, add internal accessors on the commander, replace reflection with direct calls in the same commit.
- Q4: wing business logic unchanged. Keep `EnemyAI.Squadron.Periodic`/`Launch.<id>` diagnostics.

## (15) `EnemyStrategicContextBuilder` — 4,018 lines, loc `Services/Enemy/`

- Instances: one per task group; only 7 fields are per-AI, reached through `_root.`: late-game, team-station pressure, end-game, press situation, fleet assault capitals, own reinforcement, trade ledgers. Everything else (`AssessStation`, `BuildBaseThreat`, armada/reach, capture state, targets) is per builder.
- Pieces (per builder, created in both ctors; no interfaces between them except the existing `IEnemyStrikeSituation`):
  1. `EnemyStrategicContext` — own file, unchanged.
  2. `EnemyFleetSituation` — only the 7 shared fields; replaces `_root` (plan 16B's "everything shared" is a behaviour change).
  3. `EnemyTeamRequestPlanner` — ally defense, armada response, zone strike, last stand, team assault, human-ally siege; sole `TeamAiCooperation` writer; write points inside `Build` stay where they are.
  4. `EnemyPoolZoneBuilder` — pool zones, staging/hold-back/gather points ("borrowed until next call").
  5. `EnemyTargetFinder` — local threat, last stand, raid, closest ship, focus enemy; owns sticky targets.
  6. `EnemyCapturePlanner` — capture objective selection + state.
  7. `EnemyRouteSafety` — objective/route safety, withdraw point, cut-off, retreat anchor, static `IsRouteThrough`, `IsDefended` (shares the route scratch). Do **not** merge the duplicated clear-point check (W7).
  8. `EnemyStrikeSituation : IEnemyStrikeSituation`.
  9. `EnemyLocalFightBuilder` — local forces, group deaths, fight records.
  10. `EnemyNearbyForces` — **instance**, not static (its predicate reads instance scratch).
  11. **`EnemyGroupForces`** (not in plan) — per-builder state the pieces read: own/local forces, own ships, group-scope flag, origin, home, reach scratch, lent collections.
  12. Assembler: `EnemyStrategicContextBuilder` keeps `Build` (call order unchanged), the lent collections and ~45 public members as one-line forwards → no caller changes.
- Sub-commit order (compile only): Context file → NearbyForces → GroupForces → RouteSafety → Targets → Capture → LocalFight → StrikeSituation → PoolZones → TeamRequests → FleetSituation.
- Tests: `EnemyUnitCommanderTests` reflects 24 builder privates, `EnemyStrengthRatingTests` 11 → internal accessors, in the same sub-commit as each extraction. `WithdrawRouteTests` 5 calls → `EnemyRouteSafety.IsRouteThrough`. Ctors unchanged → constructions in `EnemyDecisionSchedulingTests` (2, one with nulls), `EnemyStrengthRatingTests` (1), `EnemyUnitCommanderTests` (1) unchanged.
- Q7 P97: cached predicates (`:265–473`, `:~1251`, `:~2623`, `:~3117` today) stay in the same object as the scratch they read; no new lambdas; `Time.time` reads at the same call points; `Time.frameCount` stamps kept (P96); `EnemyAI.Context.*` markers unchanged; order of team writes, intel reveals and telemetry inside `Build` unchanged. No test covers the delegate/lending contract (Q7 coverage gap) → BattleAudit is the check.

## (16) `WeaponComponent` — 1,365 lines, loc `Battle/Combat/`

- `MonoComponent<WeaponModel>`, registered by `EntityFeatureBindings.RegisterWeapons`; `[Inject] Construct` 17 params (unchanged → no DI change).
- Groups: fire control (`Tick`, `FireTurnedSalvos`, `Engage`, `AttackOrDelay`, `DelayRetry`, `CancelWaits`, `CommitTargetSelection*`, `TryFireWeapon`, `HasFiringSolution`, `PendingSalvo`; `_retryAt`, `_turningSalvos`, `_engagedGroups`, `_groupSortAt`, `_targetPositions`); targets (`AddTarget`, `AddReplicaTarget`, `ResetTarget`, `ResetReplicaTarget`, `ApplyTarget`, `ApplyReset`, `RemoveTargetsOf`, `SetMainTarget`, `Subscribe`, `UnsubscribeIfUnused`, `OnGroupDestroyed`, `HasTarget`, `HasSameSource`, `RefreshShipsNear`, `HasShipNear`, `IgnoresStrikecraft`, `GetSelectionPreference`, `CanEngage`, `SetSpreadFire`; `_mainAttackData`, `_mainIsOrdered`, `_attackDataList`, `_subscribedGroups`, `_shipsNear`, `_spreadsFire`); candidate table (`SwitchMainCandidates`, `PrependGroup`, `RemoveFirstGroup`, `AddGroupCandidates`, `SortListedGroupsByDistance`, `MoveBlockToStart`, `EnsureCandidates`, `RebuildCandidates`, `AddCandidates`, `ReleaseCandidates`, `InvalidateCandidates`, `PrepareTargetSelection`; internal `TargetVersion`, `CandidateCount`, `CandidateGroupCount`, `CandidateSlots`, `CandidateGroupIndices`, `GroupEligibility`, `GetCandidateGroup`, `HasDoomedCandidates`); reach (`GetEngagementRange`, `HasEnoughRange`, `IsWithinReach`, `MainBatteryReaches`, `TryGetHardPointApproach`, `CanUseSiegeApproach`, `CanEngageMainWeapon`, `GetFiringTurnAngle`, `CollectFacingTargets`; `_facingSolver`, `_facingWeights`, `_facingTarget*`, `_approachPoints`); damage (`GetHitChance`, `ApplyDamage`, `CommitImpact`, `EstimateLoss`, `GetHullDamageMultiplier`, `IsTargetValid`).
- New (`internal sealed`, field initializers like today's `_facingSolver`; deps per call or one `Bind(...)` in `Initialize`):
  - `WeaponTargets` (~200): main target (optional single-writer `MainTarget { Group; Type }` replacing `_mainAttackData` + `_mainIsOrdered`), listed groups, subscriptions, ships-near, spread flag, strikecraft rules, `HasTarget`, `HasSameSource`, `Subscribe`, `UnsubscribeIfUnused`.
  - `WeaponCandidateTable` (~280): all candidate arrays + eligibility; `Version`, `Bump()`, `IsDirty`, `MarkDirty()`; `Prepend`, `RemoveFirst`, `InsertAfterMain`, `SortByDistance(origin)`, `Add(group, capture)`, `ReleaseAll(capture)`.
  - `WeaponReach` (~190): reach/facing methods, solver, `_facingWeights` (filled in `Initialize`), scratch; reads `hardPoints`, `CombatModifiers`, `WeaponModel`, view `Transform`, focused hardpoint passed **per call** (so `WeaponRangeTests` reflection on the component's `_viewTransform`/`_modifiers` keeps working). `Release` calls `_reach.Dispose()`.
  - `WeaponDamage` (static, ~25, optional): the `ApplyDamage` formula only. No `SiegeDamage`/`BomberTorpedoDamage` merge; `EstimateLoss` stays (W7 moves it).
- Component keeps (~600): orchestration sequences, `IsDoomed`, `IsCrowded`, `PrepareTargetSelection`, `CanAcquire`, events, lifecycle, `DAMAGE_TICK_INTERVAL` (read by `Editor/BattleSimulator/BattleSimulation.cs`). Internal accessors forward (`CandidateSlots => _candidates.Slots`) → `TargetSelectionBatch` (31 reads), `WeaponTargetSelectionJob`, `BattleProfilerMarkers` unchanged.
- Tests (same commit): `WeaponCandidateTests` (39 reflection + 16 internal reads): `_mainIsOrdered` (`:~514`) → `WeaponTargets`; `_facingWeights` (3) → `WeaponReach`; `EnsureCandidates` (6), `RebuildCandidates` (2), `SortListedGroupsByDistance` (2), `RefreshShipsNear` (4) stay on the component if they remain orchestrators; `_retryAt`, `_engagedGroups`, `_groupSortAt`, `FireTurnedSalvos`, `Engage`, `CanAcquire`, `IsDoomed`, `_attackCoordinator`, `_visionService`, `_viewTransform`, `_modifiers`, `_attackerClass`, `_attackRangeCircle` unchanged. Unaffected (use `Construct`/public API): `CombatAttackCoordinatorSelectionTests`, `OverkillTargetingTests`, `WeaponFiringRevealTests`, `BalanceSharedMountTests`, `HardPointPlacementToolTests`, `SquadronClusterPlacementTests`. Re-grep `NonPublic` at execution (S1 counted 60 sites in 5 files).
- Q7 P47: (1) forwarders return the current array reference every call (`SortByDistance` swaps `Slots`/`_sortSlots`); never cache across calls; (2) one `PrepareTargetSelection` per weapon per batch; (3) `Prepend`/`RemoveFirst`/`InsertAfterMain` keep index arithmetic verbatim (contiguous groups); (4) slot acquire/release only inside `Add`/`RemoveFirst`/`ReleaseAll`, never between `BeginPositionRead` and `Refresh`; (5) `WeaponReach.Dispose` in `Release`; (6) `CombatAttackCoordinator.QueueTargetSelection(WeaponComponent, WeaponHardPoint)` stays, no interfaces (P48); (7) no per-frame allocation or lambda.
- Keep: `UnityEngine.Random.Range` count and order (`CancelWaits`, `DelayRetry`, `AttackOrDelay`, `Initialize`); "bump → `CancelWaits` → table op"; `RebuildCandidates` order (bump, reset `_destroyedGroups`, clear live set, release, main block incl. clearing a destroyed main + unsubscribe, listed groups newest first, sort); `OnGroupDestroyed` subscribe/unsubscribe in one class; `Release` order. Markers `WeaponTick`, `WeaponTryFire`, `WeaponRebuildCandidates` at the same sites.
- Fixtures to watch (Q7 I1–I6): `CombatAttackCoordinatorDueTests`, `CombatAttackCoordinatorSelectionTests`, `OverkillTargetingTests`, `WeaponTargetSelectionJobTests`, `WeaponTargetSelectionDistanceParityTests`, `WeaponCandidateTests`, `TargetOriginCaptureTests`, `TargetSelectionCaptureTests`, `WeaponFacingSolverTests`. Categories `Combat`, `Ships`, `Squadrons`, `Balance`.

## (17) `OnlineMatchService` — 1,022 lines, loc `Services/Networking/Online/`

- Project scope: `ProjectScope` `Register<OnlineMatchService>(Singleton).AsImplementedInterfaces().AsSelf()` (`IInitializable`, `ITickable`, `ILateDisposable`, `INetworkPlayerDirectory`, `IOnlineLocalSlot`); ~35 production files use the concrete type's public members.
- Plan 17 pieces (full): `OnlineTransport`, `LobbyHost`, `LobbyClient`, `OnlineBattleLauncher`, `ReconnectHost`, `ReconnectClient`, facade. Flagged (see prep note): shared session state across pieces → default reduced split:
  - `OnlineTransport`: `EnterOnline`, `ApplySteamTransport`, `_root`, `_manager`, `_kcp`, `_fizzy`, `_multiplex`, `_stopHostAt`/`_stopClientAt` + their Tick part, `UseTransport`, `StartHost`, `StartClient`, `StopClient`; forwards `ServerStarted`, `ServerClientDisconnected`, `ClientStarted`, `ClientDisconnected` in today's subscribe order.
  - `ReconnectHost`: `_reservations`, `_revokedCredentials`, `ExpireReservations` + Tick part, credential branch of `OnHello` (`TryRebind`), `OnClientSynchronized`, reservation part of `MarkMatchEnded`, `_matchId`.
  - `ReconnectClient`: `_recoveryStore`, `_recovery`, startup load in `Initialize`, `Reconnect`, `DismissRecovery`, `SuspendBattle`, `CancelReconnect`, `ReturnToRecovery`, `ClearRecovery`, `StopClientWithoutLeave`, `_recoveryDeadline`/`_shownRecoverySeconds` + Tick part, `RecoveryStatus`, `RecoveryFromStartup`, `CanRejoinFromServerBrowser`.
  - Facade keeps lobby host/client, launcher, `Role`, `LastError`, events (`Changed`, `HostLeft`, `BattleBegun`, `ClientLoaded`, `PlayerAbandoned`, `SlotEditRequested`), `ResetMatch`, `Leave`/`LeaveLobby`/`CloseSession`, lifecycle, `INetworkPlayerDirectory`, `IOnlineLocalSlot`, one-line forwards for every public member.
- DI: pieces built in the facade ctor from `(IGameFlow, OnlineRecoveryProgress, SteamPlatform)`; `ProjectScope` and 9 test constructions unchanged.
- Facade `Tick` order: `_steam.Tick` → pending kicks → stop host → stop client → connect deadline → recovery countdown → `ExpireReservations` (host only).
- Mirror: one `RegisterServerHandlers` (Hello, Ready, SlotEdit, BattleLoaded, BattleSynchronized, Leave) and one `RegisterClientHandlers` (LobbyState, LobbyRejected, BattleStart, BattleBegin, then `OnConnectedEvent += SendHello`), in today's order. `LobbyHelloMessage` keeps **one** handler that delegates rejoin to `ReconnectHost` (a second `RegisterHandler` replaces the first → silent rejoin/join break). Message types not renamed (33 ids, `MirrorMessageIdSnapshotTests`).
- Keep sequences: `ExpireReservations` `Reject` → `BroadcastLobby` (`NotifyChanged`) → `PlayerAbandoned`; `OnClientDisconnect` `ResetMatch` → `NotifyChanged` → `HostLeft`; `MarkBegun` `BattleBegun` → `NotifyChanged`.
- Tests: ~70 private reflection sites in 9 fixtures → add one test helper (e.g. `OnlineMatchServiceProbe`) for two-hop lookups, same commit: `OnlineMatchRecoveryTests` (~40), `OnlineLobbyModeTests` (`OnHello`, `_lobby`, `_pendingKicks`, `BroadcastLobby`), `OnlineBattleLifetimeTests` (`OnClientDisconnect`, `ResetMatch`, `_manager`, `_recovery`, `_recoveryStore`), `HostVisionRevealSenderTests`, `TacticalMarkerNetworkingTests` (`_loaded`, `HasBegun` setter), `PopupServiceTests` (`_inLobby`, `_lobby`, `Role`/`Mode` setters), `ServerBrowserRecoveryTests`, `MatchSessionTests`, `CaptureSiteTests` (construct only). Private `Role`/`Mode`/`HasBegun` setters stay on the facade.
- Exceptions: 3 R4 lines move to `LobbyHost` only in the full split; reduced split keeps them on the facade. Categories `Networking`, `GameFlow`, `Ui`, `Capture`. User: two-PC session.

## Skipped / flagged (no design)

- `SimulationResetService` (63 lines, `Battle/Flow/`; registered in `SimulationMode`, used by `SimulationDirector`): handled by W5-f.
- `MiniMapUnitMarkerPresenter` → `UnitMiniMapMarks`: behaviour change (see prep note). If the user keeps it in W6, the minimum to stay faithful: one battle-wide owner that still creates one `ISlowTickable` mark object per entity and adds it to `SlowTickService` (keeps the spread, Q7 P108), subscribes `IPooledEntityEvents` respawn/despawn, takes the mark override from a facade instead of `EntityInstaller.Register(…, MarkType?)` (3 installers lose the parameter: `EntityInstaller`, `DynamicEntityInstaller`, `MiningFacilityInstaller`), and rewrites `MiniMapUnitMarkerVisibilityTests` (constructs the presenter with 12 args). Accept that slow-tick interleaving and marker list order change.
- `MarkerInputController` split: in S1, not in the W6 list.
