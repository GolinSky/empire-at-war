---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 03 Entity Core — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only; follows `Phase 4 — review procedure` and `User decisions (2026-12-02)`. Facade table: [[TODOs/Refactoring/Clean_Architecture_Review/03_Entity_Core - Facade Audit]].

## Scope

- `Entities/BaseEntity` (incl. `EntityFacades`, `Orders`), `Entities/Units`, `Entities/Players`, `Services/Player`, `Services/TeamContacts`.
- Measured 2026-12-02: 129 files / 4,282 lines (BaseEntity 74 / 2,532; Units 12 / 377; Players 20 / 676; Player 12 / 614; TeamContacts 2 / 83). All read in full.
- Most depended-on: `PlayerId` 285 prod files, `IEntity` 266, `IEntityLocator` 112, `ILocalPlayer` 99, `UnitTypeId` 75.

## First-pass leads (verdicts)

- **Confirmed + Changed** — facade hub: `EntityFacades/` holds 43 facade interfaces, not 45; 21 more live elsewhere (64 total + 1 class). 54 of the last 300 commits touched `EntityFacades/`, each together with another feature folder → CCP fails (C2). Moving them to features reverses commit `753b7ddf0` (2026-11-26), see Risks.
- **Confirmed** — `IEntity.HealthModel` (`IHealthModelObserver`) → core depends on `Components/Health`. Used in 137 prod files; members: `IsDestroyed` 247, `ShipClass` 63, `HasUnits` 44, `OnDestroy` 22, `Hull` 14, `Shields` 10, rest < 10.
- **Confirmed** — base `Entity` subscribes `IHangarLaunchEvents.SquadronLaunched` → `squadron.Guard(this, Vector3.zero)` (`Entity.cs:70`); `EntityInstaller` resolves `ContainerLocal<IReadOnlyList<IHangarLaunchEvents>>`.
- **Confirmed** — `EntityBindings` names 17 concrete component types from 16 namespaces (Ship, Squadron, Weapon, Hangar, Audio, Cloak, Radar, Fog, Repair…).
- **Confirmed + Changed** — `IEntityLocator.TryGetEntity(RaycastHit/Collider)` uses `GetComponentInParent<IViewEntity>` (`EntityMediator.cs:75`). Production callers: **1** (`SelectionQuery.CollectHullsAt:170`, `RaycastHit`); `Collider` overload: **0** prod, 1 test (`EntityLocatorTests`). It is the only `GetComponentInParent` in production code.
- **Confirmed** — `EntityMediator.cs` = `IEntityLocator` + `EntityLocator`; `Entity.cs` = `IEntity` + `Entity`. Also `Services/Player/PlayerService.cs` = `IPlayerService` + `PlayerService`.
- **Confirmed** — save facades expose `StructureSave`, `UnitSave`, `UnitHealthSave`; DTO fields are plain (C4 check below).
- **Changed** — `PaceCluster` is `Entities/BaseEntity/Orders/PaceCluster.cs`, 424 lines. `UnitOrderModel` references `FormationPoint` only, no squadron type.
- **Likely, not verified** — Players Ca = 81 / I = 0.06: not re-measured; `PlayerId` alone is used by 285 prod files, so "stable" holds.
- **Refuted** — "`MatchRules` and `PlayerSlot` derive `Controller`". `MatchRules` is a static class; `PlayerSlot` is a plain sealed class. Both use enum `PlayerController { Human, Ai }`; the name scan matched the `Controller` suffix. Only `GameController` and `EnemyFactionController` derive `Controller<TModel>`.
- **Confirmed** — `Services/Player` mixes rendering (`HullDamageService`, `TeamColorService`, `UnitHighlightService`) with player lookups, a station spawner and display names (6 actors, see SRP).
- **Answered** — user todo `IHealthFacade.cs:8` "add `HasCommand<T>`" (see Findings F10).

## Inventory

Verdict: K keep, R rename, M move, S split, D delete. Target folders use the approved tree.

### Entities/BaseEntity (core)

