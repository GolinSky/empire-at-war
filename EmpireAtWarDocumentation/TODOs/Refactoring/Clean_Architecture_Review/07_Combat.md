---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 07 Combat — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only (2026-12-02); no source edits, no tests run. Applies `User decisions`, `Decisions after batch 1` and `Corrections after batch 1` of the parent plan.

## Scope

- `Components/AttackComponent` (25 files), `Components/Weapon` (32), `Components/CombatModifiers` (4), `Components/ViewComponents` (52, 7 sub-folders).
- 113 files / 10,881 lines, all read. Full type table → [[TODOs/Refactoring/Clean_Architecture_Review/07_Combat - Inventory]].

## First-pass leads (verdicts)

| Lead | Verdict | Evidence |
|---|---|---|
| `WeaponComponent` 1,373 lines, several actors | **Confirmed** | 1,372 lines, 10 interfaces, ≥5 actors in its last 15 commits (C8 table) |
| Big files: `CombatAttackCoordinator` 536, `TargetSelectionBatch` 404, `WeaponFacingSolver` 375, `WeaponHardPoint` 325 | **Confirmed** | 535 / 404 / 375 / 325. Only `WeaponComponent` needs a split; the others are one actor (perf/fire timing) |
| `ViewComponents` mixed bag, 7 namespaces | **Changed** | 6 `EmpireAtWar.ViewComponents.*` + root `EmpireAtWar` (`DrawCircle`). Holds 5 features + Map + 1 dead interface |
| 3-way cycle `AttackComponent ↔ Weapon` (4/32), `AttackComponent ↔ ViewComponents` (8/32), `ViewComponents ↔ Weapon` (37/12) | **Changed** | File-level `using` counts: `AttackComponent → Weapon` **0**, `Weapon → AttackComponent` 15 (one-way, the "4" was nested `WeaponFacingSolver.Mount` colliding with `WeaponMount`); `AttackComponent → ViewComponents` 4 (prefab refs `ShotEffect`/`BeamShot` in data), back 16; `Weapon → ViewComponents` 5, back 11 |
| `AttackComponent` is data + rules, not a component | **Confirmed** | 0 MonoBehaviours; 2 SOs, 9 serializable rule classes, 9 enums, `AttackData` (runtime target group) |
| `BattleTelemetry` writes files from a component folder (D5) | **Confirmed** | `File.WriteAllText` on scene unload/quit, static, `#if UNITY_EDITOR \|\| DEVELOPMENT_BUILD` |
| Performance code justifies structure | **Confirmed** | Accepted exceptions listed under Proposal |
| `ShipClass`, `FactionType` used in damage rules | **Confirmed** | `ShipClassValues`, `SiegeDamage`, `BomberTorpedoDamage`, `WeaponEngagementRange`; `DamageMatrixData.GetFactionDamageMultiplier`, `WeaponsData.GetProfile(type, faction)`. Also `StructureKind` from `Services.Saves` in `SiegeDamage` (plan 03 exception 3) |
| Abilities are the top consumer (97) | **Changed** | Abilities never touch `WeaponComponent`. They use `CombatModifiers` (13 files), `CombatStatModifier` (13), `DamageType` (9), `WeaponsData` (7), `ImpactEffectPresenter` (6), shot prefabs, and 5 ability views parked in `ViewComponents/Weapon` |

## Pipeline

One frame, battle scope (orders from `LifecycleOrders`, see plan 02):

```
Update / Tick (order 0)
  WeaponComponent.Tick (per unit)          FireTurnedSalvos → group sort 1 s → idle mount past _retryAt
      → CombatAttackCoordinator.QueueTargetSelection → TargetSelectionBatch.Queue (+ TargetOriginCapture.Register)
  BoltFlightBatch.Tick                     advance bolts (visual only; damage already scheduled)
  IncomingMissileRegistry.Tick             prune landed/intercepted
  ShotPoolPrewarmer.Tick                   grow shot stock, 0.5 ms (2 ms with demand)
  MissileInterceptorHardPoint.Update, ShotEffect.Update (MonoBehaviour)
PostTick
  BoltFlightBatch.PostTick                 BoltParticleJob per layer → particles
LateTick
  FighterPoseBatch            (−2000)      fighter poses for this frame
  CombatAttackCoordinator     (−1000)
    1 TargetSelectionBatch.Process (try/finally clears requests)
        capture: WeaponComponent.PrepareTargetSelection (rebuild stale candidates, group eligibility:
                 vision, cloak, wreck, doomed) → slot positions job + origin job → copy candidate arrays
        < 8 requests: serial evaluate;  ≥ 8: WeaponTargetSelectionJob (Burst, Complete same frame)
        apply → WeaponComponent.CommitTargetSelection (version/generation/live re-check, else serial fallback)
              → Engage → WeaponHardPoint.TurnTowards → now or _turningSalvos
              → WeaponHardPoint.Attack → BeginSequence → EmitScheduledShot:
                   hit roll (HitAccumulator) → aim (shield-resolved) → ShotEffect.GetFlightSeconds
                   → IncomingMissile (interceptable) → IShotVisuals.Play (best effort)
                   → events ShotEmitted / MainBatterySalvoStarted / AttackEmitted (vision reveal)
                   → IWeaponHitResolver.ApplyDamage → damage formula → ScheduleImpact × ticks (+ overkill estimate)
    2 due events (serial < 64 records, collected ≥ 64): further salvo shots; impacts →
        WeaponComponent.CommitImpact → AttackData.ApplyDamage → IHealthFacade.ApplyDamage (Health)
    3 dev: BattlePerformanceCapture.RecordCombatWorkload
  ShipSfx (1000), Navigation (2000)
```

- Network client (`_followsHost = !IMatchSession.IsAuthority`): `AddTarget`/`ResetTarget` ignored; host relays `TargetAdded`/`TargetReset` through `IWeaponTargetReplicaFacade` → `HostWeaponTargetSender` → `ClientCombatEventReceiver` → `AddReplicaTarget` with `AttackData` built by `ClientAttackDataFactory` on `ReplicaHealthFacade.Instance` (no-op `ApplyDamage`). Selection, firing and visuals run unchanged; no vision reveal; damage arrives through health replication.
- Teardown: `BOLT_FLIGHT_DISPOSE` / `FIGHTER_POSE_DISPOSE` (1100, wrong anchor per plan 02); `CombatAttackCoordinator` has no dispose order (default).

