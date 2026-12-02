---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - follow-up
---
# Q3 Combat, Health, Abilities — reworked questions

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Modules: [[TODOs/Refactoring/Clean_Architecture_Review/07_Combat]], [[TODOs/Refactoring/Clean_Architecture_Review/08_Health]], [[TODOs/Refactoring/Clean_Architecture_Review/11_Abilities]].

- Source read 2026-12-02 (`main` + working tree). Analysis only: no edits, no tests run.
- Paths are relative to `Assets/Scripts`. Counts are whole-word grep over production files (no `Tests/`) unless stated.
- Fixed rules applied: jobs/Burst/native data stay; no interface dispatch or allocation added on per-frame or per-shot paths; every option is either **move only** or **behaviour change**.

## Resolved by source check

### `CombatModifiers` facts (input for Q1, Q2, Q4)

- Shape: `sealed class`, 297 lines, events `Changed` and `CloakChanged` (`Components/CombatModifiers/CombatModifiers.cs:7,31–32`). One instance per unit, registered in `EntityFeatureBindings.RegisterCombatModifiers:107–112` and `SquadronInstaller:57–58`.
- **No Burst code reads it.** Every reader runs on the main thread. The only path into a job: `WeaponComponent.PrepareTargetSelection:782–801` folds cloak (via `EntityDetection.IsCloaked()` → `ICombatModifiersFacade`, `TargetSelectionCapture:219`) and vision into a `byte` per target group; `TargetSelectionBatch:253` copies that array into a `NativeArray<byte>` for `WeaponTargetSelectionJob`. Ship navigation reads modifier values only through `ShipMoveComponent` properties (`PaceSpeed:190`, `SpeedSample:200–202`); `Services/ShipNavigation` names no modifier member.
- Writers (production):
  - Abilities, 14 files: Cloak `SetCloaked` (`CloakAbility:14,17`), Full Salvo `SetFullSalvo` (`:17,20`), Power to Main Batteries `SetMainBatteries` + `Add` (`:18–25`), Boost Weapon Power `Add` + `SetWeaponPowerTiming` (`:19–28`), Concentrate Fire `SetFocusFire`/`ClearFocusFire` + ally `Add` (`:34,56,71,74`), Fighter Coordination (`:50,59`), Sensor Jamming (`:47,54,62`), Gravity Well anchors (`:33,45`), Ion Pulse (`:89–90,159–160,176–179`), Ion Shot (`:77–87`), Tractor Beam (`:48,53`), Assault, Lock S-Foils, `StatModifierAbility`.
  - Super weapons: `SuperWeaponFireService:85–86,119–120,169–170,336–337` (stun `Add` + `SetIonDisabled`).
  - Hazards: `HazardService:87–88,146–147` (ability and shield suppression).
  - Research: `ResearchCombatModifier:36,49–50`.
  - Structures: `DefendPlatform:169`, `MiningFacility:151` (`SetConstructionActive`, raises no `Changed`).
  - Dead: `FleetCommandService:53,55,89` (unregistered; referenced only by its own file).
- Readers: 57 production files name the type; 61 import `EmpireAtWar.Components.Combat`; 56 test files name it.
- **Hot readers** (per frame, per shot or per impact; all managed, all direct calls on the sealed class):

| Reader | Path | Frequency |
|---|---|---|
| `WeaponHardPoint.TryStartScheduledSequence:199`, `IsEmitting:205`, `GetTimingMultipliers:69–77` | every salvo start; every scheduled shot (coordinator due events) | per shot |
| `WeaponComponent` `:612,900,952,986` cloak/ion checks; `GetHitChance:1266`; `ApplyDamage:1275`; `EstimateLoss:1335` (`GetFacade` per call) | fire control, commit, damage | per frame / per shot |
| `MissileInterceptorHardPoint.Update:48,53` | `MonoBehaviour.Update` | per frame |
| `HealthModel.ApplyDamage:254`, `SquadronHealthModel:167` | every impact | per impact |
| `HealthComponent:91,190`, `SquadronHealthComponent:68,136` | shield regen tick | per frame |
| `ShipMoveComponent:128,190–202,279,316,476,506,546,582,633,762`; `ShipMoveModel.BaseSpeed:23–25` | movement tick; navigation pace reads | per frame |
| `SquadronFlightModel:79` | flight speed | per frame |
| `TargetSelectionCapture.CanAcquire:219` (via `IsCloaked()` facade lookup, cached per batch) | target selection | per frame per target entity |

