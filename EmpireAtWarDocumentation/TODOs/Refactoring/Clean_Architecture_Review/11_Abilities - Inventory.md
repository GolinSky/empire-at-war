---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 11 Abilities — Inventory

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/11_Abilities]]. Analysis only (2026-12-02).

- Method: every `.cs` in scope read in full. Consumers = production files outside the declaring file naming the type (whole-word Grep, excl. `Tests`, `Editor`); `T` = test files. Serena used to confirm dead `AutoPowerCombatSnapshot.Decide`.
- Verdict: K keep, R rename, M move, S split, D delete. Target folders → main note `Proposal`.
- Measured: **123 files / 7,236 lines** (ShipAbilities 91 / 4,341; Entities/SuperWeapon 13 / 972; Services/SuperWeapons 9 / 602; Entities/Cheats 4 / 911; Services/Cheats 6 / 410).

## Framework (`Services/ShipAbilities`, root)

| Type | Kind | Lines | Purpose | Consumers (prod / T) | Verdict |
|---|---|---|---|---|---|
| `ShipAbilityService` | class (`ITickable`, `ILateDisposable`, `IShipAbilityTargeting`, `IShipAbilityCommandHandler`) | 500 | local target pick + authority execute + lifecycle runner + replica + save restore + target rule | 18 / 11 (Networking 3, Tutorial 2, Ship, Squadron, ShipUi, Saves, Enemy, Audio, Notifications, BattleService) | S (F1) |
| `IShipAbility` | iface | 10 | strategy `Start(caster, definition, target)` | 37 / 7 | K |
| `IStoppableShipAbility` | iface | 7 | `Stop()` | 11 / 6 | K |
| `ICompletableShipAbility` | iface | 7 | `IsComplete` | 4 / 2 | K |
| `IAdvancingShipAbility` | iface | 7 | `Advance(dt)` | 7 / 1 | K |
| `IFiringShipAbility` | iface | 14 | authority fire event + replica fire | 2 / 0 | K (1 impl, but replication contract) |
| `IReplicaPersistentShipAbility` | marker iface | 7 | replica restore may restart the effect | 12 / 1 | K |
| `IShipAbilityInterruptionPolicy` | iface | 8 | survives caster death / hazard | 4 / 1 | K |
| `IShipAbilityRemainingTime` | iface | 8 | save/tooltip remaining time | 3 / 0 | K |
| `ITargetedShipAbility` | iface | 10 | running target (claims, network) | 8 / 1 | K |
| `IShipAbilityReadiness` | settings iface | 9 | extra readiness | 5 / 0 | K |
| `IShipAbilityTargetRule` | settings iface | 10 | target filter | 8 / 0 | K |
| `IShipAbilityTargetPriority` | settings iface | 13 | auto target rank | 3 / 0 | K |
| `IShipAbilityDamageEstimate` | settings iface | 10 | `UntilLethal` sharing | 4 / 0 | K |
| `IShipAbilityAutoUseRule` | settings iface | 10 | auto start rule | 6 / 1 | K |
| `IShipAbilityAutoStopRule` | settings iface | 10 | auto stop rule | 3 / 1 | K |
| `IShipAbilityFactory` | iface | 7 | create ability from definition | 2 / 6 (fakes) | K (test seam) |
| `ShipAbilityFactory` | class | 12 | `definition.Settings.CreateAbility(deps)` | 1 / 3 | K |
| `IShipAbilityTargeting` | iface | 24 | local pick state for input/UI | 9 / 3 (UnitOrders 2, Input, Tutorial, UnitOrderFeedback, CinematicCamera, UnitActions, SuperWeapon) | K, moves to the new picker (F1) |
| `ShipAbilityDefinition` | `[Serializable]` | 49 | UI text, timing, targeting, auto power, `[SerializeReference]` settings | 30 / 21 | K; `CanPlayerCancel` names `GravityWellSettings` (F3) |
| `ShipAbilitySettings` | abstract `[Serializable]` | 42 | per-ability config + `CreateAbility` | 25 / 5 | K |
| `ShipAbilityCatalog` | SO (`Data`) | 17 | `ShipAbilityId → definition`, auto power tuning | 10 / 20 | K |
| `ShipAbilityId` | enum | 35 | 28 ids, gaps from retired ids | 40 / 37 | K |
| `ShipAbilityDependencies` | class | 43 | service bag passed to `CreateAbility` (10 deps, concrete `ImpactEffectPresenter`, `HarmonicBombService`, `GravityWellEffects`) | 30 / 4 | K (service locator for strategies; accepted, F12) |
| `ShipAbilityRange` | static | 33 | footprint-aware range | 7 / 1 | K |
| `ShipAbilityFire` | readonly struct | 21 | fire geometry (network-safe) | 5 / 1 | K |
| `ShipAbilityAutoUse` | class | 23 | evaluates auto-use/stop rules | 4 / 3 | K |
| `AbilityTargetSharing` | enum | 13 | Shared / Exclusive / UntilLethal | 7 / 0 | K |
| `AbilityTargetClaims` | class | 83 | running claims + reservations | 1 / 1 | K |
| `AbilityTargetCoordinator` | class | 141 | the one automatic target pick | 6 / 5 | K |
| `AutoPowerDecider` | class | 200 | one automatic decision for player + AI | 2 / 0 | K |
| `AutoPowerMonitor` | class | 79 | per-caster shield loss, confirmation, holds | 1 / 1 | K |
| `AutoPowerCombatSnapshot` | class | 234 | spatial grid + situation assessment; names EnemyAi force-rating types | 5 / 6 | K; D1 (F6); `Decide` D (Serena: test-only) |
| `AutoPowerSituation` | readonly struct | 52 | wanted roles | 3 / 0 | K |
| `AutoPowerRole`, `AutoPowerReason`, `AutoPowerShieldLoss` | enums | 4, 19, 5 | auto power vocabulary | 9/5, 3/0, 5/2 | K |
| `AutoPowerTuning` | `[Serializable]` | 35 | tuning on the catalog | 6 / 0 | K |
| `AutoPowerTelemetry` | static, file IO | 128 | CSV in **every build** | 2 / 0 | M `Platform/Diagnostics/Telemetry`, gate (F8) |
| `PlayerAutoPowerService` | class (`IPostTickable`) | 113 | local player's auto power pace | 1 / 1 | K |