| Type | Kind | Lines | Purpose | Verdict → target |
|---|---|---|---|---|
| `IEntity` | interface | in `Entity.cs` | id, owner, health observer, facade lookup | K, own file → `Battle/Entities/Shared` |
| `Entity` | class | 110 | registers in locator, pool events, **hangar guard rule** | K, drop hangar rule → Shared |
| `IEntityFacade` | marker | 8 | facade base; dead comment `//long Id` | K → Shared |
| `IEntityLocator` + `EntityLocator` | iface + class | 79 | id → entity map, add/remove events, collider lookup | K, split file, drop collider overloads → Shared |
| `IViewEntity` + `ViewEntity` | iface + Mono | 10 + 19 | id/owner on GameObject; added at runtime by `AddComponent` (`EntityInstaller:24`) only for the collider lookup | D with the collider change |
| `EntityView` | abstract Mono | 13 | base of 5 entity MonoBehaviours, holds `EntityBindings`; implements legacy `IController` marker | K → Shared |
| `EntityBindings` | Mono | 42 | prefab binding sheet: 17 concrete component fields + `Injectables` | K as composition data → `Battle/Entities` root (not Shared) |
| `EntityFeatureBindings` | static | 146 | per-feature DI helpers (health, selection, weapons, fog, repair, highlight, glow, hull damage, muzzle, ion stun) | S per feature (see Proposal) |
| `EntityInstaller` | static | 29 | registers `Entity`, transform facade, `ViewEntity`, **minimap marker presenter** | K → `Battle/Entities`; minimap registration → plan 19 decides |
| `EntityComponentLifecycle` | class | 36 | release-once guard for components | K → Shared |
| `EntityComponentData` | serializable data | 47 | structure health/radar/vision/spawn-block data (stations, mining, platforms) | M → `Battle/Entities/Structures` (plan 10); name is referenced by AGENTS.md |
| `EntityDetection` | static ext | 17 | `IsCloaked()` (Combat), `IsHiddenByFog()` (Vision) | S: each extension to its feature |
| `IDespawnable`, `IRespawnable`, `IPooledEntityEvents`, `IEntityPoolActivation`, `IEntityScopeRelease` | interfaces | 7–10 | pooling lifecycle hooks | K → Shared |
| `EntityFacades/*` (43 ifaces + 16 impls) | facades | 7–60 | see audit | M to owning feature; 2 stay in Shared |

### Entities/BaseEntity/Orders

| Type | Lines | Users (prod folders) | Verdict → target |
|---|---|---|---|
| `UnitOrderModel` | 90 | Ship 5, Squadron 3, UnitOrders 3, Health 2, PlayerCommands 2, Enemy, Networking, Saves | M → `Battle/Orders` |
| `UnitOrderType`, `UnitOrderTypeExtensions` | 15 + 14 | everywhere orders are read | M → `Battle/Orders` |
| `AttackMoveEngagement` | 209 | Ship 3, Saves 2, Squadron, Networking, UnitOrders | M → `Battle/Orders`; also holds ship facing rank policy (`ShipFacingRank`) → plan 06/07 check |
| `MovePace` | 13 | UnitOrders 5, Enemy 2, Networking, PlayerCommands | M → `Battle/Orders` |
| `PaceCluster`, `PaceClusterBuilder`, `PaceClusterTuning`, `PaceMemberCandidate` | 424 + 109 + 91 + 20 | Ship 2, Squadron 2, UnitOrders 2 | M → `Battle/Orders` (created per order by `UnitOrderService`); alt. `Battle/Navigation` — open question |

- Why they sit in `BaseEntity`: the order facades (`IAttackFacade`, `IMoveFacade`, `IAttackMoveFacade`) take `PaceCluster` / `AttackMoveEngagement` parameters and lived in `BaseEntity`, so the types followed them. Once order facades move to `Battle/Orders`, nothing in Shared needs them.
- All 4 pace types use `System.Numerics` and no `UnityEngine` → pure, testable (D7 ok).

### Entities/Units

| Type | Lines | Verdict → target |
|---|---|---|
| `UnitTypeId` | 53 | K → Shared; depends on `ShipType` (Faction) + `SquadronType` (Squadrons) — accept until [[TODOs/Refactoring/Faction_Scalability]] |
| `ShipClass`, `ShipClassExtensions`, `UnitRole` | 19 + 23 + 51 | K → Shared |
| `IUnitTypeFacade`, `UnitTypeFacade` | 9 + 12 | K → Shared |
| `EntityRoles` | 26 | K → Shared; move `IsPlayerBase` (needs `Entities/SpaceStation`) to the station feature |
| `Matchups/MatchupRules` | 79 | S: data stays; `GetPreference` + `IShipClassMatchups` impl uses `EnemyFaction.Models.Combat.ForceComposition` → move the scoring to `Battle/EnemyAi` (D1) |
| `Matchups/MatchupGroup`, `MatchupIcon`, `MatchupRule`, `MatchupSide` | 23–29 | K → Shared/Matchups (tooltip + AI data) |

