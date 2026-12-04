---
category: Refactoring
status: in-progress
tags:
  - refactor-plan
  - prep
created: 2026-12-03
---
# W8-d Prep — death events and factory return types

> [!done] Decision 2026-12-03 (user): Option A — shared entity facade death event raised where `OnRelease` / `Destroyed` are raised today; steps d0 (6 lock-in tests) → d1 facade → d2 ships → d3 mining facilities + platforms → d4 stations. Recorded in the parent plan, W8-d.

> [!warning] Live check 2026-12-03 at `455e50904` (Serena references) — these win over the names below
> - Still 21 sites: ships 4, mining facilities 6 + platforms 8 = 14, stations 3.
> - `EnemyFactionController` no longer exists (W6-11): `Track(…)` ×4, `Adopt*`, `_platforms` (`HashSet<DefendPlatformEntity>`, read by `HasPlatformConstructing`) → `EnemyDeploymentService` (`Battle/EnemyAi/Controllers`); public `Adopt*` pass-throughs in `EnemyProductionService`.
> - Paths: `Services/Saves/*` → `Platform/Saves/*` (`ReinforcementSaveSource`, `CaptureSitesSaveSource`, `BattleRestoreContext`, `AiProductionSaveSource`); `AbandonedPlayerTakeover` → `Platform/Networking`; `PlayerFactoryLookup` → `Battle/Players`; factories → `Battle/Entities/<Kind>/`. Cheats still in `Services/Cheats`.
> - `SetupCrowdedBattle.cs` calls `ShipFactory.Create` directly (lines 106–115) and `ForceSpawnShipAtDefaultZone` (line 89).
> - `TrackingShipFactory` still in `EnemyFactionControllerLifecycleTests` (fixture name unchanged). `IUnitDestroyedFacade` not created yet.
> - TODO "User picks facade vs `HealthModel.OnDestroy`" is answered (Option A).

Parent: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves]] → `W8-d`. Brief: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W8 Brief - 1]] (step d). Source check 2026-12-03, read-only, while W4 moves files: **symbols are the reference**; paths = current location (may move in W4). Serena cross-file references returned only the declaring file during W4 (index stale), so the list comes from a full-text sweep of `Assets/Scripts` (production, Editor, Tests) and `Tools/*.cs`.

## Result

- **21 subscriber sites, 0 unsubscribers.** Matches the plan's total of 21. No site missed, none gone.
  - The plan's group headings are wrong: mining/platform = **14** (not 13), stations = **3** (not 4).
  - Line numbers in the plan are stale (EFC already moved to `Battle/EnemyAi/Controllers`).
- No test or Editor code subscribes to these events. `Tools/Performance/SetupCrowdedBattle.cs` calls `EnemyFactionController.AdoptShip(ship, …)` with a concrete `Ship`.
- Out of scope (already facade-based): `ISquadronFacade.Released` subscribers (`SquadronReinforcementPlacement.Spawn`, `EnemyFactionController.Track(ISquadronFacade,…)`, `ReinforcementSaveSource.RestoreAfterUnits`, `HangarComponent`, `SquadronPool`, `EnemySquadronCommander`).

## Where the events are raised today

| Event | Raised in | Condition |
|---|---|---|
| `Ship.OnRelease(ShipType)` | `Ship.Release(true)` ← `Ship.HandleDestroyed` ← `HealthModel.OnDestroy` | death only; not already released; `EntityComponentLifecycle.Release()` true; **`gameObject.activeInHierarchy`**. Raised after `ShipService.Remove`, before explosion, wreck, `IEntityScopeRelease.Destroy(DestroyDelay)` |
| `MiningFacility.OnRelease` | `MiningFacility.Release(true)` ← `HealthModel.OnDestroy` | death only; lifecycle release true. After `TeamIncomeSource.Release`, before explosion/wreck/`Destroy(scope, delay)` |
| `DefendPlatform.OnRelease` | `DefendPlatform.Release(true)` ← `HealthModel.OnDestroy` | same as mining facility |
| `SpaceStation.Destroyed` | `SpaceStation.HandleDestroyed`, **after** `Release(true)` | death only; fires even if lifecycle release returned false |

