---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 15 Vision: Fog and Radar — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only; no source edits, no tests run. Reviewed 2026-12-02.

## Scope

- `Components/FogOfWar`, `Components/Radar`, `Entities/FogOfWar`, `Services/FogOfWar`, `Services/Radar`, `Services/Vision`.
- Measured: **33 files / 1,954 lines**, all read in full. `FogOfWarSystem` is 225 lines (first pass said 193).
- Followed outside scope: `FogModule`, `OwnedCircleSet`/`OwnedCircle`, `TeamContactService`, `HostVisionRevealSender`, `ClientVisionRevealReceiver`, `VisionRevealMessage`, `MiniMapFogMask`, `SpawnAreaOverlay`, `EntityFeatureBindings`, `EntityDetection`, vision registration in `ShipMoveComponent`, `SquadronFlightComponent`, `SpaceStation`, `ReinforcementZonesSystem`.
- Method: Serena `find_referencing_symbols` for extension/overloaded members (`VisionQueries.IsVisible`, `FogVisibilityModel.CalculateSoftVisibility`); `grep -w` for uniquely named types (counts below are production files, own definition excluded where stated).

## First-pass leads (verdicts)

| Lead | Verdict | Evidence |
|---|---|---|
| `Services/Vision` is the clean reference boundary | **Changed** | 1 impl, 55 prod consumer files, ally sharing inside. But 3 leaks (F1–F3) and a cycle with `Services/OwnedAreas` (F4) |
| `FogModule` is a good plugin example (P3) | **Confirmed** | `IBattleRevealStep` (Flow), `IMapBoundsListener` (Map), `IMiniMapOverlaySource` (MiniMap) are owned by the consumers; fog off → same `VisionService` with `fogEnabled = false` |
| `RadarModel` imports `UnityEngine` | **Changed** | Not math: `UnityEngine.Rendering.ObservableList<T>` (SRP Core collection). Same type in 7 files, only for radar contacts (F7) |
| `RadarScanService` 382 lines + replay risk | **Confirmed** | Details under `Risks` |
| `Entities/FogOfWar` = rendering code in `Entities` | **Confirmed** | 8 files, namespace `EmpireAtWar.Models.FogOfWar`; grid also used by `MiniMapFogMask` |
| `FogOfWarSystem` serialized on `SkirmishScope` | **Confirmed** | `SkirmishScope.cs:91`; it also carries a gameplay value (F2) |
| `SpawnBlockerSource` belongs to spawn blocking | **Confirmed** | Only calls `IBattleAreaWriter.Register/Unregister(SpawnBlock)`; agrees with plan 06 F14 |
| Jobs follow `UNITY_JOBS_AND_THREADING_RULES` | **Confirmed** | 2 × `NativeDisableParallelForRestriction` with written invariants + parity tests (JOB-07); see `Jobs` |
| Consumers: Ship 16, Enemy AI 11, Abilities 10 | **Changed** | `IVisionService` prod files: ShipAbilities 10, Enemy 9, Tutorial 4, TacticalMarkers 3, MiniMap 3, Vision 3, Audio 2, UnitExplosion 2, Weapon 2, Squadron 2, FogOfWar 2, others 1 each |
| Fog jobs use `Target` from `Services/Squadron` | **Refuted** | `Target` is a `NativeArray<float>` field in `FogFadeJob`, `FogFadeWriteJob`, `FogResetJob`, `FogRevealJob`. `SquadronTargetIndex.Target` (nested struct, `SquadronTargetIndex.cs:81`) is unrelated. Name collision |

## Inventory

Verdict: K keep, R rename, M move, S split, D delete. Consumers = production files outside the type's own file.

### Vision (gameplay truth)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `IVisionService` | interface | 44 | team visibility queries, sources, firing reveals | 55 (see leads) | K boundary; drop `Sources`, `FiringRevealSeconds` (F1, F2) |
| `VisionService` | class | 129 | impl: `OwnedCircleSet`, reveal map, lifted viewers, replica reveals | `FogModule`, `EnemyBaseFogLift`, `HostVisionRevealSender`, `ClientVisionRevealReceiver`; 33 test files | K |
| `VisionQueries` | static ext | 15 | `IsVisible(viewer, IEntity)` | ~22 files (Serena): Enemy 9, Ship 1, Squadron 1, Weapon 2, Audio 2, TacticalMarkers 3, Tutorial, Heroes, ShipAbilities | K |
| `VisionHullGeometry` | static | 32 | hull ∩ circle | `OwnedCircleSet` only | M → `Utils/Math/PlanarGeometry` (F4) |
| `VisionReveal` | struct | 16 | (viewer, entityId) pair | `VisionService`, `HostVisionRevealSender` | K |
| `EnemyBaseFogLift` | class | 29 | Skirmish: lift fog when enemy stations fall | registered in `SkirmishMode` | M → `Battle/Flow` (F3) |
| `FogVisionSource` | class | 31 | structure registers its vision circle | `RegisterStructureVision` (MiningFacility, DefendPlatform) | R `StructureVisionSource` |
| `IFogVisionData` | interface | 7 | `VisionRange` | `EntityComponentData`, `SquadronData`, 3 installers, `SquadronFlightComponent` | R `IVisionData` |

