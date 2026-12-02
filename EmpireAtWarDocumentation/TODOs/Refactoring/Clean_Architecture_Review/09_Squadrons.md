---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 09 Squadrons and Hangar — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only; follows `Phase 4 — review procedure`. No source edits, no tests run. Reference entity: [[TODOs/Refactoring/Clean_Architecture_Review/05_Ship]].

## Scope

- `Components/Squadron`, `Components/Hangar`, `Entities/Squadron`, `Services/Squadron`.
- 74 files / 6,367 lines (29 + 8 + 24 + 13 files). Every file read; `Squadron.cs` (924 lines) in full.
- Incoming from plan 07 (`ViewComponents`): `FighterHardPoint`, `FighterTorpedoHardPoint`, `FighterPoseBatch`, `FighterPose`, `FighterPlacementJob`, `FighterBankJob`, `SFoilsComponent`, `ISFoilsComponent`. Placed here, not re-reviewed.

## First-pass leads (verdicts)

| Lead | Verdict | Evidence |
|---|---|---|
| `Squadron` 925 lines: mediator holds behaviour | **Confirmed** | 924 lines; ~450 lines order behaviour, ~165 pace/escort, ~50 pooling, ~35 audio, ~25 telemetry inline (see `Squadron breakdown`). Ship keeps this in `ShipOrderRunner` |
| `Squadron` injects `IShipSfxService` + audio profiles and concrete `ShipAbilityService` | **Confirmed** | `Squadron.cs:158–160` (`IShipSfxService`, `ShipSfxData`, `ShipAbilityService`); calls `TryActivate` only (`:772`). Same as plan 05 runner |
| Other big files `SquadronPilot` 374, `SquadronGroupingJob` 373 | **Confirmed, no split** | `SquadronPilot` = one actor (fighter steering, 4 modes). `SquadronGroupingJob` = Burst `IJob` (performance; keep per [[Rules/UNITY_JOBS_AND_THREADING_RULES]]) |
| `HangarComponent` builds `HangarSave`, `LaunchedSquadronSave` and writes `SquadronTelemetry` | **Confirmed, C4-compliant** | `HangarComponent.cs:165–186, 243–273`. DTOs hold `int[]`, `float`, `long` ids only → plain data. Issue is SRP (3 actors in one component), not C4 |
| `Services/Squadron` nested `Target` used by fog jobs and `UnitOrderModel` | **Refuted** (name collision) | `SquadronTargetIndex.Target` (readonly struct) used only by `SquadronTargetSelector` + `SquadronTargetSelectorTests`. Same verdict as plan 06 |
| Hangar launch rule in base `Entity` (`HandleSquadronLaunched`) | **Confirmed** | `Entity.cs:29,43,61–62,73–74,82`; `EntityInstaller.cs:21–22`. Placement → `Proposal` (disagrees in part with plan 03) |
| User rules → domain rules | **Confirmed, written down** | `Domain rules` below; the "0 = no cap" wording in the review brief is wrong: `-1` = no cap, `0` = never launches |
| Consumers: Enemy AI 28, Persistence 25, Abilities 24, Game Flow 23 | **Changed** | Text match of scope type names (incl. word "Squadron" in comments) = 129 prod files: `Services/Enemy` 11, `Entities/Faction` 10 (`SquadronType`), `Editor/Balance` 9, `Services/ShipAbilities` 8, `Services/Saves` 8, `Entities/ShipUi` 8, `Services/VContainer` 6, `Services/BattleService` 5, rest ≤ 4 |

## Inventory

Legend: K keep, R rename, M move, S split, D delete. Consumers = outside-scope prod files (Grep whole-word; tests in brackets).

### Entities/Squadron

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `Squadron` | MB entity (`EntityView`), `ISquadron`, `IPooledEntityEvents` | 924 | mediator + orders + pace + pooling + audio + telemetry | ~41 (word match) | S (see breakdown) |
| `ISquadron` | facade iface (impl = the MB) | 27 | AI-facing: `Released`, `EntityId`, `WorldPosition`, `IsEngaging`, `IdleLeashRadius`, `Guard`, `AttackMoveTo`, `Hunt` | Enemy 4, EnemyFaction 1, BaseEntity 1 [7] | K; R `ISquadronFacade` optional (plan 03 Q7) |
| `SquadronInstaller` | composition | 91 | registers ~30 bindings | factory | K; weapon config imperative (`:51–55`) like Ship F4 |
| `SquadronFactory` | `BaseFactory` | 48 | loads `"<Type>SquadronData"`, `"<Type>SquadronView"` | `UnitFactoryRegistrations`, `SquadronPool`, AloImport [1] | K; `LifetimeScope` ctor (plan 02) |
| `SquadronPilot` | plain, `IFighterAttackRunObserver` | 374 | per-fighter steering: Travel, Follow, Loiter, Engage | `BattleProfilerMarkers` name only [2] | K |
| `SquadronTargetSelector` | plain | 143 | role-ranked target search (bomber → ships; others → strikecraft) | [1] | K |
| `SquadronReplicaAnchor` | plain | 90 | online client: fighters follow host root | [2] | K |
| `SquadronType` | enum | 54 | squadron identity key (prefab/data/save) | 56 prod files, 17 folders [38] | M → `Battle/Entities/Shared` beside `UnitTypeId`, `ShipType` (plan 03/05) |
| `SquadronData` | SO (`Mvc.Data`) | 92 | flight, health, radar, vision, abilities, baked loadout, roles | 13 (Balance 3, Saves, Repository, Enemy, Tooltip, MainMenu) [10] | K → `Data/` |
| `SquadronOrderFacade` | facade impl (11 ifaces) | 58 | forwards to concrete `Squadron` | registered | K; ctor → `SquadronOrderRunner` |
| `SquadronAbilityFacade` | `IShipAbilityFacade`, `IRespawnable` | 53 | ability slots | registered | K; iface R per audit |
| `SquadronSaveFacade` | `IUnitSaveFacade` | 46 | `UnitSave` capture/restore/replica | registered | K (C4 ok) |
| `SquadronSelectionFacade` | 4 ifaces | 46 | selection without world ring | registered | K; public setter → get-only (audit) |
| `SquadronTooltipFacade` | `IEntityTooltipFacade` | 37 | tooltip rows | registered | K; Battle → Ui edge (F9) |
| `SquadronDestroyFacade`, `SquadronReplicaDeathFacade` | facade impls | 17, 17 | `Kill()` | registered | K (audit renames) |
| `SquadronFighterSpreadFacade` + iface | facade | 17 + 14 | fighter centroid, loiter radius | Networking 2 [1] | K |
| `SquadronTargetMarkFacade` + iface | facade | 16 + 10 | red attack mark on icon | UnitOrderFeedback 1 | K |
| `SFoilsFacade` + `ISFoilsFacade` | facade | 10 + 10 | exposes `SFoilsModel` | ShipAbilities 1 | K |
| `IReplenishWingmenFacade`, `ISquadronMembersFacade` | facade ifaces (impl `SquadronHealthComponent`) | 10, 14 | hero wingmen; members kill | ShipAbilities 2 / 1 | K |