### Entities/Players (namespace `EmpireAtWar.Models.Players`, legacy root F7)

| Type | Lines | Verdict → target |
|---|---|---|
| `PlayerId`, `TeamId`, `OwnerRelation`, `PlayerController` | 54, 27, 11, 8 | K → `Battle/Players` (new folder, open question) |
| `PlayerSlot` | 35 | K; depends on `EnemyAiDifficulty` (EnemyFaction) → move enum to Players or accept |
| `IPlayerRelations`, `IPlayerRoster`, `PlayerRoster` | 15, 11, 42 | K |
| `ILocalPlayer`, `LocalPlayer`, `SimulationLocalPlayer` | 21, 37, 15 | K |
| `IMatchSession`, `OfflineSession`, `OnlineSession`, `IOnlineLocalSlot` | 17, 19, 16, 11 | K |
| `MatchRules` | 129 | S: `Validate(BattleDefinition)` + `GetMaxPlayers(MapSize)` → `Battle/Flow` (names `Entities/Game`, `Entities/Map`); keep line-up rules + constants in Players |
| `CaptureStrength`, `CaptureStrengthBuilder` | 31, 98 | M → `Battle/Map` (capture) |
| `TeamColorPalette`, `TeamColorEntry` | 57, 22 | K in Players (one palette for shader, minimap, setup screen) |

### Services/Player

| Type | Lines | Actor | Verdict → target |
|---|---|---|---|
| `HullDamageService`, `HullDamageSettings` | 68, 77 | rendering (shader globals) | M → `Battle/Health` (hull damage look) |
| `TeamColorService` | 25 | rendering | M → `Battle/Players` beside `TeamColorPalette` |
| `UnitHighlightService`, `UnitHighlightSettings` | 100, 21 | selection feedback (listens to `IUnitOrderService`) | M → `Battle/Orders` (Selection) with `UnitHighlightFacade` |
| `IPlayerColors`, `PlayerColors` | 11, 26 | UI color | M → `Battle/Players` |
| `PlayerDisplayNames` | 27 | UI text; depends on concrete `OnlineMatchService` | M → `Ui/Hud` (Ui may name Platform) |
| `IPlayerRegistry`, `PlayerRegistry` | 65, 135 | per-player service lookup for 6 features | S (see Proposal) |
| `IStationSpawner`, `PlayerService` | 8, 51 | battle startup: spawns station | R `PlayerService` → `StationSpawner`, M → `Battle/Entities/SpaceStation`; D `IPlayerService` (0 users) |

### Services/TeamContacts

| Type | Lines | Verdict → target |
|---|---|---|
| `ITeamContacts`, `TeamContactService` | 14, 69 | M → `Battle/Vision` (uses `IVisionService`, `IPlayerRelations`; only consumer `Entities/Ship`) |

## Facade audit (summary)

Full table: [[TODOs/Refactoring/Clean_Architecture_Review/03_Entity_Core - Facade Audit]].

- 64 interfaces + 1 class. **No facade is dead**: every one has a production caller in another feature → each is a real feature boundary (C6 ok).
- Owners: Orders 14, Health 9, Structures 10, Squadrons 9, Abilities 7, Combat 5, Vision 2, Navigation 4, Selection 4, Shared 2 (`IEntityTransformFacade`, `IUnitTypeFacade`), Ui 1, persistence hooks 3.
- Naming: 41 follow `I<Capability>Facade`. Inconsistent: 6 `IEntity*` prefixes, 2 `IShip*` implemented by squadrons, `IHangarCommand` (legacy "Command"), `IReplicaDeathFacade` word order, 4 impl names.
- Not gameplay but legitimate entity hooks: 4 replica (network), 3 save, 1 telemetry (`IShipSpeedFacade`).
- Leaks: concrete mutable `CombatModifiers` (`ICombatModifiersFacade`, `IShipAbilityFacade`) — AGENTS-approved shared model, keep. `IShipAbilityFacade` is fat (65 caller files) and returns its own `IEntity` → plan 11 split.
- We did the right thing overall: one capability per facade, entity-kind-neutral lookups via `TryGetFacade`, test fakes stay small. What went wrong is **placement** (all in one hub) and **names**, not the pattern.