## Abilities (`Services/ShipAbilities/Abilities`)

| Type | Lines | Purpose | Consumers (prod / T) | Verdict |
|---|---|---|---|---|
| `StatModifierAbility` | 24 | one `CombatStatModifier` while active | 3 / 1 | K |
| `SustainedBeamAbility` | 98 | abstract beam: damage ticks, reveal, `BeamShot` | 3 / 1 | K |
| `AssaultAbility` + `AssaultSettings` | 30 + 19 | stat buff + attack order | 1/1, 1/2 | K; replica order rule (F4) |
| `BoostEnginePowerSettings` | 17 | → `StatModifierAbility` | 0 / 5 (asset ×2) | K |
| `BoostShieldPowerSettings` | 17 | → `StatModifierAbility` | 0 / 5 | K |
| `InvulnerabilitySettings` | 17 | → `StatModifierAbility` | 0 / 2 | K |
| `BoostWeaponPowerAbility` + `Settings` | 31 + 19 | buff + weapon timing | 1/0, 1/2 | K |
| `CloakAbility` + `CloakSettings` | 19 + 13 | `SetCloaked` | 1/2, 0/1 | K |
| `CompositeBeamAbility` + `Settings` | 23 + 29 | beam from bound muzzle | 1/1, 1/1 | K |
| `ConcentrateFireAbility` + `Settings` | 78 + 24 | focus fire or ally buff + orders | 2/2, 2/2 | K; remove concrete special case (F2) |
| `FighterCoordinationAbility` + `Settings` | 64 + 19 | squadron buff aura | 1/0, 2/4 | K; tuning lives in `CombatModifiers` (F7) |
| `FighterReinforcementsAbility` + `Settings` | 12 + 16 | hangar replacement | 1/0, 0/1 | K |
| `FullSalvoAbility` + `Settings` | 22 + 18 | fire-delay multipliers | 1/0, 1/1 | K |
| `GravityWellAbility` + `Settings` | 62 + 74 | anchor, spawn block, ring | 1/1, 3/2 | K; own `PlanarDistance` dup, null-checks deps (F13) |
| `GravityWellEffects` | 77 | pooled rings + emitter culling | 3 / 2 | K |
| `HarmonicBombAbility` + `Settings` | 20 + 34 | drop a seismic charge | 1/0, 3/1 | K |
| `HarmonicBombService` | 202 | bomb fuse + travelling wave damage (ns `EmpireAtWar.Services.ShipAbilities`, folder `Abilities/HarmonicBomb`) | 4 / 1 | K; ns ≠ folder |
| `HarmonicBombEffects` | 95 | pooled markers, detonation SFX, visibility | 2 / 1 | K |
| `IonPulseAbility` + `Settings` | 207 + 55 | turn broadside, fire wave, stun | 1/2, 2/6 | K (largest effect; one actor) |
| `IonPulseModel` | 37 | wave distance; named `Model` but not `: Model` | 1 / 1 | R `IonPulseWave` (opt) |
| `IonShotAbility` + `Settings` | 91 + 33 | ion bolt + disable | 1/1, 2/1 | K |
| `LockSFoilsAbility` + `Settings` | 32 + 29 | squadron s-foils; writes `SFoilsModel` via `ISFoilsFacade.Model` | 1/0, 1/1 | K; facade returns a model (S4 smell) |
| `LuckyShotAbility` + `Settings` | 117 + 46 | Luke's precision strike | 1/1, 2/3 | K |
| `PowerToMainBatteriesAbility` + `Settings` | 28 + 19 | main battery mode | 1/1, 1/2 | K |
| `ProtonBeamAbility` + `Settings` | 22 + 34 | beam (3 catalog entries: ProtonBeam, LaserBeam, ExecutorLaserBeam) | 1/1, 1/2 | K |
| `RapidDeploymentAbility` + `Settings` | 30 + 16 | 2 immediate launches | 1/0, 0/0 | K (asset-only reference) |
| `ReplenishWingmenAbility` + `Settings` | 12 + 20 | refill escorts | 1/0, 0/1 | K |
| `SensorJammingAbility` + `Settings` | 66 + 14 | hostile accuracy aura | 1/1, 2/3 | K; tuning in `CombatModifiers` (F7) |
| `SuperlaserAbility` + `Settings` | 30 + 84 | Xyston beam scaled by class | 1/0, 4/4 | K; multiplier duplicated in `UnitCombatProfileCatalog` (F9) |
| `TractorBeamAbility` + `Settings` | 61 + 33 | slow lower-class target | 1/2, 1/5 | K |