### Components/Squadron

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `SquadronFlightComponent` | `MonoComponent<SquadronFlightModel>` | 188 | fighter poses, root on centroid, vision register | — [0] | K |
| `SquadronFlightModel` | `Model`, pure (`System.Numerics`) | 126 | kinematics array, speed cap | [2] | K |
| `ISquadronFlightComponent` | iface `: IComponent` | 34 | used by Squadron, Pilot, Anchor, facades | 0 [2] | K (AGENTS `IXComponent`); drop `IComponent`; C6 candidate |
| `FighterKinematics`, `FighterManeuver`, `FighterManeuverPhase`, `SquadronFormation` | pure | 89, 85, 8, 32 | one fighter's motion, attack-pass cycle, wedge slots | Editor/Squadron 1 [1–2] | K |
| `IFighterFlightData` | data iface | 17 | flight values | [3] | K (AGENTS step 1) |
| `IFighterAttackRunObserver` | iface | 7 | torpedo per attack run | `FighterTorpedoHardPoint` | K; C6 candidate once both sides sit in the feature |
| `SFoilsModel` | plain (no `Model` base) | 16 | S-foil lock state | ShipAbilities via facade | K with squadron (only squadrons have s-foils; ability writes it through `ISFoilsFacade`) |
| `SquadronHealthComponent` | `MonoComponent<SquadronHealthModel>` + 5 ifaces | 187 | fighters as hardpoints, shield regen, hull repair | `BattleSaveValidator` (`FighterCount`) | K; hardpoint models built in `Initialize` (plan 02 `HEALTH_INITIALIZE`) |
| `SquadronHealthModel` | `Model`, pure | 279 | per-fighter hull/shields, leader protection, replenish | BattleSimulator 1 [2] | K (>200: one actor, damage rules) |
| `ISquadronHealthComponent`, `ISquadronHealthData` | ifaces | 10, 17 | entity ↔ component; data | Squadron only; BattleSimulator 1 | K; first is C6 candidate |
| `SquadronIconComponent` | `MonoComponent<SelectionModel>`, `IRespawnable` | 116 | squadron HUD icon on the unit prefab | BaseEntity (`EntityBindings`), Editor 1 [3] | M → `Ui/Hud` (F8) |
| `BattleMarkerLayer` | MB, `IBattleMarkerLayer` | 230 | screen-space canvas for **ship and squadron** markers | Composition, StructureStatusIcons, Editor [2] | M → `Ui/Hud/BattleMarkers` |
| `BattleMarker`, `IBattleMarker`, `IBattleMarkerLayer`, `IBattleHull` | class + 3 ifaces | 215, 17, 17, 12 | marker widget (DOTween), picking contract, hull obstacles | Selection, UnitOrderFeedback, Ship comps 2, SpaceStation [2–5] | M → `Ui/Hud/BattleMarkers` |
| `BattleMarkerProjection`, `SquadronClusterPlacement`, `SquadronClusterState`, `SquadronClusterLayout`, `SquadronIconGrouping`, `SquadronGroupingJob`, `SquadronMarkerAnchor`, `ScreenSpring`, `SquadronFrameMeshEffect` | internal layout + Burst job | 220, 137, 43, 33, 146, 373, 48, 14, 35 | clustering + placement of icons | internal [tests 6] | M → `Ui/Hud/BattleMarkers` (keep job) |

### Components/Hangar

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `HangarComponent` | `MonoComponent<HangarModel>` + 6 ifaces | 279 | launch tick, bay ↔ hardpoint health, launched roster, save, telemetry, AI read, ability commands | Ship/Station installers, `EntityBindings`, Editor [11] | S (F4) |
| `HangarModel` | `Model`, pure | 226 | reserve, active per bay, cap, relaunch window, cooldown | 2 installers [4] | K |
| `HangarBay` | serializable struct | 28 | bay: type, reserve, maxActive | 7 (Station 2, Saves, Repository, Enemy, Ship, ViewComponents) [3] | K |
| `IHangarData` | data iface | 12 | 2 impls: `ShipData`, `StationHangarData` | 4 | K |
| `IHangarCommand` | facade | 16 | launch extra, replacement, immediate | ShipAbilities 4, Tutorial 1, `SquadronLauncher` | R `IHangarFacade` (audit) |
| `IHangarAirWingFacade` | facade | 20 | AI read of launched wing | Enemy 3 | K |
| `IHangarSaveFacade` | facade | 15 | save hook; `Restore` takes `IReadOnlyDictionary<long, Squadron>` (concrete) | `UnitSaveService` | K; narrow to `ISquadron` (F11) |
| `IHangarLaunchEvents` | iface | 10 | only consumer: base `Entity` guard rule | `Entity`, `EntityInstaller` [12 test files pass `Array.Empty`] | D after guard move (F3) |

### Services/Squadron

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `SquadronPool` | `ISquadronSpawner`, `ISquadronPrewarmer`, lifecycle | 236 | per-owner pool, death presentation 6 s, startup prewarm | Player scopes 2, Repository comment | K; prewarm counts → Flow (F6) |
| `ISquadronSpawner` | iface, 1 impl | 19 | spawn / spawn restored | Hangar, Reinforcement 2, BattleService, PlayerScopeBootstrap | K (boundary) |
| `ISquadronPrewarmer` | iface, 1 impl | 10 | startup prewarm | `IPlayerRegistry` | K (boundary; plan 03 `PlayerServices<T>`) |
| `ISquadronLaunchSlots` / `SquadronLaunchSlots` | iface + impl | 13 + 19 | ≤ 10 reserve launches/s battle-wide; `IsEnabled` set by `SimulationDirector` | 2nd impl `ClosedSquadronLaunchSlots` (Networking) | K |
| `ISquadronLauncher` / `SquadronLauncher` / `TeamBaseSquadronLauncher` | iface + 2 impls | 11 + 32 + 43 | launch bought squadrons from own / team station | `EnemyFactionController` | K |
| `ISquadronRegistry` / `SquadronRegistry` | iface `: IService` + `: Service` | 16 + 120 | squadron roster, capture strength, living counts | Capture 3; `PerformanceAnalyticsSampler` (concrete, debug log) | K; drop `IService`/`Service`; capture tally → Capture (F12) |
| `SquadronOrderScheduler` | `ITickable` | 67 | budgeted order updates (0.15 s, ≤ 32/frame) | composition | K (performance) |
| `SquadronTargetIndex` (+ nested `Target`) | plain | 95 | per-frame spatial grid of live entities | selector | K |
| `SquadronTelemetry` | static, file IO | 111 | dev CSV `…_squadrons.csv` | Squadron, Hangar | M → `Platform/Diagnostics/Telemetry` (plan 07 F7) |