## Contracts

| Contract | Consumers (prod) | Both-side check | Verdict |
|---|---|---|---|
| `IEntity` | 266 files; 1 impl `Entity`; 44 test fakes | `HealthModel` forces Health into core | K; see F2 |
| `IEntityLocator` | 112 files; 1 impl; 3 test fakes | `Entities` returns `Dictionary<long,IEntity>.ValueCollection` (alloc-free foreach, intentional); `GetEntity` throws bare `Exception`; derives legacy `IService` | K; drop collider overloads |
| `IViewEntity` / `ViewEntity` | 1 (locator) | exists only for collider lookup | D with F4 |
| `EntityView` | 5 entities (`Ship`, `Squadron`, `SpaceStation`, `DefendPlatform`, `MiningFacility`) + 1 test probe | ok | K |
| `EntityBindings` | 5 installers, `DynamicEntityInstaller`, `BattleSaveValidator`, 6 Editor tools, 15 test fixtures | serialized on every unit prefab | K, move out of Shared |
| `EntityFeatureBindings` | 5 entity installers | 10 feature registrations in one file | S |
| `EntityInstaller` | entity scopes | registers minimap presenter (Ui) inside core | K; minimap line → plan 19 |
| `EntityComponentLifecycle` | 6 | ok | K |
| `EntityComponentData` | 3 structure data assets + `EnemyDefenseSnapshotBuilder` | structure-only | M to Structures |
| Pooling (`IRespawnable` 15, `IDespawnable` 8, `IPooledEntityEvents` 4, `IEntityPoolActivation` 3, `IEntityScopeRelease` 3) | `EntityLifetimeScope`, Squadron, Ship, components | ok | K in Shared |
| `PlayerId` | 285 | plain value type, `default` = None | K |
| `IPlayerRoster` / `IPlayerRelations` | 54 / 40 | 1 impl; roster extends relations (ISP) | K |
| `ILocalPlayer` | 99, incl. 10 Components | 2 impls | K |
| `IMatchSession` | 51 | 2 impls; `HealthFacade` reads `IsAuthority` | K |
| `IPlayerRegistry` | 21 files in 16 folders | names `ReinforcementModel` (concrete), `IEconomyProvider`, `IEnemyStationCheat`, `ISiteFacilityBuilder`, `ISquadronPrewarmer`, `IFactionResearchModelObserver` | S (F7) |
| `IStationSpawner` | `PlayerService` (impl), Enemy (via registry) | 1 impl, cross-feature | K |
| `IOnlineLocalSlot` | impl in Networking; Audio reads | boundary owned by Players | K |
| `ITeamContacts` | Ship only | 1 impl, cross-feature | K, move |

- Domain-type check: `PlayerId`, `TeamId`, `IPlayerRoster`, `ILocalPlayer`, `IMatchSession` have no `UnityEngine` import → plain domain types. Components using them (10 files) are fine.

### C4 check (plain data where data leaves the battle)

- Confirmed compliant: `UnitSave`, `StructureSave`, `UnitHealthSave` hold `long` ids, `PlayerId` (int), enums, `Vector3`/`Quaternion`, arrays of floats. No live references.
- Confirmed compliant: replica facades take `IEntity` but run inside the battle; the network message → id → `IEntity` conversion happens in Networking (plan 17 verifies the messages).
- Confirmed compliant: `ShipSpeedSample` (telemetry) is a readonly struct of floats/bools.
- **Exception 1:** `UnitOrderSave` (fields plain) carries behaviour: `From(UnitOrderModel)` and `Apply(IEntity, IEntityLocator, Dictionary<string, AttackMoveEngagement>)` issue orders through facades → DTO with behaviour (plan 18).
- **Exception 2:** `SuperWeaponSalvoSave:38`, `SuperWeaponStunSave:28` resolve `IEntity` via `entities.GetEntity(targetId)` inside the DTO (plan 18).
- **Exception 3 (direction, not data):** gameplay reads `Services.Saves.StructureKind` (`IStructureKindFacade`, Weapon, Ship, Enemy) → a battle enum lives in the save namespace. Move it to Structures.
- Not verified: `HangarSave`, network message types (plan 17).

## Findings

