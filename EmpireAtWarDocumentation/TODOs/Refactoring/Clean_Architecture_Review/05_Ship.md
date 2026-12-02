---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 05 Ship — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only (2026-12-02); follows `Phase 4 — review procedure`, `User decisions (2026-12-02)`, `Decisions after batch 1`. Builds on [[TODOs/Refactoring/Clean_Architecture_Review/03_Entity_Core - Facade Audit]] and [[TODOs/Refactoring/Clean_Architecture_Review/02_Composition]].

## Scope

- `Entities/Ship` (Abilities, Data, EntityFacades, Orders, StateMachine), `Components/Ship` (Audio, Cloak, EngineGlow, Movement, Selection, WeaponPowerBeacons), `Services/Ship`, `Services/ShipSpawning`, `Entities/SpawnArea`.
- Measured: **83 files / 8,910 lines** (Entities/Ship 34 / 4,097; Components/Ship 33 / 3,381; Services/Ship 2 / 89; ShipSpawning 11 / 943; SpawnArea 3 / 400). All read in full.
- Navigation internals → plan 06; only the Ship side of those contracts is checked here.

## First-pass leads (verdicts)

- **Confirmed + Changed** — `Ship` (331 lines, ns `EmpireAtWar.Ship`) is the mediator. `Construct` takes **22 parameters**: 4 shared services (`ILayerService`, `IUnitExplosionService`, `IUnitWreckService`, `IShipService`) and 2 `ContainerLocal<>` (not 3 services + 1).
- **Confirmed** — big files: `ShipMoveComponent` 786, `ShipOrderRunner` 704, `AttackTargetState` 509, `ShipMovementTweenPlayer` 509, `AttackMoveState` 422.
- **Changed** — states are plain C# (`IBaseState`, no MonoBehaviour) and depend only on interfaces + `IEntity` facades. Unity types used: `Vector3`, `Quaternion`, `Transform` (allowed, C10). Real problem: static `Time.time` (AttackMove 8, Idle 5, Guard 4, ThreatSense 2 uses) and `UnityEngine.Random` (AttackMove, Idle) → timing is not driven by `Tick(deltaTime)`; tests cannot advance search intervals deterministically.
- **Confirmed + Changed** — cycle `Entities/Ship` ↔ `Services/ShipAbilities`: Abilities → Ship = 10 files, **all** through `ShipAbilitySlot`/`ShipAbilityState` (8) and `ICompositeBeamFacade` (2). Ship → Abilities = 8 files (`ShipAbilityId`, `ShipAbilityService`, `ShipAbilityCatalog`, `ShipAbilityDefinition`, `IShipAbility`, `ShipAbilityRange`, `AutoPowerRole`). Moving 3 types breaks it (Proposal).
- **Confirmed** — `Components/Ship/Audio` names `Services/Audio`: `IShipSfxService`, `ShipSfxData`, `ShipVoiceSet`, `ShipUnitAudioProfile`, `ShipAbilityAudioProfile`, `ShipSfxHandle`.
- **Refuted** — "`ShipSpawning` owns a type `Hull` used by Health, Weapon, Enemy AI, BaseEntity". `Hull` is a `private readonly struct` nested in `ShipSpawnClearance` (cached collider bounds + height per `ShipType`). The scan matched properties `HealthModel.Hull`, `ShipData.Hull`.
- **Confirmed** — `ShipType` lives in `Entities/Faction/Model` (ns `EmpireAtWar.Models.Factions`); 83 prod files in 20 folders (Faction 9, Saves 8, ShipUi 8, ShipSpawning 7, Enemy 7, Ship 6, Components/Ship 4).
- **Confirmed** — `IShipEntity` declared in `Ship.cs`; 13 prod files use it (Enemy AI 8, Capture, Victory, Analytics, ShipService).
- **Confirmed** — "only `ShipOrderRunner` changes ship state": all 13 `SetState` calls are in `ShipOrderRunner`; `ShipStateMachine` has no other user. States report `IsComplete` only.

## Inventory

Verdict: K keep, R rename, M move, S split, D delete. Consumers = prod files outside the declaring file (Grep whole-word; overloads checked with Serena).

### Entities/Ship (root, Data, Facades, Abilities)

| Type | Kind | Lines | Purpose | Consumers | Verdict → target |
|---|---|---|---|---|---|
| `Ship` | Mono entity | 331 | mediator: wiring, death sequence, roster add/remove, engine-loss rule, radar→base target | factory, 5 `OnRelease` users | K, slim (F3, F4) → `Battle/Entities/Ship` |
| `IShipEntity` | interface (in `Ship.cs`) | 9 | roster entry: owner, position, radius, speed, id, order | 13 (Enemy 8) | K, own file |
| `ShipInstaller` | installer | 129 | registers 40+ types, feature gates by data | factory | K (composition data, C2) |
| `ShipFactory` | factory | 51 | load `ShipData` + prefab `"<ShipType>ShipView"`, build scope | 8 (Reinforcement 2, Cheats, BattleService, EnemyFaction, composition) | K (plan 02 `EntityScopeSpawner`) |
| `ShipData` + `IShipData` | SO + iface (one file) | 109 | all ship tuning; implements 5 data interfaces | `ShipData` 18 prod / 45 tests / 13 Editor | K; `IShipData` own file |
| `ShipsData` | SO | 18 | `ShipType` → Addressable GUID | 15 | K → `Ship/Data` |
| `ShipHeightTier`, `ShipHeightTiersData` | enum + SO | 14 + 41 | height per tier | 3 / 2 | K → `Ship/Data` |
| `ShieldRegenTier`, `ShipShieldRegenTiersData` | enum + SO | 13 + 37 | shield regen per tier | 3 / 2 | K → `Ship/Data` |
| `ShipOrderFacade` | facade impl | 87 | 16 facade interfaces → `ShipOrderRunner` | registered only | K; drop `MoveTo(Vector2)` |
| `ShipSaveFacade` | facade impl | 53 | `IUnitSaveFacade` | registered only | K (persistence hook) |
| `ShipTooltipFacade` | facade impl | 33 | `IEntityTooltipFacade` | registered only | K |
| `ShipVisionFootprint` | facade impl | 66 | `IVisionFootprintFacade` | registered; 8 tests | R `ShipVisionFootprintFacade` (audit) |
| `ShipDestroyFacade` | facade impl | 20 | `IEntityDestroyFacade` → `HealthModel.Kill` | registered | K |
| `ShipCombatObserverFacade` | facade impl | 42 | `IUnitCombatObserverFacade` | Ship + **SquadronInstaller** | R `UnitCombatObserverFacade`, M → `Battle/Combat` (audit) |
| `ShipAbilityFacade` | facade impl | 51 | `IShipAbilityFacade`, builds slots | registered | K beside entity (like `SquadronAbilityFacade`) |
| `ShipAbilitySlot` | class | 105 | ability state machine data; `internal` setters driven by `ShipAbilityService` | 31 (ShipAbilities 7, ShipUi 7, Networking 3, Squadron 2) | M → `Battle/Abilities` (F5) |
| `ShipAbilityState` | enum | 9 | Ready/Active/Recovering | 20 | M → `Battle/Abilities` |
| `ShipAutoPowerFacade` | facade impl | 61 | auto-power eligibility + shield revision | registered | M → `Battle/Abilities` (auto power owns it) |
| `ICompositeBeamFacade` | facade | 10 | beam muzzle | ShipAbilities 2 | M → `Battle/Abilities` |
| `CompositeBeamFacade` | facade impl | 15 | reads `Ship.CompositeBeamMuzzle` via **concrete `Ship`** | registered | K in Ship; take `Transform` from installer (F9) |