- Cold readers (react to `Changed`/`CloakChanged` or UI/AI polling): `ShieldComponent`, `CloakComponent`, `ShipEngineGlowSync`, `WeaponPowerBeaconComponent`, `UnitIonStunSync`, `FogVisibilityComponent`, `SquadronIconComponent`, `SquadronFlightComponent.RefreshVision`, `RadarModel.Range`, `ShipUi`, `MiniMapUnitMarkerPresenter`, `ShipAbilityButtonUi:109`, `ShipAmbienceService:156`, `ShipSfxHandle`, `GravityWellOrderNotifier:40`, `AiOrderDeduplicator:377`, `ShipOrderTelemetry:190–191`, `ShipOrderRunner:469`, `ShipAbilitySlot:22–25`, `ShipAbilityService.Advance:420–424`.
- A namespace/folder move is a **pure move**: no `[SerializeReference]` stores `CombatModifiers`; `CombatStatModifier` is a plain `[Serializable]` struct field in ability settings and `SuperWeaponProfile` (Unity stores field names, not its namespace); no Mirror message carries it; no `typeof(...).Name` lookup.
- 35 of the 48 non-Combat files that name `CombatModifiers` import Combat **only** for it (Ships 5, Squadrons 5, Abilities 10, Entity core 3, Health 2, Vision 2, Ui 3, Audio, Hazards, SuperWeapons, Structures, dead FleetCommand).

### Ability constants (plan 07 counted 9; plan 11 said 3)

| Constant | Value | Used by | Status |
|---|---|---|---|
| `FLEET_COMMAND_DAMAGE_MULTIPLIER` | 1.1 | `Recalculate:259` | dead (only `SetFleetCommand`) |
| `FLEET_COMMAND_SPEED_MULTIPLIER` | 1.1 | `Recalculate:262` | dead |
| `FLEET_COMMAND_DAMAGE_TAKEN_MULTIPLIER` | 0.65 | `Recalculate:266` | dead |
| `FLEET_COMMAND_HULL_MULTIPLIER` | 1.2 | `HullMultiplier:127` | dead |
| `FLEET_COMMAND_SHIELDS_MULTIPLIER` | 1.1 | `ShieldsMultiplier:128` | dead |
| `FLEET_COMMAND_VISION_MULTIPLIER` | 1.5 | `VisionMultiplier:129` | dead |
| `FIGHTER_COORDINATION_SPEED_MULTIPLIER` | 1.15 | `Recalculate:263` via `AddFighterCoordination` | **live** |
| `FIGHTER_COORDINATION_ACCURACY_MULTIPLIER` | 1.2 | `AccuracyMultiplier:46–48` | **live** |
| `SENSOR_JAMMING_ACCURACY_MULTIPLIER` | 0.8 | `AccuracyMultiplier:46–48` | **live** |

- `SetFleetCommand` callers: only `FleetCommandService` (production, dead) + 8 test sites (`CombatModifiersTests:53`, `WeaponCadenceTests:136`, `WeaponRangeTests:57`, `WeaponTurnRateTests:163,165`, `HealthModelTests:569,762`, `SquadronHealthModelTests:146,152`, `ShipAbilityServiceTests:204`). Plan 11 is right: 3 live.
- Live targets: `FighterCoordinationSettings` (`Services/ShipAbilities/Abilities/FighterCoordination/FighterCoordinationSettings.cs`, today only `commandRadius`) and `SensorJammingSettings` (no fields). Each has **one** entry in `Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset` (`:661`, `:669`).
- Recommended shape (behaviour-neutral): add `speedMultiplier`, `accuracyMultiplier` to `FighterCoordinationSettings` and `accuracyMultiplier` to `SensorJammingSettings`; pass them to `AddFighterCoordination(speed, accuracy)` / `AddSensorJamming(accuracy)`; `CombatModifiers` keeps its counters and stores the value. Stacking stays "any active = one multiplier" because only one catalog entry exists per ability.
- Asset migration: write the three values explicitly into the two catalog entries (do not rely on field initializers for `[SerializeReference]` data), re-serialize only `ShipAbilityCatalog.asset`, read it back.
- Test impact: `Tests/Editor/Squadrons/FighterCoordinationModifierTests.cs:41–42,71–72,89–96,107–111` pin `1.2f` and `1.15f` → must read the values from the catalog (TEST_GUIDELINES: no pinned tuned values). Category `Squadrons`, plus `Abilities` (`ShipAbilityCatalogTests`).

### Ability cancellation map (input for Q5, Q6)

| Who ends what | When | Where | Why (code comment / doc) |
|---|---|---|---|
| `ShipOrderRunner` ends Cloak | Attack, Attack hardpoint (always, before the order is compared) | `Entities/Ship/Orders/ShipOrderRunner.cs:227,241` | cloak ends on attack orders (`ShipAbilityDefinition:34`) |
| `ShipOrderRunner` ends Cloak | Attack-move, Guard, Hunt — only after the anchored refusal check passes | `:392,408,426` | same |
| `ShipOrderRunner` ends Interdict | Retreat, before the order | `:434` | "Retreat must never soft-lock behind a gravity well" (`:433`) |
| Not ending Cloak | Move, waypoint move, Stop, Retreat, ability cast | `:221`, `:414–421`, `:460–464`, `:431–439`, `:441–458` | — |
| `ShipAbilityService.Advance` ends any ability | caster dead, ion-disabled (non-completable), hazard-suppressed, completion, duration | `Services/ShipAbilities/ShipAbilityService.cs:404–454` | generic lifecycle, not id-keyed |
| `ShipAbilityDefinition.CanPlayerCancel` lets the owner end | toggles **or** `settings is GravityWellSettings` | `Services/ShipAbilities/ShipAbilityDefinition.cs:40`; used by `ShipAbilitySlot.CanCancel:27`, `TryOwnerCancel:299–300` | "owners may end only toggles and the Interdict gravity well" (`:36–39`) |
| `ShipAbilityService.Start` type check | Concentrate Fire start gets `automatic`, `issueOrders: !replica` | `ShipAbilityService.cs:377–378` | start context, **not** a cancel rule → stays with plan 11 F2, not asked here |