### Radar (per-unit target scanning)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `RadarComponent` + `IRadarComponent` | Mono component + interface (one file) | 150 | registers scanner, applies scan diff to model | `IRadarComponent`: Ship 6, Squadron 2, Enemy telemetry 1 | K; S interface to own file; move diff to model (F7, F8) |
| `RadarModel` | `Model` | 27 | range × `VisionMultiplier`, delay, owner, contacts list | `RegisterRadar` | K; replace `ObservableList` (F7) |
| `IRadarModelObserver` | interface | 13 | `Range`, `Delay`, `Enemies` | ShipMove, DefendPlatform, SpaceStation, 2 ability facades, `ShipCombatObserverFacade`, `ShipOrderTelemetrySource` | K; drop `IModelObserver` base and `Enemies` |
| `IRadarData` | interface | 8 | `Range`, `Delay` | `ShipData`, `SquadronData`, `EntityComponentData`, installers | K |
| `IRadarScanService` | interface : `IService` | 11 | register/unregister | `RadarComponent` only; 0 test fakes | D (C6) |
| `RadarScanService` | class : `Service` | 382 | batched Burst scan of all due radars | `SkirmishServiceRegistrations:99` | K; drop `Service` base; fix replay (Risks) |
| `IRadarScanner` | interface | 20 | service → component plugin (D2) | `RadarComponent`; test fakes | K |
| `RadarRegistration` | internal class | 18 | per-radar schedule state | `RadarScanService` | K |
| `RadarQuery`, `RadarTarget` | internal structs | 19, 14 | job inputs | `RadarScanService`, jobs | K |
| `RadarDetectionJob`, `RadarPositionJob` | Burst jobs | 56, 21 | bitset detection, transform reads | `RadarScanService` | K |
| `RadarContact` | struct | 38 | obstacle shape (pos, radius, height span) | **0 radar users**; Navigation 6, UnitOrders 2, Ship 2, Obstacles 2; 11 test files | M → `Battle/Navigation`, R `ObstacleContact` (F10) |
| `LayerData` | `Data` asset | 23 | Unity layer masks | `LayerService`, Repository, VContainer; 0 radar users | M → `Core/Layers` (agrees plan 01) |

### Fog rendering (local player only)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `FogOfWarSystem` | MonoBehaviour (scene) | 225 | 3D fog plane, R8 mask, camera-ray projection | `FogModule`, `SkirmishScope` | R `FogOfWarRenderer`; F2, F11 |
| `FogVisibilityGridModel` | class (not `: Model`) | 179 | persistent native buffers + job pipeline | `FogOfWarSystem`, `MiniMapFogMask` | R `FogMaskGrid`; test-only members (F12) |
| `FogVisibilityModel` | static (not `: Model`) | 59 | soft falloff | `FogRevealJob`; `CalculateSoftVisibility` tests only | R `FogFalloff` |
| `FogResetJob`, `FogRevealJob`, `FogFadeWriteJob`, `FogWriteJob`, `FogFadeJob`, `FogRevealCircle` | Burst jobs / struct | 24, 74, 35, 24, 38, 10 | mask kernels | grid | K (`FogFadeJob.Execute` test-only path, F12) |
| `FogVisibilityComponent` | Mono component, implements `IFogVisibilityFacade` | 152 | hide hostile unit renderers under fog/cloak | `EntityBindings.FogVisibility`; facade 16 files | K; stale doc line (F13) |
| `SpawnBlockerSource` | class | 31 | spawn-block circle for a structure | `RegisterStructureVision` | M → `Battle/Map/Areas` |

- Outside scope, same feature: `IFogVisibilityFacade` + `VisibleFogFacade` + `IsHiddenByFog()` (BaseEntity), `IVisionFootprintFacade` + `ShipVisionFootprint` (Ship), `ITeamContacts` + `TeamContactService`, `MiniMapFogMask`, `FogModule`.

## Flows

### 1. Gameplay visibility truth (`IVisionService`)