## WeaponComponent breakdown

`Components/Weapon/WeaponComponent.cs`, 1,372 lines, implements `IWeaponComponent`, `IInitializable`, `ITickable`, `IWeaponHitResolver`, `IWeaponFireEvents`, `IWeaponFacing`, `IRespawnable`, `IAutoPowerWeaponObserver`, `IWeaponTargetReplica`, `IArtilleryCapability`.

| Group | Lines | Actor | Content |
|---|---|---|---|
| Constants | 29–47 | mixed | range factors (movement), retry/opening spread (fire control), sort interval, ship contact factor (targeting) |
| Fields | 49–132 | — | identity 49–60, config 62–74, candidate table 75–92 + 102–121, **main target pair** 94–97, turning salvos 123, flags 125–131 |
| Events, accessors | 134–146 | — | `ShotEmitted`, `MainBatterySalvoStarted`, `TargetAdded`, `TargetReset`, `AttackDistance`, artillery, `PreferredTarget` |
| Construct + configure | 148–185 | composition | 17 injected deps; `ConfigureWarheads/UnitFaction/Artillery` called by installers |
| Initialize | 187–238 | designer data | profiles per mount, `hardPoint.SetData` (10 args), prewarm, engagement ranges, loadout preference, debug circle |
| Lifecycle | 240–297 | — | `Respawn`, `OnDestroy`, `Release` (clears everything, calls `SetMainTarget(null,false)`) |
| Modifier/event relays | 299–325 | VFX, telemetry, vision | `OnModifiersChanged` → retime; `OnShotEmitted` → `BattleTelemetry.RecordShot`; `OnAttackEmitted` → `IVisionService.Reveal` |
| Target list commands | 327–399 | orders + AI + network | `AddTarget`, `AddReplicaTarget`, `ResetReplicaTarget`, `RemoveTargetsOf`, `ApplyTarget` |
| Main target + strikecraft rules | 401–477 | combat design | `CanAcquire`, **`SetMainTarget` 404–408**, `IsStrikecraftOrdered`, `IgnoresStrikecraft`, `GetSelectionPreference`, `CanEngage`, ships-near refresh, `GetLoadoutPreference` |
| Reach queries | 479–608 | ship movement / AI | `GetEngagementRange`, `HasEnoughRange`, `IsWithinReach`, `MainBatteryReaches` (65 lines), `TryGetHardPointApproach`, `CanUseSiegeApproach`, `CanEngageMainWeapon` |
| Facing | 610–664 | ship movement | `GetFiringTurnAngle`, static `CollectFacingTargets` |
| Main block maintenance | 666–732 | targeting perf | `ResetTarget`, `ApplyReset`, `SwitchMainCandidates`, `PrependGroup`, `RemoveFirstGroup` |
| Tick | 734–767 | fire control | turned salvos, group sort, queue selection |
| Batch hooks + overkill tiers | 769–827 | targeting perf | `TargetVersion`, `Candidate*` arrays (read by the batch), `PrepareTargetSelection`, `IsDoomed`, `SetSpreadFire`, `IsCrowded` |
| Serial selection | 829–895 | targeting | `TryFireWeapon` |
| Commit + engage | 897–994 | fire control | `CommitTargetSelection`, `Engage`, `FireTurnedSalvos`, `AttackOrDelay`, `HasFiringSolution`, `DelayRetry` |
| Subscriptions, invalidation | 996–1039 | targeting | `Subscribe`, `UnsubscribeIfUnused`, `InvalidateCandidates`, `CancelWaits`, `OnGroupDestroyed` |
| Candidate table | 1041–1238 | targeting perf | `AddGroupCandidates`, `SortListedGroupsByDistance`, `MoveBlockToStart`, `EnsureCandidates`, `RebuildCandidates` (clears destroyed main via `SetMainTarget`), `AddCandidates`, `ReleaseCandidates` |
| Lookups | 1240–1262 | targeting | `HasTarget`, `HasSameSource`, `GetTargetPosition` |
| Damage | 1264–1358 | balance design | `GetHitChance`, `ApplyDamage` (faction scale, bomber, siege, ticks), `CommitImpact` (+ telemetry 1296–1318), `EstimateLoss` ("mirrors `HealthModel.ApplyDamage`"), `GetHullDamageMultiplier` |
| Misc | 1360–1370 | — | `IsTargetValid`, `PendingSalvo` |

- Paired-state check: `_mainAttackData` / `_mainIsOrdered` written only in `SetMainTarget` (404–408); 5 callers (295, 346, 385, 676, 1171). **Confirmed** compliant with [[Rules/RUNTIME_STATE_SAFETY]].
- Other pairs checked: `_hasMainBlock` ↔ candidate block (stale only while `_candidatesDirty`, and every reader rebuilds first); `_engagedGroups[i]` stale refs only compared by reference. No new risk found.

### Proposed split (actor-based, no per-frame cost)