- `TryCancel` refuses unless the slot is Active and `Definition.CanCancel` is set (`ShipAbilityService.cs:302–309`).
- Maintenance cost measured with `git log -G`: the cancel lines changed in **2 commits** (`57bd729e2` 2026-10-21 Cloak, `2ea42bf2c` 2026-11-17 Interdict). `CanPlayerCancel` changed once (`207122f68`), the Concentrate Fire check once (`d245b2d59`). 11 ability commits since 2026-10-01 touched `ShipOrderRunner`, but for approach/cast states, not cancel rules.

### `EstimateLoss` vs `HealthModel.ApplyDamage` (input for Q7)

- `WeaponComponent.EstimateLoss:1330–1348` + `GetHullDamageMultiplier:1351–1358`; called once per weapon hit at schedule time (`ApplyDamage:1282`), split evenly over damage ticks; summed per target by `CombatAttackCoordinator.ScheduleImpact:186–211`; read by `IsDoomed:84–86` (incoming ≥ (shields + hull) × margin) → `WeaponComponent.IsDoomed:807–809` → target eligibility byte.
- `HealthModel.ApplyDamage:247–298` applies real damage at impact time.
- Exact differences:
  1. Strikecraft target → estimate 0 (`:1333`); real damage is applied by `SquadronHealthModel`.
  2. `PrecisionStrike` → real: hull only, no shields, no class or hardpoint multiplier (`:256–261`); estimate: normal formula. Not reachable from weapons today: `WeaponsData.asset` has no `damageType: 16`; only Lucky Shot, cheats and AI scuttle use it, and they bypass weapons.
  3. Shield check → real `AbsorbsDamage:349–353` adds `!IsShieldSuppressed` and `!IsDestroyed`; estimate omits both. Equivalent in practice: suppression sets `Shields = 0` (`:359`) so `HasShields` is false.
  4. Hit on a destroyed hardpoint when **no** live hardpoint remains → real: `!IsInstalled` → hull × 1, else `DamageHardPoint` → hull × that hardpoint's `HullDamageMultiplier` (`:283–295,380`); estimate: × 1 (`:1357`). Differs only for flat-health structures whose multiplier ≠ 1 (budget ships use 1).
  5. Clamp → real hull clamps at 0 (`:398`); estimate does not (overkill sum only).
  6. Timing → estimate uses shields/hull at schedule time; real uses values at impact.
  7. Damage-taken multiplier → estimate reads the target's via `GetFacade<ICombatModifiersFacade>()` per hit (dictionary lookup); real reads its own field.
- `HealthModel`: 416 lines, pure C# (no `UnityEngine`), already over the 200-line check.

### `ReplicaHealthFacade` / `ClientAttackDataFactory` (input for Q8)

- `ReplicaHealthFacade` (`Services/Networking/ReplicaHealthFacade.cs:7–14`): `IHealthFacade` with an empty `ApplyDamage`. Only user: `ClientAttackDataFactory:12–17`, registered **client-only** (`NetworkBattleRegistrations:81`); host/offline use `AttackDataFactory` (`:38`).
- `HealthFacade` is the only other `IHealthFacade` implementation; it returns on `!IsAuthority` (`Entities/BaseEntity/EntityFacades/HealthFacade.cs:25`). `IsAuthority` is immutable per session (`OnlineSession:13`).
- All 7 production damage call sites reach `IHealthFacade`: weapons `AttackData.ApplyDamage:108`, `HarmonicBombService:183`, `SustainedBeamAbility:84`, `LuckyShotAbility:103`, `SuperWeaponFireService:283`, `CheatService:198`, `EnemyUnitCommander:640`. `HealthComponent.ApplyDamage` is called only by `HealthFacade:28`. → The authority check alone stops client damage on every path.
- **Second effect found:** `AttackData.IsFrom(IHealthFacade):111–112` compares facades by reference. `WeaponComponent.HasTarget(IHealthFacade):1241–1246` uses it. On a client every weapon group holds `ReplicaHealthFacade.Instance`, so `HasTarget(realFacade)` is always **false** there. Readers: `ShipCombatObserverFacade.IsAttacking:33` (→ `ShipThreatSense:48`, `Squadron:734`, `SquadronTargetSelector:109`, AI and `FieldRepairService` — host only), `Ship.HandleEnemyAdded:294`, `Squadron:619`, `ShipOrderTelemetry:158`.
- No visuals, prediction or allocation saving depend on it: the factory allocates the same `AttackData`.
- **Removal is not provably behaviour-neutral**: client `HasTarget`/`IsAttacking` answers would change from "never" to "real".