- **Compose:** `FogModule.ConfigureBattle` / `ConfigureDisabled` → one `VisionService(relations, fogEnabled, FiringRevealSeconds)` singleton, `AsImplementedInterfaces().AsSelf()`.
- **Sources (5 writers):** `ShipMoveComponent` (radius = `RadarModel.Range`, re-registered on every `CombatModifiers.Changed`), `SquadronFlightComponent` (`IFogVisionData.VisionRange × VisionMultiplier`, same re-register), `SpaceStation` (inline, `VisionRange`), `FogVisionSource` (MiningFacility, DefendPlatform), `ReinforcementZonesSystem` (home areas, relays). Unregister in `Release`/`LateDispose`.
- **Queries:** `IsVisible(point)`, `IsVisible(footprint)` (hull ∩ allied circles), `IsAreaVisible`, `IsRevealed`, `VisionQueries.IsVisible(entity)`. `OwnedCircleSet` caches (team, allied) circle snapshots per `Time.frameCount`.
- **Team sharing:** sources and reveals are filtered by `IPlayerRelations.IsAllied(viewer, owner)` inside the service. Callers pass the viewer `PlayerId` only.
- **Firing reveal (host):** `WeaponComponent.OnAttackEmitted` (`!_followsHost`) and 4 ability sites (`IMatchSession.IsAuthority`) → `Reveal(attacked, attackerId, FiringRevealSeconds)` → `RevealChanged` → `HostVisionRevealSender` batches → flush on `NetworkTickService.SpawnsSent` → `VisionRevealMessage { PlayerId, long, bool }` → `ClientVisionRevealReceiver` → `SetReplicaReveal` (∞ until inactive). `EntityRemoved` → `ForgetReveals` on both sides. Late join → `SendBaseline` via `CopyActiveReveals`.
- **Tick:** `VisionService.Tick` expires timed reveals. `EnemyBaseFogLift.Tick` (Skirmish) → `SetFogLifted(player, AreEnemyBasesDown(team))` every frame.
- **Not persisted:** reveals and fog history are not saved; rebuilt from live entities on restore.

### 2. Radar scanning

- **Install:** `EntityFeatureBindings.RegisterRadar` → `RadarModel` + `RadarComponent` (Ship, Squadron, SpaceStation, MiningFacility, DefendPlatform).
- **Initialize:** `RadarComponent` → `LayerService.Apply(gameObject, Unit)` (F8) → `RadarScanService.Register` (interval = `floor(Delay / fixedDeltaTime) + 1`, staggered start) → dev-only range circle.
- **Service:** `Initialize` mirrors `IEntityLocator.Entities` and queues `EntityAdded/Removed` into `_pendingChanges`.
- **FixedTick:** `CollectDueRadars` counts steps. **Tick:** `ApplyPendingTargets` → `PrepareScan` (owner slots, detectable = alive, has units, not cloaked) → `RadarPositionJob` (`TransformAccessArray`) ‖ `PrepareResults` (eligibility bitsets per owner × hostility) → `RadarDetectionJob` → `Complete` → `DeliverResults` → `IRadarScanner.ApplyScan(list)`.
- **Component:** diff against `HashSet` mirror → `Model.Enemies` (`ObservableList`) add/remove → `ItemAdded` → `Ship` (base target + alarm), `SpaceStation`, `DefendPlatform`, `Squadron`. States read `Enemies` / `HasEnemy`.
- **Release:** unregister, clear lists; `IOrderedDisposable.Dispose` covers scene unload. Service `Dispose` frees 8 native containers.
- Radar ≠ vision: radar is per unit, centre-point, range-only, ignores fog; vision is team-shared, hull-based. Ship threat search = radar + `ITeamContacts` (vision).

### 3. Fog rendering (local player)

- **Compose:** `FogModule` → `RegisterComponent(FogOfWarSystem)`, `MiniMapFogMask`. Disabled → `gameObject.SetActive(false)`.
- **Awake:** `enabled = false`. `MapLayoutView` → `IMapBoundsListener.OnBoundsChanged` → scale plane, R8 `Texture2D` (≤ 512²) + `FogVisibilityGridModel` → `enabled = true`.
- **Startup:** `BattleStartupSequence` → `IBattleRevealStep.RevealImmediately` (synchronous build + upload).
- **Update:** every `updateInterval` (0.1 s): `IsFogLifted` → one full circle; else each allied `Sources` circle projected along the camera ray onto the plane → `QueueReveal`. Then `ScheduleUpdateAndWriteBytes` (Reset → parallel Reveal rows → FadeWrite into texture pixels) + `ScheduleBatchedJobs`. **LateUpdate:** `CompleteWrite` → `Texture2D.Apply` if changed. Same-frame completion (JOB-05).
- **OnDestroy:** `grid.Dispose` (completes pending write) → destroy material + texture.
- **Minimap:** `MiniMapFogMask` (128², true XZ positions, 1 Hz targets, synchronous) → `IMiniMapOverlaySource.Mask`.
- **Unit hiding:** `FogVisibilityComponent` (hostile viewers only): ships 10 Hz staggered by entity id, structures 1 Hz `SlowTick`, immediate on `CloakChanged`/`RevealChanged` → `Renderer.forceRenderingOff`. Exposes `IFogVisibilityFacade` for VFX, selection, audio, markers.