| New / kept type | Kind | Takes lines | Actor | Notes |
|---|---|---|---|---|
| `WeaponTargets` | plain C#, `internal sealed`, `Combat/Targeting` | 327–477, 996–1039, 1240–1253 (~230) | combat design + orders | Owns main target, listed groups, subscriptions, strikecraft rules, ships-near, spread fire. **Single writer**: one private field `MainTarget { AttackData Group; AttackType Type }` replaces `_mainAttackData` + `_mainIsOrdered` (RUNTIME_STATE_SAFETY "prefer deriving the flag"); `IsOrdered => Type == OrderedTarget`. Only `SetMain`/`ClearMain` assign it |
| `WeaponCandidateTable` | plain C#, `internal sealed`, `Combat/Targeting` | 666–732, 769–827, 1041–1238 (~330) | targeting perf | Slot/group arrays, version, dirty flag, prepend/insert/sort/rebuild. Rebuild drops a destroyed main by calling `WeaponTargets.ClearMain()` — still the one writer |
| `WeaponReach` | plain C#, `internal sealed`, `Combat` | 479–664 (~190) | ship movement / AI | Owns `WeaponFacingSolver` + facing weights; reads hardpoint list, `CombatModifiers`, `WeaponModel`, view `Transform`, `WeaponTargets` (focused hardpoint, `IgnoresStrikecraft`) |
| `WeaponDamage` | static, `Combat` | 1274–1286 + `SiegeDamage` + `BomberTorpedoDamage` | balance design | Pure damage formula; `EstimateLoss` moves to `HealthModel` (F5) |
| `WeaponComponent` (kept MB) | `MonoComponent<WeaponModel>` | ~350 | fire control + lifecycle | `[SerializeField] hardPoints, rangeMultiplier`, `Construct`, `Initialize/Release/Respawn`, `Tick`, retry/turning salvos, `Commit*`, `Engage`, serial `TryFireWeapon`, `IWeaponHitResolver` (delegates to `WeaponDamage`), events, replica entry points (`_followsHost` gate), interface methods forward to `WeaponReach`/`WeaponTargets` |
| `WeaponModel` (kept) | `Model` | +`PreferredTarget` | — | Remove `[VContainer.Inject]` ctor: register `builder.Register(r => new WeaponModel(r.Resolve<DamageMatrixData>().CopyAccuracy()), Lifetime.Singleton)` in `EntityFeatureBindings.RegisterWeapons`. Cannot take `WeaponProfile` (Unity types) → `GetLoadoutPreference` becomes static beside `WeaponEngagementRange` |

- Per-frame cost: delegation calls only; all three plain classes built once in `Construct`; no new allocation; the batch reads `weapon.Candidates.Slots` (one extra field hop) instead of `weapon.CandidateSlots`.
- Consumer impact: none. `IWeaponComponent`, `IWeaponFacing`, `IArtilleryCapability`, `IAutoPowerWeaponObserver`, `IWeaponTargetReplica` stay on `WeaponComponent`.
- Network replica stays in the component (4 small methods); a class for it would not pay.
- Telemetry stays inline under `#if`; only the static writer moves (F7).

## Contracts

### Exposed

| Contract | Consumers (prod, outside scope) | Both sides | Verdict |
|---|---|---|---|
| `IWeaponComponent` (13 members, derives `IComponent`, `IMonoComponent`) | 14: Ship states 9 (`ShipEngagement`, `AttackTargetState`, `AttackMoveState`, `Guard/Hunt/IdleState`, `ShipOrderRunner`), `Ship`, `SpaceStation`, `DefendPlatform`, `Squadron`, `StationaryAttackFacade`, `ShipCombatObserverFacade`, Enemy `ShipOrderTelemetry` | Commands used by mediators/states (`AddTarget`, `ResetTarget`, `HasTarget`, `SetSpreadFire`); reach queries only by Ship states (`GetEngagementRange`, `HasEnoughRange`, `IsWithinReach`, `MainBatteryReaches`, `TryGetHardPointApproach`, `CanUseSiegeApproach`, `PreferredTarget`, `AttackDistance`) | K; drop `IComponent` (plan 01); ISP split opt (F17) |
| `IWeaponFacing` | `ShipMoveComponent` | narrow sibling read (AGENTS) | K |
| `IWeaponFireEvents` | `Ship`, `Squadron`, `ShipOrderTelemetrySource`, `UnitMuzzleBlasts` | events with `Transform` muzzle | K |
| `IWeaponTargetReplica` → `IWeaponTargetReplicaFacade` | Networking 4 (`HostWeaponTargetSender`, `ClientCombatEventReceiver`, `AbandonedPlayerTakeover`, `WeaponTargetRecord`) | message carries ids; `AttackData` rebuilt client-side → C4 compliant | K |
| `IArtilleryCapability`, `IAutoPowerWeaponObserver` | Ship 3, `ShipAutoPowerFacade` | narrow reads | K |
| `IAttackDataFactory` (2 impls) | 11 (states, mediators, `WeaponTargetReplicaFacade`, Networking) | client impl swaps the health facade | K; own file |
| `AttackData`, `AttackType` | Ship, BaseEntity, Networking, Squadron | — | K |
| `CombatModifiers` via `ICombatModifiersFacade` (concrete, mutable) | 48 files | see F10/F11 | K (AGENTS-prescribed) |
| `ImpactEffectPresenter`, `ShotEffect`, `BeamShot`, `BoltFlightBatch`, `WeaponsData` | Abilities 6, SuperWeapons 3 | concrete classes, battle scope | K; rename presenter |
| `CombatAttackCoordinator`, `IncomingMissileRegistry`, `ShotPoolPrewarmer`, `BoltFlightBatch` | `SimulationResetService` (clear all), `Composition` | reset path calls `ClearPendingAttacks`, `Clear` | K |
| `AttackSequenceDiagnostics`, `ShotEffectCache` stats | `NetworkStatsCollector`, `ShotPoolStats` | read-only counters | K |
| `BattlePerformanceCapture.RecordCombatWorkload` | consumed by Combat | capture reads `CombatAttackCoordinator.JOB_SELECTION_THRESHOLD`, `TARGET_JOB_BATCH_SIZE`, `COLLECTED_DUE_THRESHOLD` (`BattlePerformanceCapture.cs:639–641`) → **cycle confirmed** (plan 01 F6) | F8 |

### Consumed