### `IShipAbilityFacade` members (input for Q9)

| Member | Impl (ship / squadron) | Files using it (receiver heuristic) | Canonical owner | Verdict |
|---|---|---|---|---|
| `Slots` | own list | 17 | — | keep |
| `Modifiers` | same `CombatModifiers` instance | ~19 (14 abilities, `ShipAbilitySlot:22,25`, `ShipAbilityService:420`, `ShipOrderRunner:469`, `ShipOrderTelemetry`) | `ICombatModifiersFacade.Modifiers` | duplicate access, see Q10 |
| `Health` | same `IHealthModelObserver` | ~16 (`ShipAbilitySlot:22–23`, `ShipAbilityService:404`, auto power 3, abilities 9, `UnitSaveService`, telemetry) | `IEntity.HealthModel` | duplicate access, see Q10 |
| `WorldPosition` | ship: view transform; squadron: `_flight.Centroid` | 10 | none for squadrons | keep (not a duplicate) |
| `Entity` | `IEntityLocator.GetEntity(id)`, throws after removal | ~30 | — | keep |
| `EntityId` | stored id, valid after removal | 2 | `IEntity.Id` only while registered | keep |
| `RadarRange` | snapshot of `IRadarModelObserver.Range` at construction | 2 (`AutoPowerCombatSnapshot`, `ShipOrderTelemetry`) | `IUnitCombatObserverFacade.RadarRange` exists for ships only | keep (squadrons have no other owner) |
| `PicksStrikecraft` | ship: `ShipEngagement.PicksStrikecraft`; squadron: default true | 4 | — | keep |

- Why `Modifiers`/`Health` are not simple duplicates: `ShipAbilityService.Advance` reads `slot.Owner.Health.IsDestroyed` (`:404`) and `slot.Owner.Modifiers` (`:420`) every frame for running slots, **including after the caster died**. The canonical owners are reached through `Entity`, which throws once the entity has left the locator (`ShipAbilityFacade:29`).

### Death sequences (input for Q10)

| Step | Ship `Release` `Ship.cs:219–250` | SpaceStation `SpaceStation.cs:121–125,148–172` | DefendPlatform `:130–156` | MiningFacility `:117–146` | Squadron `:890–921` |
|---|---|---|---|---|---|
| Re-entry guard | `_isReleased` | none | none | none | `_isReleased` |
| Unsubscribe, release components | yes | yes | yes | yes | yes |
| Dead layer | yes (before roster removal) | **no** | yes (inside effects block, after income release) | yes (before income release) | yes |
| Feature cleanup | `ShipService.Remove` | vision + spawn-block unregister | `_teamIncome.Release` | `_teamIncome.Release` | pace, scheduler, SFX release with explosion sound |
| Extra condition | effects only if `activeInHierarchy` | — | — | — | — |
| Event | `OnRelease(ShipType)` before explosion | `Destroyed` **after** `Release` | `OnRelease` before explosion | `OnRelease` before explosion | `Released` at end |
| Explosion | `Spawn(hull)` | `Spawn(hull, kind, DESTRUCTION_BURST_SCALE)`, renderers swap per level | `Spawn(hull)` | `Spawn(hull)` | none (fighters use `FighterExplosionPool`) |
| Wreck | `Data.Wreck`, `Data.DestroyDelay` | per faction + current level | `Data.Wreck`, `ComponentData.DestroyDelay` | same as platform | none |
| Scope teardown | `IEntityScopeRelease.Destroy(delay)` (pool-aware) | `Object.Destroy(_scope.gameObject, delay)` | same as station | same as station | pool `Released` |

- Truly shared across 4 entities: `PlayExplosion(Destruction)` + optional wreck spawn = 2 calls. Everything else differs and must stay (station timing differences deferred by the user).
- Squadron shares only the Dead layer line.

### `<Effect>Vfx` rename list (approved; move/rename only)