## Contracts

### Exposed

| Contract | Consumers (features) | Both sides checked |
|---|---|---|
| `IVisionService` | 55 files: Abilities, EnemyAi, Tutorial, Markers, MiniMap, Audio, Explosions, Weapon, Squadron, Ship, Map (Capture, ReinforcementZones, SpawnArea), Economy (`ReinforcementSpawnRule`), Heroes, Tooltip | Yes. No consumer reads fog rendering state for gameplay |
| `VisionService` (concrete) | `HostVisionRevealSender`, `ClientVisionRevealReceiver` (`SetReplicaReveal`, `CopyActiveReveals`, `ForgetReveals`), `EnemyBaseFogLift` (`SetFogLifted`) | Direction OK (Networking → Battle) |
| `VisionQueries.IsVisible(IEntity)` | ~22 files (Serena) | 12+ callers pair it with `IsCloaked()` (F6) |
| `IFogVisibilityFacade` / `IsHiddenByFog()` | 16 files: explosions 8, selection, hover, highlight, battle markers, audio announcements, threat notifier, cinematic camera | All local-presentation readers. **No host simulation or AI reads it** → confirmed |
| `IRadarComponent`, `IRadarModelObserver`, `IRadarData` | Ship, Squadron, structures, ability facades, Enemy telemetry | Yes |
| `IFogVisionData` | structure + squadron data | Yes |
| `RadarContact` | Navigation, UnitOrders, Obstacles | Not a radar contract (F10) |

### Consumed

| Contract | Owner | Note |
|---|---|---|
| `IPlayerRelations`, `ILocalPlayer`, `IPlayerRoster`, `PlayerId` | Players | OK |
| `IEntityLocator`, `IEntity`, `IEntityTransformFacade`, `IVisionFootprintFacade` | Entities shared / Ship | OK |
| `CombatModifiers` (`IsCloaked`, `CloakChanged`, `VisionMultiplier`, `Changed`) | Combat | `VisionMultiplier` is always 1 in production: `FleetCommandService` has no registration (batch 2 dead code) |
| `OwnedCircleSet`, `OwnedCircle` | `Services/OwnedAreas` (plan 14) | cycle (F4) |
| `ISlowTickService`, `ILayerService`, `ICameraService` | Core / Platform | OK |
| `ISelectionModelObserver`, `DebugRangeCircleFactory` (`Services/Cheats`) | Orders, Cheats | dev-only range circle in `RadarComponent` (F9) |
| `BattleVictoryModel` | Flow | wrong direction (F3) |
| `IBattleRevealStep`, `IMapBoundsListener`, `IMiniMapOverlaySource` | Flow, Map, MiniMap | consumer-owned plugin interfaces (D2) ✓ |

### `IVisionService` member audit

| Member | Callers outside Vision | Verdict |
|---|---|---|
| `RevealChanged` | `FogVisibilityComponent`, `MiniMapUnitMarkerPresenter`, `HostVisionRevealSender` | K |
| `FogEnabled` | `FogActiveHintCondition`; `ShipAbilityService:483` (redundant: `IsVisible` already returns true when fog is off) | K; drop redundant check |
| `IsFogLifted` | `FogOfWarSystem`, `MiniMapFogMask`, `SpawnAreaOverlay` (all renderers) | K |
| `FiringRevealSeconds` | `WeaponComponent` + 4 ability sites, always as `Reveal(x, y, FiringRevealSeconds)` | D → `RevealAttacker` (F2) |
| `Sources` (`IReadOnlyList<OwnedCircle>`) | 3 renderers only | replace (F1) |
| `Register` / `Unregister` | 5 writers (Flow 1) | K |
| `IsVisible` ×2, `IsAreaVisible`, `IsRevealed`, `Reveal` | many | K |

## Findings

