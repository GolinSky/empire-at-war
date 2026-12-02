---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 07 Combat — Inventory

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/07_Combat]]. Analysis only (2026-12-02).

## Method

- 113 files / 10,881 lines read under `Assets/Scripts/Components/{AttackComponent,Weapon,CombatModifiers,ViewComponents}`.
- Consumers = production files outside the 4 scope folders that name the type (whole-word text scan; `Tests` excluded, `Editor` included). Main features in brackets.
- Nested names that collide with other types (`Input`, `Result`, `Status`, `Bounds`, `Mount`) → consumers `n/a`.
- Target paths are relative to `Scripts/`. Namespace for every `Battle/Combat/**` file: `EmpireAtWar.Battle.Combat` (plan 03 precedent: sub-folder keeps the feature namespace).
- Verdicts: K keep, M move, R rename, S split, D delete. `opt` = optional.

## Components/AttackComponent → `Battle/Combat/Data` + `Battle/Combat/Targeting`

Namespace today: `EmpireAtWar.Components.AttackComponent`. Data and rules, not a component.

| Type | Kind | Lines | Purpose | Consumers | Target | Verdict |
|---|---|---|---|---|---|---|
| `AttackData` | class | 118 | One target group: health source + hardpoint list; `CanTarget`, `CanStillHit`, `ApplyDamage` | 7 (Ship 2, BaseEntity 2, Networking 2, Squadron) | `Combat/Targeting` | M; R opt `TargetGroup` |
| `IAttackDataFactory` | interface | (in `AttackDataFactory.cs`) | builds `AttackData`; 2 impls (host, `ClientAttackDataFactory`) | 11 (Ship 4, BaseEntity 2, Structures, Squadron, Networking) | `Combat/Targeting` | M, own file |
| `AttackDataFactory` | class | 32 | host impl via `IHealthFacade` | 1 (`Composition`) | `Combat/Targeting` | M |
| `AttackType` | enum | 9 | Base / MainTarget / OrderedTarget | 14 (Ship 5, BaseEntity 3, Networking 3) | `Combat/Targeting` | M |
| `TargetPreference` + `TargetPreferenceExtensions` | enum + ext | 10 + 10 | Any / Strikecraft / Ships; `Prefers` | 1 (`ShipEngagement`) | `Combat/Targeting` | M |
| `DamageMatrixData` | SO (`Data`) | 75 | accuracy, damage, shield multipliers per damage type; faction scales; miss spread | 13 (Editor/BattleSimulator 4, Enemy 3, Balance 2, Health, Squadron, Repository) | `Combat/Data` | M |
| `DamageType` | enum | 31 | damage vocabulary | 33 (Abilities 9, Health 4, Enemy 4, Balance 4, Sim 4) | `Combat/Data` | M (Health names it → accepted edge) |
| `DamageTypeProfile` | serializable class | 36 | one matrix row | 0 | `Combat/Data` | M |
| `ShipClassValues` | serializable struct | 58 | float per `ShipClass` | 0 | `Combat/Data` | M |
| `FactionBoltColor`, `FactionDamageScale` | serializable | 16, 19 | per-faction color / damage scale | 0 | `Combat/Data` | M |
| `WeaponsData` | SO (`Data`) | 107 | taxonomy rules + weapon definitions → derived `WeaponProfile`s | 17 (Abilities 7, Enemy 3, Balance 2, Ship 2) | `Combat/Data` | M |
| `WeaponDefinition` | serializable | 67 | one weapon: family, caliber, mount, variant, visual override | 1 (Balance) | `Combat/Data` | M |
| `WeaponFamilyRule`, `WeaponCaliberRule`, `WeaponMountRule` | serializable | 77, 28, 16 | base stats and scaling rules | 0 | `Combat/Data` | M |
| `WeaponFamily`, `WeaponCaliber`, `WeaponMount`, `WeaponPlatform`, `WeaponScope`, `WeaponType` | enums | 22, 10, 12, 8, 10, 144 | taxonomy | `WeaponType` 31 (Balance 9, Audio 3, Enemy 3, Abilities 3), `WeaponFamily` 4 | `Combat/Data` | M |
| `WeaponProfile` | serializable class | 150 | derived weapon stats + prefab refs + `ShipsOnly` rule | 22 (Abilities 4, Sim 3, Health 2, Ship 2, Audio 2) | `Combat/Data` | M |
| `WeaponProfileFactory` | static | 72 | family → caliber → mount → variant | 0 | `Combat/Data` | M |
| `WeaponLoadoutEntry` | serializable struct | 22 | baked hardpoint count per weapon | 8 (Enemy 4, Ship, Squadron, Platform) | `Combat/Data` | M |

