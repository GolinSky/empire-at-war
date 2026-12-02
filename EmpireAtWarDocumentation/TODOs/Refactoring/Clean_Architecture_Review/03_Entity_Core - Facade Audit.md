---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
  - facades
---
# 03 Entity Core — Facade Audit

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/03_Entity_Core]]. Analysis only (2026-12-02).

## Method

- Facade = any interface deriving `IEntityFacade` (transitively) in `Assets/Scripts`, plus classes implementing `IEntityFacade` directly.
- Found: **64 interfaces** (43 in `Entities/BaseEntity/EntityFacades`, 21 elsewhere) + **1 class** (`ShipMarqueeHull`). The main plan's "45" counts only part of them.
- Callers = production files (excl. `Tests`, declaration, implementers) naming the type, grouped by `Layer/Folder`. Text scan with whole-word match; type checks not run through Serena (MCP not used) → counts are files, not call sites.
- Exposes: `C` commands, `E` events, `D` plain data/values, `O` model observer, `M` concrete mutable/live class, `R` `IEntity` refs, `U` Unity types.
- Definition checked: AGENTS.md "one entity's API for other entities and abilities".

## Naming census

| Pattern | Count | Examples | Problem |
|---|---|---|---|
| `I<Capability>Facade` | 41 | `IMoveFacade`, `IHardPointsFacade` | none — the norm |
| `IEntity<X>Facade` | 6 | `IEntityDestroyFacade`, `IEntityHighlightFacade`, `IEntitySelectionFacade`, `IEntitySelectionObserverFacade`, `IEntityTransformFacade`, `IEntityTooltipFacade` | `Entity` prefix adds nothing: every facade is an entity facade |
| `IShip<X>Facade` implemented by squadrons too | 2 | `IShipAbilityFacade`, `IShipAbilityCastFacade` | name says ship, squadrons implement it |
| `I<X>ObserverFacade` (read-only) | 3 | `IUnitOrderObserverFacade`, `IUnitCombatObserverFacade`, `IEntitySelectionObserverFacade` | fine; keep as the read-only suffix |
| `I<X>ReplicaFacade` / `IReplica<X>` (network hooks) | 4 | `IShipRouteReplicaFacade`, `IUnitOrderReplicaFacade`, `IWeaponTargetReplicaFacade`, `IReplicaDeathFacade` | word order differs for death |
| `I<X>SaveFacade` (save hooks) | 3 | `IUnitSaveFacade`, `IStructureSaveFacade`, `IHangarSaveFacade` | fine |
| No `Facade` suffix | 2 | `IHangarCommand`, `ISquadron` | `Command` is the legacy facade name (commit `48161484d` "add health command") |
| Impl name ≠ interface | 4 | `UnitHighlightFacade : IEntityHighlightFacade`; `ShipCombatObserverFacade` registered by `SquadronInstaller:77`; `ShipVisionFootprint` (no suffix); `HealthReplicaDeathFacade` | rename impls |

- Proposed rule: `I<Capability>Facade`; suffix `Observer` = read-only, `Replica` = network hook (`I<Capability>ReplicaFacade`), `Save` = save hook. No `Entity` prefix (exception: `IEntityTransformFacade`, Shared). No `Ship` prefix when another unit kind implements it.

## Facade table