| Old | New | File |
|---|---|---|
| `MuzzleFlashView` | `MuzzleFlashVfx` | `Components/ViewComponents/Weapon/MuzzleFlashView.cs` |
| `ImpactEffectView` | `ImpactVfx` | `Components/ViewComponents/Weapon/ImpactEffectView.cs` |
| `IImpactEffectView` | `IImpactVfx` | `Components/Weapon/IImpactEffectView.cs` |
| `IonPulseView` | `IonPulseVfx` | `Components/ViewComponents/Weapon/IonPulseView.cs` |
| `IIonPulseView` | `IIonPulseVfx` | `Components/ViewComponents/Weapon/IIonPulseView.cs` |
| `HarmonicBombView` | `HarmonicBombVfx` | `Components/ViewComponents/Weapon/HarmonicBombView.cs` |
| `GravityWellView` | `GravityWellRingVfx` | `Components/ViewComponents/Weapon/GravityWellView.cs` |
| `ShockwaveView` | `ShockwaveVfx` | `Components/ViewComponents/Health/ShockwaveView.cs` |
| `UnitExplosionView` | `UnitExplosionVfx` | `Components/ViewComponents/Health/UnitExplosionView.cs` |
| `UnitWreckView` | `UnitWreckVfx` | `Components/ViewComponents/Wreck/UnitWreckView.cs` |
| `IonStunView` | `IonStunFieldVfx` | `Components/ViewComponents/Health/IonStunView.cs` |
| `ImpactEffectPresenter` (required, not Vfx) | `ImpactEffects` | `Components/Weapon/ImpactEffectPresenter.cs` (17 prod, 7 test files) |

- Plan 08's alternative names (`UnitExplosionEffect`, `ShockwaveEffect`, `UnitWreck`, `IonStunEffect`) are superseded by the approved `Vfx` rule.
- **No class is referenced by type name**: 0 `"Name"`, `nameof`, `typeof(...).Name` uses; none is `[SerializeReference]`; wrecks load by `UnitWreckData.PrefabKey` (`UnitWreckService:83`), not by class name.
- Prefabs reference these scripts by GUID → keep `.meta`, rename through Unity. Prefabs also carry `m_EditorClassIdentifier: Assembly-CSharp::<ns>.<Class>` (e.g. 113 `*WreckView.prefab`, 12 projectile prefabs) — editor metadata, refreshed by re-serialization; not a load key.
- **Keep prefab names and Addressables addresses** (`ExecutorWreckView`, `ProtonBeamView.prefab`, `TractorBeamView.prefab`, …): they are data keys in `UnitWreckData`/catalogs, not class names. Renaming them is a separate data migration nobody asked for.
- Code files to edit: 25 production + 6 test (`ShipAbilityServiceTests`, `ShipAbilitySymmetryTests`, `BoltTestRig`, `BattleAssetPreloaderTests`, `UnitWreckAssetDependencyTests`, `WreckMaterialSyncTests`), incl. 3 Editor tools (`AloDerivativeBuilder`, `ShipWreckBuilder`, `UnitHelperMeshStripper`). Hot paths: none (type names only).
- Out of scope (other modules): `HazardCloudView`, `HazardEffectsView`, `BattleAtmosphereView`, `CaptureRingView`, `MapDecorationView`, `IShieldView`.

### Combat ↔ Health edges (input for Q3)

- Health → Combat: **11 files**. `DamageType` (`HealthModel`, `HealthComponent`, `IHullBlastSpots`, `IShieldTarget`, `UnitHullScorchBlasts`), `DamageMatrixData` (`HealthModel`), `CombatModifiers` (`HealthModel`, `HealthComponent`, `ShieldComponent`, `RepairSourceFacade`), `WeaponProfile`/`WeaponType` (`HardPoint`, `HardPointAdapter`, `IHardPointStatus` — a hardpoint reports which weapon it carries), `IWeaponFireEvents` (`UnitMuzzleBlasts`, already proposed to move to Combat by plan 08 F14).
- Combat → Health: **25 files** (targeting reads `IHealthModelObserver`, `IHardPointModel`, `HardPoint` base, `IShieldTarget`, `IHealthFacade`). This is the natural direction: combat aims at and damages health.
- No runtime cycle: both sides are one assembly; the edge is a type-name reference only.

## Questions for the user

### 1. Where should the per-unit buff/debuff state (`CombatModifiers`) live?

- **Today:**
  - One `CombatModifiers` per unit in namespace `EmpireAtWar.Components.Combat` (`Components/CombatModifiers/CombatModifiers.cs:5–7`).
  - Abilities, super weapons, hazards, research and structures write it; 57 files read it.
  - 35 files in 17 feature folders import Combat **only** for this type.
- **Why it matters:**
  - Movement, shields, vision, audio, UI and squadron code all "depend on Combat" for one shared effect type. The dependency test would list ~35 exceptions.
- **Options:**
  - **A — keep in Combat.** No change. Cost: the 35 files stay as dependency-test exceptions. Hot paths: unchanged.
  - **B — move `CombatModifiers`, `CombatModifierHandle`, `CombatStatModifier`, `ICombatModifiersFacade` + `CombatModifiersFacade` to `Battle/Entities/Shared` (namespace + folder only).** `ResearchCombatModifier` stays out (it names Economy). Benefit: 35 files stop naming Combat; Combat's own readers then name Shared (allowed direction). Cost: `using` edits in ~61 production + ~57 test files; one mechanical commit. Risk: low — no serialized type names, no network ids (checked above). Shared becomes the owner of the effect list (13 named effects); Q4 and Fleet Command deletion shrink it first. **Move only.** Hot paths and Burst: identical (same sealed class, same calls; no job reads it).