## Components/Weapon → `Battle/Combat` (root, `Targeting/`), 1 file → `Platform/Diagnostics`

Namespace today: `EmpireAtWar.Components.Weapon`.

| Type | Kind | Lines | Purpose | Consumers | Target | Verdict |
|---|---|---|---|---|---|---|
| `WeaponComponent` | MB `MonoComponent<WeaponModel>` | 1,372 | targeting, fire control, reach/facing, damage, replica, telemetry (see main note) | 14 (Editor/Ship 3, Balance 2, Sim 2, `EntityBindings`, `ShipData`, `SquadronData`, Enemy) | `Combat` | S (main note) |
| `WeaponModel` | `Model` | 40 | accuracy table, max range, engagement range per class | 2 (`EntityFeatureBindings`, Sim) | `Combat` | K; drop `[VContainer.Inject]` ctor |
| `IWeaponComponent` | interface | 53 | entity-facing commands + reach queries | 14 (Ship states 9, Station, Platform, Squadron, Enemy) | `Combat` | K; drop `IComponent` base |
| `IWeaponFacing` | interface | 14 | turn angle + reach for `ShipMoveComponent` | 1 | `Combat` | K (narrow sibling read) |
| `IWeaponFireEvents` | interface | 14 | `ShotEmitted`, `MainBatterySalvoStarted` | 4 (Ship, Squadron, Enemy telemetry, `UnitMuzzleBlasts`) | `Combat` | K |
| `IWeaponTargetReplica` | interface | 24 | host→client target relay hooks | 1 (`WeaponTargetReplicaFacade`) | `Combat` | K |
| `IWeaponHitResolver` | interface | 19 | hit chance, damage scheduling, impact commit | 0 (1 impl + 3 test fakes) | `Combat` | K (test seam) |
| `IArtilleryCapability` | interface | 10 | artillery reach per class | 3 (Ship) | `Combat` | K |
| `IAutoPowerWeaponObserver` | interface | 10 | main-weapon reach for auto power | 1 (`ShipAutoPowerFacade`) | `Combat` | K |
| `ArtilleryCapability` | class | 81 | launcher + main battery reach cache | 0 | `Combat` | K |
| `WeaponEngagementRange` | static | 58 | 60% DPS coverage range | 1 (Balance) | `Combat` | K |
| `WeaponFacingSolver` | class | 375 | hull heading search; owns native sweep buffers | 0 | `Combat` | K (perf) |
| `WeaponFacingSweepJob` | Burst `IJob` | 141 | heading sweep | 0 | `Combat` | K |
| `CombatAttackCoordinator` | class, `ILateTickable` | 535 | weapon registry, salvo sequences, impact queue, overkill table, runs selection batch | 3 (`Composition`, `SimulationResetService`, `BattlePerformanceCapture`) | `Combat` | K (one feature owner, JOB rules) |
| `AttackSequenceState` | class | 84 | Ready → Emitting → Released per mount | 0 | `Combat` | K |
| `HitAccumulator` | class | 32 | even hit distribution | 2 (Sim) | `Combat` | K |
| `SiegeDamage`, `BomberTorpedoDamage` | static | 34, 28 | class multipliers vs structures / capitals | 2 each (Sim, Enemy/EnemyFaction) | `Combat` | K; merge into `WeaponDamage` opt |
| `IncomingMissile`, `IncomingMissileRegistry` | class, `ITickable` | 65, 60 | interceptable shots in flight | 0 / 2 (`Composition`, `SimulationResetService`) | `Combat` | K |
| `ImpactEffectPresenter` | class | 56 | impact surface + shield contact + impact draw | 8 (Abilities 6, SuperWeapons, `Composition`) | `Combat/Shots` | R `ImpactEffects` |
| `IImpactEffectView`, `ImpactSurface` | interface, enum | 9, 9 | humble view port; None/Shield/Armor | 0 | `Combat/Shots` | K; R opt `IImpactVfx` |
| `TargetSelectionBatch` | class | 404 | per-frame selection requests → serial or Burst job → commit | 0 | `Combat/Targeting` | K (perf) |
| `TargetSelectionCapture` | class | 290 | shared hardpoint slot table + position read for the job | 0 | `Combat/Targeting` | K — **not diagnostics** |
| `TargetOriginCapture` | class | 83 | mount transform read job | 0 | `Combat/Targeting` | K |
| `WeaponTargetSelectionJob` | Burst `IJobParallelFor` | 193 | nearest reachable candidate per request | 0 | `Combat/Targeting` | K; move `[assembly: InternalsVisibleTo]` to `AssemblyInfo.cs` |
| `TargetOriginReadJob`, `TargetSlotPositionJob` | Burst transform jobs | 23, 26 | read mount / hardpoint positions | 0 | `Combat/Targeting` | K |
| `WeaponTargetSelector` | static | 26 | planar range + yaw arc check | 0 | `Combat/Targeting` | K |
| `AttackSequenceDiagnostics` | static counters | 218 | dev counters (+ `EmittedShots` in release) | 1 (`NetworkStatsCollector`) | `Combat` | K (recorded from 9 combat files) |
| `BattleTelemetry` | static, file IO | 225 | dev CSV of shots/impacts/dreadnought hits | 1 caller (`SuperWeaponFireService`); 6 other writers share its folder name | `Platform/Diagnostics/Telemetry` | M |