## Super weapons

| Type | Kind | Lines | Purpose | Consumers (prod / T) | Verdict |
|---|---|---|---|---|---|
| `SuperWeaponPresenter` | `UiController` | 462 | HUD popup, purchases, targeting, tooltip text, announcements | 1 / 4 | R `SuperWeaponUiController`, S (F10), M `Ui/Hud` |
| `SuperWeaponsView` | Mono, `ISuperWeaponsView` | 114 | popup + rows | 4 / 2 | R `SuperWeaponsUi`, M `Ui/Hud` |
| `ISuperWeaponsView` | iface | 37 | view API with events | 5 / 2 | R `ISuperWeaponsUi` |
| `ISuperWeaponsViewProvider` | iface | 7 | `CoreGameUi` hands out the view | 2 / 1 | R `ISuperWeaponsUiProvider` |
| `SuperWeaponButton` | Mono | 80 | one row | 1 / 1 | R `SuperWeaponRowUi` (opt) |
| `SuperWeaponModel` | `Model`, pure | 117 | charges + cooldown per player; carries cheat flag | 12 / 6 | K → `Battle/Abilities/SuperWeapons` (game state, not UI) |
| `ISuperWeaponModelObserver` | iface (`: IModelObserver`) | 14 | read side | 3 / 0 (Tutorial) | K; drop `IModelObserver` base |
| `SuperWeaponTargetingModel` | class | 45 | local pending super weapon pick | 7 / 4 (UnitOrders 2, Input, UnitOrderFeedback) | K in Battle (Orders/Input read it) |
| `SuperWeaponState`, `SuperWeaponType` | enums | 9, 9 | state, 3 weapons | 12/6, 40/12 | K |
| `SuperWeaponData` | SO | 14 | profiles by type | 7 / 2 | K |
| `SuperWeaponCatalog` | SO | 16 | purchase data by type | 5 / 9 | K |
| `SuperWeaponProfile` | `[Serializable]` | 48 | weapon, stun, research, area | 5 / 1 | K |
| `SuperWeaponFireService` | service | 341 | salvos, hits, area, stun, audio | 5 / 1 | K; `IonCannon` special case (F11), unused `using VContainer` |
| `ISuperWeaponFireService` | iface | 17 | fire + `Fired` | 4 / 2 | K (boundary: PlayerCommands, Enemy) |
| `SuperWeaponSalvo` | class | 31 | salvo in flight (`IEntity`, `Transform`) | 2 / 1 | K (runtime, not DTO) |
| `SuperWeaponStun` | class | 24 | running disable | 2 / 1 | K |
| `SuperWeaponCooldownService` | `ITickable` | 19 | ticks the model | 1 / 2 | K |
| `ISuperWeaponOrigin` / `ISuperWeaponOriginRegistry` / `SuperWeaponOriginRegistry` | iface/iface/class | 10/10/45 | planet origin plugin (D2-correct) | 4/0, 2/1, 1/1 | K |
| `OrbitalConstructionCancellation` | class | 105 | confirm popup → cancel purchase | 3 / 1 | M `Ui/Hud` (names Popups, Input) (F14) |