| # | Rule | Evidence | Fix |
|---|---|---|---|
| F1 | C2 CCP, S4, C4 ADP | `Entities/BaseEntity/EntityFacades/` 43 facades for 10 features; 54/300 commits touched it with another feature | Move each facade to its owning feature; Shared keeps `IEntity`, `IEntityFacade`, locator, transform, unit type, pooling |
| F2 | D1, C3 CRP | `Entity.cs:15` `IHealthModelObserver HealthModel` on `IEntity`; 137 prod files read it; `ShipClass` (63 uses) is read through the health observer | Option A keep (alive/dead is "what every entity needs"); Option B narrow to a Shared `IEntityStatus { IsDestroyed, HasUnits, ShipClass, OnDestroy }` that `IHealthModelObserver` extends — no caller of those 4 members changes. Recommend B |
| F3 | S1, D1 | `Entity.cs:70` `HandleSquadronLaunched → squadron.Guard(this, Vector3.zero)`; base entity names `ISquadron`, `IHangarLaunchEvents` | Move the rule to the carrier mediators: `Ship` and `SpaceStation` subscribe their hangar's `IHangarLaunchEvents.SquadronLaunched` and call `Guard` with their injected `IEntity`. Drop the hangar parameter from `Entity` + `EntityInstaller` |
| F4 | AGENTS explicit binding, S4 | `EntityMediator.cs:75` `GetComponentInParent<IViewEntity>()`; 1 prod caller (`SelectionQuery:170`); `ViewEntity` added via `AddComponent` at runtime | Remove both collider overloads from `IEntityLocator`. Simplest compliant: Selection owns a `Dictionary<Collider, long>` filled from a serialized `Collider[] hitColliders` on `EntityBindings` (filled by the existing Editor builders) at entity init/release. Then delete `IViewEntity`/`ViewEntity`. Alternative: keep one `GetComponentInParent` inside Selection as a documented exception — user decides |
| F5 | C4 ADP, C2 | `EntityBindings` (Shared) names 17 concrete components → Shared depends on Ship, Squadron, Weapon, Hangar, Audio… | Real harm = compile-level cycle Shared ↔ features, not runtime. It is a prefab binding sheet (composition data, like an installer). Keep the class and its serialized fields; move it out of Shared to `Battle/Entities` beside the installers. Splitting per entity kind changes every unit prefab → not worth it now |
| F6 | S1, C2 | `EntityFeatureBindings` 146 lines, 23 commits, recent ones for ion stun, engine glow, hull blasts, repair ring, radar wiring | Split per feature: `HealthBindings`, `SelectionBindings`, `CombatBindings`, `VisionBindings`, `RepairBindings`, `UnitRenderBindings` (glow, hull damage, muzzle, ion stun, highlight). Keep the shared `RegisterComponent(s)` helper in `Battle/Entities` |
| F7 | S4, C3, D1 | `IPlayerRegistry` 23 members for 6 features; names concrete `ReinforcementModel`; Players → Economy, EnemyFaction, CaptureSites, Squadrons | Replace with one generic `PlayerServices<T>` (register/get/try-get by `PlayerId`) in Players; each feature registers its own `PlayerServices<IEconomyProvider>` etc. Removes the hub's 6 outgoing deps |
| F8 | S1 | `Services/Player` = 6 actors (rendering ×3, UI color, UI names, startup spawn, per-player lookup) | Disperse (Inventory table); delete the folder |
| F9 | D1 (Battle → Platform) | `PlayerDisplayNames` ctor takes concrete `OnlineMatchService` | Move to `Ui/Hud` (Ui may name Platform) |
| F10 | — (user todo) | `IHealthFacade.cs:8` `// todo: add HasCommand<T>: bool`. "Command" = legacy facade name (commit `48161484d` "add health command"; test fakes `FakeCommand`; `IHangarCommand`). 39 prod files call `TryGetFacade(out T _)` as a presence check | Answer: add one Shared extension `public static bool HasFacade<TFacade>(this IEntity entity) where TFacade : IEntityFacade => entity.TryGetFacade(out TFacade _);` beside `IEntity`. Not an `IEntity` member (44 test fakes would change). Remove the todo from `IHealthFacade` (wrong file) |
| F11 | D1 | `MatchRules.Validate(BattleDefinition)` names `Entities/Game`, `Entities/Map`; `PlayerSlot` names `EnemyAiDifficulty`; `MatchupRules` implements AI's `IShipClassMatchups` using `ForceComposition` | Split `MatchRules` (Flow part out); move matchup scoring to EnemyAi; `EnemyAiDifficulty` → Players or accept (open) |
| F12 | Code Simplicity / dead code | `IPlayerService` 0 users; `IEntityFacade` comment `//long Id`; `IEntitySelectionFacade.SelectionType` setter has no prod writer; `IMoveFacade.MoveTo(Vector2 screenPosition)` no caller found (Likely dead, verify with Serena) | Delete / make get-only |
| F13 | X9, main-plan F7 (namespace ≠ folder) | Namespaces: Players = `EmpireAtWar.Models.Players`; facades in `EmpireAtWar.Entities.BaseEntity.EntityFacades`; `IEntityLocator : IService`, `EntityView : IController` (legacy Mvc markers, plan 01) | New namespaces follow folders (Proposal) |
| F14 | one type per file | `Entity.cs`, `EntityMediator.cs`, `PlayerService.cs` hold 2 types each | Split |
| F15 | X1 / S1 | `IShipEngagementFacade.NoteOrderKept` is telemetry inside a gameplay API; `IStructureSaveFacade` / `IUnitSaveFacade` also serve network replica (`ApplyReplicaHealth`) | Accept for now (same DTO, A4 says do not force a split); flag for plans 16, 17 |

