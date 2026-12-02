---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - follow-up
  - optimization
  - flag/important
---
# Q7 CPU Hot Path Protection

Follow-up for [[TODOs/Refactoring/Clean_Architecture_Review]] → fixed rule "CPU optimization stays". Inventory table: [[TODOs/Refactoring/Clean_Architecture_Review/Q7_CPU_Hot_Path_Protection - Inventory]].

## Summary

- Scope: production `Assets/Scripts` (no `Tests`, no `Editor`), source read 2026-12-02; proposals from module notes 01–21.
- **37 optimization units** (I1–I37): 29 Burst job structs in 15 units, plus managed batches, budgets, staggers, pools and frame-keyed caches.
- **115 check rows covering ~170 proposals**: **59 Safe**, **52 Needs care**, **4 Rework/reject** (2 of them agree with rejections the plans already made).
- No proposal removes a job, a Burst path or a native container. Risk sits in: lifecycle order changes, interfaces/ports on per-frame paths, class splits around the target-selection batch, and shared capture code reused by per-tick replication.
- Burst discovery is not at risk from moves today: no asmdef in production, no function pointers, no generic job registration, all jobs `internal` non-generic structs.
- Separate list: 13 **free CPU wins** (dead per-frame work, release logging). Do them as their own behaviour-change waves.
- Coverage: no production benchmark exists; `Tests/Benchmarks` only compares branch variants on its own data types. Every CPU claim needs a user capture.

## Coupling map

Contract surface per unit. A refactor that changes an item here needs the matching guard rail.

### Combat (I1–I8)