## Squadron breakdown

`Squadron.cs` member groups (line ranges) vs `Ship` (331 lines; orders in `ShipOrderRunner` 704):

| Lines | Group | Kind | Actor |
|---|---|---|---|
| 47–132 | 45 fields, 3 events, properties | — | — |
| 138–150 | `CanRespawn` (no temp effects, no active slot) | pooling rule | engine/perf |
| 152–206 | `Construct`: **33 dependencies** (Ship: 22) incl. 4 `ContainerLocal` | wiring | — |
| 208–228 | `Initialize`: 4 subscriptions, s-foil sync, first pilot intent, search stagger, scheduler register, telemetry | wiring + behaviour | — |
| 230–265 | `LateDispose`, `Stow`, `Despawn`, `Respawn` | pooling lifecycle | engine/perf |
| 267–309 | `Tick`: dead-target retire, replica steer, pilot, pace, flight step, icon anchor, engine audio throttle | frame pipeline + 2 rules | mixed |
| 311–319 | death, s-foils view, shot audio | wiring | — |
| 321–351, 520–604 | 12 order commands (`MoveTo`×2, `Attack`, `CastAbility`, `AttackMoveTo`×2, `Guard`, `MoveAlong`, `Hunt`, `Retreat`, `Stop`, `ApplyReplicaOrder`) | **orders** | gameplay |
| 353–518 | `PaceSpeed`, `JoinPace`, `LeavePace`, `ResumeEscortedCourse`, `EscortShip`, `UpdatePace`, `IsPacedOrder`, `SamplePaceGeometry` (~165) | **group pace / escort** | gameplay (orders) |
| 606–626 | `PlayMoveAudio`; `HandleEnemyAdded` (radar → weapon base target + dialog) | audio routing + combat rule | audio / combat |
| 628–875 | `UpdateOrder` (per-order switch), leash, `CoverStrike`, `UpdateAbilityCast`, `UpdateHunt`, `ShouldSearchTargets`, `DefendArea`, `ResumeCourse`, `EscortGuarded`, `Engage`, `Disengage` (~250) | **order state + targeting** | gameplay |
| 877–888 | `RecordTelemetry` | dev telemetry | diagnostics |
| 890–921 | `Release` | wiring + audio death sound + dead layer | — |

- Mediator wiring ≈ 200 lines. Behaviour ≈ 700 lines (orders 450, pace 165, audio throttle, base-target rule, telemetry).

### Check against AGENTS "Entity Components"