- `LateDispose → Release(false)` (battle teardown, `SimulationResetService.ResetAsync → PlayerScopeBootstrap.Dispose`, `AbandonedPlayerTakeover → ReplaceWithAi`) unsubscribes `OnDestroy` first → **no event**. Ships and structures are never pooled (`EntityLifetimeScope.Destroy`), so "release without death" = teardown only.
- `HealthModel.OnDestroy` (exposed as `IEntity.HealthModel.OnDestroy`, `IHealthModelObserver`) is the real health death event. Raised by `HealthModel.ApplyDamage` (after `OnValueChanged`) and `HealthModel.Kill` (cheats via `ShipDestroyFacade`, client replicas via `DeathReplicaFacade.Die` ← `ClientReplicationReceiver`). `ApplyReplica` never sets `IsDestroyed`.
- `IDeathReplicaFacade` is client-only ("not used by gameplay"); it is not a subscription point.
- Client replicas: death fires `OnDestroy` → `OnRelease` on clients too, but **no subscriber is attached on clients** (all 21 sites run on the authority: `ReinforcementService.Deploy`, AI, saves, cheats; `ReplicaEntitySpawner` subscribes nothing). Moving does not change clients.

### Handler order today vs after the move

- Scope build (`BaseFactory.Spawn → child.Build()`): `DynamicEntityInstaller.Install` registers the view before `Entity` → view `Initialize` subscribes its `HandleDestroyed` **first**; then `Entity.Initialize → IEntityLocator.AddEntity` → `EntityAdded` listeners subscribe (`BattleLossTracker.Track`, `SecondStationTracker.HandleEntityAdded`, `SquadronRegistry`, `HazardService`, minimap, `ShipDestroyFlow`, `FactionAnnouncementService`, `ThreatNotifier`…). Likely, not verified: `RegisterLifecycle` runs `IInitializable` in registration order.
- Today the 21 handlers run **nested inside the view's handler** → before every locator-time `OnDestroy` listener.
- After subscribing to `HealthModel.OnDestroy` (after `Create` returns) they run **last**: after explosion, wreck spawn, scope-destroy scheduling and all locator-time listeners.

## Sites

