---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 08 Health, Repair, Destruction — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only (2026-12-02); follows `Phase 4 — review procedure`, `User decisions (2026-12-02)`, `Decisions after batch 1`. No source edits, no tests run.

## Scope

- `Components/Health` (HardPoints, Data, Shield, Overlays), `Components/Repair`, `Services/Repair`, `Services/UnitExplosion`, `Services/UnitWreck`.
- Measured: **62 files / 4,325 lines** (Health 38 / 2,652; Repair comp 1 / 52; Services/Repair 5 / 436; UnitExplosion 15 / 902; UnitWreck 4 / 283). All read in full.
- Also read for contracts: health facades in `Entities/BaseEntity/EntityFacades` (11 files), `Components/ViewComponents/Health` (14 files / 1,428 lines, inventoried by plan 07; placement only here), `Ship.cs` death path, Networking health replication, `UnitHealthSave`.

## First-pass leads (verdicts)

- **Confirmed + Changed** — 4 namespaces in `Components/Health`. Whole feature uses **7**: `EmpireAtWar.Models.Health`, `.Components.Ship.Health`, `…Health.HardPointOverlay`, `…Health.Overlay`, `.Entities.BaseEntity.EntityFacades`, `.ViewComponents.Health`, `.Services.Repair` / `.UnitExplosion` / `.UnitWreck`, `.Components.Repair`.
- **Confirmed** — sizes: `HealthModel` 416, `HardPointOverlayPresenter` 389, `HealthComponent` 327.
- **Confirmed** — `HardPointOverlayPresenter`, `HealthOverlayPresenter` inject `ISelectionQuery`, `IPointerInput`, `ICameraService` (+ `IUnitOrderService`, `ICinematicCameraModelObserver`). They are HUD, not unit parts → `Ui/Hud` (F2).
- **Changed** — `IHardPointModel`, `HullTarget` import `UnityEngine` for `Vector3 Position`, `Transform Transform`, `Transform Pivot`. They are **not models**: they are aim-point contracts for weapons. The real models `HealthModel`, `HardPointModel`, `HardPointHealthBudget` have no `UnityEngine` → model purity holds. Main plan's exception list should drop `HullTarget`, `IHardPointModel` (F6).
- **Confirmed** — `IEntity.HealthModel` (`Entity.cs:15`) makes Shared depend on Health (F1).
- **Refuted** — "Health references the `Hull` type from `Services/ShipSpawning`". `Hull` there is a `private readonly struct` nested in `ShipSpawnClearance.cs:154`; health code only uses `float Hull` properties. Name collision in the scan. `ShipClass` comes from `Entities/Units` (Shared) → fine.
- **Confirmed** — user rules exist in code; written down in `Domain rules` with locations.
- **Changed** — consumers (first pass "Abilities 50, Enemy AI 41, Ship 39, Combat 38"): text scan for `.HealthModel`, `IHealthModelObserver`, `IHealthFacade`, `IHardPointsFacade`, `IHardPointModel`, `IReadOnlyHardPointModel`, `HardPointType` outside the module = **182 prod files**: Enemy 25, ShipAbilities 24, Tutorial 12, Ship 11, Networking 10, BaseEntity 9, Weapon 8, ViewComponents 7, Squadron 6, Ship comps 6, rest ≤ 5.

## Inventory

Verdict: K keep, R rename, M move, S split, D delete. Consumers = prod files outside the type's folder (text match).

### Components/Health (core)