### Entities/Ship/Orders + StateMachine

| Type | Lines | Purpose | Depends on | Verdict |
|---|---|---|---|---|
| `ShipOrderRunner` | 704 | order API, order→state, completion, pace membership, kill replacement, ability facing, replica orders, telemetry | `IShipMovement`, `IWeaponComponent`, `IRadarComponent`, `ICameraService`, concrete `ShipAbilityService`, `IShipAbilityFacade`, `ITeamContacts`, `IFocusFireClaim`, `UnitOrderModel`, 7 states, `ShipOrderTelemetrySource` (Services/Enemy) | S (F1) |
| `ShipStateMachine` | 36 | holds current state, profiler marker | `IBaseState` | K |
| `AttackTargetState` | 509 | attack order: hold/approach, hardpoint approach, artillery, stall retry | `IShipMovement`, `IWeaponComponent`, `IAttackDataFactory`, `IFocusFireClaim`, optional `IArtilleryCapability` | K; dedupe stall bearing (F7) |
| `AttackMoveState` | 422 | attack-move slot, stop-short, close-in, transit G6 | movement, weapon, radar, `IShipThreatSense`, `AttackMoveEngagement` | K; tick clock (F6) |
| `GuardState` | 215 | follow friendly, fight within leash | + `UnitOrderSettings` | K; share hold-or-pursue (F7) |
| `HuntState` | 147 | map-wide hunt via vision | + `IEntityLocator`, `IPlayerRelations`, `IVisionService` | K |
| `IdleState` | 148 | no move; pick + face threat in reach | movement, weapon, radar, threats, focus fire | K (user rule kept: only `Stop` on enter, `LookAtTarget` after dwell) |
| `NavigateState` | 48 | move to point | movement | K |
| `AbilityApproachState` | 81 | approach ability range | movement, `ShipAbilityRange` | K |
| `ShipEngagement` | 353 | static targeting/reach rules shared by states, runner, telemetry | weapon, movement, facades | K; becomes the shared-rule home (F7) |
| `IShipThreatSense` + `ShipThreatSense` | 31 + 74 | damage clock, attacker checks, team hostiles | `IHealthDamageFacade`, locator, `ITeamContacts`, `StructureKind` (Services/Saves) | K (2 impls incl. `FakeShipThreats`) |
| `ShipFacingDwell` | 34 | 2 s facing dwell from ticks | — | K (model for F6) |

### Components/Ship

| Type | Kind | Lines | Consumers | Verdict → target |
|---|---|---|---|---|
| `ShipMoveComponent` | `MonoComponent<ShipMoveModel>` | 786 | Ship, glow sync, navigation (agent), networking facades | S (F2) → `Ship/Movement` |
| `ShipMoveModel` | `Model`, pure | 130 | 5 prod / 6 tests | K; absorb engine-loss rule (F3); drop `[Serializable]` |
| `IShipMoveComponent` | iface | 27 | Ship, glow sync, `EntityFeatureBindings` | K (AGENTS reference) — C6 open question |
| `IShipMovement` | iface | 39 | 13 (states 10) + 4 test fakes | K |
| `IShipMoveData` | iface | 16 | 4 | K; add `MinMoveCoefficient` |
| `IShipMovementDiagnostics` | iface | 18 | runner via `is` cast, telemetry | K dev-only; inject instead of cast (F11) |
| `MovementPhase`, `ShipSpawnPose` | enum, class | 9, 29 | 7, 5 | K |
| `ShipMovementTweenPlayer` | internal class | 509 | ShipMoveComponent; 4 tests | R `ShipMotion`; S/D old arc mode (F2) |
| `ShipPursuitFollower` | internal, plain | 217 | player; tests | K |
| `ShipEnginePlumes` | internal | 50 | component | K |
| `ShipRoute`, `ShipRoutePiece`, `ShipRouteSpeedProfile`, `ShipRotationKinematics` | plain | 82, 48, 199, 118 | **ShipNavigation 1–5 each** | M → `Battle/Navigation` (plan 06 confirms) |
| `ShipAvoidancePlanner` | static | 209 | ShipNavigation 2, **UnitOrders 2**, component 1 | M → `Battle/Navigation` |
| `AudioShipComponent` | Mono | 164 | Ship | K; self-tick, push cooldowns to service (F8) → `Ship/Audio` |
| `AudioDialogShipComponent` | Mono | 81 | Ship, Squadron (iface) | K → `Ship/Audio` |
| `IAudioShipComponent`, `IAudioDialogShipComponent` | iface | 32, 16 | 1 / 2 | K (dialog used by Squadron); `IAudioShipComponent` C6 candidate |
| `IShipEngineAudioObserver` | iface | 10 | impl `ShipMoveModel` | R `IShipMoveModelObserver`, M → Movement (F8) |
| `ShipEngineAudioState`, `ShipShieldAudioState` | plain | 33, 43 | audio comp; tests | K |
| `CloakComponent` | Mono | 60 | installer | K → `Ship/Visuals` |
| `ShipEngineGlowComponent`, `IShipEngineGlowComponent`, `ShipEngineGlowSync`, `EngineGlowUserValue`, `EngineGlowState`, `EngineGlowRenderer` | Mono + plain | 73, 14, 66, 46, 10, 26 | installer, `EntityFeatureBindings`; 5 tests | K → `Ship/Visuals/EngineGlow`; drop unused `using EmpireAtWar.Ship` |
| `WeaponPowerBeaconComponent` | Mono | 82 | installer | K → `Ship/Visuals` |
| `ShipBattleMarker`, `ShipHullObstacle` | plain (HUD) | 80, 59 | installer | M → `Ui/Hud` battle markers (plan 19), registered by `ShipInstaller` |