## SRP + Common Closure (C8)

| Group | Recent / likely changes | One group per change? | One actor? |
|---|---|---|---|
| `Entity` + `EntityInstaller` + `EntityLocator` | pool events; hangar guard; minimap marker | No: hangar (squadron design) and minimap (UI) changes land here | No → F3, plan 19 |
| `EntityFacades/` | AI order dwell, attack-move, speed telemetry, repair, explosions (see git) | No: every feature change edits the hub + the feature | No → F1 |
| `EntityFeatureBindings` | ion stun, engine glow, hull blasts, repair ring, radar | No | No (render vs gameplay) → F6 |
| `Orders/` (model, pace, engagement) | attack-move rows, transit G6, facing rank, pace merge | Mostly with `Services/UnitOrders` + `Entities/Ship` | Yes (unit-order behaviour) → move to `Battle/Orders` |
| Players (ids, roster, local player, sessions) | online sessions, simulation local player | Yes | Yes (match participants) |
| `MatchRules` | map size limits, simulation rules, AI ally host | Touches Flow types | Mixed (setup flow + line-up) → F11 |
| `CaptureStrength*` | capture contest rules | Changes with CaptureSites/ReinforcementZones | Capture actor → move |
| `Services/Player` | each file for a different reason | No | No (6) → F8 |
| Units (`UnitTypeId`, `ShipClass`, `UnitRole`) | new classes (Dreadnought, HeroStrikecraft), roles | Yes | Yes (unit design) |
| `Matchups` | tooltip groups, AI preference | Two actors (UI, AI) on one asset | Split logic only → F11 |

## Proposal

### Target folders and namespaces