## Components/CombatModifiers → `Battle/Combat/Modifiers` (open question: `Battle/Entities/Shared`)

Namespace today: `EmpireAtWar.Components.Combat` (≠ folder).

| Type | Kind | Lines | Purpose | Consumers | Target | Verdict |
|---|---|---|---|---|---|---|
| `CombatModifiers` | class (shared mutable model) | 297 | every unit stat modifier and disable flag | 48 (Abilities 13, Ship comps 5, Squadron comps 5, BaseEntity 4, Health 3, Squadron 3, …) | `Combat/Modifiers` | K; see F10/F11 |
| `CombatModifierHandle` | class | 16 | one application, stack key | 10 (Abilities 9, SuperWeapons) | `Combat/Modifiers` | K |
| `CombatStatModifier` | serializable struct | 48 | multiplier set | 16 (Abilities 13, SuperWeapon, Saves, SuperWeapons) | `Combat/Modifiers` | K |
| `ResearchCombatModifier` | class, `IInitializable` | 67 | faction research → modifier | 1 (`EntityFeatureBindings`) | `Combat/Modifiers` | K |

## Components/ViewComponents → 5 features + Map + delete

Namespaces today: `EmpireAtWar.ViewComponents.{Health, Weapon, Squadrons, Station, Selection, Wreck}` + root `EmpireAtWar` (`DrawCircle`).