### Services/Ship, Services/ShipSpawning, Entities/SpawnArea

| Type | Lines | Purpose / consumers | Verdict → target |
|---|---|---|---|
| `IShipService` + `ShipService` (one file) | 63 | ship roster + `AddShipStrength` (capture rule) | K roster → `Battle/Entities/Ship`; split file; move `AddShipStrength` into `CaptureStrengthSampler` (only caller); drop `IService`/`Service` bases |
| `ShipFacingSolveScheduler` | 26 | per-frame budget for facing solves (8/frame, 1 ms) | M → `Ship/Movement` (internal) |
| `IShipSpawnClearance` + `ShipSpawnClearance` | 26 + 170 | hull-vs-collider + landing reservations; grid block for overlay; consumers 9 (Map 2, Reinforcement, BattleService, Ship) + concrete use in installer, `ShipHullObstacle`, overlay | K → `Ship/Spawning`; expose `GetLocalHullBounds` on interface |
| `ShipHullFootprint` | 63 | rotated box overlap | K → `Ship/Spawning` |
| `IShipSpawnReachability` + `ShipSpawnReachability` | 19 + 94 | flyable-to-station check | K → `Ship/Spawning`; dedupe nav profile (F10) |
| `IShipSpawnPoints` + `ShipSpawnPoints` | 52 + 350 | 11 methods; callers: `EnemyFactionController` (9 methods), `CheatService` (1), `EnemyStrategicContextBuilder` (`GetHullRadius`) | S (F12) |
| `ForwardSpawnRing`, `ForwardSpawnAttempt` | 67, 13 | AI forward arrival ring | M with the AI part (F12) |
| `IEdgeSpawnPoints` + `EdgeSpawnPoints` | 15 + 74 | survival edge spawns (`SurvivalWaveDirector`) | M → `Battle/Flow` survival (plan 04) |
| `ISpawnAreaOverlay` + `SpawnAreaOverlay` | 19 + 251 | reinforcement placement texture overlay (Mono on `SkirmishScope`) | M → reinforcement placement HUD (main-plan open point: `Ui/Hud` vs beside Economy) |
| `SpawnAreaGridModel` | 130 | pure raster of the spawn rule; written by overlay + `ShipSpawnClearance` | M → `Ship/Spawning` (both writers depend on it) |

## Entity construction flow

1. Caller → `PlayerFactoryLookup` → player's `ShipFactory.Create(owner, shipType, position[, rotation | entityId + pose])`.
2. `ShipFactory` loads `ShipData` (`ShipsData.GetShipDataPath`), resolves unit faction (`FactionCatalog.GetShipFaction`), loads prefab `"<ShipType>ShipView"` → `BaseFactory.Spawn`.
3. `BaseFactory.Spawn`: inactive staging → `Instantiate` → `CreateChild<EntityLifetimeScope>` → `ShipInstaller.Install` → `RegisterLifecycle()` → ownership register → `Build()` → activate. Failure → dispose, unregister, destroy, rethrow.
4. `DynamicEntityInstaller.Install`: instances `PlayerId`, `long` id, start `Vector3`, view `Transform` (keyed `ViewTransform`), the `Ship` component → `InstallFeatures` → `EntityInstaller.Register` (entity, transform facade, `ViewEntity`, minimap marker) → `Bindings.Injectables`.
5. `ShipInstaller.InstallFeatures` (order): `ShipType`, pose, `ShipData` as 5 interfaces → vision footprint → selection → marquee hull (HeavyCruiser+) → highlight → combat modifiers → health → hull damage → radar → weapons (+ configure artillery/faction on each weapon **during registration**) → muzzle blasts → fog (hostile viewers) → hull obstacle → battle marker (data flag) → `ShipMoveModel` + move component → engine glow → hangar (bays > 0) → `ShipSfxHandle` + audio → dialog (local owner) → orders (state machine, threat sense, focus fire, 7 states, `UnitOrderModel`, runner, telemetry source) → ability facade → gravity well (Interdict) → cloak (friendly + Cloak) → beacons (prefab binding + power ability) → auto power → composite beam → order/combat/destroy/tooltip/save/unit-type facades.
6. `Ship.Construct` (`[Inject]`) assigns 22 dependencies; builds `EntityComponentLifecycle` from `ContainerLocal<IReadOnlyList<IMonoComponent>>`.
7. `Ship.Initialize`: audio init with ability slots; 13 subscriptions (10 feed audio; engine hardpoints → move coefficient; radar `ItemAdded` → weapon base target + alarm; selection → move line + dialog; replica order → dialog) → `_orders.Start()` (Idle) → `ShipService.Add` → first audio update.
8. `Ship.Tick`: `_orders.Tick(Time.deltaTime)` → `_audioShipComponent.UpdateAudio()`.
9. `Ship.Release(playDeathEffects)`: guard → runner release → `EntityComponentLifecycle.Release()` → unsubscribe → dead layer → `ShipService.Remove` → (death only) `OnRelease(ShipType)`, explosion, wreck, `IEntityScopeRelease.Destroy(delay)`. Triggers: `OnDestroy` (death) or `LateDispose` (scope teardown, no effects).