| Target folder | Namespace | Types |
|---|---|---|
| `Battle/Entities/Shared` | `EmpireAtWar.Battle.Entities` | `IEntity`, `Entity`, `IEntityFacade`, `EntityFacadeExtensions` (`HasFacade`), `IEntityLocator`, `EntityLocator`, `EntityView`, `EntityComponentLifecycle`, pooling interfaces, `IEntityTransformFacade` + impl, `IUnitTypeFacade` + impl, `UnitTypeId`, `ShipClass` + ext, `UnitRole`, `EntityRoles` (minus `IsPlayerBase`), `Matchups/*` data, `IEntityStatus` (F2 option B) |
| `Battle/Entities` (root) | `EmpireAtWar.Battle.Entities` | `EntityBindings`, `EntityInstaller`, `EntityComponentBindings` (generic `RegisterComponent(s)`) |
| `Battle/Players` *(new, open question)* | `EmpireAtWar.Battle.Players` | `PlayerId`, `TeamId`, `PlayerSlot`, `PlayerController`, `OwnerRelation`, roster/relations, local player ×2, sessions ×2, `IOnlineLocalSlot`, `LineupRules` (from `MatchRules`), `TeamColorPalette`, `TeamColorEntry`, `TeamColorService`, `IPlayerColors`, `PlayerColors`, `PlayerServices<T>` |
| `Battle/Orders` | `EmpireAtWar.Battle.Orders` | `UnitOrderModel`, `UnitOrderType` + ext, `AttackMoveEngagement`, `MovePace`, `PaceCluster*` (4), 14 order facades, `StationaryAttackFacade`, selection facades + `SelectionFacade`, highlight facade + `UnitHighlightService` + settings |
| `Battle/Health` | `EmpireAtWar.Battle.Health` | health/damage/hardpoint/repairable/replica-death/destroy/explosion facades + impls, `HullDamageService` + settings, `HealthBindings` |
| `Battle/Combat` | `EmpireAtWar.Battle.Combat` | `ICombatModifiersFacade` + impl, `IUnitCombatObserverFacade`, `IWeaponReachFacade`, `IWeaponTargetReplicaFacade` + impl, `IsCloaked()` ext, `CombatBindings` |
| `Battle/Vision` | `EmpireAtWar.Battle.Vision` | `IFogVisibilityFacade`, `VisibleFogFacade`, `IVisionFootprintFacade`, `IsHiddenByFog()` ext, `ITeamContacts`, `TeamContactService` |
| `Battle/Navigation` | `EmpireAtWar.Battle.Navigation` | `INavigationFootprintFacade`, `IShipArrivalFacade`, `IShipRouteReplicaFacade`, `IShipSpeedFacade`, `ShipSpeedSample` |
| `Battle/Abilities` | `EmpireAtWar.Battle.Abilities` | ability facades (7) |
| `Battle/Entities/Structures` (plan 10) | per plan 10 | `EntityComponentData`, `IStructureKindFacade` + impl, `StructureKind`, `IStructureSaveFacade` + impl, `IConstructionFacade` |
| `Battle/Entities/SpaceStation` | per plan 10 | `StationSpawner` (ex `PlayerService`), `IStationSpawner`, `IsPlayerBase()` ext |
| `Battle/Map` | per plan 14 | `CaptureStrength`, `CaptureStrengthBuilder` |
| `Battle/Flow` | per plan 04 | `BattleDefinitionRules` (ex `MatchRules.Validate(BattleDefinition)`, `GetMaxPlayers`) |
| `Battle/EnemyAi` | per plan 16 | matchup preference scoring (ex `MatchupRules.GetPreference`) |
| `Ui/Hud` | per plan 19 | `PlayerDisplayNames` |

### Rename map

- `IEntityDestroyFacade → IDestroyFacade`; `IEntityHighlightFacade → IHighlightFacade`; `UnitHighlightFacade → HighlightFacade`
- `IEntitySelectionFacade → ISelectionFacade`; `IEntitySelectionObserverFacade → ISelectionObserverFacade`
- `IHangarCommand → IHangarFacade`; `IHealthFacade → IDamageableFacade`; `IHealthDamageFacade → IDamageObserverFacade` (optional)
- `IReplicaDeathFacade → IDeathReplicaFacade`; `HealthReplicaDeathFacade → DeathReplicaFacade`
- `IShipAbilityFacade → IAbilityCasterFacade`; `IShipAbilityCastFacade → IAbilityCastFacade`
- `ShipCombatObserverFacade → UnitCombatObserverFacade`; `ShipVisionFootprint → ShipVisionFootprintFacade`; `ShipMarqueeHull → ShipMarqueeHullFacade`
- `PlayerService → StationSpawner`; `MatchRules → LineupRules` + `BattleDefinitionRules`; `EntityMediator.cs → EntityLocator.cs` + `IEntityLocator.cs`
- All new names checked: 0 existing uses (2026-12-02).

### Interfaces: add / move / delete (C6)

- Add: `IEntityStatus` (F2 B), `HasFacade<T>` extension (F10), `PlayerServices<T>` class (no interface: one impl, used inside features).
- Delete: `IPlayerService` (0 users), `IViewEntity` + `ViewEntity` (after F4), collider overloads of `IEntityLocator`, `IPlayerRegistry` (after F7).
- Derive: `IUnitOrderReplicaFacade : IUnitOrderObserverFacade`.
- Keep all other facade interfaces: each is a feature boundary.

### Order of work (for synthesis)

1. Pure moves + namespace changes (Orders, Units, Players, Services/Player dispersal) — no behaviour change.
2. Facade moves + renames (one feature per commit).
3. Behaviour-neutral rewires: F3 hangar guard, F10 `HasFacade`, F12 dead code.
4. Structural: F4 collider map, F7 `PlayerServices<T>`, F2 `IEntityStatus`, F6 bindings split.