| Type | Kind | Lines | Purpose | Consumers | Feature → target | Verdict |
|---|---|---|---|---|---|---|
| `Health/WeaponHardPoint` | MB : `HardPoint` | 325 | weapon mount: arc, turn, cadence, shot emission | 16 (Editor/Ship 7, Balance 4, AloImport 2) | Combat → `Battle/Combat` | M |
| `Health/MissileInterceptorHardPoint` | MB : `HardPoint` | 66 | point-defense missile interception | 1 (Balance) | Combat → `Battle/Combat` | M |
| `Health/FighterTorpedoHardPoint` | MB : `WeaponHardPoint` | 44 | one torpedo per attack run | 0 | Squadrons → `Battle/Squadrons` | M |
| `Health/HardPoint` (+ `IHardPointProvider` in same file) | MB + interface | 144 | hardpoint health, destruction VFX | 16 (Editor/Ship 8, Balance 3) | Health → `Battle/Health` | M; split file |
| `Health/IHardPoint` | interface | 26 | hardpoint contract; 2 impls | 1 | Health | M |
| `Health/Shield`, `ShieldImpactBuffer`, `ShieldSurfaceClipJob` | MB, class, Burst job | 218, 86, 49 | shield shell VFX + clip | `Shield` 25 | Health → `Battle/Health/Shield` | M |
| `Health/ExplosionVfx`, `UnitExplosionView` | MB | 118, 31 | unit and hardpoint explosions | 6, 3 (UnitExplosion) | Health → `Battle/Health/Explosion` | M; R opt `UnitExplosionVfx` |
| `Health/ShockwaveView`, `ShockwaveRefractionFeature`, `ShockwaveRefractionPass` | MB, URP feature, pass | 114, 27, 82 | death shockwave refraction (feature on 3 URP renderer assets) | 4 (UnitExplosion, Abilities, `Composition`) | Health → `Battle/Health/Explosion` | M; R opt `ShockwaveVfx` |
| `Health/IonStunView` | MB | 98 | ion pulse arc field | 0 (only `IonPulseView`) | Abilities → `Battle/Abilities` | M; R opt `IonStunFieldVfx` |
| `Wreck/UnitWreckView` | MB | 174 | pooled wreck GPU animation | 4 (Editor/Rendering 2, AloImport, UnitWreck) | Health → `Battle/Health/Wreck` | M; R opt `UnitWreckVfx` |
| `Weapon/ShotEffect` | abstract MB | 239 | pooled shot visual, lease, impact, interception | 4 (Abilities 2, SuperWeapons, Sim) | Combat → `Battle/Combat/Shots` | M |
| `Weapon/BoltShot`, `BeamShot`, `MissileShot`, `IonPulseShot` | MB : `ShotEffect` | 27, 205, 107, 95 | shot prefab types (`IonPulseShot` only on `SuperWeaponData.asset`) | `BeamShot` 3 (Abilities 2) | Combat/Shots | M |
| `Weapon/BeamVisuals`, `MuzzleFlashView` | MB | 178, 73 | beam layers; muzzle flash | 0 | Combat/Shots | M; R opt `MuzzleFlashVfx` |
| `Weapon/ShotEffectCache`, `ShotEffectPool`, `IShotVisuals`, `BoltShotVisuals` | classes + interface | 166, 122, 20, 38 | per-prefab storage, per-mount lease, draw port (2 impls) | `ShotEffectCache` 1 (Networking stats) | Combat/Shots | K |
| `Weapon/ShotPoolPrewarmer` | class, `ITickable` | 279 | runtime pool growth **and** roster prewarm at loading | 4 (CoreGame startup, SimulationReset, Networking stats, `Composition`) | Combat/Shots + `Battle/Flow` | S (F6) |
| `Weapon/BoltFlightBatch`, `BoltFlight`, `BoltLayer`, `BoltParticleJob`, `BoltPose`, `BoltLook` | batch + plain + Burst | 142, 202, 192, 46, 12, 12 | GameObject-free bolts | `BoltFlightBatch` 3 (SuperWeapons, SimulationReset, `Composition`) | Combat/Shots | K (perf) |
| `Weapon/ImpactEffectView` | MB | 56 | shared impact particle buffers | 3 (`Composition` 2, BattleService) | Combat/Shots | K; R opt `ImpactVfx` |
| `Weapon/GravityWellEmitter` | MB, facade impl | 59 | Interdictor dome particles | 3 (Balance, BaseEntity, Ship) | Abilities | M |
| `Weapon/GravityWellView` | MB | 58 | selected-only gravity well ring | 3 (Abilities) | Abilities | M; R opt `GravityWellRingVfx` |
| `Weapon/HarmonicBombView` | MB | 169 | Seismic Charge visuals; wave radius source | 3 (Abilities) | Abilities | M; R opt `HarmonicBombVfx` |
| `Weapon/IonPulseView`, `IIonPulseView` | MB + interface (1 impl) | 38, 10 | ion pulse ring | 1 (Abilities) | Abilities | M; D interface opt (C6, same feature) |
| `Squadron/FighterHardPoint` | MB, `IHardPoint` | 114 | fighter body + aim point | 4 (Squadron comps 2, Sim, Editor/Squadron) | Squadrons | M |
| `Squadron/FighterPoseBatch`, `FighterPose`, `FighterPlacementJob`, `FighterBankJob` | batch + Burst | 152, 15, 22, 22 | fighter transform writes, LateTick −2000 | `FighterPoseBatch` 4 | Squadrons | M |
| `Squadron/SFoilsComponent`, `ISFoilsComponent` | MB + interface | 25, 7 | S-foil animation | 2 / 1 | Squadrons | M; K interface (AGENTS `IXComponent`) |
| `Station/StationLevelComponent`, `StationLevelArt`, `StationMount`, `HardPointHealthObserver` | MB, MB, struct, class | 87, 17, 15, 19 | station level art and hardpoint art | 3, 2, 1, 0 | Structures → `Battle/Entities/SpaceStation` | M |
| `Rendering/DrawCircle` | MB, namespace `EmpireAtWar` | 35 | line circle on `Prefabs/Vfx/Environment/Borders.prefab` | 0 code; 1 test (`SerializedReferenceTests`) | Map → `Battle/Map` | M |
| `Selection/ISelectableView` | interface | 6 | — | 0 code, 0 assets | — | **D** |

## Counts after moves

| Destination | Files |
|---|---|
| `Battle/Combat` (root + `Data/` + `Targeting/` + `Modifiers/` + `Shots/`) | 81 (+3 new from the `WeaponComponent` split, +1 `AssemblyInfo.cs`) |
| `Battle/Health` | 11 |
| `Battle/Squadrons` | 8 |
| `Battle/Abilities` | 6 |
| `Battle/Entities/SpaceStation` | 4 |
| `Battle/Map` | 1 |
| `Platform/Diagnostics` | 1 |
| delete | 1 |