- **Recommendation:** B, after Fleet Command deletion and Q4 — every unit kind and 12 features read it, so it is a shared unit model, not combat policy.
- **Decision needed:** A (keep in Combat) or B (move to Shared, move only)?

### 2. Add a read-only interface for modifier readers?

- **Today:**
  - Readers hold the concrete, mutable `CombatModifiers` (e.g. `ShipMoveComponent:75`, `WeaponHardPoint:26`).
  - Nothing stops a reader from calling a mutator; none does today (writer list above).
- **Why it matters:**
  - Only intent documentation. No bug found from a reader writing.
- **Options:**
  - **A — keep one concrete type.** No change.
  - **B — `ICombatModifiersObserver` for all readers.** Benefit: compile-time read-only. Cost: ~30 reader files + installer bindings. **Breaks the CPU rule**: adds interface dispatch on per-shot (`WeaponHardPoint:199,205`), per-impact (`HealthModel:254`) and per-frame (`ShipMoveComponent:279`, `MissileInterceptorHardPoint:48`) paths. Move only, but not allowed by the fixed rule.
  - **C — observer for cold readers only** (UI, audio, AI, notifications, ~12 files); hot readers keep the concrete type. Benefit: small. Cost: two ways to read the same object. Move only; hot paths unchanged.
- **Recommendation:** A — B is blocked by the fixed CPU rule and C buys too little for a second access path.
- **Decision needed:** A, B or C?

### 3. Combat and Health reference each other — remove it or document it?

- **Today:**
  - Combat → Health: 25 files (aiming at hardpoints, applying damage).
  - Health → Combat: 11 files, for `DamageType`, `DamageMatrixData`, `CombatModifiers`, a hardpoint's `WeaponProfile`, and muzzle blasts.
- **Why it matters:**
  - Only the dependency test: Health would need an exception. No build, runtime or change-cost problem found.
- **Options:**
  - **A — keep, document one narrow exception:** Health may name `DamageType`, `DamageMatrixData`, `DamageTypeProfile`, `WeaponProfile`, `WeaponType` and `CombatModifiers` (until Q1). Cost: one entry in the dependency test. Move only (no code). Hot paths unchanged.
  - **B — move the damage words to a neutral folder** (`DamageType`, `DamageTypeProfile`, `DamageMatrixData` → e.g. `Battle/Damage`). Removes 6 of 11 Health files' edges. Still leaves `CombatModifiers` (Q1), `WeaponProfile` on `HardPoint` and `UnitMuzzleBlasts`. Cost: ~40+ `using` edits (abilities, AI, tooltips also name `DamageType`); damage rules split from the weapon data they belong with. Move only; `DamageMatrixData` keeps its GUID. Hot paths unchanged.
  - **C — remove every Health → Combat edge:** B + Q1-B + move `UnitMuzzleBlasts` to Combat + take weapon info off `HardPoint`/`IHardPointStatus`. The last part changes the hardpoint API used by tooltips and targeting → behaviour/API change, largest cost.
- **Recommendation:** A — the edge is narrow, one-way in practice (Health only reads damage vocabulary), and every removal option scatters damage policy.
- **Decision needed:** A, B or C?

### 4. When Fleet Command is deleted, also delete the hull/shield/vision multipliers it alone drives?

- **Today:**
  - `HullMultiplier`, `ShieldsMultiplier`, `VisionMultiplier` are non-1 only while `SetFleetCommand(true)` (`CombatModifiers.cs:127–129`). The only production caller is the dead `FleetCommandService`.
  - Readers rescale on change: `HealthModel.RefreshStatModifiers:106–126`, `SquadronHealthModel:118–123`, `RadarModel.Range:14`, `WeaponComponent:139,223,302,480`, `WeaponHardPoint:56`, `SquadronFlightComponent:118`, `BattleTelemetry` flag `WeaponComponent:1311`.
  - 8 test sites use `SetFleetCommand` to exercise these rescale paths.
- **Why it matters:**
  - After deletion they are always 1: dead rescale code on several features, and tests that keep a dead mutator alive.
- **Options:**
  - **A — delete only Fleet Command** (service, `SetFleetCommand`, 6 constants). The three multipliers stay as constant 1. Smallest change; leaves dead code.
  - **B — also delete the three multipliers and their reader code**, and rewrite or delete the 8 test sites. Benefit: less dead code in Health, Vision, Combat, Squadrons. Cost: ~10 production + ~7 test files. Behaviour in the live game: unchanged (values are always 1 today). Counts as a behaviour change for tests (removed coverage), so its own commit. Hot paths: removes a multiply on a few reads; no new cost.
  - **C — keep the multipliers as hooks for a future aura** and move them onto `CombatStatModifier` so any ability can drive them. Behaviour change (new capability), not requested.
- **Recommendation:** B — the multipliers have had one dead source since 2026-11-15 and the rescale code costs reviews in four features.
- **Decision needed:** A, B or C?