### `Ship` dependencies classified

| Class | Dependencies |
|---|---|
| Own component interfaces (7) | `IHealthComponent`, `IShipMoveComponent`, `IRadarComponent`, `IWeaponComponent`, `IAudioShipComponent`, `IAudioDialogShipComponent` list, `IUnitRenderStateComponent` |
| Sibling events / observers (4) | `IHealthAudioEvents`, `ISelectionModelObserver`, `IWeaponFireEvents`, `IShipAbilityFacade` (**a facade, used only to read own `Slots`**) |
| Own plain objects / values (6) | `ShipOrderRunner`, `IShipData`, `ShipType`, `long` id, `PlayerId`, `IEntityScopeRelease` (D2-inverted scope handle) |
| Shared battle services (4) | `ILayerService`, `IUnitExplosionService`, `IUnitWreckService`, `IShipService` |
| Container plumbing (2) | `ContainerLocal<IReadOnlyList<IAudioDialogShipComponent>>`, `ContainerLocal<IReadOnlyList<IMonoComponent>>` |

### Check against AGENTS "Entity Components"

| Step | Ship status | Deviation |
|---|---|---|
| 1 Data | `ShipData` exposes `IShipData`, `IShipMoveData`, `IRadarData`, `IHangarData`, `IHealthData` | `IShipData` in `ShipData.cs` (one-type-per-file) |
| 2 Model | `ShipMoveModel` pure | implements audio-owned `IShipEngineAudioObserver` (Movement → Audio); `[Serializable]` unused |
| 3 Component | `ShipMoveComponent` follows Construct/Initialize/Tick/Release | `AudioShipComponent` is **ticked by `Ship`** (`SynchronizeComponents`) instead of its own `Tick`; `AudioShipComponent.OnDisable → Release` runs outside `EntityComponentLifecycle` |
| 4 Registration | own `EntityBindings` fields, conditional features | weapons configured imperatively inside `InstallFeatures` (`ConfigureArtillery`, `ConfigureUnitFaction`) — logic in composition |
| 5 Mediator | wires in `Initialize`, unwires in `Release` | holds 2 rules (engine-loss `Mathf.Lerp`, radar enemy → `AttackData` base target); reads own slots through `IShipAbilityFacade`; `IController` marker + `Id` override (dead, batch-1 decision) |
| 6 From outside | `CompositeBeamFacade(Ship)` takes the **concrete entity** | facade should get the `Transform` |

## Contracts

| Contract | Owner side / consumers | Both-side check | Verdict |
|---|---|---|---|
| `IShipMovement` | Ship; states, runner, facades, telemetry (13) | narrow behaviour API; fakes in 4 tests | K |
| `IShipMoveComponent : IComponent, IShipMovement` | Ship, `ShipEngineGlowSync`, `EntityFeatureBindings` | events + `ApplyMoveCoefficient`, `HandleSelection` | K; drop `IComponent` |
| `IShipSpacingAgent`, `IShipPlanRequester` | owned by Navigation, impl `ShipMoveComponent` | D2-correct plugin | K (plan 06) |
| `ShipRoute*`, `ShipRotationKinematics`, `ShipAvoidancePlanner` | declared in Ship, used by Navigation + UnitOrders | wrong owner: Navigation produces routes, Ship consumes | M → Navigation |
| `IShipService` / `IShipEntity` | Ship; Enemy 8, Capture 2, Victory, Analytics, TacticalMarkers, ReinforcementZones | `IShipEntity` duplicates `IEntity` + 3 facades (position, radius, order) but is alloc-free for AI loops | K; open question 3 |
| `ShipFactory` (concrete, returns `Ship`) | 8 | callers subscribe `Ship.OnRelease` (Enemy, Cheats) → depend on concrete entity | K; open question 5 |
| `IShipSpawnClearance` | Ship; Map, Reinforcement, BattleService | 3 callers use concrete `ShipSpawnClearance` for `GetLocalHullBounds`/`BlockObstructedCells` | K; widen interface |
| `IShipSpawnPoints` | AI (9 methods), Cheats (1) | 6 methods take `Services.Enemy.PlacementThreatSnapshot` → battle interface names EnemyAi (D1) | S (F12) |
| `IShipSfxService` + audio data | Platform/Audio; ship audio comps | component pre-gates cooldowns (alarm, hardpoint 1 s, shield) and selection | F8 |
| `ShipOrderTelemetry`, `ShipOrderTelemetrySource` | declared in `Services/Enemy`; used by runner + installer + 4 AI files | Ship → EnemyAi edge for dev telemetry | M → `Ship/Orders/Telemetry` |
| Ship facades (audit) | — | agree with audit owners; `ShipOrderFacade` implements 16 facades of Orders, Navigation, Abilities | K one adapter per entity |
| `IMoveFacade.MoveTo(Vector2 screenPosition)` | Ship + Squadron impls | **Serena: 0 callers** of `IMoveFacade/MoveTo[0]`; only forwarders | D → removes `ICameraService` from runner |

## Findings