## Cheats

| Type | Kind | Lines | Purpose | Consumers (prod / T) | Verdict |
|---|---|---|---|---|---|
| `CheatView` | Mono IMGUI, `ICheatView` | 508 | 9-tab cheat window, Ctrl+Shift+F12 | 1 (`EconomyModule`) / 1 | R `CheatsUi`, M `Platform/Diagnostics/Cheats`, dev-only (F15) |
| `ICheatView` | iface | 63 | 19 events + setters | 4 / 1 (`HintCheatPresenter`) | R `ICheatsUi` |
| `CheatPresenter` | plain | 305 | wires 19 view events; **disables super weapon cooldown at start** | 1 / 1 | R `CheatsUiController`; fix default (F16) |
| `NetworkStatusCheatPresenter` | plain | 35 | network overlay toggle | 1 / 0 | R `NetworkStatusCheatUiController` |
| `ICheatService` + `CheatService` | iface + class, one file | 211 | own-player cheats | 1 / 1 | K; split file; dev-only |
| `CheatWorldService` | class | 94 | enemy money/station, platforms | 2 / 0 | K; dev-only |
| `RangeDebugModel`, `IRangeDebugObserver` | class, iface | 8, 7 | range ring toggle | 2/3, 3/0 | K; always compiled (Weapon/Radar inject it) |
| `DebugRangeCircle`, `DebugRangeCircleFactory` | plain | 65, 25 | `LineRenderer` rings; ns `EmpireAtWar.Utils` | 3/2, 3/0 | K; ns → Diagnostics |