### 5. Should ships keep "end Cloak on attack orders" and "end Interdict on Retreat" as explicit calls?

- **Today:**
  - `ShipOrderRunner` calls `TryCancel(Cloak)` in Attack, Attack hardpoint, Attack-move, Guard, Hunt (`:227,241,392,408,426`) and `TryCancel(Interdict)` in Retreat (`:434`). Full map above.
  - These lines changed in 2 commits over ~6 weeks.
- **Why it matters:**
  - Low real cost today. A new "ends on order X" ability would add one line per order method.
- **Options:**
  - **A — keep the explicit calls.** No change.
  - **B — same behaviour, named methods:** e.g. `EndCloakForAttackOrder()` and `EndGravityWellForRetreat()` on the runner (or one per rule on the ability service), still called from the same 6 places. Benefit: the rule has a name and one body. Cost: 1–2 files. Move only (refactor); verify order: Attack/AttackHardPoint cancel before matching, the other three only after the anchored refusal.
  - **C — settings flag `EndsOn` (`AttackOrder`, `Retreat`)** read by the runner once per order. Behaviour change in form (rules move to data). Cost: new enum, catalog migration for 2 entries, `[MovedFrom]`/catalog serialization risk if namespaces move in the same wave (plan 11 risk 1), one test per order kind (5 for Cloak, 1 for Retreat).
- **Recommendation:** A — two edits in six weeks do not pay for a data-driven rule; pick B only if a third ability needs the same rule.
- **Decision needed:** A, B or C?

### 6. Keep "the owner may end Interdict early" as a settings-type check?

- **Today:**
  - `CanPlayerCancel => canCancel && (isToggle || settings is GravityWellSettings)` (`ShipAbilityDefinition.cs:40`).
  - Used by `ShipAbilitySlot.CanCancel:27`, `TryOwnerCancel:299–300`, tooltip text (`ShipAbilityTooltipContent:79`), `BalanceValidation:86`.
- **Why it matters:**
  - One concrete-type check in the definition. No change in it since `207122f68` (2026-11-22).