| # | Rule | File | Evidence |
|---|---|---|---|
| F1 | S1, AGENTS 200-line check | `Entities/Ship/Orders/ShipOrderRunner.cs` | 704 lines, 6 jobs: orders/state (core), pace membership (`JoinPace`…`SamplePaceGeometry`, ~110 lines), kill replacement (`FindReplacement`, `GetFightApproach`, ~70), ability facing/approach (~50), replica order (~20), dev telemetry (~80 under `#if`); 22 ctor params incl. concrete `ShipAbilityService` |
| F2 | S1 | `Components/Ship/Movement/ShipMoveComponent.cs`, `ShipMovementTweenPlayer.cs` | component = transform + plan queue + repath throttle + settle acceptance + facing solve (stern hysteresis, scheduler) + 3 telemetry strings. Player runs **two motion modes**: `usePursuitFollower` (default `true`, field not serialized in any prefab → all ships use pursuit) and the old arc-tracking path (~150 lines), which only tests exercise (ctor default `usePursuit = false`) |
| F3 | AGENTS Entity Components step 5 | `Entities/Ship/Ship.cs:316–329, 289–306` | engine-loss speed rule (`Lerp(1, MinMoveCoefficient, destroyed/total)`) and radar → base-target rule live in the mediator |
| F4 | AGENTS step 3 | `Ship.cs:188–207, 308–314` | Ship ticks `AudioShipComponent.UpdateAudio()`; 10 of 13 `Initialize` subscriptions only route events to audio |
| F5 | C4 ADP | `Entities/Ship/Abilities/ShipAbilitySlot.cs`, `ShipAbilityState.cs`, `ICompositeBeamFacade.cs` | ability-owned types declared in Ship; `ShipAbilityService` drives `internal` slot setters → cycle Ship ↔ ShipAbilities |
| F6 | D7 | `AttackMoveState`, `IdleState`, `GuardState`, `ShipThreatSense` | `Time.time` (19 uses) and `UnityEngine.Random` for search phases; `ShipFacingDwell` already shows the tick-driven alternative |
| F7 | A3 vs A4 (duplicated rules) | states | stall-bearing formula 3× in `AttackTargetState` (375, 446, 471) with **different sign/phase**; hold-or-pursue block identical in `GuardState:558–569` and `HuntState:82–92`; radar + team-vision threat search near-identical in `IdleState.FindThreat` / `GuardState.FindTarget`; fire-range point identical in `ShipOrderRunner.GetFightApproach` and `AttackMoveState.CloseIn`; `PicksStrikecraft` computed in both `ShipThreatSense` and `ShipAbilityFacade` |
| F8 | user rule (SFX service decides), S1 | `Components/Ship/Audio/AudioShipComponent.cs:203–232` | component owns play/refuse cooldowns: alarm (`_alarmReadyAt`), hardpoint lost (literal `1f`), local-owner check for restore; `ShipMoveModel : IShipEngineAudioObserver` makes Movement depend on Audio |
| F9 | D1/S5 (concrete entity) | `CompositeBeamFacade.cs` | ctor takes `EmpireAtWar.Ship.Ship` to read one serialized `Transform` |
| F10 | A3 duplication | `ShipSpawnReachability.Profile`, `ShipMoveComponent.NavigationRadius/NavigationHullSpan`; `IShipSpawnPoints.GetHullRadius` = `IShipSpawnClearance.GetPlanarRadius` | same formula in two places ("Same clearance … ShipMoveComponent plans with" comment) |
| F11 | S3 (type check) | `ShipOrderRunner.cs:168,173,179`; `ShipEngagement.cs:215,241` | `_movement is IShipMovementDiagnostics`; `weapon is IArtilleryCapability` special-case in reach rules |
| F12 | D1, S4, dead code | `Services/ShipSpawning/IShipSpawnPoints.cs` | 11 methods; 6 take `Services.Enemy.PlacementThreatSnapshot`; `TryGetDefenseSpawnPosition`, `TryGetBestDefenseSpawnPosition` have **0 prod callers** (only test fakes implement them) |
| F13 | D1 (Battle → EnemyAi) | `ShipInstaller.cs:352`, `ShipOrderRunner.cs:14` | `using EmpireAtWar.Services.Enemy` for `ShipOrderTelemetrySource` / `ShipOrderTelemetry` |
| F14 | D1 (Battle → Ui) | `Components/Ship/Selection/ShipBattleMarker.cs`, `ShipHullObstacle.cs` | HUD marker classes (`IBattleMarkerLayer`, `Components.Squadrons.Icon`) in ship components; use `HUD_PRESENTERS_INITIALIZE` order |
| F15 | dead code | `IMoveFacade.MoveTo(Vector2)` + `ShipOrderRunner.MoveTo(Vector2)` | Serena 0 callers; only reason for `ICameraService` in the runner |
| F16 | dead base types (batch-1 decision) | `Ship : IController` + `Id`; `IShipMoveComponent`, `IAudioShipComponent`, `IAudioDialogShipComponent : IComponent`; `AudioShipComponent.Id`, `AudioDialogShipComponent.Id`; `IShipService : IService`, `ShipService : Service` | delete with plan 01 wave |
| F17 | one type per file | `Ship.cs` (`IShipEntity`), `ShipData.cs` (`IShipData`), `ShipService.cs` (`IShipService`) | split |
| F18 | F7 namespace | `EmpireAtWar.Ship` (Ship, installer, factory), `EmpireAtWar.Services.Ships` (folder `Services/Ship`), `EmpireAtWar.Views.SpawnArea`, `EmpireAtWar.Models.SpawnArea` | namespace ≠ folder; `ShipEntity = EmpireAtWar.Ship.Ship` alias already needed |
| F19 | C2 (VContainer in pure C#) | `ShipAbilityFacade`, `ShipSaveFacade`, `ShipBattleMarker`, `ShipHullObstacle` (`[Key(ViewTransform)]`); `ShipFactory` (`LifetimeScope`); `Ship` (`ContainerLocal`) | covered by plan 02 fixes; no new decision here |
| F20 | naming | `ShipMovementTweenPlayer` | DOTween only for the hyperspace jump; class is the per-frame motion integrator + route line |
| F21 | naming / smell (Likely, not verified) | `ShipMoveComponent.UpdateRouteSpeed:780–784` | re-registers vision on every `CombatModifiers.Changed`; probably for radar-range modifiers, but the method name hides it |
| F22 | `Ship.OnRelease` contract | `Ship.cs:80,240` | fires only on death with an active GameObject, not on scope dispose; name says "release" |

## SRP + Common Closure (C8)

| Group | Recent changes (git, since 2026-11-24) | One group per change? | One actor? |
|---|---|---|---|
| `Ship` + `ShipInstaller` + `ShipFactory` | beacons, cloak, focus fire, engine glow, muzzle blasts, explosion VFX, hull scorch | Installer: yes, every unit feature adds a line (expected for composition). `Ship.cs` itself: VFX/explosion, AI idle pursuit, auto power | Installer = composition (fine). `Ship.cs` mixes audio routing, death VFX, movement rule, combat rule → F3/F4 |
| Order runner + states + `ShipEngagement` | `7b22a72e0`, `32ac06ec3`, `b73a68332`, `7a1e6e67e`, `a18cdc906`, `c69f192de`, `8ad5155b3` | **No**: every behaviour commit also touched `Components/Ship/Movement` (5/5), often `Services/ShipNavigation` (3/5) and `BaseEntity/Orders` (4/5) | Yes: "ship combat behaviour" (player experience of fights; AI tuning rides along) → one feature folder `Battle/Entities/Ship` holding orders + movement is right (A3) |
| Move component + helpers | same commits + `8d9fd5174` speed telemetry, `0c0343377` glow | with orders/navigation | Mostly one (ship motion); facing solve is combat-facing, telemetry is diagnostics |
| Audio components | `0e6c4362f`, `859bf2dc6`, `6687e4771` | Yes, plus `Services/Audio` each time | One (audio design) |
| Engine glow | `0c0343377`, `c82ead202`, `be4a303d7` | Yes (+ `EntityFeatureBindings`) | One (visuals) |
| `Services/ShipSpawning` | AI rounds 5, 6, 10, reinforcement previews | Mostly with `Services/Enemy` | Two: AI spawn placement vs hull clearance used by reinforcement/map → F12 split |

## Proposal

### Target folders and namespaces

| Target folder | Namespace | Types |
|---|---|---|
| `Battle/Entities/Ship` | `EmpireAtWar.Battle.Entities.Ship` | `Ship`, `IShipEntity`, `ShipInstaller`, `ShipFactory`, `IShipService`, `ShipService` |
| `Battle/Entities/Ship/Data` | same | `ShipData`, `IShipData`, `ShipsData`, height + regen tiers (4) |
| `Battle/Entities/Ship/Facades` | same | `ShipOrderFacade`, `ShipSaveFacade`, `ShipTooltipFacade`, `ShipVisionFootprintFacade`, `ShipDestroyFacade`, `ShipAbilityFacade`, `CompositeBeamFacade` |
| `Battle/Entities/Ship/Orders` (+ `States/`) | same | `ShipOrderRunner`, new `ShipOrderPace`, `ShipStateMachine`, 7 states, `ShipEngagement`, `IShipThreatSense`, `ShipThreatSense`, `ShipFacingDwell`, `ShipOrderTelemetry`, `ShipOrderTelemetrySource` (from `Services/Enemy`) |
| `Battle/Entities/Ship/Movement` | same | `ShipMoveComponent`, `ShipMoveModel`, `IShipMoveComponent`, `IShipMovement`, `IShipMoveData`, `IShipMoveModelObserver`, `IShipMovementDiagnostics`, `MovementPhase`, `ShipSpawnPose`, `ShipMotion`, `ShipPursuitFollower`, `ShipEnginePlumes`, new `ShipFacingSolver`, `ShipFacingSolveScheduler` |
| `Battle/Entities/Ship/Audio` | same | `AudioShipComponent`, `AudioDialogShipComponent`, 2 ifaces, `ShipEngineAudioState`, `ShipShieldAudioState` |
| `Battle/Entities/Ship/Visuals` | same | `CloakComponent`, `WeaponPowerBeaconComponent`, engine glow (6) |
| `Battle/Entities/Ship/Spawning` | same | `IShipSpawnClearance`, `ShipSpawnClearance`, `ShipHullFootprint`, `IShipSpawnReachability`, `ShipSpawnReachability`, `SpawnAreaGridModel`, `IShipSpawnPoints` + `ShipSpawnPoints` (zone-based part) |
| `Battle/Entities/Shared` | per plan 03 | `ShipType` (beside `UnitTypeId`, which needs it) |
| `Battle/Navigation` (plan 06) | per plan 06 | `ShipRoute`, `ShipRoutePiece`, `ShipRouteSpeedProfile`, `ShipRotationKinematics`, `ShipAvoidancePlanner` |
| `Battle/Abilities` (plan 11) | per plan 11 | `ShipAbilitySlot`, `ShipAbilityState`, `ICompositeBeamFacade`, `ShipAutoPowerFacade` |
| `Battle/Combat` (plan 07) | per plan 07 | `UnitCombatObserverFacade` |
| `Battle/EnemyAi` (plan 16) | per plan 16 | `AiDefenseSpawnPoints` (Rear, Wide, NearUnits), `ForwardSpawnRing`, `ForwardSpawnAttempt` |
| `Battle/Flow` (plan 04) | per plan 04 | `IEdgeSpawnPoints`, `EdgeSpawnPoints` |
| `Battle/Map` capture (plan 14) | per plan 14 | ship weight in `CaptureStrengthSampler` (ex `IShipService.AddShipStrength`) |
| `Ui/Hud` (plan 19) | per plan 19 | `ShipBattleMarker`, `ShipHullObstacle`; `SpawnAreaOverlay` + `ISpawnAreaOverlay` unless synthesis puts feature HUD beside Economy |

### Rename map

- ns `EmpireAtWar.Ship`, `EmpireAtWar.Entities.Ship.*`, `EmpireAtWar.Components.Ship.*`, `EmpireAtWar.Services.Ships`, `EmpireAtWar.Services.ShipSpawning` → `EmpireAtWar.Battle.Entities.Ship` (one namespace for the feature; sub-folders without sub-namespaces unless synthesis wants them).
- `ShipMovementTweenPlayer → ShipMotion`; `IShipEngineAudioObserver → IShipMoveModelObserver`.
- `ShipVisionFootprint → ShipVisionFootprintFacade`; `ShipCombatObserverFacade → UnitCombatObserverFacade`; `IShipAbilityFacade → IAbilityCasterFacade` (all from the audit).
- `ShipSpawnPoints` → `ShipSpawnPoints` (zone/station/default/near) + `AiDefenseSpawnPoints` (EnemyAi).
- New names checked with Grep: `ShipMotion`, `ShipOrderPace`, `ShipFacingSolver`, `IShipMoveModelObserver`, `AiDefenseSpawnPoints` → 0 existing uses (2026-12-02).

### Splits and merges (actor named)

1. `ShipOrderRunner` (ship combat behaviour):
   - Extract `ShipOrderPace` (group pacing: join/leave/update/straggler/stuck) — plain class, owned by the runner.
   - Move kill replacement + fire-range point into `ShipEngagement` (`FindReplacement`, `FireRangePoint`); `AttackMoveState.CloseIn` uses the same point.
   - Delete `MoveTo(Vector2)` + `ICameraService` (F15).
   - Inject `IShipMovementDiagnostics` (dev builds) instead of `is` casts.
   - Target ≈ 420 lines, 18 ctor params.
2. `ShipMoveComponent` (ship motion): extract `ShipFacingSolver` (facing solve, stern hysteresis, re-solve interval, scheduler request; ~100 lines); move `NotePlan`/`NoteSettle`/`MovementDiagnostics` text into a dev-only helper. Plan queue stays (tied to motion callbacks).
3. `ShipMotion` (ex tween player): if the pursuit follower stays (default since `32ac06ec3`), delete the arc-tracking mode, `usePursuitFollower` and `UsesPursuit` (~150 lines); `ShipRouteSpeedProfile` stays for Navigation's plan output only if plan 06 still needs it.
4. `Ship` mediator: engine loss → `ShipMoveModel.ApplyEngineLoss(destroyed, total)` (add `MinMoveCoefficient` to `IShipMoveData`); radar contact → `IWeaponComponent.AddBaseTarget(IEntity)` (plan 07 owns the method); `AudioShipComponent` ticks itself; Ship reads slots from `ShipAbilityFacade`'s owner data, not the facade. Wiring stays in `Ship` (AGENTS: the entity connects components).
5. States: replace `Time.time` with tick-accumulated timers (pattern `ShipFacingDwell`); replace `Random.value` phase with an entity-id hash (pattern already in `ShipMoveComponent.Construct`). No new clock interface.
6. Shared state rules into `ShipEngagement`: `StallBearing(attempt)` (decide which of the 3 sequences is intended), `HoldOrPursue(...)` for Guard/Hunt, one threat search for Idle/Guard. Merge only these: they changed together in `b73a68332`/`7a1e6e67e` (one actor) — verify per helper before merging (C12).
7. Audio (user rule: SFX service decides): move cooldown/refusal into `IShipSfxService` intent calls (`TryPlayAlarm(ship, unit)`, `TryPlayHardPointLost(ship, unit)`, `TryPlayShieldTransition(ship, up)`), service keeps per-`ShipSfxHandle` timers. Component keeps only transition detection (`ShipShieldAudioState`, `ShipEngineAudioState`) and reports events. No audio MVP, no budget helper.
8. `ShipSpawnPoints` (two actors): battle-side `IShipSpawnPoints` keeps zone-based methods without `PlacementThreatSnapshot`; AI threat-based search moves to `AiDefenseSpawnPoints` in EnemyAi. Delete 2 dead methods and `GetHullRadius`.
9. `ShipSpawnReachability.Profile` → reuse one `ShipNavigationProfile.From(IShipMoveData)` also used by `ShipMoveComponent` (F10).

### Interfaces (C6)

- Delete: `IMoveFacade.MoveTo(Vector2)`; `IShipSpawnPoints.TryGetDefenseSpawnPosition`, `TryGetBestDefenseSpawnPosition`, `GetHullRadius`; legacy `IController`/`IComponent`/`IService` markers (F16).
- Move: `ICompositeBeamFacade` → Abilities; `IShipEngineAudioObserver` → Movement (renamed); `IShipEntity`, `IShipData`, `IShipService` → own files.
- Add members: `IShipSpawnClearance.GetLocalHullBounds` (3 concrete users); `IShipMoveData.MinMoveCoefficient`.
- Keep (boundary or 2+ impls): `IShipMovement`, `IShipThreatSense`, `IShipService`, `IShipEntity`, `IShipSpawnClearance`, `IShipSpawnReachability`, `IShipSpawnPoints`, `IEdgeSpawnPoints`, `ISpawnAreaOverlay`, `IAudioDialogShipComponent`.
- C6 candidates (one impl, inside feature) — conflict with AGENTS step 3 `IXComponent`: `IShipMoveComponent`, `IAudioShipComponent`, `IShipEngineGlowComponent`. Recommend keep until synthesis decides the AGENTS rule.

### Order of work (for synthesis)

1. Dead code: F15, F12 dead methods, F16 markers, unused usings. Compile only.
2. Pure moves + namespace: folders above; `ShipRoute*` to Navigation; slot/state/beam facade to Abilities (breaks cycle); telemetry out of `Services/Enemy`.
3. Behaviour-neutral extractions: `ShipOrderPace`, `ShipFacingSolver`, engine-loss into model, `CompositeBeamFacade(Transform)`, audio self-tick.
4. Behaviour-touching: tick clocks in states (F6), shared state rules (F7), audio intents (F8), spawn split (F12), motion-mode deletion (F2). Each needs Navigation/Ships test runs and an in-game check by the user.

### Tests affected (not run)

- Ships: `ShipAssetIntegrityTests`, `ShipEngineGlowComponentTests`, `ShipEngineGlowPrefabTests`, `ShipEngineGlowSyncTests`, `ShipEngineHardpointTests`, `ShipEnginePlumePrefabTests`, `EngineGlowUserValueTests`, `WeaponPowerBeaconComponentTests`, `WeaponPowerBeaconPrefabTests`, `ShipSpawnPointsTests`, `ForwardSpawnRingTests`, `ForwardLandingTests`, `TitanShipTests`, `ProcursatorShipTests`, `RaiderCorvetteTests`, `AllegianceShipTests`.
- Navigation: `NavigateStateTests`, `ShipPursuitTests`, `ShipStopTests`, `ShipPursuitFollowerTests`, `ShipMoveModelTests`, `ShipRouteTests`, `ShipRotationKinematicsTests`, `ShipAvoidancePlannerTests`, `ShipHullFootprintTests`, `ShipSpawnClearanceGridTests`, `SpawnAreaGridModelTests`, `ShipTangentRouteBuilderTests`, `ShipTangentCapturedGeometryTests`, `ShipNavigationServiceTests`, `ShipArchetypeRouteSweepTests` (explicit), `FakeShipThreats`.
- Abilities: `ShipAbilityServiceTests`, `ShipAbilitySymmetryTests`, `ShipAbilityAudioTransitionTests`, `ShipAbilitySubsystemAvailabilityTests`, `ShipAbilityPerformanceTests`, `AbilityTargetClaimsTests`, `AbilityTargetCoordinatorTests`, `IonPulseTargetPriorityTests`, `PowerToMainBatteriesTests`, `ShieldAbilityMigrationTests`, `CheatServiceTests` (spawn-point fake).
- EnemyAi: `EnemyFactionControllerLifecycleTests` (spawn-point fakes), `EnemyUnitCommanderTests`, `AiOrderDeduplicatorTests`, `EnemyDecisionSchedulingTests`, `EnemyShipAbilityControllerTests`, `EnemyStrengthRatingTests`, `EnemyStructurePlacementServiceTests`, `FleetJobsDataTests`.
- Audio: `ShipEngineAudioModelTests`, `ShipShieldAudioStateTests`, `ShipSfxBudgetTests`.
- Other: `RealEntityCompositionTests` (Composition), `SerializedReferenceTests`, `AuditSharedOperationsTests` (Core), `CaptureStrengthSamplerTests`, `ReinforcementZonesSystemTests`, `TargetSelectionCaptureTests`, `ReinforcementInteractionTests`, `ReinforcementSpawnRuleTests`, `BattleSaveServiceTests`, `BattleVictoryServiceTests`, `BattleVictoryModelTests`, `SurvivalSpawnTests`, `UnitSaveTests`, `HealthOverlayAnchorTests`, `BattleMapLoaderHazardTests`, `NetworkTickReplicationTests`, `ShipSelectionReuseTests`, `FighterCoordinationModifierTests`, `SquadronTargetSelectorTests`, `MiniMapUnitMarkerVisibilityTests`, `FogDetectionEventTests`, `VisionHullGeometryTests`, `VisionServiceTests`.
- 17 test files in `Tests/Editor/Ships` + `Navigation` use `BindingFlags.NonPublic` → C7: convert when the class is refactored.
- Categories: `Ships`, `Navigation`, `Abilities`, `EnemyAi`, `Audio`, `Capture`, `Economy`, `GameFlow`, `Composition`, `Core`, `Vision`, `Health`, `Networking`, `Squadrons`, `Ui`, `BattleInput`.

## Risks

- `Ship`, `ShipMoveComponent`, audio, cloak, glow, beacons are MonoBehaviours on ~80 unit prefabs: move `.cs` + `.meta` only through Unity-aware tooling; class renames (`ShipMovementTweenPlayer` is plain, safe; Mono renames are not planned).
- `ShipData`, `ShipsData`, tier SOs: moving files keeps GUIDs; namespace change is safe for SO assets (script GUID), but `[FormerlySerializedAs]` is not needed. Verify Addressables keys `"<ShipType>ShipView"` are unaffected (string, not namespace).
- Motion changes (F2, F6, F7) can break user gameplay rules: dreadnought heading rate 3–5°/s (`ShipPursuitFollower.LOOKAHEAD_TURN_RADII` comment, Praetor case), idle never moves, ships ignore squadrons except AA corvettes/frigates (`ShipEngagement.PicksStrikecraft`, runner `MayReplaceWith`). Re-check each after the refactor; user in-game acceptance needed.
- Stall-bearing sequences differ today; unifying changes approach angles (behaviour change, not a pure refactor).
- Deleting the arc-tracking mode removes code paths 4 test fixtures exercise (`usePursuit` default false in tests).
- `IShipSpawnPoints` split touches 3 big AI fakes in `EnemyFactionControllerLifecycleTests` (1,600+ lines).

## Open questions

1. Namespace `EmpireAtWar.Battle.Entities.Ship` collides with class `Ship` (today solved with alias `ShipEntity = EmpireAtWar.Ship.Ship`). Keep folder `Ship` + alias (AGENTS Code Simplicity allows), or name the folder/namespace `Ships`? Recommend alias (no tree change).
2. Pursuit follower experiment (`32ac06ec3`, 2026-12-01): accepted? If yes, delete the arc-tracking mode.
3. `IShipEntity` + `IShipService` roster duplicate `IEntity` + facades. Keep (cheap AI loops, 13 users) or replace with `IEntityLocator` + `IUnitTypeFacade` filter? Recommend keep.
4. Feature HUD placement for `SpawnAreaOverlay`, `ShipBattleMarker`, `ShipHullObstacle`: `Ui/Hud` or beside their feature (main-plan open point).
5. `ShipFactory` returns concrete `Ship`; `EnemyFactionController` and `CheatService` subscribe `Ship.OnRelease(ShipType)`. Rename to `Destroyed` (it fires only on death) and expose through an interface, or leave for plan 16/11?
6. C6 vs AGENTS step 3: keep one-implementation `IShipMoveComponent`, `IAudioShipComponent`, `IShipEngineGlowComponent`?
7. Weapon special case `weapon is IArtilleryCapability` in `ShipEngagement`: add artillery range to `IWeaponComponent` (plan 07)?

## todo answers

- No `// todo` or `todo:review` comment inside this scope (`grep -niE "//\s*todo|todo\s*:"` over the 5 folders → 0 hits, 2026-12-02).
- Related, owned by plan 13: `Entities/Faction/Model/ShipType.cs:3` `//todo: not scalable - refactor`. Ship-side answer: `ShipType` (81 values) is the ship identity key for prefab names, `ShipsData`, saves and audio; it must sit in `Battle/Entities/Shared` beside `UnitTypeId` (which depends on it). Making it data-driven is [[TODOs/Refactoring/Faction_Scalability]]; this review only moves it.

## Not verified

- Behaviour impact of F6/F7 changes; no tests run (analysis only).
- F21 (vision re-register on modifier change) intent.
- Whether `ShipRouteSpeedProfile` is still needed by Navigation once the arc mode is gone (plan 06).
- Reference counts are Grep whole-word file counts; Serena used only for `IMoveFacade.MoveTo` overloads and `ShipOrderRunner.MoveTo`.
- Diagram (procedure step 8) not generated: needs the Unity Editor.
- `IWeaponComponent` member count / fatness (plan 07).