### Tests affected (not run)

- Core: `EntityLocatorTests` (collider test goes with F4), `EntityOwnershipLifecycleTests`, `EntityFactoryLifecycleTests`, `EntityComponentLifecycleTests`, `EntityBindingsTests`. Composition: `RealEntityCompositionTests`.
- Navigation / BattleInput (Orders move): `PaceClusterTests`, `PaceClusterBuilderTests`, `AttackMoveEngagementTests`, `UnitOrderModelTests`, `UnitOrderServiceTests`, `UnitActionsPresenterTests`, `PlayerOrderInputHandlerTests`, `ShipPursuitTests`, `ShipStopTests`, `SelectionQueryTests` (F4), `UnitHoverServiceTests`, `UnitHighlightFacadeTests`, `UnitHighlightSettingsTests`.
- Players: `MatchSessionTests`, `CaptureStrengthBuilderTests`, `CaptureStrengthSamplerTests`, `BattleDefinitionTests`, `SkirmishModelTests`, `TestPlayers` helper; `IPlayerRegistry` fakes in 11 fixtures (`BattleVictoryServiceTests`, `EnemyUnitCommanderTests`, `SuperWeaponTests`, …) change with F7.
- Units: `MatchupRulesPreferenceTests`, `UnitMatchupResolverTests`.
- Facade renames: fakes listed per facade in the audit (heaviest: `ShipAbilityServiceTests`, `ShipAbilitySymmetryTests`, `EnemyUnitCommanderTests`, `UnitOrderServiceTests`, `FactionAnnouncementTests`).
- `IEntity` change (F2 B only adds a base interface): 44 test fakes compile unchanged if `HealthModel` keeps type `IHealthModelObserver`.
- Categories: `Core`, `Composition`, `Navigation`, `BattleInput`, `Capture`, `Abilities`, `EnemyAi`, `Health`, `Ui`, `GameFlow`, `Networking`.

## Risks

- **Reverses a 6-day-old decision.** Commit `753b7ddf0` (2026-11-26) moved health, selection, combat-modifier, stationary-attack and replica facades **into** `BaseEntity` because ships, stations, platforms and mining facilities all use them. Feature folders (`Battle/Health`) are entity-kind-neutral, so the reason still holds after the move — but the user should confirm.
- `EntityBindings` and `ViewEntity` are MonoBehaviours: moving the `.cs` with its `.meta` keeps the script GUID; renaming the class/file breaks prefab references → move only through Unity-aware tooling.
- F4 collider map needs every hit collider listed on `EntityBindings`; a missing entry makes a unit unclickable. Needs an EditMode prefab test before switching.
- `AGENTS.md` names `EntityComponentData`, `EntityBindings.Injectables`, `EntityFeatureBindings.RegisterComponent` → update with the refactor.
- Rename churn: `IShipAbilityFacade` alone touches 65 prod files + 14 test fakes.

## Open questions

1. Players folder: new `Battle/Players`, or `Battle/Entities/Shared/Players`? Menu (skirmish setup) and Networking also use `PlayerId`/`PlayerSlot`.
2. F2: keep `IEntity.HealthModel` as is (A) or narrow core to `IEntityStatus` (B)?
3. F4: serialized collider list (no lookup) or one documented `GetComponentInParent` exception inside Selection?
4. `PaceCluster*`: `Battle/Orders` or `Battle/Navigation`?
5. `IWeaponReachFacade`: merge into `IUnitCombatObserverFacade` (stations would implement the combat observer)?
6. Facade naming rule (`I<Capability>Facade`, `Observer` / `Replica` / `Save` suffixes, no `Entity`/`Ship` prefix): adopt project-wide and add to `AGENTS.md`?
7. `ISquadron` (the squadron entity's own API, 13 callers): keep or rename `ISquadronFacade`?

## Not done / not verified

- Serena reference search not used; counts are whole-word text matches over files (may include comments). Overloads (`MoveTo(Vector2)`) need a symbol check.
- Diagram (procedure step 8) not generated: needs the Unity Editor; skipped in this analysis-only pass.
- Ca/I metrics not recomputed.
- `HangarSave` and network messages not checked for C4 (plans 17, 18).