| # | Symbol (current file, may move in W4) | Kind | Handler effect | Fires today on | Risk after move to `HealthModel.OnDestroy` |
|---|---|---|---|---|---|
| 1 | `EnemyFactionController.Track(Ship, ShipUnitRequest)` (`Battle/EnemyAi/Controllers/EnemyFactionController.cs`); reached from `Build` and `AdoptShip` | Ship | `ReleaseUnit(request)` → AI capacity/limit freed | AI ship death (incl. adopted on save restore and takeover via `AiProductionSaveSource`) | Low. Order shift only |
| 2 | `CheatService.ForceSpawnShipAtDefaultZone` (`Services/Cheats`) → `HandleShipDestroying` | Ship | `ReinforcementModel.RemoveUnitCapacity(shipType)` | cheat ship death | Low. Needs `ShipType` from `IUnitTypeFacade` |
| 3 | `ShipReinforcementPlacement.Spawn` (`Battle/Economy/Reinforcement`) | Ship | `ReinforcementModel.RemoveUnitCapacity(shipType)` (human capacity) | death of a deployed ship (host/offline) | Low. `inactive` guard edge |
| 4 | `ReinforcementSaveSource.RestoreAfterUnits` (ships loop) (`Services/Saves`) | Ship | `RemoveUnitCapacity` for restored ships | death after load / after takeover restore of a human | Low |
| 5 | `EnemyFactionController.Track(MiningFacility, …)` | Mining | `RecordDestroyedPosition(transform.position)` + `ReleaseUnit` | AI mine death (built, adopted) | Low. Needs `IEntityTransformFacade` |
| 6 | `EnemyFactionController.Track(DefendPlatform, …)` | Platform | `_platforms.Remove`, `RecordDestroyedPosition`, `ReleaseUnit` | AI platform death | Low–med. `_platforms` is `HashSet<DefendPlatform>` read for `IsConstructing` → becomes `HashSet<IEntity>` + `IConstructionFacade` |
| 7 | `SiteFacilityBuilder.Build` case `Mining` (`Battle/Map/CaptureSites`) | Mining (site) | `onDestroyed` → capture site `ReleaseFacility` (site back to neutral) | site mine death | **Med**: disposed-entity case below |
| 8 | `SiteFacilityBuilder.Build` case `BattleAsteroid` | Platform (site) | same | site asteroid death | Med (same) |
| 9 | `SiteFacilityBuilder.Build` satellite cases | Platform (site) | same | satellite death | Med (same) |
| 10 | `CheatWorldService.ForceSpawnPlatform` (`Services/Cheats`) | Platform | `ProductionModel.ReleaseStructure(request)` | cheat platform death | Low |
| 11 | `AbandonedPlayerTakeover.RelinkSiteFacilities` (mining) (`Services/Networking`) | Mining (site) | `site.ReleaseFacility` on the rebuilt facility | death after an AI takeover | **Med**: old facility handler (#7) must not fire later |
| 12 | `AbandonedPlayerTakeover.RelinkSiteFacilities` (platform) | Platform (site) | same | same | Med |
| 13 | `MiningFacilityReinforcementPlacement.Spawn` | Mining | `ReleaseStructure<MiningFacilityUnitRequest>` | placed mine death | Low |
| 14 | `DefendPlatformReinforcementPlacement.Spawn` | Platform | `ReleaseStructure<DefendPlatformUnitRequest>` | placed platform death | Low |
| 15 | `CaptureSitesSaveSource.RestoreAfterUnits` (mining) (`Services/Saves`) | Mining (site) | `site.ReleaseFacility` | death after load | Med (same as #7) |
| 16 | `CaptureSitesSaveSource.RestoreAfterUnits` (platform) | Platform (site) | same | death after load | Med |
| 17 | `ReinforcementSaveSource.RestoreAfterUnits` (mining) | Mining | `ReleaseStructure<MiningFacilityUnitRequest>` | death after load (non-site) | Low |
| 18 | `ReinforcementSaveSource.RestoreAfterUnits` (platform) | Platform | `ReleaseStructure<DefendPlatformUnitRequest>` | death after load (non-site) | Low |
| 19 | `EnemyFactionController.Track(SpaceStation, SecondStationUnitRequest)` (via `Build`, `AdoptSecondStation`) | 2nd station | `RecordDestroyedPosition` + `ReleaseUnit` | AI second-station death | **High: station timing** |
| 20 | `SecondStationReinforcementPlacement.Spawn` | 2nd station | `ReleaseStructure<SecondStationUnitRequest>` | human second-station death | **High: station timing** |
| 21 | `ReinforcementSaveSource.RestoreAfterUnits` (second stations) | 2nd station | `ReleaseStructure<SecondStationUnitRequest>` | death after load | **High: station timing** |

No site fires on teardown, simulation reset, takeover teardown, or on clients. Save restore and takeover re-subscribe on the **new** entity (rows 4, 11–12, 15–18, 21; AI via `AiProductionSaveSource → Adopt*`).

## Behaviour risks of a plain move to `HealthModel.OnDestroy`

1. **Station order (rows 19–21) — must not change.** Today `Destroyed` runs before `SecondStationTracker.HandleLost` (→ `SecondStationLevelModel.HandleLost` → EFC `HandleSecondStationChanged` refunds an upgrade) and before `BattleLossTracker` records the loss. After the move it runs after both. Plan rule "station death timing stays" → do not use a late `OnDestroy` subscription for stations.
2. **Order shift for ships and structures (rows 1–18).** Handlers move from "inside the view's release, before explosion" to "after explosion, wreck, locator listeners". No reader of capacity or site state is known among those listeners, but it is unverified.
3. **Disposed entity dying later (rows 7–9, 11–12, 15–16).** Today `Release(false)` unsubscribes the view from `OnDestroy`, so a torn-down entity never raises `OnRelease`. A subscriber on `HealthModel.OnDestroy` stays attached. On AI takeover the old facility's model can still take a shot (in-flight projectile, weapon not yet retargeted) → its old handler calls `site.ReleaseFacility` on a site now linked to the rebuilt facility → **site freed under a live facility**. Same for capacity rows, but those services are in the disposed human scope (harmless).
4. **`Ship` inactive guard (rows 1–4).** `OnRelease` is skipped when `!gameObject.activeInHierarchy`; `OnDestroy` is not. No production path deactivates a ship (no ship pooling); edit-mode composition tests may. Low.
5. **Handler arguments.** `Action<ShipType>` → handlers read `IUnitTypeFacade.UnitTypeId.ShipType`; structure handlers need `IEntityTransformFacade` (position) and `IConstructionFacade` (`Progress`, `ProgressChanged`, `IsConstructing`).

## Decision proposal

- **Chosen:** add an entity facade death event raised exactly where `OnRelease` / `Destroyed` are raised today, e.g. `IUnitDestroyedFacade { event Action Destroyed; }` implemented by `Ship`, `MiningFacility`, `DefendPlatform`, `SpaceStation` (station raises it at the end of `HandleDestroyed`, as now). Subscribers use `entity.GetFacade<IUnitDestroyedFacade>().Destroyed`.
  - Why: same cases, same order, same "teardown never fires" gate, risks 1–4 gone; callers stop depending on concrete types, which is what unblocks the factory return type.
  - Avoid: subscribing to `HealthModel.OnDestroy` directly (risks 1, 3). If the user insists on `HealthModel.OnDestroy`, every site must also unsubscribe on `IEntityLocator.EntityRemoved` without treating removal as death (unlike `SecondStationTracker.HandleEntityRemoved`, which does), and stations keep their event.
- Ask the user: facade event (no behaviour change) vs literal `HealthModel.OnDestroy` (order change). The plan text says "health death event"; this note recommends the facade.

## Factories → `IEntity`

`BaseFactory.Spawn<TEntity>` returns the view; to return `IEntity` resolve it from the child scope (`child.Container.Resolve<IEntity>()`) after `Build()`.

| Factory method | Callers relying on the concrete type |
|---|---|
| `ShipFactory.Create` ×3 (first is `virtual`) | `EnemyFactionController.Build` → `Track(Ship)`; `CheatService.ForceSpawnShipAtDefaultZone` (`ship == null` check); `ShipReinforcementPlacement.Spawn`; `PlayerFactoryLookup.SpawnRestoredShip`/`SpawnArrivingShip` (return `Ship`) → `UnitSaveService` → `BattleRestoreContext.Ships` (`Dictionary<long, Ship>`) → `ReinforcementSaveSource`, `AiProductionSaveSource → AdoptShip(Ship, …)`; `PlayerFactoryLookup.Spawn` (ignores); `ReplicaEntitySpawner` (ignores); `Tools/Performance/SetupCrowdedBattle.cs` (`AdoptShip(ship, …)`); tests below |
| `MiningFacilityFactory.Create` ×2 (`virtual`) | `EnemyFactionController.Build`; `MiningFacilityReinforcementPlacement.Spawn`; `SiteFacilityBuilder.Build` (`ConstructionProgress`, `ConstructionProgressChanged`); `PlayerFactoryLookup.SpawnRestoredMiningFacility` → `BattleRestoreContext.MiningFacilities` → `CaptureSitesSaveSource`, `AbandonedPlayerTakeover.RelinkSiteFacilities`, `ReinforcementSaveSource`, `AiProductionSaveSource → AdoptMiningFacility` |
| `DefendPlatformFactory.Create` ×4 (first `virtual`) | `EnemyFactionController.Build` (+ `_platforms` set); `DefendPlatformReinforcementPlacement.Spawn`; `SiteFacilityBuilder.Build`; `CheatWorldService.ForceSpawnPlatform`; `PlayerFactoryLookup.SpawnRestoredDefendPlatform` → `BattleRestoreContext.DefendPlatforms` → same four restore users |
| `SpaceStationFactory.Create` ×2, `CreateSecond` ×2 | `EnemyFactionController.Build` (`CreateSecond`); `SecondStationReinforcementPlacement.Spawn`; `PlayerFactoryLookup.SpawnRestoredStation`/`SpawnRestoredSecondStation` → `BattleRestoreContext.SecondStations` → `ReinforcementSaveSource`, `AiProductionSaveSource → AdoptSecondStation`; `PlayerService.Spawn`, `EnemyService` (ignore) |

Tests that need edits with the return-type change:
- `RealEntityCompositionTests` (`Tests/Editor/Core`, `Composition`): `ship.transform`, `ship.EntityId` (→ `Id`), `ship.CompositeBeamMuzzle` (Xyston test; needs a facade or a scope resolve), `AssertEntity(EntityView …)` over factory results, `var station = …Create(...)`.
- `EnemyFactionControllerLifecycleTests.TrackingShipFactory` (`EnemyAi`): overrides `virtual Ship Create(...)` and returns `AddComponent<Ship>()` → needs a fake `IEntity` with the death facade.
- `CheatServiceTests` (`Abilities`): `new ShipFactory(null…)` only — constructor unchanged, no edit.

## Steps (one buildable commit each; compile only per Speed rules)

1. **d1 — facade.** Add `IUnitDestroyedFacade`; register it on the 4 entity installers (facade list); raise from the existing `OnRelease`/`Destroyed` points. No subscriber moves yet.
2. **d2 — ships.** Rows 1–4 subscribe through the facade; `ShipType` from `IUnitTypeFacade`. `ShipFactory.Create` → `IEntity`; `PlayerFactoryLookup.SpawnRestoredShip`/`SpawnArrivingShip`, `BattleRestoreContext.Ships`, `EnemyFactionController.AdoptShip`/`Track` take `IEntity`; delete `Ship.OnRelease`. Fix `SetupCrowdedBattle.cs` in the same commit. Test edits ride along.
3. **d3 — mining facilities and platforms.** Rows 5–18. `_platforms` → `HashSet<IEntity>` + `IConstructionFacade.IsConstructing`; positions via `IEntityTransformFacade`; construction via `IConstructionFacade.Progress`/`ProgressChanged`. Both factories, lookup methods, context dictionaries, `Adopt*` → `IEntity`. Delete both `OnRelease` events.
4. **d4 — stations.** Rows 19–21 through the facade, raised at the end of `SpaceStation.HandleDestroyed` as today. `SpaceStationFactory` → `IEntity`; `SpawnRestored*Station`, `BattleRestoreContext.SecondStations`, `AdoptSecondStation` → `IEntity`. Delete `SpaceStation.Destroyed`.
5. Before d2, re-run the sweep: `\.(OnRelease|Destroyed)\s*[-+]=` over `Assets/Scripts` and `Tools` → expect 21 (minus migrated). After d4 → 0 for these entity types.

Per-site rule: same subscription point in code, `X.OnRelease += h` → `entity.GetFacade<IUnitDestroyedFacade>().Destroyed += h'`, where `h'` captures what `h` received as an argument or read from the concrete type.

## Tests

Categories at wave end: `Economy`, `Capture`, `EnemyAi`, `GameFlow`, `Abilities` (cheats), `Composition`, plus `DependencyDirectionTests`.

Existing coverage (none links a real death to a handler):
- `RealEntityCompositionTests.SavedSkirmish_RestoresPlayerStateStructuresAndOwnerBookkeepingIntoNewBattle` — restore re-reserves capacity and structure slots; teardown (`DisposeRoot`) between battles.
- `RealEntityCompositionTests.AiPlayer_RejectsSecondStationInOpeningAndAfterProductionLoss` — kills a real second station (`KillStation` helper: `HealthModel.Kill` via the scope).
- `EnemyFactionControllerLifecycleTests` (capacity, refunds, `SecondStationUpgrade_…RefundedWhenTheStationFalls` via `SecondStationLevelModel.HandleLost`, not a real station).
- `CaptureSiteTests`, `CaptureSiteModelTests` — `ReleaseFacility` on the site, not wired to an entity.

Gaps — add **before d1** (lock today's behaviour; `Composition` fixture, reuse `KillStation`-style kill):
- [ ] Human ship deployed via placement, killed → `ReinforcementModel.CurrentUnitCapacity` drops; battle teardown → no drop.
- [ ] AI ship built by `EnemyFactionController`, killed → `EnemyUnitLimitModel` capacity freed.
- [ ] Site mine built via `SiteFacilityBuilder`, killed → site neutral; restored from save, killed → site neutral.
- [ ] Placed platform killed → structure slot free (`ProductionModel.CanQueueUnit`).
- [ ] Human second station killed → `ReleaseStructure` happened **before** `SecondStationLevelModel.HandleLost` (record order with a spy on both); AI second station → `ReleaseUnit` before upgrade refund.
- [ ] Takeover-shaped case: dispose a facility's scope, then `Kill()` its old `HealthModel` → site keeps its new facility (locks risk 3).

## User acceptance (wave-end pass)

- Skirmish vs AI: lose a ship → the population counter drops; rebuy up to the cap.
- Build a mine and a battle asteroid on capture sites; lose them → the site turns neutral and can be rebuilt.
- Build and lose a defense platform → it can be bought again.
- Buy a second station, buy its upgrade, lose the station → slot frees, upgrade refunded, loss shown in the end screen.
- Quicksave → load → lose a restored ship, mine, site facility and second station → same results as above.
- Cheats: spawn a ship and a platform, kill them → capacity and slot return.
- Two-PC: client deploys ships and builds a site mine; host kills them → client's counter and site update; nothing double-frees on host. Client drops out past the grace time → AI takes over; then destroy one of its site facilities → site frees once, and a facility destroyed right at takeover does not free a site that holds a new facility.

## TODO

- [x] User picks facade event vs literal `HealthModel.OnDestroy` (Decision above): Option A.
- [x] Correct the group counts in the parent note's W8-d list (14 / 3) when W8-d starts. Done 2026-12-03; Serena recount 21 (4 / 6+8 / 3) at W8-d start.
- 2026-12-03: W8-d done — d0 `35ac46e0f` (6 lock-in tests, green before d1), d1 `a753a2e16`, d2 `cdbf797f3`, d3 `aac086e85`, d4 `3596956d7`; Composition 49/49 at wave end.
- [ ] Verify `RegisterLifecycle` initialization order (view before `Entity`) before relying on the order notes.