- **Options:**
  - **A — keep.** No change.
  - **B — virtual property on settings** (`ShipAbilitySettings.OwnerMayEnd`, `GravityWellSettings` overrides to true). Code only, no asset change. Move only (same answers for every catalog entry). 2 files.
  - **C — serialized `ownerMayCancel` bool on `ShipAbilityDefinition`.** Data change: catalog migration (set for Interdict; toggles keep today's rule). Behaviour stays if migrated correctly; asset risk.
- **Recommendation:** B — removes the concrete-type check with no asset work and no behaviour change.
- **Decision needed:** A, B or C?

### 7. Where should the "is this target already doomed" damage estimate live?

- **Today:**
  - `WeaponComponent.EstimateLoss:1330–1358` copies part of `HealthModel.ApplyDamage:247–298` to predict damage of shots in flight; overkill avoidance uses it (`CombatAttackCoordinator.IsDoomed:84–86`).
  - The copies differ in 7 points (list above); only #4 (destroyed hardpoint, no live ones, multiplier ≠ 1) can matter in play.
  - `HealthModel` is 416 lines.
- **Why it matters:**
  - A change to shield overflow or hull multipliers must be made in two files in two folders.
- **Options:**
  - **A — keep in `WeaponComponent`.**
  - **B — move the estimate unchanged into Health as a static method** (`HealthDamageEstimate.Estimate(IHealthModelObserver target, …)` beside `HealthModel`, or a static on `HealthModel`). No interface change (no edit to `IHealthModelObserver` or its 54 test fakes). Cost: 2 files + `OverkillTargetingTests`. **Move only**: same formula, same per-shot cost (static call, no allocation). `HealthModel` stays pure; a separate class avoids growing it past 416 lines.
  - **C — one formula for both** (e.g. `ApplyDamage` computes through the estimate code). Behaviour change in target selection (difference #4, possibly #2). Needs new tests: estimate equals real loss for shield-only, overflow, live hardpoint, dead hardpoint with/without live ones, locked hardpoint, piercing; plus `OverkillTargetingTests` re-baselined.
- **Recommendation:** B as a separate static class — it puts the two copies side by side for review without touching gameplay.
- **Decision needed:** A, B (static class beside `HealthModel`), B' (static on `HealthModel`), or C?

### 8. Remove the client-only "no damage" facade (`ReplicaHealthFacade`)?

- **Today:**
  - Online clients build every weapon target group with `ReplicaHealthFacade.Instance` (`ClientAttackDataFactory:12–17`).
  - `HealthFacade:25` already blocks damage on clients for all 7 damage paths.
  - Side effect: client `WeaponComponent.HasTarget(facade)` is always false (`AttackData.IsFrom:111–112`), which feeds `ShipCombatObserverFacade.IsAttacking:33`.
- **Why it matters:**
  - Two mechanisms for one rule. Removing one changes what clients answer for "is this ship attacking X".
- **Options:**
  - **A — keep both.** No change.
  - **B — delete `ReplicaHealthFacade` + `ClientAttackDataFactory`; clients use `AttackDataFactory`.** Cost: 3 files, registration line. **Behaviour change** on clients: `HasTarget`/`IsAttacking` return real answers (affects any client-side reader of `ShipThreatSense`, `Squadron:734`, `SquadronTargetSelector:109`, `ShipOrderTelemetry`). Needs an online check. Hot paths: one extra branch per client impact (negligible).
  - **C — B plus keep client answers identical** by making `HasTarget` return false when `!IsAuthority`. Behaviour-neutral by construction, but adds an authority branch in Combat.
- **Recommendation:** A until "Still unknown" item 1 is answered; then B if no client reader depends on today's "never attacking".
- **Decision needed:** A now (revisit after the client check), or B/C now?

### 9. Keep `Modifiers` and `Health` on the ability caster facade?

- **Today:**
  - `IShipAbilityFacade.Modifiers` and `.Health` return the same objects as `ICombatModifiersFacade.Modifiers` and `IEntity.HealthModel` (`IShipAbilityFacade.cs:12,17`).
  - `ShipAbilityService.Advance:404,420` and `ShipAbilitySlot:22–25` read them every frame, also after the caster died and left the locator.
  - The canonical owners are reachable only through `Entity`, which throws after removal (`ShipAbilityFacade:29`).
- **Why it matters:**
  - Earlier approval said "remove verified duplicates". Source shows these are cached references the runner needs after death, not duplicated state.
- **Options:**
  - **A — keep both members**, document them as "cached owner references, valid after the caster leaves the locator". No code change.
  - **B — remove them; callers resolve through `Entity`.** Behaviour change: abilities of a dead caster throw; per-frame facade lookups (dictionary) in `Advance`. Violates the no-cast/no-workaround rule unless the runner caches them itself (which recreates the member).
  - **C — rename for intent only** (e.g. `CasterModifiers`, `CasterHealth`). Move only; ~35 files touched for a name.
- **Recommendation:** A — no member is a removable duplicate (full member table above); all 8 stay.
- **Decision needed:** Yes/no — keep all `IShipAbilityFacade` members (A)?

### 10. How much of the unit death sequence should be shared?

- **Today:**
  - Ship, SpaceStation, DefendPlatform and MiningFacility each run release → (Dead layer) → event → explosion → wreck → scope destroy; Squadron only sets the Dead layer (table above).
  - Shared by all four: 2 calls (explosion, wreck). Differences: Dead layer missing on station; event order; ship `activeInHierarchy` check; station burst scale and per-level wreck; pool-aware vs `Object.Destroy` teardown.
- **Why it matters:**
  - Little duplication today. Station differences must stay (deferred by the user).
- **Options:**
  - **A — keep per-entity code.** No change.
  - **B — small plain helper** `UnitDeathEffects.Play(hullRenderers, burstScale, wreckData, transform, wreckUserValue, delay)` doing explosion + optional wreck; injected into the 4 mediators instead of `IUnitExplosionService` + `IUnitWreckService`. Benefit: one place for "explosion hides the wreck swap". Cost: 1 new class, 4 constructors, 4 installers/tests. Move only (same calls, same order). Not a `MonoComponent`: it has no own state and no serialized fields.
  - **C — `MonoComponent` that owns `explosionHullRenderers` and implements `IUnitExplosionFacade`.** Moves a serialized field off 4 mediator types → prefab migration on every unit prefab; station swaps renderers per level. Behaviour risk; highest cost.
- **Recommendation:** A — two shared calls do not pay for a new type; choose B only if a fifth entity kind gets death effects.
- **Decision needed:** A, B or C?

## Still unknown

1. **Do online clients run code that reads `HasTarget`/`IsAttacking`?** Clients receive order state (`ClientUnitOrderReceiver:25–31`) and run squadrons as replicas (`Squadron:175`), but whether `ShipThreatSense`/`SquadronTargetSelector` tick on clients was not traced. Establish: trace who ticks `ShipOrderRunner`/states and `SquadronTargetSelector` when `IsAuthority` is false, or log `IsAttacking` calls in an online session. Blocks Q8-B.
2. **`[SerializeReference]` default for new fields** in `ShipAbilityCatalog.asset`: whether Unity applies field initializers to existing managed-reference entries. Avoided by writing values explicitly during migration; confirm by reading the asset back after the edit.
3. **Flat-health structures with a hardpoint `HullDamageMultiplier` ≠ 1** (estimate difference #4): no structure asset was opened. Establish: scan `EntityComponentData` assets' `HardPointHealth` entries. Only matters for Q7-C.
4. **`m_EditorClassIdentifier` after class renames**: assumed to be editor metadata refreshed by re-serialization (scripts bind by GUID). Confirm on one renamed prefab after the Unity rename.
5. Reference counts for `IShipAbilityFacade` members use receiver-name heuristics (`caster.`, `Owner.`…); exact call-site counts need Serena `find_referencing_symbols`.