| # | Rule | File | Evidence | Fix |
|---|---|---|---|---|
| F1 | S4, D3 | `Services/Vision/IVisionService.cs:25` | `Sources` returns live `OwnedCircle` with public `Owner`/`Radius` setters and a `Transform`. Only renderers use it; each repeats "lifted → reveal all" + allied filter (`FogOfWarSystem:162`, `MiniMapFogMask:88`, `SpawnAreaOverlay:183`) | Replace with `void FillVisibleCircles(PlayerId viewer, List<Vector3> xzr)` reusing `OwnedCircleSet`'s per-frame snapshot; lifted case returns a flag |
| F2 | P5, S1 | `Services/FogOfWar/FogOfWarSystem.cs:23–25`, `FogModule.cs:37` | Gameplay value `firingRevealSeconds` is serialized on the fog **rendering** object and read even when fog is disabled. 5 callers repeat `Reveal(attacked, id, FiringRevealSeconds)` with 2 different authority guards (`_followsHost`, `IsAuthority`) | Move the value off the renderer (open question 1); add `RevealAttacker(PlayerId attacked, long attackerId)`; drop `FiringRevealSeconds` from the interface |
| F3 | C5 (SDP), D1 | `Services/Vision/EnemyBaseFogLift.cs` | Stable Vision (55 dependents) names Flow's `BattleVictoryModel` and concrete `VisionService`; Skirmish-only rule | Move to `Battle/Flow` (mode rules); Flow → Vision is the right direction |
| F4 | C4 (cycle) | `Services/OwnedAreas/OwnedCircleSet.cs:72` ↔ `VisionService` | OwnedAreas → `VisionHullGeometry`; Vision → `OwnedCircleSet` | Move `IntersectsCircle` into `Utils/Math/PlanarGeometry` (already used by `OwnedCircle`) |
| F5 | A3 (duplicated rule) | `SpaceStation.cs:112–113,157–158` | Station registers vision + spawn-block inline; `FogVisionSource` + `SpawnBlockerSource` do the same for MiningFacility/DefendPlatform | `SpaceStationInstaller` calls `RegisterStructureVision`; verify release order first (open question 3) |
| F6 | A3 (duplicated rule) | 12+ `IsCloaked() && IsVisible` pairs (HuntState ×2, SquadronTargetSelector ×3, EnemyStrategicContextBuilder ×6, TeamContactService, ShipAmbience, ShipSfx); hidden-unit rule ×3 (`FogVisibilityComponent:133`, `MiniMapUnitMarkerPresenter:122`, `SquadronIconComponent:97`) with point vs area divergence | One gameplay rule, one actor (designer) → `VisionQueries.CanSee(viewer, entity)` that folds cloak for hostile viewers. Marker/icon read `IFogVisibilityFacade` instead of re-deriving. Likely, verify each caller |
| F7 | AGENTS Model purity | `Components/Radar/RadarModel.cs:5`, `IRadarModelObserver.cs:3` | `UnityEngine.Rendering.ObservableList<IEntity>`; only `ItemAdded` is subscribed (Ship, SpaceStation, DefendPlatform, Squadron); `GuardState:125,165` uses linear `Contains` | `IReadOnlyList<IEntity> Contacts` + `event Action<IEntity> ContactAdded` + `HasContact`; removes `UnityEngine.Rendering` from 7 files |
| F8 | AGENTS Entity Components step 2–3 | `RadarComponent.cs:90–121` | Scan diff (state rule) lives in the component; model is a passive list. `Initialize` applies `LayerKey.Unit` to the whole unit — the only `LayerKey.Unit` apply in the project, hidden in radar | `RadarModel.ApplyContacts(list)` owns the diff (pure, testable); entity installers/entities apply the unit layer |
| F9 | S1, release cost | `RadarComponent.cs:51,78–88` | Injects `ISelectionModelObserver` + `DebugRangeCircleFactory` (Cheats) for a dev circle; `ITickable` is empty in player builds but still ticked for every radar (hundreds of squadrons) | Move the circle to a dev-only debug drawer, or register `ITickable` only under `UNITY_EDITOR \|\| DEVELOPMENT_BUILD` |
| F10 | P9, C2 | `Components/Radar/RadarContact.cs` | 0 radar users; Navigation's obstacle shape | Move + rename `ObstacleContact` in `Battle/Navigation` |
| F11 | AGENTS serialized naming, dead state | `FogOfWarSystem.cs:27–50,35,87` | 8 `public` mutable fields; `mapCenter` written, never read | `[SerializeField] private`; delete `mapCenter` |
| F12 | dead code (prod) | `FogVisibilityGridModel` `GetVisibility`×2, `ResetTargets`, `Reveal`, `ApplyReveals`, `Fade` (+`FogFadeJob.Execute`); `FogVisibilityModel.CalculateSoftVisibility` | 0 production callers (Serena/grep); used as the "separate path" oracle in `FogVisibilityGridModelTests` parity tests | Open question 4 |
| F13 | stale doc | `FogVisibilityComponent.cs:18` | "ion stun effect … is hidden with the unit": code removed in `4bb7211d5` (2026-11-24) | Delete the line |
| F14 | wrong name / namespace | `Entities/FogOfWar/*` | Namespace `EmpireAtWar.Models.FogOfWar`; `*Model` names on non-`Model` classes | Rename map below |
| F15 | dead base types (batch 1) | `IRadarScanService : IService`, `RadarScanService : Service`, `IRadarComponent : IComponent`, `IRadarModelObserver : IModelObserver` | decided deletions | drop bases; delete `IRadarScanService` (C6) |
| F16 | one type per file | `RadarComponent.cs:19` | `IRadarComponent` in the component's file | own file |
| F17 | hidden duty | `ShipMoveComponent.cs:272,783` | Movement registers the ship's vision circle (radius = radar range) and re-registers on every modifier change, only for `VisionMultiplier`, which is constant 1 today | Owner: `RadarComponent` registers vision (`Range` already includes the multiplier) and refreshes on `CombatModifiers.Changed`; answers plan 05 F21 |
| F18 | C2 (`VContainer` in pure C#) | `FogVisionSource.cs:5`, `SpawnBlockerSource.cs:5` | `[Key(EntityBindType.ViewTransform)]` needs `using VContainer` | Accept (listed by plan 02) or inject `IEntityTransformFacade` |
| F19 | C7 | `FogDetectionEventTests`, `RadarScanServiceTests`, `HostVisionRevealSenderTests`, `VisionRevealReplicationTests` | use `BindingFlags.NonPublic` | Convert when refactored unless state-corruption tests |

- Dependency test (Battle must not name `Ui`, `Platform/Networking`, `EnemyAi`): **0 violations in scope** (using-list checked). Inbound edges from Networking and EnemyAi go the allowed way.
- C4 (plain data leaving battle): `VisionRevealMessage { PlayerId Viewer; long EntityId; bool Active }` is plain (`PlayerId` wraps one `int`). Vision state is not saved. `ShipOrderTelemetry` takes live `IRadarComponent` but writes CSV values (plan 16 scope). **No exception.**
- Jobs: JOB-04/05/09 respected (grid completes before every read/dispose; fog write completes same frame in `LateUpdate`). JOB-07: `FogRevealJob` (one row per index) and `RadarDetectionJob` (own slice per radar) document their invariant; parity tests exist (`FogVisibilityGridModelTests`, `RadarDetectionParityTests`). JOB-12: managed-side throws only.

### SRP + Common Closure (C8)

| Group | Last changes (git) | Actor(s) | One change stays in group? |
|---|---|---|---|
| Vision truth: `VisionService`, `IVisionService`, `VisionQueries`, `OwnedCircleSet` | `220a12fef` fog lift (14 files: Vision, FogOfWar, MiniMap, SpawnArea, Game, Composition); `d19023145`/`6ea80ebcd` hull visibility + firing reveal; `5abf8a440` battle areas | designer (rules), network (replica) | **No**: fog lift touched 3 renderers because each re-implements lift + filter (F1) |
| Radar: component, model, scan service, jobs | `cf8c0c032`, `39bf01ad4`, `718b5fcaf`, `1cd8319a7` (perf); `59a65f38a`, `7f1c0ca0b`, `e84297792` (fixes) | performance; designer (detectable rule) | Yes, but split over `Components/Radar` + `Services/Radar` |
| Fog renderer: `FogOfWarSystem`, grid, jobs, `MiniMapFogMask` | `1af140c42`, `d05bff8c0`, `718b5fcaf`, `76e7222f8` (perf) | rendering/performance | Yes, but split over `Entities/FogOfWar` + `Services/FogOfWar` + MiniMap |
| `FogVisibilityComponent` | `3eaf29719` slow tick, `13bce76b5` fog targeting, `d19023145` hulls, `4bb7211d5` ion stun | presentation | Yes |

## Reference patterns

Copy:
- **Optional module:** `IBattleModule` with `ConfigureBattle` / `ConfigureDisabled`; consumers own the contributor interfaces (`IBattleRevealStep`, `IMapBoundsListener`, `IMiniMapOverlaySource`) and inject `IReadOnlyList<T>`. Gameplay truth stays one service in both modes (flag, not a null object).
- **Service boundary:** one interface keyed by viewer `PlayerId`; team sharing inside the service; time injected as `Func<float>` for tests; network sync through a plain message with `long` ids and a host sender / client receiver pair.
- **Small component + batch service:** service owns the plugin interface (`IRadarScanner`), batches every instance in Burst, the component only applies results; `_isReleased` guard; `IOrderedDisposable` for scene unload.
- **Optional facade with a trivial impl:** `IFogVisibilityFacade` + `VisibleFogFacade` for friendly units.
- **Jobs:** persistent buffers owned by one class; `Dispose` completes first; parity test against a reference path.

Do not copy:
- Gameplay tuning on a rendering object (F2).
- Service queries that hand out mutable live objects (F1).
- Side duties hidden in a component (radar sets the unit layer F8; movement registers vision F17).
- One-shot event queues applied without per-entry removal (Risks).
- `*Model` names on classes that are not `Model`; namespace ≠ folder (F14).
- The same rule copied into every consumer (F1, F6).

## Proposal

### Target folders (sub-folders justified: 30+ files, 3 actors, fog is optional)

| Folder | Namespace | Types |
|---|---|---|
| `Battle/Vision` | `EmpireAtWar.Battle.Vision` | `IVisionService`, `VisionService`, `VisionQueries`, `VisionReveal`, `IVisionFootprintFacade` (from BaseEntity), `IVisionData`, `StructureVisionSource`, `ITeamContacts`, `TeamContactService` (plan 03) |
| `Battle/Vision/Radar` | `EmpireAtWar.Battle.Vision.Radar` | `RadarComponent`, `IRadarComponent`, `RadarModel`, `IRadarModelObserver`, `IRadarData`, `RadarScanService`, `IRadarScanner`, `RadarRegistration`, `RadarQuery`, `RadarTarget`, `RadarDetectionJob`, `RadarPositionJob` |
| `Battle/Vision/Fog` | `EmpireAtWar.Battle.Vision.Fog` | `FogOfWarRenderer`, `FogMaskGrid`, `FogFalloff`, 5 jobs + `FogRevealCircle`, `FogVisibilityComponent`, `IFogVisibilityFacade`, `VisibleFogFacade`, `IsHiddenByFog()` ext |
| Out | — | `SpawnBlockerSource` → `Battle/Map/Areas`; `RadarContact` → `Battle/Navigation` (`ObstacleContact`); `LayerData` → `Core/Layers`; `EnemyBaseFogLift` → `Battle/Flow`; `VisionHullGeometry` → `Utils/Math/PlanarGeometry`; `MiniMapFogMask` stays MiniMap (`Ui/Hud`); `FogModule` stays `Composition` |

- Dependency-test rule to add: `Battle.Vision` (root) and `Battle.Vision.Radar` must not name `Battle.Vision.Fog`. Today true except `FogModule` (Composition) reading `FiringRevealSeconds` (F2).

### Rename map

- `FogOfWarSystem → FogOfWarRenderer` (keep file GUID: rename class + file together)
- `FogVisibilityGridModel → FogMaskGrid`; `FogVisibilityModel → FogFalloff`
- `FogVisionSource → StructureVisionSource`; `IFogVisionData → IVisionData`
- `RadarContact → ObstacleContact`
- `IRadarModelObserver.Enemies`, `IRadarComponent.Enemies → Contacts`; `HasEnemy → HasContact`
- `ShipVisionFootprint → ShipVisionFootprintFacade` (audit, plan 03)

### Splits / merges / moves of responsibility

| Change | Actor | Why |
|---|---|---|
| Scan diff → `RadarModel.ApplyContacts` | radar rules | AGENTS: model owns state + rules (F8) |
| Ship vision registration: `ShipMoveComponent` → `RadarComponent` | vision rules | F17 |
| Unit layer apply: `RadarComponent` → entity installers/entities | render/physics setup | F8 |
| `Sources` → `FillVisibleCircles(viewer, list)` | fog renderers | F1 |
| `Reveal(…, FiringRevealSeconds)` ×5 → `RevealAttacker(attacked, id)` | combat designer | F2 |
| Merge cloak + vision check → `VisionQueries.CanSee` | designer | F6 (same rule, same actor → C12 satisfied) |
| `SpaceStation` inline registration → `RegisterStructureVision` | structures | F5 |

### Interfaces

- Keep: `IVisionService` (boundary), `IRadarScanner` (D2 + fakes), `IRadarComponent`, `IRadarModelObserver` (narrow to `Range`, `Delay`), `IRadarData`, `IVisionData`, `IFogVisibilityFacade` (2 impls), `IVisionFootprintFacade`, `ITeamContacts`.
- Delete: `IRadarScanService` (C6: 1 impl, same feature, no fakes).
- Remove from `IVisionService`: `Sources`, `FiringRevealSeconds`. Add: `FillVisibleCircles`, `RevealAttacker`.

### Dead code (0 production callers verified)

- `FogOfWarSystem.mapCenter` (write-only).
- Test-only: grid `GetVisibility`×2, `ResetTargets`, `Reveal`, `ApplyReveals`, `Fade`/`FogFadeJob.Execute`, `CalculateSoftVisibility` (decision: open question 4).
- Inert today: `VisionMultiplier` path (`RadarModel.Range`, ship/squadron re-registration) because `FleetCommandService` is unregistered — owner decision in plans 07/11.

### Affected test fixtures (not run)

- `Vision`: `VisionServiceTests`, `VisionHullGeometryTests`, `FogDetectionEventTests`, `FogVisibilityGridModelTests`, `FogVisibilityModelTests`, `RadarScanServiceTests`, `RadarDetectionParityTests`.
- `Networking`: `HostVisionRevealSenderTests`, `VisionRevealReplicationTests`. `Combat`: `WeaponFiringRevealTests`, `WeaponCandidateTests`, `TargetSelectionCaptureTests`. `Ui`: `MiniMapUnitMarkerVisibilityTests`. `Core`/`Composition`: `RealEntityCompositionTests`, `SerializedReferenceTests`, `AuditSharedOperationsTests`. `BattleInput`: `CinemaCameraLayerTests`, `TacticalMarkerRegistryTests`. `GameFlow`: `BattleVictoryModelTests`.
- `Navigation` (`RadarContact` move): `ShipAvoidancePlannerTests`, `ShipNavigationServiceTests`, `ShipTangentRouteBuilderTests`, `ShipTangentCapturedGeometryTests`, `ShipNavMeshTests`, `PaceClusterBuilderTests`, `ShipArchetypeRouteSweepTests` (explicit), `ShipPursuitTests`, `Support/EmptyObstacles`, `Navigation/ShipPathGrid`.
- Others referencing `VisionService`/radar: Abilities (9 fixtures), EnemyAi (6), `SquadronTargetSelectorTests`, `FighterExplosionPoolTests`, `DefendPlatformTests`, `ReinforcementZonesSystemTests`, `ReinforcementSpawnRuleTests`, `ShipSfxBudgetTests`, `Benchmarks/RadarBenchmarkData`.

## Risks

- **`RadarScanService.ApplyPendingTargets` replay (`RadarScanService.cs:297–307`).** The loop applies `_pendingChanges` in order and calls `Clear()` only after the loop. If `AddTarget` throws (duplicate key in `_targetIndices`, or missing `IEntityTransformFacade`) or `RemoveTarget` throws (`KeyNotFoundException` for an entity whose add failed), the list is not cleared. Next `Tick` replays from index 0: the first already-applied add now throws a duplicate key **every frame**, and `ScanDueRadars` (same `Tick`, after it) never runs → **every radar in the battle stops detecting** for the rest of the match. Second effect: `AddTarget` writes `_targetIndices` and `_targets` before `GetFacade`; a throw there leaves the three collections misaligned (`TransformAccessArray` length ≠ `_targets.Count`).
  - A move/rename in this review does **not** remove it.
  - Smallest fix (behaviour change, separate wave): remove each entry from the queue **before** applying it (`Queue<T>.Dequeue` or a read index kept on throw) so only the faulty entry is lost and the exception still propagates (fail-fast, no swallow); resolve the transform first in `AddTarget` so a throw mutates nothing. Regression test: throwing add → next tick applies the rest, collections stay aligned. Rejected: rebuilding targets from `IEntityLocator` each scan (rebuilds `TransformAccessArray`, perf regression).
- Renaming `FogOfWarSystem`, `FogVisibilityComponent`, `RadarComponent` must keep `.meta` GUIDs (scene + 5 entity prefabs serialize them).
- `ObservableList` replacement touches 4 entity mediators and ship states; `GuardState` semantics depend on `Contains`.
- Moving `RevealAttacker` authority guard into the service needs `IMatchSession` in Vision; wrong guard → client-side reveals desync.

## Open questions

1. Where should `firingRevealSeconds` (gameplay) live: a field on `BattleScope` passed to `FogModule`, or an existing battle/combat settings asset? Recommendation: `BattleScope` field next to the fog reference (smallest change).
2. Should `RevealAttacker` own the host-only guard (inject `IMatchSession`), or keep the guard in the 5 callers? Recommendation: service owns it.
3. `SpaceStation` registers vision + spawn block inline instead of `RegisterStructureVision`: intended (release order inside `_componentLifecycle.Release()`), or legacy? Needed before F5.
4. Grid test-only members (F12): keep as the parity oracle, or delete and rewrite `FogVisibilityGridModelTests` against the scheduled pipeline only?
5. Radar under `Battle/Vision` (approved tree) vs `Battle/Combat` (radar feeds targeting, ignores fog). Recommendation: keep under Vision; the actors (sensing rules) match.
6. Plan 06 open question 5 recommends "accept `RadarContact` coupling". **Disagreement:** radar code never uses `RadarContact`; moving it is a relocation, not a new type. Recommendation: move + rename in the Navigation wave.

## todo answers

- `grep -i todo` over the 6 scope folders: **0 comments**. Nothing to answer.
- Commit `59a65f38a` (2026-10-23) "fix radar bug. [must be revisited]": replaced the linear bit scan in `RadarDetectionJob` with `tzcnt` over set bits + a parity test. `BuildEligibility` only sets bits for `i < targets.Length`, so the new loop cannot read past the arrays. No open defect found; original bug cause not recorded (Not verified).

## Not verified

- Diagram step (needs the Unity Editor; not run).
- Whether radar scanning runs on network clients and whether replica ship states read it.
- Each of the 12+ `IsCloaked && IsVisible` callers wants the folded rule (F6); `SustainedBeamAbility`/`LuckyShot` authority guards read only at the reveal line.
- Purpose of `NonPublic` reflection in the 4 test fixtures (F19).
- `Rules/BATTLE_PERFORMANCE_GUIDELINES` not re-read for this pass; no rendering change is proposed beyond renames.
- Reference counts for uniquely named types are `grep -w` file counts; Serena was used for extension and overloaded members.