| Type | Kind | Lines | Purpose | Consumers | Verdict → target |
|---|---|---|---|---|---|
| `HealthModel` | `Model`, pure | 416 | shields/hull/hardpoint damage rules, repair, upgrade, construction, restore, replica | 13 (facades, entities, `ShipAutoPowerFacade`, Editor sim) | K → `Battle/Health`; drop dead `OnFullyRepaired`, `[Serializable]`, LINQ in `DamageHardPointOnly` |
| `HealthComponent` (+ `IHealthComponent` same file) | `MonoComponent<HealthModel>` | 327 | entity health component; implements 9 interfaces; shield regen tick; hardpoint target list | `IHealthComponent` 9 (4 entities, `HealthFacade`, glow, hull damage sync) | S: extract `HardPointTargets` (F10); split file; drop `Equal` |
| `IHealthModelObserver` | interface | 39 | unit health read API (16 members) | 48 prod files typed, 182 via `IEntity`; 2 impls; **54 test fakes** | S (F1, Contracts) |
| `IHealthTooltipObserver` | interface | 13 | max values + regen for tooltip/HUD | 9 (tooltips, ShipUi, auto power) | K |
| `IHealthAudioEvents` | interface | 11 | `ShieldImpacted`, `HealthRestored` | `Ship` | K (boundary) |
| `IHealthUpgrade` | interface | 13 | level upgrade | `SpaceStation` | K (boundary) |
| `IHullBlastSpots` | interface | 18 | hull hit spots for blasts | `UnitHullScorchBlasts` (same feature) + test fake | K as test seam (C6 candidate) |
| `Data/IHealthData` | interface | 17 | read-only health data | `ShipData`, `EntityComponentData`, `ResearchHealthData`, sim | K |
| `Data/ResearchHealthData` | decorator | 52 | research multipliers on hull/shields | `EntityFeatureBindings` | K; remove `[Key]` (VContainer in pure C#, plan 02 item 2) |
| `Data/HardPointHealth` | serializable struct | 19 | flat per-type HP + hull multiplier (structures without budget) | `ShipData`, `EntityComponentData`, Balance | K |
| `Data/HardPointHealthSettings` | `Data` SO | 20 | budget ratio, weights, class minimums | `ProjectScope`, `EntityComponentData`, 4 Editor tools | K |
| `HardPoints/HardPointModel` | `Model`, pure | 124 | one hardpoint's health, generation, install | 12 (Squadron, Editor) | K; derive `HealthPercentage` (F15) |
| `HardPoints/HardPointHealthBudget` | pure class | 58 | hull-derived hardpoint HP | `HealthModel`, Settings, Editor | K |
| `HardPoints/HardPointType` | enum | 18 | hardpoint kind | 66 prod | K |
| `HardPoints/IReadOnlyHardPointModel` | interface | 19 | read-only hardpoint model | 14 (Ship, Abilities, Audio…) | K |
| `HardPoints/IHardPointModel` | interface | 23 | aim point: model state + `Transform` | 29 prod / 58 test files | **R `IHardPointTarget`** |
| `HardPoints/IHardPointStatus` | interface | 18 | aim point + HP + weapon info | 10 (Weapon, Tooltip, Enemy, overlay) | K |
| `HardPoints/IHardPointsSource` | interface | 10 | hardpoint list for the facade | `HardPointsFacade` only | **D** (F11) |
| `HardPoints/HardPointAdapter` | class | 67 | pairs `HardPointModel` + `IHardPoint` view; edge-detects death | `HealthComponent` | **R `HardPointTarget`** |
| `HardPoints/HullTarget` | class | 40 | whole-hull aim point (no hardpoints) | `HealthComponent` | K |
| `Shield/ShieldComponent` | plain class | 62 | shield shell on/off + boost look | `HealthComponent` | **R `ShieldVisuals`** (not a component) |
| `Shield/IShieldTarget` | interface | 16 | impact position/show for shots | `ImpactEffectPresenter` (Combat) | K (boundary) |
| `Shield/IShieldView` | interface | 17 | shield shell view | `Shield` + test fake | K (test seam) |

### Components/Health/Overlays (HUD)

| Type | Kind | Lines | Purpose | Verdict → target |
|---|---|---|---|---|
| `HealthOverlayPresenter` | plain, `ITickable` | 181 | hover health bar: picks hovered entity, positions bar | R `HealthOverlayUiController`, M `Ui/Hud/UnitOverlays` |
| `HealthOverlayView` (+ `IHealthOverlayView` same file) | Mono, builds canvas | 172 | bar widget | R `HealthOverlayUi`; split file |
| `HardPointOverlayPresenter` | plain, `ITickable` | 389 | hover markers, hit test, targeted marker, order tracking | R `HardPointOverlayUiController`; S layout math (F19) |
| `HardPointOverlayView` | Mono | 72 | marker canvas | R `HardPointOverlayUi` |
| `IHardPointOverlayView` | interface | 17 | view seam (test fake) | K |
| `HardPointOverlayModel` | plain state | 64 | inspected/hovered/targeted hardpoint; implements `IHardPointHoverObserver` | K (screen owns state, C5) |
| `IHardPointHoverObserver` | interface | 13 | hovered/attack hardpoint for input | **M `Battle/Orders`** (consumed by `PlayerOrderInputHandler`, `UnitHoverService`) |
| `IHardPointOverlayLayout` | interface | 9 | marker top for health bar | **D**: 1 impl, 1 consumer in same folder |
| `HardPointOverlayData`, `HardPointOverlayEntry` | `Data` SO + struct | 32 + 22 | icons, names, max camera height | K, M (also read by `WorldTooltipPresenter`) |
| `HardPointMarkerData`, `HardPointMarkerLayout` | struct, static | 35 + 25 | marker state, closest hit | K, M |
| `HardPointMarkerView`, `HardPointIconImage`, `HardPointTargetRing` | Mono / `Image` / `MaskableGraphic` | 128 + 33 + 43 | widgets | K, M (widget naming → plan 19) |

### Repair

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `RepairService` | service | 218 | host-only: repairers pick most-damaged allies in flat range, heal per tick | `SkirmishScope`, `SimulationResetService` | K |
| `FieldRepairService` | service | 128 | host-only research regen after 10 s calm | `SkirmishScope` | K; `IPlayerRegistry.TryGetResearch` → plan 03 F7 |
| `IRepairSourceFacade` | facade | 22 | repairer API | Enemy 3, `RepairService` | K; `TargetsChanged` 0 subscribers, `Targets` test-only (F7) |
| `RepairSourceFacade` | facade impl | 42 | profile, position, `CanRepair`, mirrored targets | `EntityFeatureBindings.RegisterRepair` | K; remove `[Key]` (plan 02) |
| `RepairProfile` | `ScriptableObject` | 26 | radius, interval, % per tick, caps | Platform data, Enemy 2 | K; derives `ScriptableObject`, not `Data` (style only) |
| `RepairRangeComponent` | Mono component | 52 | flat ring while selected | `EntityBindings.RepairRange` | K |
| `IRepairableFacade`, `RepairableFacade` | facade (BaseEntity) | 12 + 20 | `NeedsRepair`, `HullPercentage`, `Repair` | Repair services | K, M → `Battle/Health` |

### Services/UnitExplosion

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `IUnitExplosionService` / `UnitExplosionService` | service | 12 / 188 | death + orbital-hit explosion, shockwave, pools | 4 entity mediators; reset | K; drop `IService` / `Service` bases |
| `UnitExplosionKind` | enum | 11 | Destruction / OrbitalHit | 9 | K |
| `IHardPointExplosionPool` / `HardPointExplosionPool` | pool | 18 / 223 | anchored, fog-aware hardpoint fire; also the engine of hull + muzzle pools | `HardPoint`; `HullScorchBlastPool`, `MuzzleBlastPool` (concrete) | K |
| `IHullScorchBlastPool` / `HullScorchBlastPool`, `HullBlastLimits` | pool + limits | 18 / 110 / 24 | budgeted hull hit blasts | `UnitHullScorchBlasts` | K |
| `UnitHullScorchBlasts` | per-entity listener | 86 | `IHullBlastSpots.HullDamaged` → blast | `EntityFeatureBindings` | K; remove `[Key]` |
| `IMuzzleBlastPool` / `MuzzleBlastPool`, `UnitMuzzleBlasts` | pool + listener | 15 / 35 / 47 | weapon salvo flash on `IWeaponFireEvents` | Combat | **M `Battle/Combat`** (F14) |
| `IFighterExplosionPool` / `FighterExplosionPool` | pool | 10 / 86 | fighter deaths | `FighterHardPoint` (Squadrons) | K (boundary) |
| `VfxScreenSize` | static | 19 | on-screen pixel size | 2 pools | K |

### Services/UnitWreck

| Type | Kind | Lines | Purpose | Verdict |
|---|---|---|---|---|
| `IUnitWreckService` / `UnitWreckService` | service | 15 / 135 | pooled wrecks, lifetime by `Time.time` (shader clock) | K; drop `IService` / `Service` bases |
| `UnitWreckData` | `Data` SO | 60 | wreck look/timing | K |
| `WreckCutPlan` | pure struct | 73 | random cut fractions | K |

### Components/ViewComponents/Health (plan 07 inventories) — placement from this side

| Type | Home | Why |
|---|---|---|
| `HardPoint`, `IHardPoint`, `IHardPointProvider` (2 types in `HardPoint.cs`) | `Battle/Health/HardPoints` | targetable hardpoint view; listed in `HealthComponent.ShipUnits`; split file |
| `Shield`, `ShieldImpactBuffer`, `ShieldSurfaceClipJob` | `Battle/Health/Shield` | implements `IShieldView` |
| `ExplosionVfx`, `UnitExplosionView`, `ShockwaveView`, `ShockwaveRefractionFeature`, `ShockwaveRefractionPass` | `Battle/Health/Effects` | used only by explosion pools/service (render feature: plan 21 may claim) |
| `WeaponHardPoint`, `FighterTorpedoHardPoint`, `MissileInterceptorHardPoint` | `Battle/Combat` | weapons; derive `HardPoint` (Combat → Health, fine) |
| `IonStunView` | `Battle/Abilities` | ion pulse ability VFX |
| `ViewComponents/Wreck/UnitWreckView` | `Battle/Health/Wreck` | only `UnitWreckService` pools it |

## Flows

### Damage (host / offline)

1. Weapon shot lands → `WeaponComponent:1309 AttackData.ApplyDamage` → `IHealthFacade.ApplyDamage(dmg, type, hardPointId)`. Abilities, super weapons, cheats, AI scuttle call `GetFacade<IHealthFacade>()` directly.
2. `HealthFacade.ApplyDamage`: returns if `!IMatchSession.IsAuthority`; snapshots hull+shields → `IHealthComponent.ApplyDamage` → `HealthModel.ApplyDamage`; raises `IHealthDamageFacade.Damaged` if either dropped.
3. `HealthModel.ApplyDamage`: × `CombatModifiers.DamageTakenMultiplier` → `PrecisionStrike` → hull only; else shields absorb (`DamageMatrixData` shield multiplier; overflow continues) → hull damage × class multiplier → route:
   - no hardpoints → hull; hit hardpoint dead & others alive → 90% hull + 90% split across live (`DEAD_HARDPOINT_*_SHARE`); not installed → hull; else hardpoint takes `d`, hull `d × HullDamageMultiplier` (budget ships: 1).
   - last shield generator dies → `IsLostShieldGenerator`, shields 0.
4. Events, in order: `OnValueChanged` → `OnDestroy` (once, when hull ≤ 0) **or** `HullDamaged(spot, type)` → `UnitHullScorchBlasts`.
5. Hardpoint: `HardPointModel.OnHardPointHealthChanged` → `HardPointAdapter` → `IHardPoint.UpdateData` (view; at 0 → `IHardPointExplosionPool.Play` fire) → `IHardPointModel.OnDestroyed` (weapons drop target); `OnDestroyedByDamage` → `Ship` audio.

### Destruction

- `HealthModel.OnDestroy` → entity mediator `Release(true)` (`Ship:209`, `SpaceStation:121`, `DefendPlatform:156`, `MiningFacility`): release components → layer `Dead` → `PlayExplosion(Destruction)` (`IUnitExplosionService.Spawn(hullRenderers)`, shockwave if visible) → `IUnitWreckService.Spawn(wreckData, transform, renderUserValue, delay)` → `IEntityScopeRelease.Destroy(delay)` → pool/scope release.
- Same 5-step sequence written 4 times (F16). `Kill()` (cheat, `AuthorityCommandSink` via `IEntityDestroyFacade`) uses the same path.

### Repair

- `RepairService.Advance` (authority only, per repairer interval) → drop invalid targets → fill free slots with allied, `NeedsRepair`, in flat radius, < `MaxHealersPerTarget` → `IRepairableFacade.Repair(fraction)` → `HealthModel.Repair` (hull + live hardpoints) → `SetTargets` mirror.
- `FieldRepairService.Advance` (authority) → ships with `IUnitCombatObserverFacade` + research tier → after 10 s without hull/shield loss or target → `Repair(1%)`.

### Replica (online client)

- Damage: client attack data uses `ReplicaHealthFacade.Instance` (no-op, `ClientAttackDataFactory`) and `HealthFacade` also returns on `!IsAuthority` (F12).
- Health: host `NetworkTickService.SendChangedHealth` (hull%/shield% changed) → `EntityHealthMessage { ushort Index; string HealthJson }` (JSON `UnitHealthSave`) → `ReplicaEntitySpawner.ApplyHealth` → `IUnitSaveFacade` / `IStructureSaveFacade.ApplyReplicaHealth` → `HealthModel.ApplyReplica` (hardpoints via `ApplyReplicaHealth`: plays hardpoint loss).
- Death: `EntityDiedMessage { ushort Index }` → `ClientReplicationReceiver.Die` (skips if already `IsDestroyed`) → `IReplicaDeathFacade.Die` → `HealthModel.Kill` → same destruction flow.

## Domain rules (write into guidance)

| Rule | Where in code | Enforced by |
|---|---|---|
| Healing never revives a destroyed hardpoint | `HardPointModel.Repair` early return on `IsDestroyed`; `HealthModel.Repair` doc; `SetConstructionMaxHealth` keeps 0 | `HealthModelTests` (reflection-free paths not checked) |
| Exceptions (not healing): station level-up reinstalls and refills all hardpoints | `HealthModel.Upgrade` → `InitializeHardPoints` → `SetHealth` | doc comment on `Upgrade` |
| Exceptions: save load / host state may set any fraction | `Restore`, `ApplyReplica` | layout-count check throws |
| Every hardpoint (incl. every weapon) is in `HealthComponent.ShipUnits` | `HealthComponent.ShipUnits` (serialized list) is the only aim list | Editor `ShipHardPointValidator.Validate` ("is not in HealthComponent.ShipUnits"); `ShipAssetIntegrityTests.RepairedShip_EveryHardPointIsTargetableAndHasHealth` (**3 ships: AcclamatorAssault, VictoryI, VictoryII**; `SavedShips_InstalledHardpointsCoverHullBudget…` is roster-wide but reads only `ShipUnits`, so it cannot find a missing mount); ALO importer recipe still has a `targetable` flag (`AloExistingShipBuilder:66`) that allows `false` |
| Ship dies only at hull 0; all hardpoints dead ⇒ hull already ≤ 0 (budget ≥ 1, multiplier 1) | `HardPointHealthBudget.Calculate`, `InitializeHardPoints` (`SetHealth(budget, 1f)`) | budget tests |
| Model id = list index (damage routes by index) | `HealthComponent.InitializeHardPoints:267` | `ShipHardPointValidator` id check |
| `IsDestroyed` is a latch, written only by `DamageHull` / `Kill`; `OnDestroy` raised once, after `OnValueChanged` | `HealthModel` | replica death relies on it (`Die` skips if destroyed) |
| Paired state, one writer: repair targets | `RepairService` is the only caller of `SetTargets` | — |
| Only the host deals damage and repairs | `HealthFacade`, `RepairService`, `FieldRepairService` check `IsAuthority` | — |

## Contracts

### `IHealthModelObserver` — members and callers

Members: `OnDestroy`, `OnValueChanged`, `ShipClass`, `HardPointModels`, `Hull`, `HullPercentage`, `Shields`, `ShieldPercentage`, `IsDestroyed`, `IsLostShieldGenerator`, `HasUnits`, `HasLiveHardPoints`, `HasShields`, `Owner`, `GetShipUnits`, `CopyShipUnits` (default impl). Base: legacy `IModelObserver`.

| Group | Members | Prod files (text) | Main callers |
|---|---|---|---|
| Status | `IsDestroyed` | 111 via `.HealthModel` (+ typed fields) | everywhere |
| Status | `ShipClass` | 29 | Weapon, Enemy, Abilities, Tooltip, BoltFlight |
| Status | `HasUnits` | 27 | Enemy, Ship, SuperWeapons |
| Status | `OnDestroy` | 14 | `AttackData`, MiniMap, Audio, Notifications, Ship marker |
| Values | `Hull`, `Shields`, `HullPercentage`, `ShieldPercentage`, `OnValueChanged` | 11 / 10 / 3 / 1 / 4 (+ typed) | Enemy (5 files), ShipUi, MiniMap, Tutorial, FieldRepair, Networking, HUD overlay, hull damage sync |
| Targeting | `GetShipUnits`, `CopyShipUnits`, `HasLiveHardPoints` | ~6 | `AttackData`, `WeaponComponent`, `TargetSelectionCapture`, `HangarComponent`, `EnemyStrategicContextBuilder` |
| Hardpoint list | `HardPointModels` | 5 | `Ship`, `ShipEngineGlowSync`, `ShipAbilitySettings`, `SuperWeaponFireService`, `ForceCompositionBuilder` |
| Shield detail | `HasShields`, `IsLostShieldGenerator` | 1–2 | `ShieldComponent`, `ForceCompositionBuilder` |
| Duplicate | `Owner` | 2 | `IncomingMissileRegistry`, `MissileInterceptorHardPoint` (duplicates `IEntity.Owner`) |

- Impl: `HealthComponent`, `SquadronHealthComponent` (forward to their models). Test fakes: **54**, each implementing all 16 members.
- **Narrowest split, fewest changes (S4):**
  1. Add `IEntityStatus { IsDestroyed; HasUnits; ShipClass; event OnDestroy }` in `Battle/Entities/Shared`; `IHealthModelObserver : IEntityStatus`. Zero caller changes.
  2. Remove `Owner` (2 callers read `IEntity.Owner` instead).
  3. Only if Shared must stop naming Health: retype `IEntity.HealthModel` → `IEntity.Status : IEntityStatus`; full health via a facade. Cost: 19 prod files read non-status members through `entity.HealthModel`, 23 pass it on (overlap) → ~35 files; the 54 test fakes shrink to 4 members.
- **For `IEntityStatus`:** yes. **Against plan 03's claim** that option B removes the Shared → Health dependency while `IEntity.HealthModel` keeps type `IHealthModelObserver`: it does not (step 3 is needed). Interface is stable (9 commits total, 3 since 2026-11-10) → step 3 is optional; user decides (Open questions).
- `ShipClass` stays in status: structures have no `IUnitTypeFacade` (only Ship, Squadron register it), so health data is the only uniform source.

### Exposed

| Contract | Kind | Consumers | Verdict |
|---|---|---|---|
| `IHealthModelObserver` (via `IEntity`) | read API | 182 files | split (above) |
| `IHealthComponent` | entity ↔ component | 4 entity mediators, `HealthFacade`, glow, hull damage sync | K; drop dead `Equal`; `Destroyed` duplicates `IsDestroyed` (used by `Squadron`) |
| `IHealthFacade` → plan 03 `IDamageableFacade` | facade, command | 16 files | agree with rename |
| `IHealthDamageFacade` → `IDamageObserverFacade` | facade, event | Ship, Audio, Notifications, Enemy | agree (optional) |
| `IHardPointsFacade` | facade | 8 | K; impl via `HealthComponent` (F11) |
| `IRepairableFacade`, `IRepairSourceFacade` | facades | Repair; Enemy 3 | K |
| `IEntityDestroyFacade` → `IDestroyFacade` | facade (cheats, `AuthorityCommandSink:121`) | 2 | agree; impls stay with Ship/Squadron |
| `IReplicaDeathFacade` → `IDeathReplicaFacade` | network hook | Networking 1 | agree |
| `IUnitExplosionFacade` | facade (impl = 4 entity classes) | `SuperWeaponFireService` | K |
| `IUnitExplosionService`, `IUnitWreckService` | services | 4 entity mediators | K (cross-feature boundary) |
| `IHardPointExplosionPool`, `IFighterExplosionPool`, `IHullScorchBlastPool` | VFX pools | `HardPoint`, `FighterHardPoint`, `UnitHullScorchBlasts` | K |
| `IShieldTarget`, `IHealthTooltipObserver`, `IHealthAudioEvents`, `IHealthUpgrade` | narrow reads/commands | Combat, Tooltip/ShipUi, Ship, SpaceStation | K |
| `IHardPointHoverObserver` | HUD → input | `PlayerOrderInputHandler`, `UnitHoverService` | M to `Battle/Orders` |

### Consumed

| Contract | Owner | Note |
|---|---|---|
| `CombatModifiers` (concrete), `DamageMatrixData`, `DamageType`, `WeaponType`, `WeaponProfile` | Combat | Health ↔ Combat **cycle** (Combat uses `IHealthModelObserver`, `IHardPointModel`, `HardPoint` base). Accept inside `Battle`; list in the C9 exception seed |
| `ShipClass`, `PlayerId`, `IMatchSession`, `IEntityLocator`, `IPlayerRelations` | Shared / Players | fine |
| `IPlayerRegistry.TryGetResearch`, `IFactionResearchModelObserver` | Players / Economy | `FieldRepairService`, `ResearchHealthData`; plan 03 F7 |
| `IUnitCombatObserverFacade` | Combat | `FieldRepairService` |
| `IFogVisibilityFacade`, `IVisionService`, `ILocalPlayer` | Vision / Players | explosion pools hide fogged VFX |
| `IWeaponFireEvents` | Combat | muzzle blasts → move to Combat |
| `ISelectionQuery`, `IPointerInput`, `ICameraService`, `IUnitOrderService`, `ICinematicCameraModelObserver`, `IHudVisibilityObserver` | Orders / Platform / Ui | only the HUD overlays → fine once they live in `Ui/Hud` |
| `ISelectionModelObserver` | Selection | `RepairRangeComponent` (sibling read) |
| `IAssetService`, `ViewPool<T>` | Core / Platform | wreck + explosion pools |

### C4 (plain data where data leaves the battle)

- **Compliant:** `UnitHealthSave` — `float hull, shields`, `float[] hardPoints, memberHull, memberShields` (fractions). `EntityHealthMessage` — `ushort Index`, `string HealthJson`. `EntityDiedMessage` — `ushort Index`. `HealthModel.Restore/ApplyReplica` take floats.
- No exception inside this module. Note: one DTO serves save and network (A4: keep).

## Findings

| # | Rule | Evidence | Fix |
|---|---|---|---|
| F1 | S4, C3, D1 | `IHealthModelObserver` 16 members; `IEntity.HealthModel` (`Entity.cs:15`); 54 test fakes implement all members | `IEntityStatus` base; remove `Owner`; optional retype (Contracts) |
| F2 | X9, P9, D1 | `Components/Health/Overlays/*` = HUD (canvas built in `Awake`, `ISelectionQuery`, camera, pointer); registered in `SkirmishScope:184–190`, `SkirmishServiceRegistrations:70–74` | Move to `Ui/Hud/UnitOverlays`; `IHardPointHoverObserver` to `Battle/Orders` so Battle does not name Ui |
| F3 | AGENTS UI MVP naming | `HealthOverlayPresenter`, `HardPointOverlayPresenter`, `*OverlayView` | R → `XUiController` / `XUi` (project convention); base classes (`UiController`, `BaseUi`) → plan 19 |
| F4 | main-plan F7 | 7+ namespaces for one feature | One namespace `EmpireAtWar.Battle.Health` |
| F5 | C2 CCP | 9 health facades in `BaseEntity/EntityFacades`; "Add repair feature" (2026-11-21) touched 15 folders | Facades → `Battle/Health/Facades` (batch-1 decision) |
| F6 | naming, main-plan purity list | `IHardPointModel` holds `Transform`; `HardPointAdapter`; `ShieldComponent` is not a component | `IHardPointTarget`, `HardPointTarget`, `ShieldVisuals`; drop `HullTarget`/`IHardPointModel` from model exceptions |
| F7 | dead code | `HealthModel.OnFullyRepaired`: 0 prod subscribers since `010f3793a` (2026-11-30); `IHealthComponent.Equal`: 0 callers incl. tests; `IRepairSourceFacade.TargetsChanged`: 0 subscribers, `Targets` read only by `RepairServiceTests`; `[Serializable]` on `HealthModel`, `HardPointModel` | Delete (keep `Targets` only if repair beams are planned — Open questions) |
| F8 | C2 decision | `[Key]` in pure C#: `ResearchHealthData`, `RepairSourceFacade`, `UnitHullScorchBlasts`; unused `using VContainer`: `HardPointOverlayPresenter`, `HealthOverlayPresenter`, `FighterExplosionPool`, `HardPointExplosionPool`, `UnitExplosionService`, `UnitWreckService` | Plan 02 item 1–2 |
| F9 | batch-1 delete list | `IHealthModelObserver : IModelObserver`, `IHealthComponent : IComponent`, `IUnitExplosionService`/`IUnitWreckService : IService`, `UnitExplosionService`/`UnitWreckService : Service` | Drop bases |
| F10 | S1, 200-line smell | `HealthComponent` 327 lines, 9 interfaces; last 8 commits: 6 VFX (shield bands, beam contacts, hardpoint fire, ion stun, hull blasts), 1 move | Extract `HardPointTargets` (adapters + hull targets + `GetShipUnits`/`CopyShipUnits`/`CollectHardPoints`, ~100 lines; actor: combat targeting). Create hardpoint models in `Construct` (agrees with plan 02 `HEALTH_INITIALIZE`) |
| F11 | C6 | `IHardPointsSource` + `HardPointsFacade` only forward `HealthComponent.HardPoints`; `IHardPointOverlayLayout` 1 impl, 1 consumer, same folder | `HealthComponent` implements `IHardPointsFacade` (precedent: `ConstructionComponent`, `FogVisibilityComponent`); delete both wrappers and `IHardPointOverlayLayout` |
| F12 | duplicated rule | "client deals no damage" in `HealthFacade.ApplyDamage` (`IsAuthority`) and `ClientAttackDataFactory` → `ReplicaHealthFacade.Instance` | Keep one; plan 17 decides (Likely the no-op facade is redundant; not verified) |
| F13 | A4 note | `ShipDestroyFacade.Destroy` and `HealthReplicaDeathFacade.Die` both = `HealthModel.Kill()` | Keep: different actors (cheat/command vs network), different registration (ships only vs all health) |
| F14 | C2 CCP, wrong folder | `UnitMuzzleBlasts` listens to `IWeaponFireEvents.MainBatterySalvoStarted`; lives in `Services/UnitExplosion` | M `UnitMuzzleBlasts`, `IMuzzleBlastPool`, `MuzzleBlastPool` → `Battle/Combat`; keeps using concrete `HardPointExplosionPool` |
| F15 | RUNTIME_STATE_SAFETY "prefer deriving" | `HardPointModel` stores `HealthPercentage` beside `Health`/`_originHealth`; 7 methods write it | `HealthPercentage => _originHealth <= 0 ? 0 : Health / _originHealth` |
| F16 | S1 / C12 check | death sequence (Dead layer → explosion → wreck → scope destroy) in 4 mediators; each injects `IUnitExplosionService` + `IUnitWreckService` | No merge now: variants differ (station wrecks per level, burst scale); co-change not measured. Open question |
| F17 | doc drift | [[Review/Refactoring/Hardpoint_Health_From_Hull_Plan]] says `R = 1.15`, structures flat; code: `DEFAULT_BUDGET_RATIO = 1.35` (commit 2026-11-13), structures opt in with ratio 2.0 (`useHullHardPointBudget`, commit 2026-11-30) | Update that plan's values when its gate closes; this review changes no balance |
| F18 | domain-rule coverage | "every weapon targetable" checked by Editor validator + a 3-ship `TestCase` list | Add a roster-wide EditMode check over all ship view prefabs (no stat values) |
| F19 | 200-line smell | `HardPointOverlayPresenter` 389: inspection, layout, render, order tracking | Move layout math into `HardPointMarkerLayout` (instance); plan 19 |
| F20 | C7 | reflection in Health tests: `HealthModelTests` 6, `HardPointMarkerViewTests` 2, `HardPointExplosionPoolTests` 1, `HealthOverlayAnchorTests` 1 | Convert when the class is refactored |

## SRP + Common Closure (C8)

| Group | Recent changes (git) | Stays in group? | One actor? |
|---|---|---|---|
| `HealthModel` + `HardPointModel` + budget + data (49 commits) | budget ratio, dead-hardpoint spread, research, repair, structure budget | Yes (+ data assets) | Yes — combat/balance design; one VFX leak: `HullDamaged` event added for hull blasts |
| `HealthComponent` (53) | shield bands, beam contacts, hardpoint fire, ion stun, hull blasts | No: VFX changes edit the gameplay component | No → F10 |
| Overlays (18) | marker flicker, fade, ring, input blocking | Yes | Yes (HUD/input) — wrong folder only (F2) |
| Repair (3) | flat range, field repairs, feature add | No: add touched `BaseEntity` facades + `EntityFeatureBindings` | Yes → F5 |
| UnitExplosion (27) | burn loop, shockwave, culling, muzzle color | Yes | VFX actor; muzzle trigger belongs to Combat (F14) |
| UnitWreck (11) | hull scorches, Data base | Yes | Yes (rendering) |

## Proposal

### Target folders and namespace

One namespace for the feature: `EmpireAtWar.Battle.Health`. Sub-folders only for size.

| Folder | Types |
|---|---|
| `Battle/Health` | `HealthModel`, `HealthComponent`, `IHealthComponent`, `HardPointTargets` (new, F10), `IHealthModelObserver`, `IHealthTooltipObserver`, `IHealthAudioEvents`, `IHealthUpgrade`, `HealthBindings` (plan 03 F6) |
| `Battle/Health/Facades` | `IDamageableFacade`, `HealthFacade`, `IDamageObserverFacade`, `IHardPointsFacade`, `IRepairableFacade`, `RepairableFacade`, `IDestroyFacade`, `IDeathReplicaFacade`, `DeathReplicaFacade`, `IUnitExplosionFacade` |
| `Battle/Health/Data` | `IHealthData`, `ResearchHealthData`, `HardPointHealth`, `HardPointHealthSettings` |
| `Battle/Health/HardPoints` | `HardPointModel`, `IReadOnlyHardPointModel`, `IHardPointTarget`, `IHardPointStatus`, `HardPointTarget`, `HullTarget`, `HardPointHealthBudget`, `HardPointType`, `HardPoint`, `IHardPoint`, `IHardPointProvider` |
| `Battle/Health/Shield` | `ShieldVisuals`, `IShieldTarget`, `IShieldView`, `Shield`, `ShieldImpactBuffer`, `ShieldSurfaceClipJob` |
| `Battle/Health/Repair` | `RepairService`, `FieldRepairService`, `IRepairSourceFacade`, `RepairSourceFacade`, `RepairProfile`, `RepairRangeComponent` |
| `Battle/Health/Effects` | `IUnitExplosionService`, `UnitExplosionService`, `UnitExplosionKind`, `IHardPointExplosionPool`, `HardPointExplosionPool`, `IHullScorchBlastPool`, `HullScorchBlastPool`, `HullBlastLimits`, `UnitHullScorchBlasts`, `IHullBlastSpots`, `IFighterExplosionPool`, `FighterExplosionPool`, `VfxScreenSize`, `ExplosionVfx`, `UnitExplosionView`, `ShockwaveView`, `ShockwaveRefraction*`, `HullDamageService` + settings (plan 03) |
| `Battle/Health/Wreck` | `IUnitWreckService`, `UnitWreckService`, `UnitWreckData`, `WreckCutPlan`, `UnitWreckView` |
| `Battle/Entities/Shared` | `IEntityStatus` (new) |
| `Battle/Orders` | `IHardPointHoverObserver` |
| `Battle/Combat` | `UnitMuzzleBlasts`, `IMuzzleBlastPool`, `MuzzleBlastPool`, `WeaponHardPoint`, `FighterTorpedoHardPoint`, `MissileInterceptorHardPoint` |
| `Battle/Abilities` | `IonStunView` |
| `Ui/Hud/UnitOverlays` (`EmpireAtWar.Ui.Hud`) | `HealthOverlayUi`, `IHealthOverlayView`, `HealthOverlayUiController`, `HardPointOverlayUi`, `IHardPointOverlayView`, `HardPointOverlayUiController`, `HardPointOverlayModel`, `HardPointOverlayData`, `HardPointOverlayEntry`, `HardPointMarkerData`, `HardPointMarkerLayout`, `HardPointMarkerView`, `HardPointIconImage`, `HardPointTargetRing` |

- `ShipDestroyFacade`, `SquadronDestroyFacade`, `SquadronReplicaDeathFacade` stay with their entities.

### Rename map

- `IHardPointModel → IHardPointTarget`; `HardPointAdapter → HardPointTarget`; `ShieldComponent → ShieldVisuals`
- `HealthOverlayPresenter → HealthOverlayUiController`; `HealthOverlayView → HealthOverlayUi`; `HardPointOverlayPresenter → HardPointOverlayUiController`; `HardPointOverlayView → HardPointOverlayUi`
- From plan 03 (agreed): `IHealthFacade → IDamageableFacade`; `IHealthDamageFacade → IDamageObserverFacade`; `IEntityDestroyFacade → IDestroyFacade`; `IReplicaDeathFacade → IDeathReplicaFacade`; `HealthReplicaDeathFacade → DeathReplicaFacade`
- Optional, with the project-wide non-UI `*View` decision: `UnitExplosionView → UnitExplosionEffect`, `ShockwaveView → ShockwaveEffect`, `UnitWreckView → UnitWreck`, `IonStunView → IonStunEffect`
- Name check: `IHardPointTarget`, `HardPointTarget`, `ShieldVisuals`, `HardPointTargets`, `IEntityStatus`, `HealthOverlayUi*`, `HardPointOverlayUi*` → 0 existing uses (text search 2026-12-02).

### Splits, merges, deletes

- Split `HealthComponent` → `HardPointTargets` (actor: combat targeting). Split files: `HealthComponent.cs` (2 types), `HealthOverlayView.cs` (2), `HardPoint.cs` (2).
- Delete: `IHardPointsSource`, `HardPointsFacade`, `IHardPointOverlayLayout`, `OnFullyRepaired`, `IHealthComponent.Equal`, `IRepairSourceFacade.TargetsChanged`, `IHealthModelObserver.Owner`, legacy bases (F9), `[Serializable]` on models.
- Add: `IEntityStatus`. No new adapter layer.
- No merges (F13, F16 documented why).

### Interfaces (C6)

- Keep (feature boundary): `IHealthModelObserver`, `IHealthComponent`, `IHealthTooltipObserver`, `IHealthAudioEvents`, `IHealthUpgrade`, `IShieldTarget`, `IHardPointStatus`, `IReadOnlyHardPointModel`, `IHardPointTarget` (2 impls), all facades, `IUnitExplosionService`, `IUnitWreckService`, `IHardPointExplosionPool`, `IFighterExplosionPool`, `IHardPointHoverObserver`.
- Keep as test seams only (1 impl, same feature, fakes exist): `IHullBlastSpots`, `IHullScorchBlastPool`, `IShieldView`, `IHardPointOverlayView`, `IHealthOverlayView`.
- Delete: `IHardPointsSource`, `IHardPointOverlayLayout`.

### Order of work (for synthesis)

1. Pure moves + one namespace (no behaviour change); move `.meta` with MonoBehaviours (`HealthComponent`, `HardPoint`, `Shield`, views, `RepairRangeComponent`) through Unity-aware tooling.
2. Renames + dead-code deletes (F6, F7, F9).
3. `IEntityStatus` step 1–2; `HardPointTargets` extraction; facade wrapper removal (F11).
4. HUD overlays to `Ui/Hud` with plan 19; `IHardPointHoverObserver` to Orders.
5. Optional: `IEntity.Status` retype (step 3).

### Affected tests (list only, not run)

- `Health`: `HealthModelTests`, `HardPointOverlayPresenterTests`, `HardPointMarkerLayoutTests`, `HardPointMarkerViewTests`, `HealthOverlayAnchorTests`, `HardPointExplosionPoolTests`, `HullScorchBlastPoolTests`, `ShieldComponentBoostTests`, `RepairServiceTests`, `FieldRepairServiceTests`, `WreckCutPlanTests`, `HardPointDestructionVfxPrefabTests`, `ShipExplosionPrefabTests`, `UnitWreckAssetDependencyTests`, `WreckMaterialSyncTests`.
- `Ships`: `UnitHullScorchBlastsTests`, `UnitMuzzleBlastsTests` (→ Combat), `UnitHullDamageSyncTests`, `ShipAssetIntegrityTests`, `ShipSystemHardpointTests`, `HardPointPlacementToolTests`, hero/ship prefab fixtures reading `ShipUnits`.
- `IHealthModelObserver` fakes (54): Abilities (`ShipAbilityServiceTests`, `SuperWeaponTests`, `HarmonicBombTests`…), BattleInput (`UnitOrderServiceTests`, `SelectionQueryTests`…), Combat (`WeaponCandidateTests`, `BoltTestRig`…), EnemyAi, Audio, Economy, Capture, Core. Steps 1–2 touch only those implementing `Owner`; step 3 touches all.
- `IHardPointModel` rename: 58 test files. `OnFullyRepaired` delete: `HealthModelTests:726`.
- Categories: `Health`, `Ships`, `Combat`, `Abilities`, `BattleInput`, `EnemyAi`, `Squadrons`, `Networking`, `Ui`, `Composition` (`RealEntityCompositionTests`).

## Risks

- MonoBehaviour moves/renames (`HealthComponent`, `HardPoint`, `Shield`, `RepairRangeComponent`, `UnitWreckView`, overlay views) touch every unit prefab via script GUID → move with `.meta`; renames only through Unity tooling.
- Serialized property `<ShipUnits>k__BackingField` is named in `ShipHardPointRegistry:23` and Balance bindings → do not rename `ShipUnits`.
- `HealthPercentage` derivation (F15): `Restore` stores the given fraction; derived value may differ by float rounding. Low risk; cover with existing `HealthModelTests`.
- Replica: `NetworkTickService` sends health only when hull%/shield% change. A flat-health structure mount with `hullDamageMultiplier` 0 would lose hardpoint damage on clients. Likely, not verified (no such asset checked).
- Facade moves reverse commit `753b7ddf0` (already accepted in batch-1 decisions).

## Open questions

1. `IEntityStatus` step 3: retype `IEntity.HealthModel` → `IEntity.Status` (~35 prod files, 54 fakes shrink), or keep `IEntity.HealthModel` and accept Shared → Health as a listed exception?
2. Repair beams planned? If not, delete `IRepairSourceFacade.Targets` / `SetTargets` mirror and let tests read `RepairService`.
3. F12: keep `HealthFacade`'s authority check or `ReplicaHealthFacade`? (plan 17)
4. F16: one shared death-effects helper for the 4 entity mediators, or keep per-entity code?
5. Health ↔ Combat cycle (`DamageType`, `DamageMatrixData`, `CombatModifiers` vs `IHardPointTarget`, `HardPoint`): accept inside `Battle` (C9 exception list) or move the damage vocabulary?
6. Non-UI `*View` effect names (`UnitExplosionView`, `ShockwaveView`, `UnitWreckView`): rename project-wide or keep as legacy?

## todo answers

- `Entities/BaseEntity/EntityFacades/IHealthFacade.cs:8` — `// todo: add HasCommand<T>: bool`. Answer: agree with plan 03 F10 — one Shared extension `HasFacade<TFacade>(this IEntity)`; remove the todo from `IHealthFacade`.
- No other `todo` in scope (`grep -i todo` over the 5 folders, `ViewComponents/Health`, health facades).

## Not verified

- Serena not used: counts are whole-word text matches (files, not call sites); receivers named outside `*Health*`/`*Model*`/`*Observer*` may be missed in the member grouping.
- Diagram (procedure step 8) not generated: needs the Unity Editor.
- Whether `ShipHardPointValidator` runs over every ship prefab in a test (only `HardPointPlacementToolTests` references it).
- Co-change of the 4 entity death sequences (F16) not measured.
- F12 redundancy of `ReplicaHealthFacade`.
- No tests run.

## Reusable guidance

- Domain rules table above → `Rules/` health note or `AGENTS.md` in phase 8; none extracted yet (plan in review).