| Facade | Implemented by (registered for) | Prod caller files by feature | Exposes | Owner | Verdict |
|---|---|---|---|---|---|
| `IAbilityFacingFacade` | `ShipOrderFacade` (Ship) | ShipAbilities 1, BattleService 1 | C, U `Vector3` | Abilities | keep, move |
| `IAttackFacade` | `ShipOrderFacade`, `SquadronOrderFacade` | ShipAbilities 3, UnitOrders 2, UnitActions 1, Enemy 1, Networking 1, Saves 1 | C, R, `PaceCluster` (M), pos/radius/pace | Orders | keep, move |
| `IAttackMoveFacade` | order facades | UnitActions 1, Saves 1, UnitOrders 1 | C, `AttackMoveEngagement` (M), `ShipClass` | Orders | keep, move |
| `ICombatModifiersFacade` | `CombatModifiersFacade` (Ship, Station, Platform, Mining, Squadron) | ShipAbilities 7, Weapon, BaseEntity, ShipUi, Tooltip, Audio, Notifications, Enemy, FleetCommand, Hazards, Saves, SuperWeapons (18) | **M** concrete `CombatModifiers`, written by abilities (`Add*`, `Remove*`, `SetIonDisabled`) | Combat | keep (AGENTS-approved shared model: `CloakAbility` sets `CombatModifiers`); optional read-only split later |
| `ICompositeBeamFacade` | `CompositeBeamFacade` (Ship) | ShipAbilities 2 | C | Abilities | keep (already in feature) |
| `IConstructionFacade` | `ConstructionComponent` (component implements facade) | Networking 2, Health 1, Saves 1 | C, E, D; `Restore` serves save + replica | Structures | keep |
| `IDefendPlatformTypeFacade` | `DefendPlatformTypeFacade` | Enemy 2 | D | Structures | keep |
| `IEntityDestroyFacade` | `ShipDestroyFacade`, `SquadronDestroyFacade` | Cheats 1, PlayerCommands 1 (`AuthorityCommandSink:121`) | C | Health | rename `IDestroyFacade`; doc says "used by cheats" but `AuthorityCommandSink` also uses it → fix doc |
| `IEntityHighlightFacade` | `UnitHighlightFacade` (Ship, Station, Platform, Mining via `RegisterHighlight`) | Player 1 (`UnitHighlightService`), Selection 1 | C | Orders/Selection | rename `IHighlightFacade`, impl `HighlightFacade`, move with `UnitHighlightService` |
| `IEntitySelectionFacade` | `SelectionFacade`, `SquadronSelectionFacade` | Selection 5, UnitOrders 2, Health 1, ControlGroups 1 | C + **public setter** `SelectionType` | Orders/Selection | rename `ISelectionFacade`; setter has no production writer (only `FactionService` writes its own model) → make get-only |
| `IEntitySelectionObserverFacade` | same two | ShipAbilities 1 | O `ISelectionModelObserver` | Orders/Selection | rename `ISelectionObserverFacade`; keep |
| `IEntityTooltipFacade` | 5 kind-specific facades | Tooltip 1 | D | Ui/Hud | keep — one caller, but polymorphic over 5 kinds |
| `IEntityTransformFacade` | `EntityTransformFacade` (all, `EntityInstaller`) | 77 files in 29 folders | U live `Transform` | Shared | keep in Shared (AGENTS: "another entity's Transform comes from `IEntityTransformFacade`") |
| `IFocusFireFacade` | `StationaryAttackFacade` (Station, Platform) | UnitOrders 2, UnitActions 1, Networking 1 | C, R | Orders | keep; stations only — ships focus through `IAttackFacade` |
| `IFogVisibilityFacade` | `FogVisibilityComponent` (component), `VisibleFogFacade` | UnitExplosion 8, Ship 2, Squadron, ViewComponents, BaseEntity, SpaceStation, Audio, Notifications (16) | E, D | Vision | keep, move |
| `IGravityWellEmitterFacade` | `GravityWellEmitter` (ViewComponents, Interdict ships) | ShipAbilities 2 | C, U `Bounds` | Abilities | keep, move; `Bounds` allowed (C10) |
| `IGuardFacade` | order facades | UnitActions, Saves, UnitOrders | C, R | Orders | keep |
| `IHangarAirWingFacade` | `HangarComponent` | Enemy 3 | D | Squadrons | keep |
| `IHangarCommand` | `HangarComponent` | ShipAbilities 4, Squadron 1, Tutorial 1 | C | Squadrons | **rename `IHangarFacade`** |
| `IHangarSaveFacade` | `HangarComponent` | Saves 1 | save DTO | Squadrons | keep (save hook) |
| `IHardPointAttackFacade` | `StationaryAttackFacade`, `ShipOrderFacade` | UnitOrders 2, Networking 1, Saves 1 | C, R | Orders | keep |
| `IHardPointsFacade` | `HardPointsFacade` (`RegisterHealth`) | Networking 2, AttackComponent, Health, Weapon, Ship, Tooltip, Enemy (8) | read-only `IReadOnlyList<IHardPointStatus>` | Health | keep, move |
| `IHealthDamageFacade` | `HealthFacade` | Ship, Audio, Notifications, Enemy | E `Damaged` | Health | rename `IDamageObserverFacade` (optional) |
| `IHealthFacade` | `HealthFacade`, `ReplicaHealthFacade` (Networking) | ShipAbilities 4, Ship 3, AttackComponent 2, Weapon 2, Enemy 2, Squadron, Cheats, SuperWeapons (16) | C `ApplyDamage` only | Health | rename `IDamageableFacade`; remove the `HasCommand<T>` todo (answered in parent note) |
| `IHuntFacade` | order facades | UnitActions, Saves, UnitOrders | C | Orders | keep |
| `IMiningFacilityFacade` | `MiningFacilityFacade` | Enemy 4, Tutorial 2, Audio, Notifications | D, E | Structures | keep |
| `IMoveFacade` | order facades | Tutorial 5, UnitOrders 2, Environment, CinematicCamera, CoreGameUi, ShipUi, Enemy, Saves (13) | C, U; **`MoveTo(Vector2 screenPosition)`** = input concern in unit API | Orders | keep; drop screen overload (Likely dead: no caller found by text search; verify with Serena) |
| `INavigationFootprintFacade` | `ShipOrderFacade`, `StationFootprintFacade` | Ship 3, Enemy 2, Health, Ship comp, ShipAbilities, UnitOrders (9) | D | Navigation | keep, move |
| `IPlayerBaseFacade` | `PlayerBaseFacade` (Station) | Units 1 (`EntityRoles.IsPlayerBase`, used in 14 files) | marker | Structures | keep; move `IsPlayerBase` extension to SpaceStation feature |
| `IProductionBaseFacade` | `ProductionBaseFacade` | Selection 1, Station 1 | C, D | Economy | keep |
| `IRepairSourceFacade` | `RepairSourceFacade` (Platform) | Enemy 3, Repair 1 | D | Health | keep (already in feature) |
| `IRepairableFacade` | `RepairableFacade` (`RegisterHealth`) | Repair 2 | C, D | Health | keep, move |
| `IReplenishWingmenFacade` | `SquadronHealthComponent` | ShipAbilities 2 | C | Squadrons | keep |
| `IReplicaDeathFacade` | `HealthReplicaDeathFacade`, `SquadronReplicaDeathFacade` | Networking 1 | C (network hook) | Health | rename `IDeathReplicaFacade`, impl `DeathReplicaFacade`; network hook, not gameplay |
| `IRetreatFacade` | order facades | UnitActions, Saves, UnitOrders | C | Orders | keep |
| `ISFoilsFacade` | `SFoilsFacade` | ShipAbilities 1 | C | Squadrons | keep (cross-feature) |
| `ISecondStationFacade` | `SecondStationFacade` | Enemy 3, SpaceStation, Faction, ShipNavigation | D | Structures | keep |
| `IShipAbilityCastFacade` | `ShipOrderFacade`, `SquadronOrderFacade` | ShipAbilities 1 | C, R | Abilities | rename `IAbilityCastFacade` |
| `IShipAbilityFacade` | `ShipAbilityFacade`, `SquadronAbilityFacade` | ShipAbilities 49, Ship 4, Networking 3, Tutorial 3, Enemy 2, Ship comp, ShipUi, Squadron, Saves (65) | **fat**: slots, **M** `CombatModifiers`, `Vector3`, own `IEntity`, **O** `IHealthModelObserver`, radar range, default-implemented members | Abilities | rename `IAbilityCasterFacade`; split candidate for plan 11 (duplicates `ICombatModifiersFacade` and `IEntity.HealthModel`, returns its own entity) |
| `IShipArrivalFacade` | `ShipOrderFacade` | Hazards, Networking, ShipAbilities | D | Navigation | keep |
| `IShipAutoPowerFacade` | `ShipAutoPowerFacade` | ShipAbilities 4, ShipUi, Enemy, Saves, Tutorial | C, D | Abilities | keep |
| `IShipEngagementFacade` | `ShipOrderFacade` | Enemy 1 | D, R + telemetry command `NoteOrderKept` | Orders | keep (cross-feature); `NoteOrderKept` is telemetry inside a gameplay API (X1 smell, plan 16) |
| `IShipRouteReplicaFacade` | `ShipMoveComponent` | Networking 3 | E, U `Vector3[]` (network hook) | Navigation | keep |
| `IShipSpeedFacade` | `ShipMoveComponent` | Networking 2 | D `ShipSpeedSample` (telemetry hook) | Navigation | keep; move `ShipSpeedSample` with it |
| `ISquadron` | `Squadron` entity itself | Hangar 4, Enemy 4, Squadron 3, BaseEntity 1, EnemyFaction 1 | C, E, U | Squadrons | keep; remove BaseEntity caller (see Findings); optional rename `ISquadronFacade` |
| `ISquadronFighterSpreadFacade` | `SquadronFighterSpreadFacade` | Networking 2 | D | Squadrons | keep |
| `ISquadronMembersFacade` | `SquadronHealthComponent` | ShipAbilities 1 | D | Squadrons | keep |
| `ISquadronTargetMarkFacade` | `SquadronTargetMarkFacade` | UnitOrderFeedback 1 | C | Squadrons | keep |
| `IStationDurabilityFacade` | `StationDurabilityFacade` | Enemy 1 | D | Structures | keep |
| `IStationHullFacade` | `StationFootprintFacade` | Ship 2, Enemy, Selection, ShipNavigation | D, U `Collider` | Structures | keep |
| `IStationLevelFacade` | `StationLevelFacade` | Notifications 2, Audio, BattleService | E, D | Structures | keep |
| `IStopFacade` | `StationaryAttackFacade`, order facades | UnitActions, UnitOrders | C | Orders | keep |
| `IStructureKindFacade` | `StructureKindFacade` (Station, Platform; **not** Mining) | Enemy 3, Weapon, Ship | D enum from `Services.Saves` | Structures | keep; move `StructureKind` out of `Services/Saves` (gameplay type in save namespace) |
| `IStructureSaveFacade` | `StructureSaveFacade` (Station, Platform, Mining) | Networking 3, BattleService, Saves | save DTO + replica apply | Persistence hook | keep (C4 compliant) |
| `IUnitCombatObserverFacade` | `ShipCombatObserverFacade` (Ship, Squadron) | Enemy 5, Squadron 2, Ship, Repair | D, R | Combat | keep; impl → `UnitCombatObserverFacade` |
| `IUnitExplosionFacade` | `Ship`, `SpaceStation`, `DefendPlatform`, `MiningFacility` (entity classes) | SuperWeapons 1 | C | Health | keep |
| `IUnitOrderObserverFacade` | order facades | ShipAbilities 8, Enemy 5, ShipUi 4, Ship 2, BattleService 2, FocusFireCounter, Tooltip, Networking (24) | D, R | Orders | keep |
| `IUnitOrderReplicaFacade` | order facades | Networking 2 | C, D, R (network hook) | Orders | keep; derive from `IUnitOrderObserverFacade` (repeats `CurrentOrder`, `AttackTarget`) |
| `IUnitSaveFacade` | `ShipSaveFacade`, `SquadronSaveFacade` | Networking 3, Saves 1 | save DTO | Persistence hook | keep (C4 compliant) |
| `IUnitTypeFacade` | `UnitTypeFacade` (Ship, Squadron) | 27 files, 17 folders | D | Shared | keep in Shared |
| `IVisionFootprintFacade` | `ShipVisionFootprint` (Ship only) | Vision 3, FogOfWar, MiniMap, TeamContacts | D, U `Vector2`/`Rect`; `EntityId` duplicates `IEntity.Id` | Vision | keep; impl → `ShipVisionFootprintFacade` |
| `IWaypointMoveFacade` | order facades | UnitOrders 2, UnitActions, Saves | C | Orders | keep |
| `IWeaponReachFacade` | `StationaryAttackFacade` | Enemy 1 | D | Combat | keep; merge candidate with `IUnitCombatObserverFacade.WeaponRange` (open question) |
| `IWeaponTargetReplicaFacade` | `WeaponTargetReplicaFacade` (`RegisterWeapons`) | Networking 4 | E, C, R (network hook) | Combat | keep |
| `ShipMarqueeHull` (class) | itself (Ship) | Selection 1 (`SelectionQuery:381`, by concrete type) | U `Transform`, `Bounds` | Orders/Selection | keep; rename `ShipMarqueeHullFacade` |