| Step | Squadron status | Deviation |
|---|---|---|
| 1 Data | `SquadronData` implements `IFighterFlightData`, `ISquadronHealthData`, `IRadarData`, `IFogVisionData` | registered `.AsSelf().AsImplementedInterfaces()` (`SquadronInstaller:40`), not explicit `As<…>`; `Squadron`, `SquadronHealthComponent`, `SquadronAbilityFacade` inject concrete `SquadronData` |
| 2 Model | `SquadronFlightModel`, `SquadronHealthModel`, `HangarModel` pure | `SFoilsModel` has no `Model` base (fine: plain state) |
| 3 Component | Construct/Initialize/Release, `_isReleased` guards present | flight `Step` and icon `AdvanceAnchor` driven by `Squadron.Tick` (deliberate pipeline order); health builds hardpoint models in `Initialize`; `Respawn` re-runs `Initialize` (pool) |
| 4 Registration | own `EntityBindings` fields (`SquadronHealth`, `SquadronFlight`, `SquadronIcon`, `SFoils`, `AudioDialog`); conditional s-foils/dialog | weapons configured in `InstallFeatures` (`:51–55`); `SelectionType.Ship` registered twice (`:45`, `:48`) |
| 5 Mediator | wires in `Initialize`, unwires in `Release` | holds all order behaviour, pace, targeting, radar → base-target rule, engine throttle rule; `IController` + `Id` (dead) |
| 6 From outside | facades; `ISquadron` | `SquadronOrderFacade(Squadron)` takes the concrete MB (Ship's takes the runner); `ISquadron` implemented by the MB itself |

## Flows

### Construction and pooling

1. Caller (`HangarComponent.Launch`, `SquadronReinforcementPlacement`, `TeamBaseSquadronLauncher`, `ReplicaEntitySpawner` via `PlayerUnitFactories`) → `ISquadronSpawner.Spawn` / `SpawnRestored` (`SquadronPool`, one per player scope).
2. Pool: `TryTakeDespawned` (needs `CanRespawn`) or `TryTakeWithId` (save/replica id; a dying copy is despawned first) → `Squadron.Respawn(pos, rot)`; else `SquadronFactory.Create`.
3. Factory: `FighterPoseBatch.CompletePlacement` → load `"<Type>SquadronData"` → unit faction → `BaseFactory.Spawn(view)` → child `EntityLifetimeScope` → `SquadronInstaller.Install` → `Build()`.
4. `DynamicEntityInstaller.Install`: owner, id, start pos, `ViewTransform`, the `Squadron` MB `AsImplementedInterfaces` (→ `ISquadron` facade, `IPooledEntityEvents`) → `InstallFeatures` → `EntityInstaller.Register` (`Entity`, transform facade, minimap marker) → injectables.
5. `Squadron.Construct` (33 deps) → `Initialize` (ordered: health −100, flight −90, then default).
6. Pool subscribes `Released` per life → on death (`HandleDestroyed → Release(true)`) adds to `_dying`; after 6 s `Despawn()`: pose batch complete → `LifecycleTickGate.SetTicking(false)` → `Despawned` (base `Entity` leaves locator) → `IDespawnable`s → `IEntityPoolActivation.SetActive(false)`.
7. `Respawn`: activate → health respawn → flight respawn → `Respawned` (locator re-add) → `IRespawnable`s (`SquadronAbilityFacade`, `SquadronSelectionFacade`, `SquadronIconComponent`) → drop `Released` listeners → `EntityComponentLifecycle.Restart()` → `Initialize()` → tick gate on.
8. Prewarm: `BattleStartupSequence:88` → `IPlayerRegistry.GetSquadronPrewarmer(id).PrewarmAsync` → create + `Stow()` per frame (≤ 12 per type).

### Hangar launch

1. `HangarComponent.Tick`: slot busy → `HangarModel.AdvanceCooldown`; else `TryLaunch` → `ISquadronLaunchSlots.Take` → `LaunchFromBay` → `ISquadronSpawner.Spawn` at bay point → `SquadronLaunched` event → base `Entity` → `squadron.Guard(carrier)` → `Track` (release handler frees bay) → telemetry.
2. Abilities: `IHangarCommand.TryLaunchReplacement` (Fighter Reinforcements), `TryLaunchImmediately` (Rapid Deployment). Purchases: `ISquadronLauncher` → station `IHangarCommand.Launch(type)` (outside reserve, still guarded).
3. Bay hardpoint destroyed → `DisableBay`; all hangar hardpoints dead → `Shutdown`; release → `Shutdown`.

## Domain rules (user rules, located)

| Rule | Lives today | Duplicates | Proposal |
|---|---|---|---|
| Simultaneous launches = min(Σ bay `MaxActive`, `HangarMaxActive`); `-1` = no ship cap, `0` = never launches | `HangarModel.IsShipCapReached`, `PendingLaunchCount`, `FindLaunchBay` (authoritative); tooltip `ShipData.cs:93` | `UnitCombatProfileCatalog.CreateShip:82–92` (AI), `BattleAssetPreload.Squadrons:155` (skips `0`), `SquadronPool.CountPrewarm` (**ignores the cap**), `FactionUiController.LaunchesSquadrons:166`, `ShipRoleRules:122`, `CarrierDeploymentTests:83–91` | one static `HangarCapacity.MaxLaunched(IHangarData)` in `Hangar/`; all 6 callers use it (A3: true duplication, same actor) |
| A ship's `hangarBays` must never be left empty when a squadron type is disabled (empty → `ShipInstaller:77` skips the hangar = "hangar removed") | memory only; no test | — | wiring test in `Ships`: every ship view prefab with a `HangarComponent` (or `HardPointType.Hangar`) has ≥ 1 bay, and vice versa. Data-authoring rule, not runtime |
| Ships ignore squadrons except anti-strikecraft corvettes/frigates (not carriers); guns still fire; PD 360° | `ShipEngagement.PicksStrikecraft` (Ship, plan 05); `IShipAbilityFacade.PicksStrikecraft => true` default (squadrons always pick) | `ShipThreatSense`, `ShipAbilityFacade` compute it twice (plan 05 F7) | owned by Ship/Combat; squadron side needs nothing |
| Squadron role targeting: bombers take ships first, others strikecraft first; free focus-fire slot ranks first | `SquadronTargetSelector` (`Tier`, `IsOffRole`, `PrefersShips`) | `Squadron.CoverStrike`, `DefendArea` use it | K; moves with the runner |
| A launched squadron guards its carrier | base `Entity.HandleSquadronLaunched` | — | `HangarComponent` (see Proposal 3) |

## Contracts

| Contract | Owner / consumers | Both-side check | Verdict |
|---|---|---|---|
| `ISquadron` | Squadrons; Enemy (`EnemySquadronCommander` 1,355 lines, `EnemySquadronCaptureAssignments`, `EnemyWingGroup`, `IEnemySquadronCommander`), `EnemyFactionController`, base `Entity` | AI uses it as dictionary key + `IsEngaging`, `IdleLeashRadius`, `Guard`, `AttackMoveTo`, `Hunt`; the 3 orders duplicate `IGuardFacade`/`IAttackMoveFacade`/`IHuntFacade` | K; drop `Entity` caller; R optional |
| `ISquadronSpawner` | Squadrons; Hangar, Reinforcement 2, `PlayerUnitFactories`, `PlayerScopeBootstrap` | returns concrete `Squadron` (needed by save restore dictionary) | K; return `ISquadron`? → open Q4 |
| `ISquadronLaunchSlots` | Squadrons; impls `SquadronLaunchSlots`, `ClosedSquadronLaunchSlots` (Networking implements Battle's iface → correct D2) | `SimulationDirector` writes concrete `IsEnabled` | K |
| `ISquadronLauncher` | Squadrons; `EnemyFactionController` | 2 impls (AI scope override) | K |
| `ISquadronPrewarmer` | Squadrons; `IPlayerRegistry` → `BattleStartupSequence` | — | K; input counts change (F6) |
| `ISquadronRegistry` | Squadrons; `CaptureStrengthSampler`, `CaptureSitesSystem`, `Entities/Capture` | takes `CaptureStrengthBuilder` (Players) + capture weight → capture rule inside Squadrons | S (F12) |
| `IHangarAirWingFacade` | Squadrons; `AiWorldSnapshot`, `EnemyStrategicContextBuilder`, `EnemyTaskForceExecutor` | read-only counts + `GetLaunched` | K (also source for [[TODOs/Refactoring/Derived_Carrier_Role]]) |
| `IHangarCommand` | Squadrons; FighterReinforcements, RapidDeployment (4), Tutorial, `SquadronLauncher` | command facade | R `IHangarFacade` |
| `IHangarSaveFacade` | Squadrons; `UnitSaveService.RestoreHangar` | `Restore(…, IReadOnlyDictionary<long, Squadron>)` names concrete MB; doc says "missing ones are not taken back" but code throws (`HangarComponent:181–182`) | K; `ISquadron`; fix doc |
| `IHangarLaunchEvents` | Hangar → base `Entity` | sole consumer is the rule being moved | D |
| `IHangarData` | Hangar; `ShipData`, `StationHangarData` | 2 impls | K |
| `HangarSave`, `LaunchedSquadronSave` (Persistence) | built by `HangarComponent` | `int[]`, `float`, `long` → **C4 plain data ✓** | K |
| `UnitSave` via `SquadronSaveFacade` | Saves, Networking replication | ids, `UnitTypeId`, pose, health fractions → **C4 ✓** | K |
| `SquadronTelemetry` rows | dev CSV | primitives, `PlayerId`, `Vector3` → **C4 ✓** | M (Platform) |
| `IBattleMarkerLayer`, `IBattleMarker`, `IBattleHull` | declared in `Components/Squadrons/Icon`; used by `ShipBattleMarker`, `ShipHullObstacle`, `SpaceStation`, `SelectionInputService`-side picking, `UnitOrderFeedback` | HUD contract filed under Squadrons; `CreateShipMarker` returns concrete `BattleMarker` | M → `Ui/Hud` (F8) |
| `IFighterAttackRunObserver` | Squadrons; `FighterTorpedoHardPoint` | 1 impl (`SquadronPilot`) | K now; C6 candidate after plan 07 moves torpedo here |
| Consumed: `IShipAbilityFacade` (impl `SquadronAbilityFacade`), `ShipCombatObserverFacade`, `IFocusFireClaim`, `UnitOrderModel`, `PaceCluster`, `IShipSfxService`, `IAttackDataFactory`, `CombatModifiers`, `IVisionService`, `IStationRegistry`, `IProductionAccess` | other features | names: `IShip*` on squadrons, `ShipCombatObserverFacade` registered by `SquadronInstaller:77` | per audit renames |

## Findings

| # | Rule | File | Evidence |
|---|---|---|---|
| F1 | S1, AGENTS step 5, 200-line check | `Entities/Squadron/Squadron.cs` | 924 lines; 33 ctor deps; order behaviour (12 commands, per-order switch, leash, cover strike, hunt, ability cast), pace/escort, targeting, audio throttle, telemetry inside the mediator. Tests reach private `UpdateOrder` by reflection (`SquadronTargetSelectorTests:273,518`) |
| F2 | AGENTS step 6, S5 | `EntityFacades/SquadronOrderFacade.cs:31` | facade takes concrete `Squadron`; `internal` `AttackTarget`, `PaceSpeed` exist only for it |
| F3 | S1, D1 (plan 03 F3) | `Entities/BaseEntity/Entity.cs:82`, `EntityInstaller.cs:21–22` | base entity names `ISquadron`, `IHangarLaunchEvents`; every unit kind resolves a hangar list |
| F4 | S1, C8, 200-line check | `Components/Hangar/HangarComponent.cs` (279) | 4 actors: launch scheduling (gameplay), bay ↔ hardpoint health (gameplay), save capture/restore (persistence, `:165–186`), dev telemetry (`:243–273`); also AI read facade + ability commands |
| F5 | A3 (true duplication) | `HangarModel`, `UnitCombatProfileCatalog:82–92`, `BattleAssetPreload:155`, `SquadronPool.CountPrewarm`, `FactionUiController:166`, `ShipRoleRules:122` | launch-capacity rule in 6 places with 3 different readings (`>= 0` cap, `== 0` skip, ignored) |
| F6 | C4 ADP, A3 | `Services/Squadron/SquadronPool.cs:383–402` | pool loads `ShipsData`, `ShipData`, `SpaceStationData` → Squadrons → Ship + SpaceStation while Ship/Station → Hangar (cycle); same squadron set computed by `BattleAssetPreload.Squadrons` (Flow) |
| F7 | A3 (duplicated rule) | `Squadron.HandleEnemyAdded:615–626`; `Ship.cs:289–298`; `SpaceStation.cs:128–132`; `DefendPlatform.cs:159–163` | radar contact → weapon base target, 4 copies with 2 variants (`HasTarget` check vs factory). Plan 07 `IWeaponComponent.AddBaseTarget(IEntity)` fixes all 4 |
| F8 | D1 (Battle → Ui), P9 | `Components/Squadron/Icon/*` (13 files, 1.6 k lines) | screen-space HUD layer for ships **and** squadrons filed under Squadrons; `ShipBattleMarker` (Ship) and `Services/Selection` import `Components.Squadrons.Icon`; `Squadron.Tick:301` calls concrete `SquadronIconComponent.AdvanceAnchor`; `SquadronTargetMarkFacade` wraps the icon |
| F9 | D1 (Battle → Ui) | `EntityFacades/SquadronTooltipFacade.cs:4,7` | imports `EmpireAtWar.Entities.Tooltip`, `Services.Tooltip`; implements Ui-owned `IEntityTooltipFacade`. Same in Ship, Station, Platform, Mining (5 impls) → synthesis/plan 19 |
| F10 | dead code | `Squadron.MoveTo(Vector2):321–322`, `SquadronOrderFacade.MoveTo(Vector2):35`; `ICameraService` field | plan 05 Serena: `IMoveFacade.MoveTo(Vector2)` 0 callers → removes `Services.Camera` from Squadron |
| F11 | S5, D3 | `IHangarSaveFacade.cs:13`, `HangarComponent.cs:176` | facade contract names concrete `Squadron`; method uses only `ISquadron` members. Doc/behaviour mismatch on missing squadrons |
| F12 | S1, A1 | `ISquadronRegistry.AddSquadronStrength`, `HasSquadronInside` | capture weighting rule lives in Squadrons; plan 05 moves the ship twin (`IShipService.AddShipStrength`) to `CaptureStrengthSampler` → do the same |
| F13 | dead base types (batch 1) | `Squadron : IController` + `Id` (`:47,123`); `ISquadronFlightComponent : IComponent`; `ISquadronRegistry : IService`; `SquadronRegistry : Service` | delete with plan 01 wave |
| F14 | C2 / unused imports | `SquadronPool.cs:209` `using VContainer` (unused, pure C#); `Squadron.cs:32` `using UnityEngine.Rendering` (unused) | delete |
| F15 | F7 namespace ≠ folder | folders `Squadron` vs namespaces `…Squadrons`; `ViewComponents/Squadron` → `ViewComponents.Squadrons`; `IBattleMarker*` in `Components.Squadrons.Icon` | one feature namespace |
| F16 | X5, C2 | `Squadron.Construct:157–163` (4 `ContainerLocal`), `SquadronFactory` (`LifetimeScope`) | covered by plan 02 |
| F17 | naming (audit) | `SquadronAbilityFacade : IShipAbilityFacade`; `ShipCombatObserverFacade` registered by `SquadronInstaller:77`; `SelectionType.Ship` for squadrons | follow audit renames (`IAbilityCasterFacade`, `UnitCombatObserverFacade`) |
| F18 | AGENTS step 3 / plan 02 | `SquadronHealthComponent.Initialize:92–99` | hardpoint models created in `Initialize`; `SQUADRON_FLIGHT_INITIALIZE` order exists only because of it |
| F19 | D5, X1 (main F9) | `Services/Squadron/SquadronTelemetry.cs` | `File`, `Directory`, `SceneManager`, `Application.quitting` in a battle service; repeats `persistentDataPath/BattleTelemetry` path (plan 07 F7) |
| F20 | S4 (light) | `ISquadron` vs `SquadronOrderFacade` | `Guard`, `AttackMoveTo`, `Hunt` on both; `Guard(…, Vector3 offset)` and `Attack(…, formationOffset)` ignore the offset (interface-imposed) |
| — | `Time.timeScale` | scope | **0 writers** |
| — | Battle → `Platform/Networking` | scope | 0 (Networking implements `ISquadronLaunchSlots`, uses `ISquadronFighterSpreadFacade` → correct direction) |
| — | Battle → `EnemyAi` | scope | 0 |

### SRP + Common Closure (C8)

| Group | Recent changes (git) | One group per change? | One actor? |
|---|---|---|---|
| `Squadron` + `SquadronPilot` + selector + anchor | `f868cde59` strike roles, `aa22df1e0` attack-move, `cc6bd2f23` leash, `f720ba112` escort pace, `4851003e6` multiplayer follow, `34a2eef6e` focus fire | Yes: behaviour commits touch `Entities/Squadron` only (+ `BaseEntity/Orders` for pace, `Components/Squadron` + Networking for replica) | Squadron combat behaviour = one actor; **inside the file** pooling, audio and telemetry ride along → split by class, not by folder |
| `Icon/*` | `cf3a95d6e`, `a79d54f15`, `5c4609609`, `b3aa9c6fb`, `51de16a0e`, `8a4b9d8db` (11 of last 12 commits icon-only) | Yes, isolated | HUD/visual design actor, not squadron gameplay → belongs to `Ui/Hud` (F8) |
| `HangarComponent` + `HangarModel` | `b5cef55ad`/`37c7b4f8c` cap (add/revert), `931f39881` deployments, `6c2808343` telemetry (+ Enemy, Services/Squadron), `2092c2468`/`2b65a80c0` save restore | Cap/deploy: Hangar only. Telemetry and save: Hangar + other folder | 3 actors (gameplay, persistence, diagnostics) → F4 |
| `Services/Squadron` | `8f23d1266` FPS counters (+ Analytics, Timing), `6c2808343`, `759d43d9c` team base launch, `6439a51b8` hero prewarm | mostly yes | Pool/launcher = squadron runtime; registry counters = analytics (plan 01 F7) |
| `Components/Squadron/Health` | `ee6b70e5f` Vader wingmen, `ad8191bbe` harmonic bomb, `5bfe5e2fe` damage matrix | Yes (+ ability/combat data) | One (squadron survivability) |

## Proposal

### Target folders and namespaces

Tree places squadrons in `Battle/Entities/Squadron` (approved). Plan 07 wrote `Battle/Squadrons/` for the fighter view files → **use `Battle/Entities/Squadron/Visuals`** (correction for synthesis).

| Target folder | Namespace | Types |
|---|---|---|
| `Battle/Entities/Squadron` | `EmpireAtWar.Battle.Entities.Squadron` (alias question = plan 05 Q1) | `Squadron`, `ISquadron`, `SquadronInstaller`, `SquadronFactory` |
| `…/Squadron/Data` | same | `SquadronData`, `IFighterFlightData`, `ISquadronHealthData` |
| `…/Squadron/Orders` | same | new `SquadronOrderRunner`, new `SquadronPace`, `SquadronTargetSelector`, `SquadronTargetIndex`, `SquadronOrderScheduler`, `SquadronReplicaAnchor` |
| `…/Squadron/Flight` | same | `SquadronFlightComponent`, `ISquadronFlightComponent`, `SquadronFlightModel`, `SquadronPilot`, `FighterKinematics`, `FighterManeuver`, `FighterManeuverPhase`, `SquadronFormation`, `IFighterAttackRunObserver`, `SFoilsModel` |
| `…/Squadron/Health` | same | `SquadronHealthComponent`, `ISquadronHealthComponent`, `SquadronHealthModel` |
| `…/Squadron/Visuals` (plan 07 set) | same | `FighterHardPoint`, `FighterTorpedoHardPoint`, `FighterPoseBatch`, `FighterPose`, `FighterPlacementJob`, `FighterBankJob`, `SFoilsComponent`, `ISFoilsComponent` |
| `…/Squadron/Facades` | same | 9 facade impls + 5 squadron facade ifaces |
| `…/Squadron/Pooling` | same | `SquadronPool`, `ISquadronSpawner`, `ISquadronPrewarmer` |
| `…/Squadron/Hangar` | same | `HangarComponent`, `HangarModel`, new `HangarAirWing`, new `HangarCapacity`, `HangarBay`, `IHangarData`, `IHangarFacade`, `IHangarAirWingFacade`, `IHangarSaveFacade`, `ISquadronLaunchSlots`, `SquadronLaunchSlots`, `ISquadronLauncher`, `SquadronLauncher`, `TeamBaseSquadronLauncher` |
| same root | same | `ISquadronRegistry`, `SquadronRegistry` (roster only) |
| `Battle/Entities/Shared` | per plan 03 | `SquadronType` |
| `Ui/Hud/BattleMarkers` | `EmpireAtWar.Ui.Hud` | `BattleMarkerLayer`, `BattleMarker`, `BattleMarkerProjection`, `SquadronIconGrouping`, `SquadronGroupingJob`, `SquadronCluster*` (3), `SquadronMarkerAnchor`, `ScreenSpring`, `SquadronFrameMeshEffect`, `SquadronIconComponent` |
| `Battle/Entities/Shared` (Battle-owned HUD port, D2) | per plan 03 | `IBattleMarkerLayer`, `IBattleMarker`, `IBattleHull`, new `ISquadronMarker` (2 members) — only if synthesis keeps the strict Battle ↛ Ui rule for unit-prefab HUD (open Q2) |
| `Platform/Diagnostics/Telemetry` | per plan 01/07 | `SquadronTelemetry` |
| `Battle/Map` capture (plan 14) | per plan 14 | squadron weight tally (ex `ISquadronRegistry.AddSquadronStrength`, `HasSquadronInside`) |

- Hangar sits under Squadron, not Shared: it launches squadrons and depends on `ISquadronSpawner`; Ship and SpaceStation installers reference it one way (Ship → Squadron). Audit owner already "Squadrons".

### Rename map

- ns `EmpireAtWar.Entities.Squadrons(.*)`, `EmpireAtWar.Components.Squadrons.{Flight,Health}`, `EmpireAtWar.Components.Hangar`, `EmpireAtWar.Services.Squadrons`, `EmpireAtWar.ViewComponents.Squadrons` → `EmpireAtWar.Battle.Entities.Squadron`.
- ns `EmpireAtWar.Components.Squadrons.Icon` → `EmpireAtWar.Ui.Hud`.
- `IHangarCommand → IHangarFacade` (audit). `ISquadron → ISquadronFacade` optional (open Q3).
- New names checked with Grep (2026-12-02, 0 existing uses): `SquadronOrderRunner`, `SquadronPace`, `HangarAirWing`, `HangarCapacity`, `ISquadronMarker`.

### Splits and merges (actor named)

1. **`Squadron` (squadron combat behaviour, gameplay actor)** — Ship shape:
   - `SquadronOrderRunner` (plain C#): 12 order commands, `UpdateOrder` (registered with `SquadronOrderScheduler`), leash, cover strike, hunt, guard, ability cast, `Engage`/`Disengage`, focus-fire claim, `CurrentOrder`/`AttackTarget`/`OrderRevision`. Owns `UnitOrderModel`, `SquadronPilot`, `SquadronTargetSelector`, `IFocusFireClaim`, `ShipAbilityService`. ≈ 330 lines.
   - `SquadronPace` (plain, owned by runner): `JoinPace`, `LeavePace`, `UpdatePace`, `EscortShip`, `ResumeEscortedCourse`, `SamplePaceGeometry`, `PaceSpeed`. ≈ 160 lines. Mirrors plan 05 `ShipOrderPace`; do **not** merge the two (A4: different motion models).
   - Runner reports move intent via `event Action<Vector3> MoveOrdered` / `AttackOrdered` → mediator routes to audio + dialog (keeps audio out of orders).
   - `Squadron` keeps: Construct, Initialize/Release wiring, frame pipeline in `Tick` (replica steer → pilot → pace → flight → icon; order matters), pooling (`CanRespawn`, `Stow`, `Despawn`, `Respawn`), audio routing (shot, move, engine throttle, death sound), telemetry calls. Target ≈ 300 lines, ≈ 22 deps.
   - `SquadronOrderFacade` wraps the runner (like `ShipOrderFacade`); `internal` members on `Squadron` disappear.
   - Radar → base target: `IWeaponComponent.AddBaseTarget(IEntity)` (plan 07) replaces F7 copies in all 4 entities.
2. **`HangarComponent` (persistence + AI read vs launching)**: extract `HangarAirWing` (plain): launched roster (`Track`, release handlers, `LaunchedCount`, `GetLaunched`), `Capture`/`Restore` of `HangarSave` (with `HangarModel`), implements `IHangarAirWingFacade`, `IHangarSaveFacade`. Component keeps launch points, bay ↔ hardpoint mapping, `Tick`, ability commands. ≈ 190 + 90 lines. One new type removes 2 facade roles and the save DTO from the MB.
3. **Guard-carrier rule (squadron design actor)** — `HangarComponent.Launch` calls `squadron.Guard(carrier, Vector3.zero)` with `carrier = IEntityLocator.GetEntity(_carrierId)` (precedent: `SquadronAbilityFacade.Entity`; direct `IEntity` injection would cycle through the facade list). Delete `IHangarLaunchEvents`, the hangar list in `Entity` + `EntityInstaller`. **Differs from plan 03 F3** (rule in `Ship` + `SpaceStation` mediators): one place instead of two, rule stays with its owner (hangar), and no mediator gains a hangar subscription. Open Q1.
4. **Launch capacity (A3)**: `HangarCapacity.MaxLaunched(IHangarData)` = `HangarMaxActive < 0 ? Σ MaxActive : min(Σ MaxActive, HangarMaxActive)`; used by `HangarModel.PendingLaunchCount` (pending part stays), `UnitCombatProfileCatalog`, `BattleAssetPreload`, prewarm counts, `FactionUiController`, `ShipRoleRules`, `CarrierDeploymentTests`. Ready input for [[TODOs/Refactoring/Derived_Carrier_Role]] step 1.
5. **Prewarm counts (F6)**: `BattleAssetPreload` (Flow, already loads the data) computes `IReadOnlyDictionary<SquadronType, int>` per faction with `HangarCapacity`; `ISquadronPrewarmer.PrewarmAsync(counts, ct)`. `SquadronPool` drops `ShipsData`, `SpaceStationData`, `FactionCatalog`, `IAssetService` (−4 deps, breaks Squadron → Ship/Station cycle). Behaviour change: ships with cap `0` stop prewarming their bay types (matches preload).
6. **`SquadronRegistry`**: drop `Service`/`IService`; capture tally → Capture (F12); `GetLivingCount`/`GetLivingCraftCount` only feed the `[Squadrons]` debug log in `PerformanceAnalyticsSampler:101` → move with that log to Diagnostics or delete (plan 01 Q5).
7. **Icon/markers → `Ui/Hud`** (HUD actor). `Squadron` calls `ISquadronMarker.AdvanceAnchor(centroid, dt)`; `SquadronTargetMarkFacade` → `ISquadronMarker.PlayAttackMark`. `IBattleMarkerLayer.CreateShipMarker` returns `IBattleMarker`.

### Interfaces (C6)

- Delete: `IHangarLaunchEvents`; `IMoveFacade.MoveTo(Vector2)` impl in `SquadronOrderFacade`; `IController`/`IComponent`/`IService` markers (F13).
- Narrow: `IHangarSaveFacade.Restore(HangarSave, IReadOnlyDictionary<long, ISquadron>)`.
- Add: `ISquadronMarker` (only with Proposal 7 under strict D1); `HangarCapacity` is static, no iface.
- Keep (boundary or 2+ impls): `ISquadron`, `ISquadronSpawner`, `ISquadronPrewarmer`, `ISquadronLaunchSlots`, `ISquadronLauncher`, `ISquadronRegistry`, `IHangarData`, `IHangarFacade`, `IHangarAirWingFacade`, `IHangarSaveFacade`, 5 squadron facades, `IBattleMarker*`, `IFighterFlightData`, `ISquadronHealthData`.
- C6 candidates (1 impl, inside feature) — conflict with AGENTS step 3, same as plan 05 Q6: `ISquadronFlightComponent`, `ISquadronHealthComponent`, `IFighterAttackRunObserver`, `ISFoilsComponent`. Recommend keep until synthesis rules.

### Dead code (verified)

- `Squadron.MoveTo(Vector2)` + `SquadronOrderFacade.MoveTo(Vector2)` + `_cameraService` (plan 05 Serena: 0 callers of `IMoveFacade.MoveTo(Vector2)`).
- `Squadron.Id`, `IController` (batch-1 decision).
- `using VContainer` in `SquadronPool`; `using UnityEngine.Rendering` in `Squadron` (0 uses in file).
- `SquadronHealthComponent.Equal` (plan 08: `IHealthComponent.Equal` dead).
- Not dead: `SquadronHealthModel.GetMemberShields` (tests only, 15 asserts) → test API, keep.

### Order of work (for synthesis)

1. Dead code + markers (compile only).
2. Pure moves + namespace; `SquadronType` → Shared; icons → `Ui/Hud`; telemetry → Platform. MonoBehaviours via Unity-aware moves (prefab GUIDs).
3. Behaviour-neutral: guard rule into hangar (F3), `HangarAirWing`, `IHangarSaveFacade` narrowing, `SquadronOrderRunner` + `SquadronPace` extraction, facade rewire.
4. Behaviour-touching: `HangarCapacity` adoption + prewarm counts (F5/F6), `AddBaseTarget` (F7), capture tally (F12). `Squadrons`, `Ships`, `EnemyAi`, `Capture`, `GameFlow` runs + user in-game check.

### Tests affected (not run)

- Squadrons: `SquadronTargetSelectorTests` (reflection into `UpdateOrder` → rewrite against `SquadronOrderRunner`), `SquadronOrderTimingTests`, `SquadronReplicaAnchorTests`, `HangarModelTests` (`ClosedSquadronLaunchSlots`, reflection), `QuasarFireHangarTests`, `SquadronLauncherTests`, `SquadronHealthModelTests`, `FighterFlightTests`, `FighterHardPointTests`, `FighterPoseBatchTests`, `FighterCoordinationModifierTests`, `FighterExplosionPoolTests`, `DarthVaderSquadronTests`, `LukeRedSquadronTests`, `SeparatistGinivexHeroTests`, `SquadronPrefabVisualsTests`, `SquadronIconPrefabTests`, `SquadronIconGroupingTests`, `SquadronClusterLayoutTests`, `SquadronClusterPlacementTests`, `SquadronMarkerAnchorTests`, `BattleMarkerProjectionTests`.
- `new Entity(…, Array.Empty<IHangarLaunchEvents>())` (12 files): `HarmonicBombTests`, `SuperWeaponTests`, `PlayerCommandSinkTests`, `ShipSelectionReuseTests`, `TargetSelectionCaptureTests`, `EntityOwnershipLifecycleTests`, `BattleVictoryServiceTests`, `NetworkTickReplicationTests`, `ShipSpawnPointsTests`, `SquadronTargetSelectorTests`, `HeroUiControllerLifecycleTests`, `ShipDestroyFlowTests`.
- Other naming scope types: `RealEntityCompositionTests`, `EntityBindingsTests`, `BattleBindingTests`, `AuditSharedOperationsTests` (registry counts), `BattleAssetPreloaderTests`, `CarrierDeploymentTests`, `ShipRoleValidationTests`, `ShipAssetIntegrityTests`, `ShipBattleMarkerAssetTests`, `StructureStatusIconPresenterTests`, `SelectionInputTests`, `ControlGroupPreviewTests`, `FocusFireSlotsTests`, `BattleSaveServiceTests`, `UnitSaveTests`, `SurvivalSpawnTests`, `EnemyUnitCommanderTests`, `EnemySquadronCaptureAssignmentsTests`, `EnemyDecisionSchedulingTests`, `FleetJobsDataTests`, `ForceCompositionBuilderTests`, `BalanceInventoryTests`, `BalanceCompareOrderTests`, `FactionUnitAvailabilityTests`, `HazardServiceTests`, `WeaponTaxonomyTests`, `WeaponTurnRateTests`, `EndGameLossCatalogTests`.
- New: hangar-bay wiring test (`Ships`) for the "never empty" rule; `HangarCapacity` logic test (own inputs, literal numbers allowed).
- Reflection (`BindingFlags.NonPublic`) in `Tests/Editor/Squadrons`: `FighterHardPointTests`, `HangarModelTests`, `SquadronTargetSelectorTests` → C7: convert when the class is refactored.
- Categories: `Squadrons`, `Ships`, `Core`, `Composition`, `Abilities`, `EnemyAi`, `Capture`, `GameFlow`, `Ui`, `BattleInput`, `Networking`, `Combat`, `Balance`, `Economy`, `Map`.

## Risks

- `Squadron`, `HangarComponent`, `SquadronIconComponent`, flight/health components and `BattleMarkerLayer` are MonoBehaviours on ~38 squadron prefabs + carrier/station prefabs: move `.cs` + `.meta` with Unity-aware tooling; no MB class renames planned.
- `SquadronData` SOs and `HangarBay` serialized structs: namespace change is safe (script GUID / field names unchanged).
- Tick order inside `Squadron.Tick` (replica steer → pilot → pace → flight → icon anchor) and `SquadronOrderScheduler` budgets are performance contracts; the runner extraction must keep both.
- Guard rule move: purchased station squadrons and AI-adopted squadrons (`EnemyFactionController.AdoptSquadron`) must still receive `Guard` first, then the AI order. Order of handlers changes from `Entity` subscription to direct call.
- Prewarm count change (F6) alters startup allocation; check loading time and first-launch hitch.
- `SquadronType` → Shared touches 56 prod + 38 test files (namespace only).

## Open questions

1. Guard-carrier rule: in `HangarComponent` (one place, recommended) or in `Ship` + `SpaceStation` mediators (plan 03 F3)?
2. Unit-prefab HUD (`SquadronIconComponent`, `ShipBattleMarker`, `ShipHullObstacle`): `Ui/Hud` with a Battle-owned port (`ISquadronMarker`, `IBattleMarkerLayer`), or allow feature HUD next to the feature (main-plan open point)? Recommend `Ui/Hud` + port.
3. Keep `ISquadron` as is, rename `ISquadronFacade`, or reduce it to read members (orders via the shared order facades)? Recommend keep; reduction touches `EnemySquadronCommander` (1,355 lines).
4. `ISquadronSpawner` returns concrete `Squadron` (save restore needs `Squadron` in `BattleRestoreContext.Squadrons`). After F11 only `ISquadron` is needed → return `ISquadron`?
5. Prewarm for ships with `HangarMaxActive == 0`: stop prewarming (F6, matches preload) — confirm.
6. `[Squadrons]` debug log every 10 s (`PerformanceAnalyticsSampler`): keep (→ Diagnostics) or delete? (= plan 01 Q5.)
7. C6 vs AGENTS step 3 for 4 one-impl component interfaces (= plan 05 Q6).

## todo answers

- No `// todo` or `todo:review` in scope (`grep -rni "todo"` over the 4 folders → 0 hits, 2026-12-02).

## Not verified

- Behaviour impact of F5/F6 (capacity unification, prewarm counts) — no tests or Play Mode run.
- "`SquadronPool.CountPrewarm` over-prewarms for cap-0 carriers": likely from code reading, not measured.
- Consumer counts are Grep whole-word file counts (the word "Squadron" also matches comments); Serena not used in this review — `IMoveFacade.MoveTo(Vector2)` dead-code status taken from plan 05's Serena check.
- Prefab count (~38 squadron views) estimated from `SquadronType` values, not listed.
- Diagram (procedure step 8) not generated: needs the Unity Editor.