| Contract | Owner | Use |
|---|---|---|
| `IHealthModelObserver`, `IHardPointModel`, `IHealthFacade`, `IHardPointsFacade`, `IShieldTarget`, `HardPoint` base, `HealthModel.DEAD_HARDPOINT_HULL_SHARE` | Health (plan 08) | targets, damage, shield impact, hull share |
| `IEntity`, `IEntityTransformFacade`, `IUnitTypeFacade`, `IStructureKindFacade`, `IsCloaked()` | Entity core (plan 03) | positions, telemetry name, siege, cloak |
| `IVisionService` | Vision (plan 15) | acquire check, firing reveal |
| `IPlayerRoster`, `PlayerId`, `IMatchSession` | Players (plan 03) | hostility, faction, authority |
| `ISelectionModelObserver`, `DebugRangeCircleFactory` | Selection (plan 12) | debug range circle |
| `IFighterAttackRunObserver` | Squadrons (plan 09) | `FighterTorpedoHardPoint` |
| `ShipData`, `SquadronData`, `DefendPlatformData`, `SpaceStationData`, `HangarBay`, `FactionCatalog`, `BattleDefinition`, `BattleAssetPreload` | Ship, Squadrons, Structures, Economy, Flow | **only** `ShotPoolPrewarmer.PrewarmRosterAsync` (F6) |
| `IFactionResearchModelObserver` | Economy (plan 13) | `ResearchCombatModifier` |
| `SfxProfile` | Audio | `HarmonicBombView` (moves to Abilities) |
| `StructureKind` (`Services.Saves`) | Saves → Structures (plan 03 exc. 3) | `SiegeDamage` |

### CombatModifiers: writers and readers

- Writers (prod): Abilities 13 files (cloak, ion pulse, anchors, jamming, focus fire, full salvo, main batteries, weapon power, stat modifiers), SuperWeapons (`SetIonDisabled` ×4, stun), `FleetCommandService` (`SetFleetCommand`), `HazardService` (ability + shield suppression), `ResearchCombatModifier`, mediators `DefendPlatform`/`MiningFacility` (`SetConstructionActive`), `SuperWeaponStunSave` (builds a `SuperWeaponStun` that writes — plan 03 exception 2).
- Readers subscribed to `Changed`/`CloakChanged`: 15 (Health ×2, Shield, Cloak, EngineGlow, ShipMove, WeaponPowerBeacon, SquadronFlight, SquadronHealth ×2, SquadronIcon, FogVisibility, UnitIonStunSync, `WeaponComponent`, `ShipUi`). Models reading values: `HealthModel`, `ShipMoveModel`, `SquadronFlightModel`, `SquadronHealthModel`, `RadarModel`.
- Contract is sound for its purpose (AGENTS "From outside": abilities write the shared model, components react). Every writer is an effect source (ability, super weapon, hazard, aura, research) except the construction flag (F11).

## Findings