- **Job data layouts:** `WeaponTargetSelectionJob.Input/Result`, `TargetSlotPositionJob`, `TargetOriginReadJob`, `BoltParticleJob`, `BoltPose`, `BoltLook`, `WeaponFacingSweepJob.Mount/Bounds`. Field order and types are copied by index in `TargetSelectionBatch.cs:124-139`.
- **Managed SoA feeding native copies:** `WeaponComponent` `int[] CandidateSlots`, `int[] CandidateGroupIndices`, `byte[] GroupEligibility` (`WeaponComponent.cs:770-777`) → `NativeArray.Copy` (`TargetSelectionBatch.cs:249-254`). Invariant: one group's candidates are contiguous; the job and the serial path stop when the group changes (`TargetSelectionBatch.cs:302`).
- **Concrete hot-path types:** `TargetSelectionBatch` takes `WeaponComponent` and `WeaponHardPoint` (no interfaces); dedupe by `Dictionary<WeaponComponent,int> _capturedOwners` (`:21`).
- **Ordering inside one LateTick:** owners prepared → position + origin jobs scheduled → `ScheduleBatchedJobs` → copies → `CompleteRead` → `Refresh` (`TargetSelectionBatch.cs:185-281`). No slot may be acquired between `BeginPositionRead` and `Refresh` (`TargetSelectionCapture.cs:133-136`).
- **Generations:** commits and impacts are rejected by `IHardPointModel.Generation`, owner generation and hardpoint generation (`CombatAttackCoordinator.cs:121-143,357-370`). Anything that recreates or reuses hardpoint models must keep generations advancing.
- **Lifecycle:** `FIGHTER_POSE_LATE_TICK` −2000 → `COMBAT_LATE_TICK` −1000 (fighter guns fire from this frame's pose). `BOLT_FLIGHT_DISPOSE`/`FIGHTER_POSE_DISPOSE` 1100. Bolt particles written in PostTick after every Update.
- **Time:** coordinator uses `Time.time` + `Time.frameCount` (`EarliestFrame = frame + 1`, no catch-up). `BoltFlightBatch.Tick` uses `Time.time`.
- **Pools:** shot caches keyed by `(ShotEffect prefab, bool)` (`ShotPoolPrewarmer.cs:39`), not by C# type name.
- **Single writer, main thread:** coordinator, batch and capture are main-thread only; jobs complete within the same LateTick.

### Squadrons and markers (I9, I11, I28, I29, I37)

- `FighterPoseBatch` owns transforms through `TransformAccessArray`; main-thread reads of fighter transforms after PostTick wait for the job.
- `FighterPoseBatch.Unregister` is a no-op after `Dispose` (`FighterPoseBatch.cs:63-64`): units may release after the batch.
- `Squadron.Tick` order (09:117) and `SquadronOrderScheduler` caps (0.15 s, ≤32 updates / 64 visits) are perf contracts.
- `SquadronGroupingJob` nested structs `Member/Cluster/ClusterOrder/RankKey/Bucket` are the job layout; the grouping keeps last published clusters until a batch completes.
- `SquadronPool` prewarm: ≤12 per type, 1 per frame; pooled scopes stop via `LifecycleTickGate`; respawn runs `Initialize`, not `Construct`.

### Vision and radar (I12, I13, I30–I32)

- `RadarScanService`: `_targets`, `_targetIndices`, `_targetTransforms` must stay index-aligned (`RadarScanService.cs:309-329`). `_detected` is one list reused for every scanner (`:260,271`).
- Hot readers: `IsDetectable` reads `entity.HealthModel.IsDestroyed/HasUnits` and `entity.IsCloaked()` per target per scan (`:379-380`); `IsCloaked()` is a `TryGetFacade` linear scan (`EntityDetection.cs:7-8`).
- Fog: a scheduled write owns the grid until `CompleteWrite`; every sync accessor calls `CompleteWrite` (`FogVisibilityGridModel.cs:44-56,58-97,159-177`) → a production call to them between schedule and `LateUpdate` stalls the main thread.
- `OwnedCircleSet` snapshot is keyed by `Time.frameCount` (`:80`); `Register` invalidates it and does a linear `IndexOf` (`:21-33`).

### Navigation (I15–I20)

- `ShipRoutePiece` (`Components/Ship/Movement`) is a **Burst job element**: `NativeList<ShipRoutePiece>` in `ShipTangentRouteJob.cs:24`, used by `ShipRouteGeometry` inside Burst. Members: `Vector3 Start`, `float Heading`, `float Length`, `float Curvature` (`ShipRoutePiece.cs:5-11`).
- Graph cache compares obstacle contacts element by element (`ShipNavigationCache.cs:46-60`); `RadarContact` is a `readonly struct`.
- Reachability cache is keyed by the caller's `Vector3[]` **identity** + origin (`ShipNavMesh.cs:168-169`); results arrive async (poll `IsCompleted`, then `Complete`).
- Plan budget: ≤4 plans or 2 ms per LateTick; spacing only on authority, only when the plan queue is empty (`ShipNavigationService.cs:159-173`).
- `ShipDestinationRegistry.ReservationVersion` is O(1); `Version` scans positions (guideline 2026-11-16).

### Audio (I14, I35)

- `ShipAmbienceService` schedules a write-mode transform job at Tick 1000 and polls it next frame; `ShipSfxService` follows emitter transforms in Tick.
- `SHIP_SFX_TICK` 1000 places both after every order-0 gameplay Tick in the battle scope.

### Lifecycle and infrastructure (I24–I27)

- Callback order: ascending per phase, ties = registration order. Many hot services run at order 0, so **registration order is a hidden contract** (07:36-63 frame pipeline).
- Profiler markers per callback = `<Type.FullName>.<Phase>()` → renames change capture marker names. BattleAudit reads private fields by reflection (`Ship._orders._stateMachine.CurrentState`, `ShipNavigationService._planQueue`, `ShipMoveComponent._hasQueuedPlan`, `Tools/BattleAudit/README.md:125`).
- `Entity.TryGetFacade` is a linear scan in registration order (`Entity.cs:84-90`): every added facade lengthens lookups that come after it.
- Enemy AI: cached delegates close over shared scratch fields; `Build` lends collections until the next `Build`; caches are frame-stamped.

## Proposal check

Verdicts: **S** Safe, **N** Needs care, **R** Rework/reject. CPU only: behaviour risks are tracked in the parent note.

### 01 Foundation

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P1 | `NativeArrayBuffer` → `Core/Collections` (01:44) | I21 | S | Static helper. If `Core` gets an asmdef later, reference `Unity.Collections`. |
| P2 | `SlowTickService`, `ViewPool`, `LifecycleTickGate`, lifecycle interfaces, `LifecycleOrders` → `Core` (01:79,84,167; 02:43) | I24, I30, I34 | S | Namespace `EmpireAtWar.Lifecycle` kept → compile-neutral. |
| P3 | `BattleProfilerMarkers` → `Core/Profiling`; `BattleSystemAttribution` + capture → `Platform/Diagnostics` (01:95-96) | I25 | S | Marker strings unchanged; attribution stays static and `#if`-gated. |
| P4 | Split `BattlePerformanceCapture`; `CombatWorkload` own file; threshold fields (01 F8, 07 F8) | I1, I25 | N | Keep the static `IsSampling` gate at `CombatAttackCoordinator.cs:252`; `CombatWorkload` stays a struct passed by value; no interface between coordinator and capture. |
| P5 | Split `PerformanceAnalyticsSampler` (01 F7) | I25 | S | One histogram feed per side per frame; UGS side allocation-free. |

### 02 Composition

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P6 | Split `SkirmishServiceRegistrations` into 8 classes; `SkirmishScope` → `BattleScope` per-feature registration (02 F9) | I24, all order-0 services | N | Ties run in registration order. Dump the battle-scope Tick/PostTick/LateTick order before and after; keep relative order of order-0 callbacks (`BattleClock`, `RadarScanService`, `BoltFlightBatch`, `IncomingMissileRegistry`, `ShotPoolPrewarmer`, `EnemyAiScheduler`). |
| P7 | `BaseFactory` → `EntityScopeSpawner.Spawn` (02:64) | spawn path, I29 | N | Keep staging → `CreateChild` → `Build` → activate; compare `SquadronPool.PrewarmItem` and spawn markers. |
| P8 | `BattleAssetPreload`/`BattleAssetWarmup` → `Battle/Flow/Startup` (02 F12) | I8 | S | `ShotPoolPrewarmer` keeps calling `PlatformDataKeys()`. |
| P9 | Remove `INPUT_LOCK`, `INTERFACE_SFX`, `CORE_HUD`, `ORDER_INPUT`, `HUD_PRESENTERS` (per case), `CAPTURE_SITE_BUILD_UI_LATE_DISPOSE` (02:163-179) | none | S | Initialize/teardown only; startup ordering risk is behaviour (02:349). |
| P10 | Remove `HEALTH_INITIALIZE`/`SQUADRON_FLIGHT_INITIALIZE`; create hardpoint models in `Construct` (02:168-169, 08 F10, 09 F18) | I1, I3, I29 | N | Pooled squadrons respawn through `Initialize`, not `Construct`. Models built once must reset on respawn and `Generation` must still advance, or stale impacts/target slots hit the respawned unit. |
| P11 | `SHIP_SFX_TICK` → `IPostTickable` (02:172, 21:116) | I14, I35, I7, I9 | N | PostTick also hosts `FighterPoseBatch` (schedules transform jobs) and `BoltFlightBatch`. Audio reading fighter/unit transforms after the fighter job is scheduled waits for it. Give SFX an explicit PostTick order before both batches (so the constant stays in another form), or keep Tick 1000. Check no job-fence wait in a capture. |
| P12 | Keep late-tick pipeline −2000/−1000/1000/2000 (02:173) | I1, I9, I19 | S | Required. |
| P13 | One `BattleLateTickPipeline` class (rejected in 02:173) | I1, I9, I19 | R | Agree with plan 02: couples 4 features and adds a layer. Alternative: keep the 4 constants. |
| P14 | Re-anchor `BOLT_FLIGHT_DISPOSE`/`FIGHTER_POSE_DISPOSE` (02:175) | I7, I9 | N | Battle-scope value must stay above `PLAYER_SCOPES_DISPOSE` (300) and `PLANETS_DISPOSE` (200). Both batches `Complete()` before `Dispose`. Late unregistration stays safe (`FighterPoseBatch.cs:63-64`, `CombatAttackCoordinator.cs:97`). Update `BoltFlightSchedulingTests`, `FighterPoseBatchTests`. |
| P15 | Keep `PLAYER_SCOPES_*`, `ENTITY_SCOPES_DISPOSE`, `PLANETS_DISPOSE`, `SHIP_SFX_DISPOSE` | I24 | S | Required. |
| P16 | `WithLocalList<T>()`, single `WeaponModel` ctor, `IPlayerScopes`, `IsPlayerMatch` (02 F3, F20, 02:306,311) | — | S | Construction time only. |

### 03 Entity Core

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P17 | New `IEntityStatus`; `IHealthModelObserver` extends it, 0 caller changes (03 F2) | I3, I12 | S | Same object, same property type. |
| P18 | Retype `IEntity.HealthModel` → `IEntity.Status` (08 F1) | I12, I14, I27 | N | Status keeps `IsDestroyed`, `HasUnits` (radar `:379-380`). Readers needing more (AI: 115 `HealthModel.` reads; `Ship.HandleEnemyAdded`) cache a typed reference once per entity. Never `GetFacade`/cast per read. |
| P19 | `HasFacade<T>` extension (03 F10) | I26 | S | Must call the indexed `TryGetFacade`; no LINQ, no `foreach`. |
| P20 | Split `EntityDetection`: `IsCloaked` → Combat, `IsHiddenByFog` → Vision (03:53) | I3, I12 | S | Static extensions, same body. |
| P21 | Split `EntityFeatureBindings` into 6 binding classes (03 F6) | I26 | N | Facade list order = registration order. Keep hot facades (`ICombatModifiersFacade`, `IEntityTransformFacade`, health) at their current positions or measure. |
| P22 | `IPlayerRegistry` → generic `PlayerServices<T>` (03 F7) | — | N | Not verified whether it is read per frame. Keep any dictionary lookup off per-entity per-frame paths. |
| P23 | Split `IShipAbilityFacade` → `IAbilitySlotsFacade` + `IAbilityCasterFacade` (FA:79, 11 F5) | I26 | N | +1 facade per ship. Register it after the hot facades. |
| P24 | `IHealthFacade` → `IDamageableFacade`; merge `IWeaponReachFacade`; observer facade renames (FA:64,95,103) | per hit | S | Rename keeps dispatch; merge removes one facade. |
| P25 | Guard-carrier rule out of `Entity` (03 F3, 09:271); `PaceCluster*` moves (03:63) | per launch/order | S | Not per frame. |

### 04 Game Flow

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P26 | One time-scale writer; pause entry point with `PauseChanged` (04 F8, 17 F8, 21:115) | I14, I35 | S | CPU win: removes per-frame `Time.timeScale` polls and the per-frame `AudioListener.pause` write; client applies host scale only on change. |
| P27 | `IBattleResettable` for ~15 services (04 change 6, 11:270) | I1, I7, I8, I9, I12, I18 | N | Implementers that own jobs complete their handle before mutating. Clear Persistent buffers, do not dispose/reallocate them. Iterate by index. Reset pools after the systems that lease from them. |
| P28 | Move `BattleVictoryService`, `SurvivalWaveDirector`, `SimulationDirector` (04:127-132) | — | S | Move only. |

### 05 Ship

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P29 | States drop `Time.time` → tick-accumulated timers + entity-id hash (05 F6) | per ship per frame | N | Accumulate inside the existing state Tick; no new tickable, no per-state allocation. |
| P30 | `ShipOrderRunner` extraction: `ShipOrderPace`, `ShipEngagement`, `IShipMovementDiagnostics` (05 F1) | per ship Tick | N | Helpers built once in `Construct`; diagnostics interface only under `#if UNITY_EDITOR \|\| DEVELOPMENT_BUILD`; update BattleAudit reflection paths. |
| P31 | Unify stall bearing, hold-or-pursue, threat search (05 F7) | per ship | S | CPU-neutral; behaviour wave (already flagged). Shared threat search keeps current scan cadence. |
| P32 | Extract `ShipFacingSolver` from `ShipMoveComponent` (05 F2) | I6, I20 | N | Keep `ShipFacingSolveScheduler` (8 solves / 1 ms), the `Battle.Ship.FacingSolve.Trigger` marker and `WeaponFacingSolver` disposal. Pick a name distinct from `WeaponFacingSolver`. |
| P33 | `ShipMovementTweenPlayer` → `ShipMotion`; delete arc mode / pursuit flags (05 F20) | per ship integrator | S | Removes dead branches. Check dreadnought 3–5°/s turn. |
| P34 | Move `ShipRoute`, `ShipRoutePiece`, `ShipRouteSpeedProfile`, `ShipRotationKinematics`, `ShipAvoidancePlanner` → `Battle/Navigation/Routes` (05:91, 06 F2) | I16 | S | `ShipRoutePiece` is a Burst job element: keep `readonly struct` with the same 4 members and no managed fields; recompile and confirm `ShipTangentRouteJob` still Burst-compiles. |
| P35 | Optional: move `ShipMoveComponent`/model/motion to `Navigation/Movement` (06:248) | — | S | Entity component; registration unchanged. |
| P36 | Engine loss in `ShipMoveModel`; `ShipNavigationProfile.From`; `OnRelease` → `Destroyed`; telemetry folder; `ShipBattleMarker`/`ShipHullObstacle` → `Ui/Hud` (05 F3, F10, F13, F14, F22) | — | S | Event-driven or move only. Keep the HUD init order semantics for the two markers. |
| P37 | `AudioShipComponent` ticks itself (05 F4) | per ship per frame | N | Adds one callback per ship to each entity coordinator (dev: attribution + marker per callback, `OrderedLifecycleCoordinator.cs:95-101`). Prefer keeping the call from `Ship.Tick`; otherwise compare `Battle.Ship.Audio` and keep it after `_orders.Tick`. |
| P38 | Audio cooldowns → `ShipSfxHandle` fields (05 F8, 21:168-183) | I35 | S | Fields on the handle; no per-cue dictionary. Clock choice is a behaviour decision. |

### 06 Navigation

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P39 | Keep all Burst jobs and native types (06:58-77) | I15–I18 | S | Required. |
| P40 | `INavigationReachability` split (06 F3) | I17 | N | One class implements both interfaces. Callers keep passing the same reused `Vector3[]` (cache keyed by identity, `ShipNavMesh.cs:168`). No adapter that copies arrays; async poll/complete contract unchanged. |
| P41 | Remove `Plan` `obstacleContacts` param; `heightTolerance` constant (06 F5) | I15, I19 | S | Removes an always-empty loop. Graph cache comparison unchanged. |
| P42 | Extract `ShipDestinationSearch` + `NavigationContactFilter` (06 F4) | I19 | N | Plain sealed classes sharing the service's scratch lists; keep in-place compaction (`ShipNavigationService.cs:555-563`); stay inside the 4-plan / 2 ms budget. |
| P43 | Optional `NavMeshReachabilityQuery` out of `ShipNavMesh` (06 F6) | I17 | N | One owner for handle / pending / discard state (`ShipNavMesh.cs:160-212`); complete before buffer reuse and graph disposal. |
| P44 | `ShipDestinationRegistry.Version` → `RefreshVersion()` (06 F7) | I18 | N | Keep O(1) `ReservationVersion` for spacing wake checks; never refresh per candidate. |
| P45 | Remove guards (06 F9, F18), dead interfaces (F11), `FleetCommandService`; `ShipDestinationRegistry` internal; file splits; `ShipTangentFailureSnapshot` → Diagnostics; `InternalsVisibleTo` → `AssemblyInfo.cs` | I16, I19 | S | Snapshot stays Editor/Development only. Assembly attribute works anywhere in `Assembly-CSharp`. |
| P46 | `FormationPoint` → `PlanarPoint`, `FormationModel` → `FormationLayout`, `BattleFormationModel` → `SurroundFormation` (06:83) | AI loops | S | `FormationPoint` is a `readonly struct` (`FormationModel.cs:7`); keep it a struct with the same fields (161 AI uses). |

### 07 Combat

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P47 | Split `WeaponComponent` → `WeaponTargets`, `WeaponCandidateTable`, `WeaponReach`, `WeaponDamage` (07 F1) | I2, I3, I5, I6 | N | (1) Batch keeps reading the managed `int[]`/`byte[]` directly for `NativeArray.Copy`; no `IReadOnlyList`, no copies. (2) One `PrepareTargetSelection` per weapon per batch. (3) Contiguous group invariant and slot ref counting unchanged. (4) No slot acquisition between `BeginPositionRead` and `Refresh`. (5) `WeaponReach` disposes `WeaponFacingSolver` buffers. (6) `internal sealed` concrete classes; coordinator keeps `QueueTargetSelection(WeaponComponent, WeaponHardPoint)`. (7) No per-frame allocation. Move tests off private-field reflection first. |
| P48 | Optional `IWeaponTargeting` + `IWeaponReach` (07 F17) | I2 | R | Reject on the batch/coordinator path: adds interface dispatch per request per frame. Alternative: batch keeps `internal` access to the concrete classes; interfaces only for AI/entity callers if a second implementation appears. |
| P49 | Targeting group stays together in `Combat/Targeting`; job moves (07:232, Inv:71-76) | I2–I4 | S | Burst check after the move. Do not merge the three captures (07:261). |
| P50 | `EstimateLoss` → `HealthModel.EstimateLoss` (07 F5) | I1 | N | One call per scheduled impact, no allocation; keep separate from `ApplyDamage` (sharing changes targeting). |
| P51 | Split `ShotPoolPrewarmer` → `ShotRosterPrewarm` in Flow (07 F6) | I8 | N | Same cache instances, one creation queue, 4 ms loading / 0.5–2 ms runtime budgets, ≤1 runtime clone per frame; keep `Battle.Projectile.Prewarm.<prefab>` markers. |
| P52 | Ability constants out of `CombatModifiers` into ability data (07 F10, 11 F7) | per damage/shot | N | Getters like `HullMultiplier` (`CombatModifiers.cs:127-128`) are read per hit. Copy the value into a field when the ability applies; no data-asset lookup per read. |
| P53 | `SetConstructionActive` raises `Changed` (07 F11) | 15 subscribers | N | Fires vision re-registration and 14 other handlers; do the vision free win (W1) first. |
| P54 | Read-only `ICombatModifiersObserver` (~30 files) (07 F11) | I1–I5, I12 | N | Hot readers keep the sealed concrete `CombatModifiers`: `WeaponComponent` (14 reads), `WeaponHardPoint` (9), `HealthModel` (7), `SquadronHealthModel` (10), `EntityDetection.IsCloaked`. Observer only for UI/AI/audio. Jobs never see the type (only byte flags). |
| P55 | Renames: `AttackData` → `TargetGroup`, `CombatModifiers` → `UnitModifiers`, `ImpactEffectPresenter` → `ImpactEffects`, `WeaponPresenter` → `HitResolver` (07:244, F12) | I1, I7 | S | Keep class kinds (`sealed class`). |
| P56 | `<Effect>Vfx` renames (07:249-253, 11:176) | I8, I23, I34 | S | Pools key by prefab/data (`ShotPoolPrewarmer.cs:39`, `UnitWreckService.cs:22,83`), not type name. Move `.cs` with `.meta` so prefab script GUIDs hold. MPB fields untouched. |
| P57 | Move `Shield`/`ShieldSurfaceClipJob` → Health, `Bolt*` → `Combat/Shots`, `Fighter*` → Squadrons (Inv:102-119) | I7, I9, I10 | S | Burst check; `FighterPoseBatch` keeps its LateTick/Dispose orders. |
| P58 | `BattleTelemetry` → Diagnostics; merge `SiegeDamage`/`BomberTorpedoDamage` into static `WeaponDamage` (07 F7, 07:260) | per hit | S | Static functions. |

### 08 Health

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P59 | Extract `HardPointTargets` from `HealthComponent` (08 F10) | I3 | N | Same as P10 for generations; `GetShipUnits`/`CopyShipUnits` keep copying into the caller's list. |
| P60 | `IHardPointModel` → `IHardPointTarget`, `HardPointAdapter` → `HardPointTarget`, `ShieldComponent` → `ShieldVisuals`; delete `IHardPointsSource` etc. (08 F6, F11) | I3 | S | Rename only (capture dictionary key type). |
| P61 | Hover overlays → `HealthOverlayUi(Controller)`, `HardPointOverlayUi(Controller)` (08 F2/F3, 19:339) | per frame UI | N | One tickable each, same hover cadence; `UiService` loads by type name (`UiService.cs:24`) → rename Addressables keys in the same step. Add no per-frame `TryGetFacade` (presenter already has several, `HardPointOverlayPresenter.cs:218-354`). |
| P62 | Muzzle blasts → Combat; derived `HealthPercentage`; shared death helper; keep pools (08 F14-F16, 08:96) | per salvo/death | S | Not per frame. `HealthPercentage` rounding is behaviour. |

### 09 Squadrons

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P63 | Split `Squadron` → `SquadronOrderRunner` + `SquadronPace`; events `MoveOrdered`/`AttackOrdered` (09 F1) | I28, I29 | N | Keep `Squadron.Tick` order (09:117) and scheduler caps; register `UpdateOrder` as a cached delegate; events fire per order only; `Despawn` still completes the pose batch before the gate stops. |
| P64 | Markers → `Ui/Hud/BattleMarkers` incl. `SquadronGroupingJob` (09 F8) | I11, I37 | S | Burst check; job struct layout unchanged. |
| P65 | `ISquadronMarker` port replaces `SquadronIconComponent` call in `Squadron.Tick:301` (09 F8) | per squadron per frame | N | One call per squadron per frame, no event, no allocation. Prefer the concrete sealed type until a second implementation exists (C6). Compare `Battle.Squadron.*` markers. |
| P66 | `SquadronPool` prewarm counts from Flow (`ISquadronPrewarmer.PrewarmAsync`) (09 F6) | I29 | N | Keep 1 item/frame, ≤12 per type, the hold and prewarm position; build the count dictionary once at load; apply the user rule for cap 0 (prewarm the ship type, skip its squadrons). |
| P67 | `HangarCapacity.MaxLaunched` replaces 6 readings (09 F5) | I29, I8 | N | `CountPrewarm` ignores the cap today → unified counts change prewarm size and first-launch hitch. Compare load time and `SquadronPool.PrewarmItem`. |
| P68 | `IWeaponComponent.AddBaseTarget(IEntity)` replaces 4 copies (09 F7, 10 F2, 05 F3) | I5 | S | Per radar contact. Keep `HasTarget` before `new AttackData` (`Ship.cs:293-298`). |
| P69 | `HangarAirWing`, registry cleanup, save facade narrowing (09 F4, F11, F12) | — | S | Not per frame. |

### 10–13 Structures, Abilities, Orders, Economy

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P70 | `RegisterStructureVision`, `UnitDeathEffects`, facades for concrete entities (10:134-136, F4; 15 F5) | per spawn/death | S | Blocker timing is a user decision. |
| P71 | Extract `ShipAbilityTargetPicker` (11 F1) | AI casters | N | Keep one capture grid per decision (`CaptureIfStale`) and 4 casters per frame. |
| P72 | `ShipAbilityStart` param, `EndsOn`, ability stat interfaces, force rating move (11 F2, F3, F9, F6) | per cast/order | S | `ShipAbilityStart` as a small struct passed by value. |
| P73 | Split `UnitOrderService` → `FocusFireSplit`, `OrderPaceClusters`, `AttackMoveLayout` (12:180) | per order | N | Reuse scratch lists; merging 3 `Create*Clusters` adds no pass over the selection; no LINQ. |
| P74 | `SelectionService` split, `ISelectableMarkers`, `OrderTargeting`, `CanReceive`, AI marker clock, `MoveTo` deletes (12) | input path | S | Per click/hover. |
| P75 | Economy renames and splits (13 F2, 13:158-252) | — | S | Not per frame. |

### 14 Map and Capture

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P76 | `OwnedCircleSet` → `Battle/Vision` (14 F11) | I32 | N | One frame-keyed snapshot shared by `VisionService` and `BattleAreaService`; no second builder; keep `Time.frameCount` keying. |
| P77 | Sampler iterates rosters itself (14 F16) | I33 | N | Measure first (perf commits `b090c7cb4`, `7220b4f6e`). Indexed loops over roster lists (no boxed enumerator); keep ≤4 visits / ≤2 refreshes and the prepare-callback snapshot. |
| P78 | `*System` → `*Service`; `MapLayoutView`, `HazardCloudView`, `CaptureRingView` renames (14 F1, 14:225) | I23 | S | Keep MPB arrays (`HazardCloudView.cs:31-60`); `.meta` moves. |
| P79 | Worker-thread map generation calls Unity `==` and `.name` (`MapDecorationPlacer.cs:20,26,28`; 14 D4) | map load | N | Jobs rules §1 violation. Move those reads into a main-thread prepare step; keep the worker and 8 ms slices. |

### 15 Vision

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P80 | `RadarContact` → `ObstacleContact` in Navigation (15 F10) | I15 | S | `readonly struct`, same members; cache compare unchanged. |
| P81 | `RadarScanService` drops `Service` base; delete `IRadarScanService` (15:61, F15) | I12 | S | Removes a dispatch. |
| P82 | Radar replay fix: dequeue before apply, resolve transform first (15:262) | I12 | N | Cursor or swap buffer, no `RemoveAt(0)`; resolve `IEntityTransformFacade` before writing `_targetIndices`/`_targets`/`_targetTransforms`; apply once per Tick before `PrepareScan`. |
| P83 | Rebuild radar targets from the locator each scan (rejected in 15:262) | I12 | R | Agree: O(N) facade lookups + `TransformAccessArray` rebuild per scan. Alternative: P82. |
| P84 | `FogOfWarSystem` → `FogOfWarRenderer`, `FogVisibilityGridModel` → `FogMaskGrid`, `FogVisibilityModel` → `FogFalloff` (15:73) | I13 | S | Burst check; `.meta` for the MonoBehaviour. |
| P85 | Test-only grid members (15 F12) | I13 | N | They are the parity oracle for the scheduled path. Keep them (or move to a test helper calling the same Burst kernels, including `FogFadeJob`). Never call them from production per frame: each forces `CompleteWrite`. |
| P86 | `Sources` → `FillVisibleCircles(PlayerId, List<Vector3>)` (15 F1) | I13, I17, I32 | N | Fill a caller-owned reused list from the frame snapshot. Likely win: removes the `IReadOnlyList` `foreach` at `SpawnAreaOverlay.cs:186` (not measured). |
| P87 | `RevealAttacker` replaces 5 per-shot callers (15 F2) | per shot (`WeaponComponent.cs:324`) | N | Guard reads a cached field, not a facade or session lookup per shot; no allocation. |
| P88 | `VisionQueries.CanSee` merges 12+ copies (15 F6) | I3, I12 | N | Static, non-allocating. `TargetSelectionCapture` keeps its per-batch `(entity, viewer)` cache (`:207-231`) and calls `CanSee` only on a miss. |
| P89 | `RadarModel` → `IReadOnlyList` + `ContactAdded` + `HasContact` (15 F7) | I12 | N | Event per contact change only. `HasContact` O(1) helps `GuardState` (`:125,165`). |
| P90 | Scan diff → `RadarModel.ApplyContacts(list)` (15 F8) | I12 | N | The list is the service's reused `_detected` → never keep the reference; diff stays allocation-free. |
| P91 | `EnemyBaseFogLift` → Flow; `IntersectsCircle` → `PlanarGeometry` (15 F3/F4) | I32 | S | Static helper. |

### 16 Enemy AI

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P92 | Split `EnemyFactionController` (ticked every frame) (A:283-322) | I27 | N | One Tick entry with early-outs; new services are plain classes called from it, not new per-frame tickables. Dropping wing config and telemetry from Tick is a win. |
| P93 | `EnemyZoneAllocationInput` struct, `Preview`, normal-path exception fix (A F9, F10, F14) | I27 | S | Pass the struct by `in` if large. |
| P94 | Scheduler: advance `DueTime` in `finally` (B:287) | I27 | S | Correctness; negligible cost. |
| P95 | Schedule 4 bypassing workers through `EnemyAiScheduler` (B F7) | I27 | N | They join the 2 ms budget and starvation rule. Convert the super-weapon per-frame countdown to a due time. Compare `EnemyAI.Scheduler.Tick` p95. |
| P96 | One `BattleClock` for AI (B F8, 12:299, 19 F13) | I27, I1, I32 | N | Replace time reads only. Keep `Time.frameCount` stamps for per-frame caches (`AiWorldSnapshot.cs:167-170`, `TeamAiPicture.cs:98`, `OwnedCircleSet.cs:80`, coordinator `EarliestFrame`). Combat/bolt `Time.time` is not in this wave. |
| P97 | Split `EnemyStrategicContextBuilder` (10 classes), `EnemyProductionStrategy`, `EnemyTaskForceExecutor`, `EnemySquadronCommander` (B:116-169) | I27 | N | Keep cached predicate delegates (`EnemyStrategicContextBuilder.cs:265-473`, `:1251`, `:2623`, `:3117`) with the scratch fields they read in one owner; keep the lent-collection contract; no interfaces between pieces; no new lambdas capturing locals; keep order of issued orders. Compare `EnemyAI.*` markers. |
| P98 | AI wing orders through `IUnitOrderService` (B F5) | per AI order | N | Adds focus-fire split + pace clustering to every AI order. Not approved; measure if pursued. |
| P99 | Shared geometry helpers (`PlanarGeometry`, `EnemyRouteSafety`, `EnemyNearbyForces`) (B:109-112) | I27 | S | Static, allocation-free helpers. |

### 17–18 Networking and Persistence

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P100 | Delete `ReplicaHealthFacade` + `ClientAttackDataFactory` (17 R1) | client per shot | S | CPU-neutral or better; behaviour check pending. |
| P101 | Capability flags replace client `TryGetFacade` checks (17 R2) | I26 | S | Removes a facade scan (`ClientCombatEventReceiver.cs:68-69`). |
| P102 | Generic `ReplicatedState<TSnapshot>` (17:146-150) | I36 | N | Snapshots reused; no boxing through interface constraints; keep 0.5 s diff and change-only sends; no extra `JsonUtility` calls. |
| P103 | Host sender replay fixes (17:312-320) | I36 | N | Swap buffers or a cursor, no `RemoveAt(0)`; same per-tick send set. |
| P104 | `ShotPoolStats` → Diagnostics (17 F16) | I8 | S | Dev counters. |
| P105 | Inject `BattleClock`, drop static `CurrentElapsed` (18 F6) | I27 | S | Field read on an injected instance; `BattleClock` keeps ticking before its readers. |
| P106 | One `Capture()`/`Restore()` for save **and** network (18 F7, 10:204, 14 F8) | I36 | R | Per-tick replication (`HostTickReplicator.cs:212`, keyframes 20 Hz, health on % change) would build save-shaped snapshots each tick. Alternative: share a per-feature field writer (struct), keep network's change-only cadence and its own buffers. |
| P107 | `ITelemetryCsv` with `Null` writer in release (18 F15) | — | S | Win (W8). |

### 19–21 UI, Menu, Audio

| # | Proposal | Unit | Verdict | Condition / reason |
|---|---|---|---|---|
| P108 | Battle-wide `UnitMiniMapMarks` replaces per-entity presenter (19 F12) | I30, I26 | N | Likely win. Keep the SlowTick spread (no O(N) pass every frame), dense list with swap-remove, indexed loops, vision checks at the same rate; verify `EntityAdded`/`EntityRemoved` on pooled respawn. |
| P109 | `MiniMapData`/`MiniMapModel`, `IUiClock`, tooltip fold, `ThreatNotifier` split, minimap renames (19) | — | S | Folding the tooltip presenter removes one tickable. |
| P110 | Render state → `Shared/Rendering`; outline/ion → `Platform/Graphics` (19:145) | I23 | S | Keep MPB reuse. |
| P111 | `HintService` kept whole (20:121) | — | S | No change. |
| P112 | Ambience fix: resolve facade in `Add` (21:227-232) | I14 | S | Moves one lookup to entity add. |
| P113 | `SuperWeaponFireService` per-shot `AudioSource` → `IWorldSfxService` (21:113) | I35 | S | Win if it uses the pooled sources. |
| P114 | Shared hostile-audibility rule (21 F8) | I14, I35 | N | Static, non-allocating; ambience keeps its 1 Hz mask. |
| P115 | `NextAlarmDelay()`, `UiSfxService`, `GraphicsUpscalerSupport` statics (21) | — | S | Not hot. |

## Free CPU wins (optional, separate)

Each is a behaviour-change wave of its own (rule: never bundle with moves). Measure before/after.

| # | Dead or wasted work | Evidence | Fix |
|---|---|---|---|
| W1 | Vision re-registered on every `CombatModifiers.Changed` | `ShipMoveComponent.cs:753-784` → `VisionService.cs:46-47` → `OwnedCircleSet.Register` linear `IndexOf` + snapshot invalidation (`:21-33`); also `SquadronFlightComponent` (15 F17) | Register once; refresh only when range changes. |
| W2 | Capture/reinforcement status canvases off since 2026-11-01, still updated | `CaptureSiteComponent.cs:58` collider ray per frame, `:68` `Camera.main`, `:73` `LateUpdate`, `:126,155-174` interpolated strings; `ReinforcementZoneComponent.cs:72,82-89` | Delete the dead updates (prefab edit). |
| W3 | Empty `RadarComponent.Tick` in player builds | `RadarComponent.cs:78-88` (body `#if`-gated, callback still dispatched per radar) | Register the tickable only in Editor/Development. |
| W4 | Radar scans on clients | Registered unconditionally (`SkirmishServiceRegistrations.cs:99`, 17:115-119) | Decision first: alarm audio needs `ContactAdded` (21:239-244). |
| W5 | Selection probe allocates a string per observer per notify | `SelectionService.cs:469` `"SelectionProbe.Notify." + GetType().Name`; also `:377-384`, `SelectionModel.cs:19-27` | Remove (investigation closed by `7d5ef526b`). |
| W6 | Audio polls `Time.timeScale` and writes `AudioListener.pause` every frame | `ShipSfxService:124,126,157,254-255`, `ShipAmbienceService.cs:86` | Pause event (P26). |
| W7 | LINQ on the per-damage path | `HealthModel.DamageHardPointOnly` (08:38) | Indexed loop. |
| W8 | Release logging/telemetry on tick paths | `[Squadrons]` log every 10 s (09:101); 5 release `Debug.Log` per AI purchase (B F10); deployment strings built with telemetry off (A F13); `EconomyService` + capture tick telemetry (13 F1, 14 F4); `NetworkStatsCollector` CSV every second (17 F15); `AutoPowerTelemetry` (11 F8) | `#if` gate or `Null` sink (P107). |
| W9 | Client writes `Time.timeScale` every `LateTick` | `ClientReplicationReceiver.cs:57` | Apply on change (P26). |
| W10 | Obstacle contacts rebuilt per `IsPositionClear`/`IsReachable` call inside AI loops | `ShipNavigationService.cs:504-535` → `BuildNavigationContacts` copies all map contacts; AI calls from 9 sites (06 F16) | Cache static contacts per map + hull span; measure first. |
| W11 | `EnemyBaseFogLift.Tick` calls `SetFogLifted` every frame | 15:91; `VisionService.cs:40-44` (HashSet add/remove) | Call on change. |
| W12 | `SpawnAreaOverlay` iterates `IReadOnlyList` with `foreach` | `SpawnAreaOverlay.cs:186` (boxed enumerator likely, not measured) | P86. |
| W13 | `FactionUiController.GetUnitClass` may load `ShipData` per sort key | 13:322 (not verified) | Cache per type if confirmed. |

## Guard rails

Apply whenever a change touches a unit in the inventory or its contract surface.

1. **Classify the wave.** Move/rename only, or behaviour change. Never both. Every N row above is at least a "move + condition" wave; P10, P11, P27, P63, P95, P96 are behaviour-sensitive.
2. **Diff these before commit:**
   - Job struct fields (name, type, order) and `[ReadOnly]`/`[WriteOnly]`/`NativeDisable*` attributes.
   - Every `Schedule`/`Run`/`Complete` site (grep `\.Schedule\w*\(|\.Complete\(\)|\.Run\(`): same phase, same handle owner, `Complete` before main-thread reads.
   - Allocator and disposal site of each Persistent buffer.
   - `[LifecycleOrder]` values and the battle-scope callback order dump (P6).
   - New `interface`, `event`, `Func<>`/lambda, `new List/Dictionary` or `foreach` over `IReadOnlyList` inside a per-frame/per-shot method.
3. **Burst check after a job type moves:** compile, then confirm the job still shows as Burst-compiled (Jobs → Burst → Inspector, or a Burst compile log). No asmdef boundary for job types without Burst/Collections/Mathematics references.
4. **Markers:** a rename changes `<FullName>.<Phase>()` markers. Record old → new names in the wave note so BattleAudit comparisons stay linked. Update BattleAudit reflection paths (`Tools/BattleAudit/README.md:125`).
5. **Run the related fixtures** (do not run the full suite unless asked):

| Unit | Fixtures (category) |
|---|---|
| I1–I5 | `CombatAttackCoordinatorDueTests`, `CombatAttackCoordinatorSelectionTests`, `OverkillTargetingTests`, `WeaponTargetSelectionJobTests`, `WeaponTargetSelectionDistanceParityTests`, `WeaponCandidateTests`, `TargetOriginCaptureTests` (Combat); `TargetSelectionCaptureTests` (in `Tests/Editor/Capture`, category not verified) |
| I6, I20 | `WeaponFacingSolverTests` (Combat); `ShipNavigationServiceTests` (facing refresh queue, Navigation) |
| I7, I8 | `BoltFlightSchedulingTests`, `BoltParticleSimulationTests`, `ShotEffectPoolLifecycleTests`, `BeamVisualsTests`, `PowerToMainBatteriesTests` |
| I9, I11, I28, I37 | `FighterPoseBatchTests`, `FighterHardPointTests`, `SquadronIconGroupingTests`, `BattleMarkerProjectionTests`, `SquadronOrderTimingTests` (Squadrons); `SelectionQueryTests` (BattleInput) |
| I10 | `ShieldSurfaceClipParityTests` |
| I12 | `RadarScanServiceTests`, `RadarDetectionParityTests` (Vision) |
| I13 | `FogVisibilityGridModelTests` (Vision) |
| I14, I35 | `ShipAmbienceJobTests`, `ShipSfxBudgetTests`, `SuperWeaponAudioTests` (Audio) |
| I15–I19 | `ShipNavMeshTests`, `ShipNavigationServiceTests`, `ShipSpacingCoordinatorTests`, `ShipSpacingJobTests`, `ShipTangentRouteBuilderTests`, `ShipTangentCapturedGeometryTests`, `NavigationOptimizationParityTests`, `ShipRouteTests` (Navigation); `ReinforcementSpawnRuleTests` (Economy); `ShipArchetypeRouteSweepTests` explicit, user request only |
| I22 | `DecorAsteroidBuilderTests`, `DecorAsteroidOcclusionTests` (Map) |
| I24, P6, P10, P11, P14 | `LifecycleContractTests`, `VContainerCompositionTests`, `PostTickLifecycleTests` (Core); `RealEntityCompositionTests` (Composition) |
| I27 | `EnemyDecisionSchedulingTests`, `EnemyUnitCommanderTests`, `EnemyStructurePlacementServiceTests` (EnemyAi) |
| I33 | `CaptureStrengthSamplerTests` (Capture) |
| I34 | `HardPointExplosionPoolTests` (Health) |

6. **User checks (agents do not run Play Mode):** same seed, same population, Development Player when possible.
   - `battle_audit.py csv` on two detailed battle CSVs (before/after) → workload columns (`TargetRequests`, `DueRecords`, `pool_*`).
   - `battle_audit.py profiler` on a 90-frame capture → compare `Battle.Combat.*`/`TargetBatch*`, `DueBatch*`, `Battle.Spacing.*`, `Battle.Navigation.*`, `Battle.Markers.*`, radar markers, `EnemyAI.Scheduler.Tick`, `SquadronPool.*`, and `<FullName>.Tick()` per system.
   - `battle_audit.py decoder allocations` for any wave that touched a per-frame path: GC bytes per frame must not rise.
   - `battle_audit.py hitches` for prewarm/startup waves (P7, P51, P66, P67).
   - In-game: dreadnought turn 3–5°/s (P33), fighter guns fire from current pose (P11, P14), no bolt pops at battle end (P14, P27).

## Coverage gaps

- **No production benchmark.** `Tests/Benchmarks` measures branch variants (`RadarDetectionIf/Select/TernaryJob`, `TargetFilter*Job`) on their own data types; it cannot detect a regression in production code.
- **No fixture names:** `OwnedCircleSet` (I32), `NativeArrayBuffer` (I21), `NavMeshReachabilityJob` (I17; maybe indirect via `ShipNavMeshTests`, not verified), `FogOfWarSystem` and `MiniMapFogMask` (composition only), `SquadronPool` prewarm (composition only), `ShipAmbienceService` change/mask logic (only budget + job tests; the `ApplyChanges` bug is untested), `SpawnAreaOverlay` reachability polling (only `ReinforcementInteractionTests`, scope not verified), `DecorAsteroidRenderer` draw path, `EnemyStrategicContextBuilder` delegate/lending contract.
- **No test pins** the battle-scope order of order-0 tickables (P6) or the PostTick order between SFX and the two batches (P11).
- Several tests read private fields by reflection (`_mainIsOrdered`, `_candidate*`, `_targetSelection`, `UpdateOrder`): they break under P47 and P63 before any behaviour changes.

## Not verified

- Actual facade registration order per entity type (P21, P23).
- Whether `ShipSfxService` reads fighter transforms in the same frame as `FighterPoseBatch.PostTick` (P11); whether ambience's write-mode transform job (`ShipAmbienceService.cs:168`) causes a fence wait on next frame's ship moves.
- `IPlayerRegistry` per-frame callers (P22).
- `MiniMapUnitMarkerPresenter` SlowTick spread size and the replacement's cost (P108).
- Measured cost of any proposal: none was profiled in this pass (no Play Mode, no profiler).
- Burst "compiled" state after moves: reasoning from attributes and the absence of asmdefs, not a Burst inspector run.
- `JOB-07` invariants for the three `NativeDisableParallelForRestriction` uses: source has them, no written invariant was checked in this pass.
- Vault module line numbers come from the extraction pass; spot-checked, not all reread.

## Files

- Inventory: [[TODOs/Refactoring/Clean_Architecture_Review/Q7_CPU_Hot_Path_Protection - Inventory]].
- Rules: [[Rules/UNITY_JOBS_AND_THREADING_RULES]], [[Rules/BATTLE_PERFORMANCE_GUIDELINES]], [[Architecture/VCONTAINER_LIFECYCLE]].
- Key sources: `Components/Weapon/{CombatAttackCoordinator,TargetSelectionBatch,TargetSelectionCapture,WeaponComponent}.cs`, `Services/Radar/RadarScanService.cs`, `Entities/FogOfWar/FogVisibilityGridModel.cs`, `Services/ShipNavigation/{ShipNavigationService,ShipNavMesh}.cs`, `Services/Audio/ShipAmbienceService.cs`, `Components/ViewComponents/{Weapon/BoltFlightBatch,Squadron/FighterPoseBatch}.cs`, `Services/VContainer/Lifecycle/{LifecycleOrders,OrderedLifecycleCoordinator}.cs`, `Services/OwnedAreas/OwnedCircleSet.cs`.