## Verdict summary

- Delete: none. Every facade has at least one caller in another feature → each is a real feature boundary (C6 allows the interface).
- Rename: 10 interfaces + 4 impl classes (`IEntityDestroyFacade`, `IEntityHighlightFacade`, `IEntitySelectionFacade`, `IEntitySelectionObserverFacade`, `IHangarCommand`, `IHealthFacade`, `IHealthDamageFacade`*, `IReplicaDeathFacade`, `IShipAbilityFacade`, `IShipAbilityCastFacade`, impls `ShipCombatObserverFacade`, `ShipVisionFootprint`, `UnitHighlightFacade`, `ShipMarqueeHull`). *optional.
- Structural edits: `IUnitOrderReplicaFacade : IUnitOrderObserverFacade`; `IEntitySelectionFacade.SelectionType` get-only; drop `IMoveFacade.MoveTo(Vector2)` if confirmed dead.
- Split candidate: `IShipAbilityFacade` (plan 11).
- Merge candidate (open): `IWeaponReachFacade` ↔ `IUnitCombatObserverFacade`.
- Not merged on purpose: the 7 order facades (`IMove`, `IAttack`, `IAttackMove`, `IGuard`, `IHunt`, `IRetreat`, `IWaypointMove`). Same 2 impls, but callers use subsets and 6 test fakes implement only 1–2 (S4 beats fewer types here).
- Not gameplay facades but legitimate entity hooks: 4 replica (network), 3 save, `IShipSpeedFacade` (telemetry). They stay facades: the service needs the entity's API; only the DTO / message must be plain data (C4).
- Leaks: concrete mutable `CombatModifiers` (2 facades), `PaceCluster` / `AttackMoveEngagement` (3 order facades, shared order state by design), own `IEntity` (`IShipAbilityFacade.Entity`). Unity types (`Transform`, `Bounds`, `Collider`, `Vector3`) are allowed (C10).