| # | Rule | File / evidence | Finding | Fix |
|---|---|---|---|---|
| F1 | S1, C2 (C8) | `Components/Weapon/WeaponComponent.cs` | 1,372 lines, 10 interfaces, actors: balance (`9916c9ff8`, `f868cde59`, `1940d5dd8`), fire control (`2d2ac5195`), targeting/orders (`16cc53d86`, `504d831f3`), ship movement (`00289bca2`, `a0bc9955d`, `f71b35269`), perf (`e6c6e868a`), VFX (`8bb9b4447`) | Split (above) |
| F2 | C4 | `AttackComponent/WeaponDefinition.cs`, `WeaponFamilyRule.cs`, `WeaponProfile.cs`, `WeaponProfileFactory.cs` name `ShotEffect`/`BeamShot`; `Weapon/*` ↔ `ViewComponents/Health/WeaponHardPoint` | Folder cycles exist only because one feature is spread over 3 folders | Becomes internal to `Battle/Combat`. Direction: `Targeting`/root → `Data`; root → `Shots`; `Shots` → `Data`, `Targeting`. One accepted back-edge `Data → Shots` (prefab references in designer data; typed refs keep Inspector safety) |
| F3 | S1, P9, X9 | `Components/ViewComponents/*` | 52 files for Combat (21), Health (11), Abilities (6), Squadrons (8), Structures (4), Map (1), dead (1) | Move per feature ([[TODOs/Refactoring/Clean_Architecture_Review/07_Combat - Inventory]]) |
| F4 | D1, C4 | Health → Combat: `HealthModel`/`HealthComponent` (`DamageType`, `DamageMatrixData`, `CombatModifiers`), `IHardPointStatus`/`HardPointAdapter` (`WeaponProfile`, `WeaponType`), `IShieldTarget`, `UnitMuzzleBlasts`; Combat → Health: health observers, `HardPoint` base, `IShieldTarget` | `Battle/Combat ↔ Battle/Health` two-way at feature level | Right direction: Combat → Health. Health may name only `Combat/Data` (`DamageType`, `DamageMatrixData`, `WeaponProfile`, `WeaponType`) and `Combat/Modifiers`. Record as dependency-test exception; no code change |
| F5 | A4 true duplication | `WeaponComponent.EstimateLoss` 1330–1358: "Mirrors HealthModel.ApplyDamage" | Any change to shield overflow / hull multiplier must be made twice | `HealthModel.EstimateLoss(damage, damageType, hardPointId)` (pure, plan 08); `WeaponComponent` calls it. Same cost per scheduled impact |
| F6 | S1, D1 | `ViewComponents/Weapon/ShotPoolPrewarmer.cs` 709–808 | Runtime pool growth (combat VFX) + roster prewarm at loading (names 8 Ship/Squadron/Structure/Flow types, `BattleAssetPreload`) | Split: `ShotRosterPrewarm` → `Battle/Flow` beside `BattleAssetPreload` (plan 02 #12); caller `BattleStartupSequence:71`. Keep `ShotPoolPrewarmer` runtime part (`CreateVisuals`, `Tick`, `RequestPrewarm`, `CompletePrewarmAsync`, `WarmLoadout`) |
| F7 | D5, X1 (main F9) | `Components/Weapon/BattleTelemetry.cs` | File IO + `SceneManager`/`Application.quitting` hooks inside combat; 6 other writers (`ShipOrderTelemetry`, `EnemyAiTelemetry`, `BattleMapTelemetry`, `AutoPowerTelemetry`, `SquadronTelemetry`, `NetworkStatsCollector`) repeat `Path.Combine(persistentDataPath, "BattleTelemetry", …)` | Move to `Platform/Diagnostics/Telemetry`. Opt: one `BattleTelemetryFiles.CreatePath(suffix)` for the 7 writers |
| F8 | C4 | `Services/Timing/BattlePerformanceCapture.cs:639–641` ↔ `CombatAttackCoordinator.cs:252–278` | Timing ↔ Combat cycle (plan 01 F6) | Add `TargetThreshold`, `TargetBatchSize`, `DueThreshold` fields to `CombatWorkload`; combat fills them where it already records. Capture then names no combat type. Simpler than a new static setter |
| F9 | C2 decision | `Weapon/WeaponModel.cs:22` `[VContainer.Inject]`; unused `using VContainer;` in `CombatAttackCoordinator`, `IncomingMissileRegistry`, `ResearchCombatModifier`, `FighterPoseBatch` | Model imports the container (plan 02 #20 confirmed) | Factory registration; delete 4 usings |
| F10 | S2, C2, CCP | `CombatModifiers/CombatModifiers.cs` 297 lines | Knows 13 named effects; hard-codes ability balance (`FLEET_COMMAND_*` ×6, `FIGHTER_COORDINATION_*` ×2, `SENSOR_JAMMING_ACCURACY_MULTIPLIER`); history = ability commits (`a5458acc9`, `2ea42bf2c`, `ce4363536`, `3e1bf299a`, `ecf62c17a`). Read by 12 features, not only combat | One actor (effect design) → no split. Opt: move the 9 constants into ability data. Open question on name/home |
| F11 | S4, contract | `CombatModifiers.SetConstructionActive` (152) | Only mutator that does not raise `Changed`; duplicates `ConstructionComponent.IsConstructing`, synced by 2 mediators | Raise `Changed` (consistency). Opt: read-only `ICombatModifiersObserver` for ~30 reader files (C6 allows: feature boundary) |
| F12 | AGENTS Architecture (legacy names) | `Weapon/ImpactEffectPresenter.cs`; `WeaponHardPoint.WeaponPresenter` (53) + `SetData(… weaponPresenter …)` (116, leftover of `046f79e89`); 8 effect `*View` MonoBehaviours | Non-UI Presenter/View names | `ImpactEffects`, `HitResolver`; effect rule + optional renames (Proposal) |
| F13 | dead code | `ViewComponents/Selection/ISelectableView.cs` | 0 code refs, 0 asset refs | Delete |
| F14 | AGENTS one type per file | `AttackComponent/AttackDataFactory.cs` (+`IAttackDataFactory`), `ViewComponents/Health/HardPoint.cs` (+`IHardPointProvider`); `WeaponTargetSelectionJob.cs:8` holds `[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]` | — | Split files; `Combat/AssemblyInfo.cs` |
| F15 | X9, main F7 | Namespaces `Components.AttackComponent`, `Components.Weapon`, `Components.Combat` (folder `CombatModifiers`), `ViewComponents.*` ×6, root `EmpireAtWar` | Namespace ≠ folder, 10 roots | `EmpireAtWar.Battle.Combat` for all Combat sub-folders; others per target feature |
| F16 | C6 | 1-impl interfaces: `IIonPulseView`, `ISFoilsComponent`, `IImpactEffectView`, `IWeaponHitResolver`, `IArtilleryCapability`, `IAutoPowerWeaponObserver` | — | Delete `IIonPulseView` opt (impl + only caller both in Abilities after move). Keep the rest: AGENTS `IXComponent` / narrow sibling reads, or test fakes (`IWeaponHitResolver` 3 fixtures, `IImpactEffectView` humble view) |
| F17 | S4 | `IWeaponComponent` | Two client groups (see Contracts) | Opt split `IWeaponTargeting` + `IWeaponReach`; `AttackTargetState`, `GuardState`, `AttackMoveState` need both → low value; keep one interface now |
| F18 | domain rules | see below | 3 user rules spread over 3 features; one without a direct test | Document as explicit rules (phase 8) |
| F19 | static mutable state | `BattleTelemetry` (4 statics), `AttackSequenceDiagnostics` (~30 static counters) | Dev-only (`#if`) except `EmittedShots` (release, network overlay) | Accepted exception; record |
| F20 | RUNTIME_STATE_SAFETY | `ResearchCombatModifier.Dispose` unsubscribes but never removes `_applied` | If a pooled entity re-runs `Initialize` on the same `CombatModifiers`, research applies twice | **Not verified** whether entity scopes re-run `Initialize` on reuse; check in plan 09/10 |

### Domain rules (keep explicit)

| Rule (user) | Enforced at | Test |
|---|---|---|
| Every ship weapon is targetable (in `HealthComponent.ShipUnits`) | Health data on prefabs; `WeaponHardPoint : HardPoint` | `ShipAssetIntegrityTests.RepairedShip_EveryHardPointIsTargetableAndHasHealth`, `BattleBindingTests.RosterAudit_BuildsEveryUnit_WithEveryWeaponTargetable`, per-ship `*ShipTests` |
| Ships ignore squadrons except AA corvettes/frigates | Combat: `WeaponProfile.ShipsOnly`, `WeaponComponent.IgnoresStrikecraft` (heavy guns skip strikecraft while ships are near unless ordered), `GetLoadoutPreference` → `PreferredTarget`; Ship: `ShipEngagement.DefersStrikecraft`/`IsPreferred`, `IShipThreatSense.PicksStrikecraft` (commit `b73a68332`) | `WeaponCandidateTests.HeavyGuns_SkipStrikecraftWhileFightingShipsUnlessOrdered`, `WeaponTaxonomyTests.ShipGuns_OnlyLasersAndPointDefenseCanTargetStrikecraft`, `BattleSimulationTests.ShipGuns_OnlyLasersAndPointDefenseFireAtStrikecraft` |
| Point defense covers 360° | `WeaponHardPoint.SetData`: `_isFullCircle = profile.Family == PointDefense` → `MinYaw/MaxYaw = ±180` (`b73a68332`, 2026-12-01) | Only `WeaponTurnRateTests.TurnTowards_CrossesRearSeamOnlyForFullCircleMounts`; **no test found** asserting a PD mount reports ±180 whatever its authored arc (Likely gap) |

## SRP + Common Closure (C8)

| Group | Recent changes (git) | One group per change? | Actors | Verdict |
|---|---|---|---|---|
| `WeaponComponent` + `WeaponModel` + `ArtilleryCapability` + `WeaponFacingSolver` | 15 commits: damage rules, opening volley, targeting freeze, spread fire, facing, main battery hold, muzzle blast | No: damage changes also hit `SiegeDamage`/`BomberTorpedoDamage`; facing changes also hit Ship states | ≥5 | Split (F1) |
| `CombatAttackCoordinator` + `TargetSelectionBatch` + captures + jobs | `16cc53d86` freeze fix, `e6c6e868a` job audit, `3e4207e7e`/`e84297792` low-FPS cadence, `205afa55e` late shots | Yes | perf / fire timing | Keep |
| Weapon data (`AttackComponent`) + `WeaponsData.asset` | `ccd55ef4d`, `1f7a80851`, `572b20905`, `4c248f0b2`, `578f1b9ec`, `892c99e3d`, `3fa52ed49` | Yes (asset + rule class) | balance designer | Keep, move to `Combat/Data` |
| `CombatModifiers` + ability writers | `a5458acc9`, `2ea42bf2c`, `ce4363536`, `3e1bf299a`, `e18290ca9`, `b19830c53` | No: new ability = ability class + `CombatModifiers` + `WeaponHardPoint.GetTimingMultipliers` | effect design | Accept (AGENTS shared model); F10 constants opt |
| Shot pipeline (`ShotEffect*`, `ShotPoolPrewarmer`, bolts, beams) | `bd5c4d106`, `205afa55e`, `3e4207e7e`, `92630fb4c`, `130ce38ab`, `dff5d8082` | Mostly; roster stock changes with unit rosters | VFX/perf + loading | Split roster part (F6) |
| `ViewComponents` as a folder | `b73a68332` (PD arc), `8b2aa45eb` (Seismic), `010f3793a` (hardpoint fire), `96253ef69`/`c6c5135a1` (shield), `4c248f0b2` (squadrons) | No | 5 features | Disperse (F3) |

## Proposal

### Target tree

```
Battle/Combat/                 EmpireAtWar.Battle.Combat
  WeaponComponent, WeaponModel, WeaponReach*, WeaponDamage*, IWeapon* (6), ArtilleryCapability,
  WeaponEngagementRange, WeaponFacingSolver, WeaponFacingSweepJob, WeaponHardPoint, MissileInterceptorHardPoint,
  AttackSequenceState, HitAccumulator, CombatAttackCoordinator, IncomingMissile, IncomingMissileRegistry,
  AttackSequenceDiagnostics, AssemblyInfo*, CombatBindings (plan 03) + combat facades (plan 03)
  Data/        WeaponsData, WeaponDefinition, *Rule ×3, WeaponProfile, WeaponProfileFactory, taxonomy enums ×6,
               WeaponLoadoutEntry, DamageMatrixData, DamageTypeProfile, DamageType, ShipClassValues,
               FactionBoltColor, FactionDamageScale
  Targeting/   AttackData, IAttackDataFactory, AttackDataFactory, AttackType, TargetPreference(+Extensions),
               WeaponTargets*, WeaponCandidateTable*, TargetSelectionBatch, TargetSelectionCapture,
               TargetOriginCapture, WeaponTargetSelectionJob, TargetOriginReadJob, TargetSlotPositionJob, WeaponTargetSelector
  Modifiers/   CombatModifiers, CombatModifierHandle, CombatStatModifier, ResearchCombatModifier
  Shots/       ShotEffect, BoltShot, BeamShot, MissileShot, IonPulseShot, BeamVisuals, MuzzleFlashView,
               ShotEffectCache, ShotEffectPool, IShotVisuals, BoltShotVisuals, ShotPoolPrewarmer,
               BoltFlightBatch, BoltFlight, BoltLayer, BoltParticleJob, BoltPose, BoltLook,
               ImpactEffects (was ImpactEffectPresenter), IImpactEffectView, ImpactSurface, ImpactEffectView
Battle/Health/                 HardPoint, IHardPointProvider*, IHardPoint, Shield/ (3), Explosion/ (5), Wreck/UnitWreckView
Battle/Abilities/              GravityWellEmitter, GravityWellView, HarmonicBombView, IonPulseView, IIonPulseView, IonStunView
Battle/Squadrons/              FighterHardPoint, FighterTorpedoHardPoint, FighterPoseBatch, FighterPose, FighterPlacementJob,
                               FighterBankJob, SFoilsComponent, ISFoilsComponent
Battle/Entities/SpaceStation/  StationLevelComponent, StationLevelArt, StationMount, HardPointHealthObserver
Battle/Map/                    DrawCircle
Battle/Flow/                   ShotRosterPrewarm*
Platform/Diagnostics/Telemetry/ BattleTelemetry
(* new or split-out)
```

- `TargetSelectionCapture` stays in Combat: it is the hardpoint slot table the Burst job reads, **not** diagnostics (corrects plan 01's grouping).
- `AttackSequenceDiagnostics` stays in Combat: recorded from 9 combat files; moving it makes each of them name Platform. `BattleTelemetry` alone goes to `Platform/Diagnostics`.

### Rename map

| Old | New | Required? |
|---|---|---|
| namespaces `EmpireAtWar.Components.AttackComponent`, `.Components.Weapon`, `.Components.Combat`, `EmpireAtWar.ViewComponents.Weapon` | `EmpireAtWar.Battle.Combat` | yes (with the move) |
| `EmpireAtWar.ViewComponents.{Health,Wreck}`, `.Squadrons`, `.Station`, root `EmpireAtWar` (`DrawCircle`) | target feature namespace | yes |
| `ImpactEffectPresenter` | `ImpactEffects` | yes (AGENTS: no Presenter outside UI) |
| `WeaponHardPoint.WeaponPresenter`, param `weaponPresenter` | `HitResolver`, `hitResolver` | yes (leftover of `046f79e89`) |
| `ShotPoolPrewarmer.PrewarmRosterAsync` + helpers | `ShotRosterPrewarm.PrewarmAsync` (`Battle/Flow`) | yes (F6) |
| `AttackData`, `AttackDataFactory`, `IAttackDataFactory` | `TargetGroup`, `TargetGroupFactory`, `ITargetGroupFactory` | optional (code already says "group") |
| `CombatModifiers` | `UnitModifiers` | optional (open question 1) |

### Effect naming rule (proposed, AGENTS phase 8)

- A MonoBehaviour that only draws a spawned or pooled effect → `<Effect>Vfx` (precedent `ExplosionVfx`).
- A shot prefab type keeps `<Kind>Shot` (`BoltShot`, `BeamShot`, `MissileShot`, `IonPulseShot`).
- A plain class that drives effects → `<Effect>Effects` or a service name. Never `View`/`Presenter` outside UI.
- Optional renames (only when asked): `MuzzleFlashView → MuzzleFlashVfx`, `ImpactEffectView → ImpactVfx` (+ `IImpactEffectView → IImpactVfx`), `IonPulseView → IonPulseVfx`, `HarmonicBombView → HarmonicBombVfx`, `GravityWellView → GravityWellRingVfx`, `ShockwaveView → ShockwaveVfx`, `UnitExplosionView → UnitExplosionVfx`, `UnitWreckView → UnitWreckVfx`, `IonStunView → IonStunFieldVfx`.
- MonoBehaviour renames: move/rename `.cs` with `.meta` through Unity; script GUID keeps prefab references.

### Splits and merges

- `WeaponComponent` → `WeaponComponent` + `WeaponTargets` + `WeaponCandidateTable` + `WeaponReach` + `WeaponDamage` (actors in the table above).
- `ShotPoolPrewarmer` → runtime part (combat VFX) + `ShotRosterPrewarm` (battle loading).
- `EstimateLoss` → `HealthModel` (Health owns the damage-landing rule).
- Merge opt: `SiegeDamage` + `BomberTorpedoDamage` into `WeaponDamage` (same actor: balance; both always read together in `ApplyDamage`; `SiegeDamage.IsEligibleTarget` also used by `CanUseSiegeApproach` and EnemyFaction → keep its public API).
- No merge of the 3 position captures (`TargetSelectionCapture`, `TargetOriginCapture`, `FighterPoseBatch`): different owners and job shapes (A4).

### Interfaces

- Delete: `ISelectableView`; `IComponent` base on `IWeaponComponent` (plan 01); `IIonPulseView` opt.
- Add opt: `ICombatModifiersObserver` (read-only view for the ~30 reader files).
- Move (plan 03): `ICombatModifiersFacade`, `CombatModifiersFacade`, `IUnitCombatObserverFacade`, `IWeaponReachFacade`, `IWeaponTargetReplicaFacade` + impl, `IsCloaked()` → `Battle/Combat`.
- Keep: everything else (see F16).

### Accepted exceptions (performance or design; rule bent)

| Structure | Rule bent | Why / source |
|---|---|---|
| `TargetSelectionBatch` reads `WeaponComponent` internal arrays (`CandidateSlots`, `CandidateGroupIndices`, `GroupEligibility`) and calls `internal` commit methods | S4, encapsulation | `NativeArray.Copy` from managed arrays; [[Rules/UNITY_JOBS_AND_THREADING_RULES]] reference pattern |
| One battle-wide `CombatAttackCoordinator` owns every weapon's sequences, impacts and job buffers | S1 smell (535 lines) | JOB rule "one feature-level owner"; due microbenchmark 2026-11-26 (`COLLECTED_DUE_THRESHOLD = 64`) |
| `CombatAttackCoordinator`, `TargetOriginCapture`, `ShotEffectPool` use concrete `WeaponHardPoint` | S5 | hot path, same feature |
| Static counters `AttackSequenceDiagnostics`, static `BattleTelemetry` | no static mutable state | dev-only `#if`; `EmittedShots` feeds release network overlay |
| `WeaponProfile` holds `ShotEffect`/`BeamShot` prefab refs | D1 (data → visuals) | Inspector type safety for designers |
| Unity types (`Transform`, `Vector3`, `Time`, `Random`) in `CombatAttackCoordinator`, `IncomingMissileRegistry`, targeting classes | — | C10 decided: allowed; only `XModel : Model` pure (`WeaponModel` is) |
| `FIGHTER_POSE_LATE_TICK (−2000) → COMBAT_LATE_TICK (−1000)` | lifecycle-order todo | frame pipeline, plan 02 keeps it |
| `TargetSelectionBatch.Process` clears in `finally` | — | [[Rules/RUNTIME_STATE_SAFETY]] incident 2026-11-27 |

### Dependency test seed (C9)

- `Battle/Combat/Data` names nothing in `Battle/Combat` except `Shots` prefab types (exception F2).
- `Battle/Health` may name `Battle/Combat/Data` and `Battle/Combat/Modifiers` only (exception F4).
- `Battle/Combat` names no `Platform/Networking`, `EnemyAi`, `Ui`; may name `Platform/Diagnostics` (telemetry, capture).
- `Services/Timing` / `Platform/Diagnostics/Performance` names no `Battle/Combat` type after F8.

### Tests affected (list only, not run)

- Combat (`Editor/Combat`, 29 files): `WeaponCandidateTests` (reflection on `_mainIsOrdered`, `_candidate*`, `_attackDataList`, `_retryAt`, `_turningSalvos`, `_facingWeights`, `_engagedGroups` → retarget to `WeaponTargets`/`WeaponCandidateTable`; keep `DestroyedOrderedMainTarget_ClearsTheOrder` as C7 safety test), `CombatAttackCoordinatorSelectionTests` (`_targetSelection`, `CaptureTargetSelections`), `CombatAttackCoordinatorDueTests`, `OverkillTargetingTests` (F5), `WeaponFiringRevealTests`, `WeaponRangeTests`, `WeaponFacingSolverTests`, `WeaponCadenceTests`, `WeaponTurnRateTests`, `WeaponTaxonomyTests`, `WeaponTargetSelectionJobTests`, `WeaponTargetSelectionDistanceParityTests`, `TargetOriginCaptureTests`, `ShotEffectPoolLifecycleTests`, `BoltFlightSchedulingTests` (dispose anchor, plan 02), `BoltParticleSimulationTests`, `BeamVisualsTests`, `IncomingMissileTests`, `HitAccumulatorTests`, `AttackSequenceStateTests`, `BomberTorpedoDamageTests`, `CombatModifiersTests`, `FullSalvoModifierTests`, `FactionDamageScaleTests`, `ModelMuzzleFlashTests`, `WeaponLoadoutBakeTests`, `CombatMatchupTests`.
- Category moves: `ShieldBoostFadeTests`, `ShieldImpactBufferTests`, `ShieldSurfaceClipParityTests` test Health types → `Health` category; `AttackMoveEngagementTests` is Orders.
- Other folders naming scope namespaces: Ships 30, Squadrons 13, Abilities 13, Health 9, EnemyAi 7, Balance 5, Navigation 4 (`ShipPursuitTests`, `ShipStopTests`), Core 4 (`SerializedReferenceTests` for `DrawCircle` and renamed MonoBehaviours, `RealEntityCompositionTests`), Ui 3, Vision 2, Networking 2, Map 2, Capture 2, BattleSimulator 2, GameFlow 1, Audio 1.
- Plan 01 side: `BattlePerformanceCaptureReportTests` (F8).
- New test (gap): point-defense mount reports `MinYaw −180 / MaxYaw 180` for any authored arc.
- Categories: `Combat`, `Ships`, `Squadrons`, `Abilities`, `Health`, `EnemyAi`, `Balance`, `Navigation`, `Core`, `Composition`, `Ui`, `Vision`, `Networking`, `Map`, `Capture`, `Simulation`, `GameFlow`, `Audio`.

### Order of work (for synthesis)

1. Pure moves + namespaces (one feature per commit: Health, Squadrons, Abilities, Structures, Map parts of `ViewComponents`, then Combat) — Unity-aware moves for MonoBehaviours/SOs.
2. Small fixes: F8, F9, F11 (`Changed`), F13, F14, F12 required renames.
3. `ShotRosterPrewarm` split (F6), `BattleTelemetry` move (F7).
4. `WeaponComponent` split (F1) + `EstimateLoss` move (F5) with `Combat` tests updated in the same change.

## Risks

- **`WeaponComponent` split touches the 2026-11-27 incident code.** Move `SetMainTarget` semantics first (single field `MainTarget`), keep `WeaponCandidateTests` destroyed-target cases green before any other change.
- Reflection-based tests (15 Combat files use `BindingFlags.NonPublic`) break on field moves; C7 allows only state-corruption tests to keep reflection.
- MonoBehaviour/SO moves (`WeaponComponent`, `WeaponHardPoint`, `ShotEffect` subclasses, `DamageMatrixData`, `WeaponsData`, `ShockwaveRefractionFeature` on 3 URP renderer assets) must keep `.meta` GUIDs; class renames must match file names.
- `IonPulseShot` is referenced only by `SuperWeaponData.asset`; keep it with `ShotEffect` (base class) to avoid an Abilities → Combat/Shots → Abilities loop.
- Namespace change of `AttackType`/`DamageType` enums: values unchanged; check Mirror message serialization uses values, not type names (Likely fine, not verified).
- Renaming `CombatModifiers` touches 48 prod + 56 test files.

## Open questions

1. `CombatModifiers`: keep in `Battle/Combat/Modifiers` (plan 03) or move to `Battle/Entities/Shared` as `UnitModifiers`? 12 features read it; abilities, hazards, fleet command, super weapons and research write it.
2. Move the 9 hard-coded ability multipliers (Fleet Command ×6, Fighter Coordination ×2, Sensor Jamming ×1) from `CombatModifiers` into ability data assets?
3. Adopt the `<Effect>Vfx` naming rule and do the 9 optional renames now, or only the required ones?
4. Rename `AttackData → TargetGroup`?
5. One namespace `EmpireAtWar.Battle.Combat` for all Combat sub-folders (plan 03 precedent) — confirm.
6. `EstimateLoss` → `HealthModel` (Combat calls Health for the estimate) — accept?
7. Add read-only `ICombatModifiersObserver` for readers, or keep one mutable type (AGENTS wording)?

## todo answers

- No `// todo`, `todo:review`, `FIXME` or `HACK` comment in the 113 files (grep `-i "todo|fixme|hack"`, 2026-12-02). Nothing to answer.

## Contradictions with plans 01–03

- Plan 01 groups `AttackSequenceDiagnostics` and `TargetSelectionCapture` with diagnostics. `TargetSelectionCapture` is the targeting slot table (runtime gameplay); `AttackSequenceDiagnostics` stays in Combat. Only `BattleTelemetry` moves to `Platform/Diagnostics`.
- Plan 01 F6 fix: agree on direction; propose `CombatWorkload` fields instead of `SetCombatThresholds(...)`.
- Plan 03 places `CombatModifiers` in Combat; its consumer spread argues for `Battle/Entities/Shared` (open question 1).
- Main plan lead "Abilities top consumer (97)" — abilities reach no weapon internals.

## Not verified

- Counts are whole-word text scans over files (Serena not used); nested names (`Input`, `Result`, `Status`, `Bounds`, `Mount`) excluded by hand.
- UML diagram (procedure step 8) not generated: needs the Unity Editor.
- F20: whether pooled entities re-run `ResearchCombatModifier.Initialize` on the same `CombatModifiers`.
- `CombatAttackCoordinator` dispose order relative to entity release: code reading suggests `Unregister` after `Dispose` is safe (owner maps cleared), not run.
- Point-defense 360° test gap: grep only.
- Mirror serialization of `AttackType`/`DamageType` after a namespace move.
- Line ranges are as of 2026-12-02 (`main` at `fea0d9827` + working tree).
