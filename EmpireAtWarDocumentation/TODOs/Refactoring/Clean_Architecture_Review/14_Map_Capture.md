---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 14 Map, Capture, Zones — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only; follows `Phase 4 — review procedure`. Read with [[Architecture/Map_Generation]], [[Architecture/Map_Archetypes]].
Reviewed 2026-12-02 from the working tree. No source edits, no tests run, no diagram (needs the Editor). Reference counts are whole-word grep, not Serena.

## Scope

- `Entities/Map` (Generation, Hazards), `Entities/Planet`, `Entities/Capture`, `Entities/CaptureSites`, `Entities/ReinforcementZones`.
- `Services/CaptureSites`, `Services/ReinforcementZones`, `Services/OwnedAreas`, `Services/Hazards`, `Components/Environment`.
- Measured: 140 files / 9,869 lines (Map 5,430 incl. Generation ~3.6 k; CaptureSites 1,069 + 769; Environment 990).
- Followed outside scope: `MapRegistrations`, `CaptureSitesModule`, `SkirmishScope`, `BattleSaveValidator`, `CaptureSitesSaveSource`, `ReinforcementZonesSaveSource`, `CaptureSitesReplicatedState`, `ReinforcementZonesReplicatedState`, `SimulationDirector`, `MapSpec`, `GameData`, `ShipService`, `SquadronRegistry`, `CaptureSite.prefab`, `CaptureSiteData.asset`.

## Inventory

- Full table (every type, kind, lines, consumers, verdict): [[TODOs/Refactoring/Clean_Architecture_Review/14_Map_Capture - Inventory]].
- Top consumers of this module: Enemy AI (`IReinforcementZoneSource` 12 files, `ReinforcementZone` 14, `IMapModelObserver` 6, capture interfaces 4–8), Main menu (`MapSize` 12, `PlanetType` 6), Tutorial (`ICaptureSiteDirectory` 7, `ICaptureSite` 6), MiniMap (`BattleMap` 3, concrete `CaptureSite`/`ReinforcementZonesSystem`), Game definition (`MapSize`, `PlanetType` 9–10).

## First-pass leads

| Lead | Verdict | Evidence |
|---|---|---|
| Map generation is a pure algorithm; runs without Unity objects | **Confirmed** | `Generation/*` use only value types, `Mathf`, `Mathf.PerlinNoise`, `System.Random`; run after `Awaitable.BackgroundThreadAsync()` (`BattleMapLoader.cs:62`); explicit fixtures build `MapFeatureRadii` by hand and load the settings asset, no scene (`MapLayoutGeneratorTests.cs:592–596`). Inputs still name `BattleDefinition`, `SimulationSetup`, `IShipSpawnClearance` (F13) |
| `MapModel` imports `UnityEngine` | **Changed** | `MapModel` does not derive `Model`; it imports `UnityEngine` only for `Vector3`. Not an impure model → drop from main plan's list (F5). Real issue: mutable `Vector2Range` behind a read-only interface |
| `MapLayoutView` is a legacy non-UI `*View` | **Confirmed** | `MonoBehaviour` that spawns the layout; proposed `BattleMapBuilder` (F6) |
| `CaptureSite` injects `ITooltipService` → domain knows UI | **Confirmed + dead** | `CaptureSite.cs:65,77`; the hover trigger sits under `StatusCanvas`, which is inactive in `CaptureSite.prefab` and forced inactive in code → path never fires; real tooltip is `CaptureSiteTooltipSource` (F2) |
| `CaptureSitesSystem` 403, `ReinforcementZonesSystem` 315: `System` vs `Service` | **Confirmed** | Scene `MonoBehaviour` + service; 13 and 7 interfaces; 7 and 5 member groups (F1) |
| `Kind` owned by `Services/Tutorial` | **Refuted** (main plan, batch 3) | name-scan noise |
| `BattleMapTelemetry` writes files | **Confirmed** | dev-only CSV, `[Conditional]` + `#if`; `File.WriteAllText` (F12) |
| `Entities/Game ↔ Entities/Map` both ways | **Confirmed** | Map → Game: 6 files (`BattleMapLoader`, `BattleMapTelemetry`, `SurvivalLayoutGenerator`, `EmptyLayoutGenerator`, `PlanetSpawner`, `PlanetAtmosphereApplier`). Game → Map/Planet: 11 files (`MapSpec`, presets, `GameData`, saves) (F13) |
| `Components/Environment` references map types 9× | **Confirmed, direction correct** | 6 files read `AsteroidSpot`, `HazardShape`, `SpaceHazardData`, `PlanetAtmosphere`. Reverse edge: `MapLayoutView` → `MapSpaceDust`, `HazardCloudView`, `DecorAsteroidRenderer`; `PlanetAtmosphereApplier` → `BattleAtmosphereView`. Cycle disappears when both sit in `Battle/Map` |
| One asteroid capture site; no "Battle" duplicate | **Confirmed clean** | Only enum gaps remain: `CaptureSiteKind` `Mining = 0, Satellite = 2` (1 = removed Battle), `MapNodeKind` gap at 3 (`BattleSite = 3` removed in `0da1f8e73`). `CaptureSiteData.asset` allows Mining site → `[Mining, BattleAsteroid]`. No branch, data key or AI objective for a separate battle site (F9) |

## Flows

### 1. Map generation (pure) → scene objects (Unity)

```
MapSpec (Flow) + PlayerSlots + BattleFeatures
  → BattleMapLoader.LoadAsync                     main thread: read prefab radii (MapFeatureRadii), warm DictionaryWrappers
  → worker thread: MapLayoutGenerator.Generate | SurvivalLayoutGenerator | EmptyLayoutGenerator
       settings: MapGenerationSettings → MapSizeSettings.ForArchetype(PlanetMapProfileEntry → MapArchetype)
       pipeline: StationPlacer → PointOfInterestPlacer (Main/Additional/Free) → LaneNetworkBuilder → routers
                 → MapLayoutFairness → HazardPlacer/HazardCloudGenerator → MainLineBlocker → FreeSatellitePlacer
                 → AsteroidFieldBuilder/FieldDensity → SealedSpaceFiller → DecorAsteroidBuilder → MapDecorationPlacer
       out: MapLayout (immutable value data + HazardShape baked distance fields)
  → main thread: MapLayoutView.BuildAsync (8 ms frame slices) → relays, sites, field colliders, rocks, hazard clouds, decor
  → MapModel.SetLayout → BattleMapTelemetry.Write → publish BattleMap (INotifier<BattleMap>)
```

- Pure: everything under `Generation/`, `Hazards/` geometry, `MapLayout` and spots. Needs Unity objects: prefab radii, `MapLayoutView`, `PlanetFactory`, environment renderers.
- Scene-free: yes, given `MapGenerationSettings` asset + hand-made `MapFeatureRadii` (explicit `MapGeneration` / `MapExhaustive` sweeps do this).

### 2. Runtime map state and queries

- `INotifier<BattleMap>` is the map-loaded event: 13 observers (in scope: sites, zones, hazards, planet, atmosphere; outside: MiniMap 3, ShipNavigation 2, SpawnBlocking, Tooltip, SpawnArea).
- `IMapModelObserver` (`SizeRange`, `GetStationPosition`) → 21 production files. `SizeRange` is a shared mutable `Vector2Range` instance; consumers cache it (`SimulationDirector.cs:60` comment).
- Obstacles: `BattleMap.Obstacles` (`MapObstacle` colliders from fields + site rocks), `StationObstacles` → Navigation (plan 06).
- Hazards: `HazardService` (pure C#) ticks every 0.1 s → membership → `CombatModifiers` ability/shield suppression; queries `BlocksReinforcement`, `TryGetHazardAt`, `GetPathCost`; `Sources` must be the same list as `Layout.Hazards` (plan 06 contract).
- Owned areas: `OwnedCircleSet` = per-frame snapshot of owned circles, used by `VisionService` and `BattleAreaService`.

### 3. Capture sites

```
BattleMap.SiteViews → CaptureSitesSystem.UpdateState
  per view: CaptureSiteModel(CaptureControl) + CaptureSite(view, model, data, local player, tooltip)
            → BattleAreaLayer.StructureExclusion + OrderSnap; CaptureStrengthSampler.Add(area)
Tick: sampler (ships + squadrons, 0.25 s, ≤2 refresh/frame) → site.TickCapture → events → render if visible
Build: world click → selection → CaptureSiteBuildUi → BuildSiteFacilityCommand(site index) → command handler
       → TryStartConstruction → ISiteFacilityBuilder (player scope: EconomyModel.TrySpend + Mining/DefendPlatform factory)
       → facility OnRelease → site.ReleaseFacility (Neutral)
```

- Site kinds: Mining (facilities Mining, BattleAsteroid) and Satellite (6 satellite types). Capture range: Mining ×1.5 (`CaptureSite.cs:54`).
- Income: not here; `MiningFacilityFactory` holds the mine share rule (plan 10 F9).
- AI: `ICaptureSitePresence`, `ICaptureSiteConstruction`, `ICaptureSiteDirectory`; objectives `site:{index}` (`EnemySiteObjectives`).
- Save: `CaptureSitesSaveSource` ↔ `CaptureSiteSave` by layout index; re-links facilities by `long` id. Network: `CaptureSitesReplicatedState` reuses `CaptureSiteSave` as JSON; client `FollowHost` + `ReplayHostChange`.
- Tooltip: `CaptureSiteTooltipSource` (world ray). HUD: `StructureStatusIcons` via `ICaptureSiteStatusEvents` (plan 10). Minimap: `CaptureSiteMiniMapPresenter`.

### 4. Reinforcement zones (relays + home areas)

```
BattleMap.Layout.Zones: non-capturable → home areas (vision anchor GameObjects, radius HomeAreaRadius)
BattleMap.ZoneViews: ReinforcementZoneModel(CaptureControl) + ReinforcementZone
  RegisterRelay: StructureExclusion(view.Radius) + SpawnBlock(RelaySpawnBlockRadius) for owner's team + vision
Tick: sampler → zone.Tick → re-register relay, telemetry, OwnershipChanged, RelayOwnershipChanged
Queries: owned relay count/bounds, home centre, home exit point, nearest capture target
```

- Placement rule: only the owner's team spawns inside a relay's `SpawnBlock` circle (Map/Areas, plan 06); hazards block reinforcement via `IHazardService.BlocksReinforcement`.
- Save/network: `ReinforcementZonesSaveSource` and `ReinforcementZonesReplicatedState` both call `RestoreZones(ReinforcementZoneSave[])`.

### 5. Presentation

- `Components/Environment`: decor asteroids (instanced, no GameObjects), dust, hazard clouds, entry cues, nebula + impostor, atmosphere, post-processing toggle. All presentation; no gameplay reads them.
- `Entities/Planet`: `PlanetComponent` (rotation, `VisualTop`, `FitObstacle`), `PlanetSuperWeaponOrigin`, spawner. Docs still call it `PlanetView`.

## Shape check (AGENTS "map object = plain C# object + component")

| Pair | Shape | Gaps |
|---|---|---|
| `CaptureSite` + `CaptureSiteComponent` + `CaptureSiteModel : Model` | ✓ object + component + pure model | object holds dead tooltip path (UI types); component holds dead status canvas, `Camera.main` (`:68`); `ICaptureSiteComponent` exposes `TooltipHoverView` |
| `ReinforcementZone` + `ReinforcementZoneComponent` + `ReinforcementZoneModel : Model` | ✓ | namespaces `Presenters.*`, `Views.*`, `Models.*` in one folder; dead capture canvas; `Camera.main` every `LateUpdate` (`:84–89`) |

## Contracts

| Contract | Direction | Consumers (prod files) | Check |
|---|---|---|---|
| `INotifier<BattleMap>` / `BattleMap` | Map → 8 features | MiniMap 3, ShipNavigation 2, SpawnBlocking, Tooltip, SpawnArea | K; carries concrete components (inside battle, C4 ok) |
| `IBattleMapLoader` | Flow → Map | `BattleStartupSequence` | K; loader itself belongs to Flow (F13) |
| `IMapModelObserver` | Map → 21 | Enemy 6, ShipSpawning 2, BattleService 2, Camera, StationFacing, Tutorial, Reinforcement, ShipMove, MiniMap | K; mutable `SizeRange` (F5) |
| `IMapBoundsListener` | Map plugin ← Vision | `FogOfWarSystem` | K (plan 15); only Vision → Map edge |
| `ICaptureSite` + `ICaptureSiteDirectory` | CaptureSites → 17–19 | Tutorial 7, Enemy 4, TacticalMarkers 2–4, UnitOrders | K |
| `ICaptureSiteEvents`, `ICaptureSiteStatusEvents` | → HUD, markers, notifications | 2 / 1 | K |
| `ICaptureSitePresence`, `ICaptureSiteConstruction` | → EnemyAi | 3 / 1 | K (feature boundary) |
| `ICaptureSiteSaveState` | → Saves, Networking takeover | 2 | K; rename `SitePresenters` → `Sites` |
| `ICaptureSiteBuildSelection` | → build UI, Tutorial | 2 | M → Ui with the split (F1) |
| `ISiteFacilityBuilder` | CaptureSites ← player scope | `IPlayerRegistry` (plan 03 F7) | K |
| `IReinforcementZoneSource` | Zones → EnemyAi | 14 (Enemy 12) | K; returns concrete `ReinforcementZone` (ok inside battle) |
| `IReinforcementZonesSystem` | Zones → 9 | Enemy 4, UnitOrders, TacticalMarkers, ShipSpawning, Cheats, Notifications | R `IReinforcementZoneQueries`; `DefaultZone` → `HomeArea` |
| `IRelayStatusEvents` | → HUD | 1 | K |
| `IHazardService`, `IHazardSource` | Hazards → 9 / 6 | Tutorial, Reinforcement, ShipSpawning, ShipNavigation 5, Enemy, Notifications | K |
| Concrete `CaptureSitesSystem`, `ReinforcementZonesSystem` | → Networking ×2, Saves, MiniMap | 4 | use interfaces after rename (F1) |
| `IShipService.AddShipStrength(CaptureStrengthBuilder)`, `ISquadronRegistry.AddSquadronStrength` | Ships/Squadrons → capture type | 2 | F16 |
| Consumed: `IVisionService`, `IBattleAreaWriter`, `IPlayerRoster`, `ILocalPlayer`, `IEntityLocator` + facades, `CombatModifiers`, `IPlayerCommandSink`, `ICameraService`, `IPointerGestures`, `IUiCancelRouter`, `ITooltipService`, `EnemyAiTelemetry` | | | last three are violations (F4) |

### C4 check (plain data where data leaves the battle)

| Boundary | Type | Plain? | Note |
|---|---|---|---|
| Save | `CaptureSiteSave`, `ReinforcementZoneSave` | ✓ ints, enums, floats, `long` facility id | matched by layout index |
| Network | same DTOs as JSON; `BuildSiteFacilityCommand(site index)` | ✓ | Networking reuses Saves DTOs (fine) |
| Telemetry | `BattleMapTelemetry` CSV, `EnemyAiTelemetry.RecordZoneOwner` | ✓ primitives | direction wrong (F4, F12) |
| Menu → battle | `MapSpec` (type, planet, size, `int` seed) | ✓ | `MapPlanetSeed` hashes the `PlanetType` number → never renumber |
| Exceptions | `ReinforcementZonesSystem.RestoreZones` takes `ReinforcementZoneSave`; `BattleMapLoader` reads `GameData.PendingBattleSave` | — | Battle names Saves DTOs (F4) |

## Findings

| # | Rule | File | Evidence | Fix |
|---|---|---|---|---|
| F1 | S1, C2, naming | `Services/CaptureSites/CaptureSitesSystem.cs`, `Services/ReinforcementZones/ReinforcementZonesSystem.cs` | Only `*System` classes. Scene `MonoBehaviour` serialized on `SkirmishScope` (`:119–120`), `[Inject] Construct`, lifecycle interfaces. `CaptureSitesSystem` = 13 interfaces, 7 groups: map load (~60 lines), capture tick/render (~35), event relay + AI telemetry (~25), **local selection/build UI** (world click, `IUiCancelHandler`, screen position, `CanAfford`, ~50), construction rules (~30), AI presence queries (~35), network follow/replay (~35). `ReinforcementZonesSystem` = map load + home anchors (~55), tick (~25), restore (~20), AI/spawn queries (~70), relay registration (~20). MonoBehaviour needed only for `ConfigureDisabled → SetActive(false)` (sites) and `transform` parent + `spawnEdgePadding` (zones) | Rename `CaptureSiteService`, `ReinforcementZoneService`; make plain classes (padding → `ReinforcementZoneData`; anchors under builder's zone root). Split selection → `CaptureSiteBuildSelection` in `Ui/Hud/CaptureSites` (actor: local player UI) |
| F2 | D1 (Battle → Ui), dead code | `Entities/CaptureSites/CaptureSite.cs:65,72–77,153–155`; `ICaptureSiteComponent.TooltipHover` | `TooltipHoverView` trigger lives under `StatusCanvas` (`CaptureSite.prefab`, `m_IsActive: 0`; code forces inactive) → hover never fires. Tooltip actually comes from `CaptureSiteTooltipSource` | Delete `ITooltipService`, `TooltipRequests`, `TooltipHoverSubscription`, `PlayerDisplayNames` from `CaptureSite`; drop `TooltipHover` from interface + component. Satellite prefab not traced |
| F3 | dead code, wasted per-frame work | `CaptureSiteComponent.cs:66,133` + `LateUpdate`, `GetStatus`; `ReinforcementZoneComponent.cs:44,79–89`; `ReinforcementZonesSystem.cs:188–190` | Status/capture canvases disabled since `d325df934` (2026-11-01) and `SetVisibility` ignores `showStatus`/`showCaptureUi`. Still run: status text formatting, billboard `LateUpdate` (`Camera.main` per frame per zone), and a camera ray (`GetWorldPoint`) per zone per frame for an ignored hover flag | Delete canvases, text, progress image, billboard, hover computation; remove the unused parameter. Prefab edit needed |
| F4 | Battle → EnemyAi / Ui / Saves | `CaptureSitesSystem.cs:279`, `ReinforcementZonesSystem.cs:179` (`EnemyAiTelemetry.RecordZoneOwner`); `CaptureSitesSystem` → `IUiCancelHandler`, `IUiCancelRouter`, `ITooltipService`; `ReinforcementZonesSystem.cs:144` (`ReinforcementZoneSave`); `BattleMapLoader.cs:52` (`PendingBattleSave`) | AI telemetry already has events to listen to (`ICaptureSiteStatusEvents`, `IRelayStatusEvents`) | EnemyAi telemetry subscribes to those events. UI parts move with F1/F2. `RestoreZones(IReadOnlyList<ReinforcementZoneState>)` with a Map-owned struct; saves/network map DTO → state. Legacy survival layout flag passed in by the loader's caller |
| F5 | read-only contract mutated; main plan correction | `IMapModelObserver.SizeRange`; `SimulationDirector.cs:61` | `Vector2Range` is a mutable class; simulation writes through the observer and consumers cache the instance. `MapModel` is not `: Model` | `MapModel.SetLayout(layout)` from simulation + `BoundsChanged` event, or consumers read `SizeRange` per use. Drop `MapModel` from impure-model list. Drop `IModelObserver` base (decided) |
| F6 | AGENTS naming | `MapLayoutView`, `MapDecorationView`, `CaptureRingView`, `BattleAtmosphereView`, `HazardCloudView`, `HazardEffectsView` | non-UI `*View` | Rename map below (optional per AGENTS) |
| F7 | namespace ≠ folder (main F7) | `Entities/ReinforcementZones/*` | `EmpireAtWar.Views.ReinforcementZones`, `.Presenters.ReinforcementZones`, `.Models.ReinforcementZones` | → `EmpireAtWar.Battle.Map.Zones` |
| F8 | A3 duplicated rule | `CaptureSitesSaveSource.Capture` ↔ `CaptureSitesReplicatedState.Capture`; same for zones; `MapLayoutGenerator.cs:61` ↔ `BattleSaveValidator.cs:167` (archetype branch); `BattleSaveValidator.cs:174–185` (site-count formula + feature filter) ↔ generator + `BattleMapLoader.cs:67–68`; facility re-link `CaptureSitesSaveSource.RestoreAfterUnits` ↔ `SiteFacilityBuilder.Build` | 4 rules written twice | Map owns `MapLayoutRules.ResolveSize(spec, players)` + `ExpectedSiteCount(spec, players, features)`; site/zone `ToSave()`/state snapshot used by both saves and network (plans 17/18 agree) |
| F9 | user rule check | `CaptureSiteKind.cs`, `MapNodeKind.cs` | Only numeric gaps from the removed Battle kind. Asset keys `0`, `2` persisted | Keep values; no code change. Never "remove battle sites" |
| F10 | S3 type special cases | see table below | 6 site-kind branches, 2 facility switches, 26 archetype branches, 1 `MapSize`, 3 `HazardType` | data where noted |
| F11 | C4 cycle | `OwnedCircleSet.cs:72` → `VisionHullGeometry`; `VisionService` → `OwnedCircleSet`; Map → Vision (sites, zones) + Vision → Map (`IMapBoundsListener`) | plan 15 F4 fixes the geometry edge | Put `OwnedCircle*` in `Battle/Vision` (owner), not `Battle/Map/Areas` (plan 06 tentative): Map → Vision already exists, so no new edge |
| F12 | D5 IO in Battle | `BattleMapTelemetry.cs` | writes `persistentDataPath/BattleTelemetry/*_map.csv`; names `BattlePerformanceCapture` | → `Platform/Diagnostics`, as an `IObserver<BattleMap>` registered in dev builds; loader stops calling it |
| F13 | C4 cycle Game ↔ Map; Map → Ship | `BattleMapLoader.cs:44–58`, `SurvivalLayoutGenerator.Generate(BattleDefinition)`, `EmptyLayoutGenerator.GetSpacing(…, IShipSpawnClearance)`, `PlanetSpawner`, `PlanetAtmosphereApplier` (`IGameModelObserver`) | Map reads Flow types; `GameData` duplicates `_battle` (`GameData.MapSize => Battle.Map.Size`); `IShipSpawnClearance` makes Map → Ship while Ship → Navigation → Map | Direction **Flow → Map**: loader moves to `Battle/Flow/Startup`; generators take plain inputs (`MapSpec` fields, player list, fleet spacing floats); `BattleMap` carries `Planet` + `Size` so planet/atmosphere observers stop reading `IGameModelObserver`; `GetSpacing` moves to the simulation runner |
| F14 | X5 (data names composition) | `MapGenerationSettings.cs:19,73` | `DictionaryWrapper<PlanetType, PlanetScope>` | Move planet prefabs to a Composition-owned `PlanetPrefabCatalog` asset read by `PlanetFactory` (plan 02 open point). Serialization risk |
| F15 | hack, duplicated | `MapSizeSettings.cs:52`, `EmptyLayoutGenerator.cs:37` | `JsonUtility.FromJson<Vector2Range>` with backing-field names to build a range | Add `Vector2Range.Create(min, max)` in `Core` (plan 01) |
| F16 | dependency direction | `ShipService.cs:23,52`, `ISquadronRegistry.cs:11` | Ships/Squadrons expose capture-specific `AddShipStrength(CaptureStrengthBuilder)`; plan 03 moves `CaptureStrength*` to Map → Ship → Map edge | Sampler iterates `IShipService.Ships` / squadron positions itself; delete the two capture methods. Measure first (sampler is perf-tuned) |
| F17 | static mutable | `MatchNebula.cs:13–16` | `static bool NebulaEnabled { get; set; }` written by `GraphicsSettingsApplier:128` and an Editor tool; `static _previousVariant` | Accept as visual-only (no gameplay) or inject a graphics settings observer; record |
| F18 | C6, C2 | `IHazardEffectsView` + `HazardEffectsPresenter` (1 impl, 0 tests); `IPlanetData` (1 impl, 0 tests); unused `using VContainer` in `SiteFacilityBuilder.cs`, `CaptureSiteBuildUiController.cs` (no `[Inject]`; compile not verified) | | Delete interface + presenter (`HazardEntryCueSpawner` subscribes to `IHazardService.Entered`); inject `PlanetData`; drop usings |
| F19 | 200-line smell | `CaptureSitesSystem` 403, `ReinforcementZonesSystem` 315, `AdditionalZonePlacer` 277, `MapLayoutGenerator` 269, `PointOfInterestPlacer` 254, `HazardCloudView` 251, `HazardPlacer` 246 | generation files are one actor (map designer) | Split only the two systems (F1); leave generation |

### S3 special cases (F10)

| Where | Switch on | Honest? | Proposal |
|---|---|---|---|
| `CaptureSite.cs:54` | Mining ×1.5 capture range | no — tuning | `CaptureSiteSettings.CaptureRangeMultiplier` |
| `CaptureSitesSystem.cs:145,147` | Satellite footprint / order radius | no — tuning | `CaptureSiteSettings.FootprintRadius`, `OrderRadius` (move `SatelliteFootprintRadius` from generation settings; generator reads the same value) |
| `CaptureSiteTooltipSource` title | Satellite vs mining | no | `CaptureSiteSettings.DisplayName` |
| `MapLayoutView.cs` site prefab switch | 2 kinds | yes (2 prefabs) | keep, or prefab per kind in data |
| `SiteFacilityBuilder.Build` + `IsSatellite` + `SiteFacilityTypeExtensions` | 8 facility types → 2 factories; satellite list written twice | no — table in code | facility definition names its structure (`DefendPlatformType` / `MiningFacilityType`); one structure factory call. Waits for plan 10 Q1 (factory return type) |
| `CaptureSiteAnnouncer` | Mining vs satellite cue | partly | keep; read cue from facility definition if the definition grows |
| Generation, 26 branches on `MapArchetypeKind` (`AdditionalZonePlacer` 4, `ArchetypeFieldPattern` 7, `HazardPlacer` 5, `MapSizeSettings` 3, `StationSlotGeometry` 2, `ArchetypeLaneRouter` 2, `MapLayoutGenerator` 2, `MainZonePlacer` 1, `FieldDensity` 1) + `BattleSaveValidator` 1 | shapes are honest code; numbers are not (`0.31`/`0.36` pass, `0.08` ring obstacle, `0.55` wall) | move numbers to `MapArchetype`; keep enum switches until an 8th archetype (B8). Strategy per archetype only then |
| `MapLayoutGenerator.cs:100` | `mapSize != MapSize.Small` → team grouping | no | `MapSizeSettings.GroupTeams` |
| `MatchRules.GetMaxPlayers(MapSize)` | S/M/L → 4/6/8 | table | `MapSizeSettings.MaxPlayers` (plan 03 owns `MatchRules`) |
| `HazardCloudView`, `HazardEntryCue`, `HazardPlacer` | `HazardType.IonStorm` | presentation style + storm pick | keep (2 types); add a style field if a 3rd hazard appears |
| `PlanetType` | only `Editor/MapArchetypeAssetBuilder` | yes (builds the profile asset) | keep |

## SRP + Common Closure (C8, `git log -15`)

| Group | Recent changes (commits) | Actors | One group per change? |
|---|---|---|---|
| `CaptureSitesSystem` + `CaptureSite*` | AI economy fixes `8e2ebefe6`, `28d1a41fd`, `529094e87`, `a945072cc`; tooltips `51bb5ecd1`; status icons HUD `e35feafc0`, `2788e58b2`; capture range `185f26f27`; component shape `876428154` | AI, HUD, tooltip, capture designer, network | **No** — 5 actors in one class → F1 split |
| `ReinforcementZonesSystem` + zone trio | AI `8e2ebefe6`, `a945072cc`; HUD icons `e35feafc0`; network `cd885d335`; battle areas `5abf8a440`; anchors `eae5a682f` | AI, HUD, network, spawn rules | **No** — queries for AI dominate (~70 lines) |
| `Generation/*` | relay fallback `c7e951bba`, outer relays `efa634819`, pads `fa7d138ad`, team grouping `ac7ff075c`, `4ebf74ff4`, survival `dc4ad5624` | map designer | Yes |
| `MapLayoutView` + `BattleMapLoader` | decorations `12acf2505`, `5a0e5f608`; telemetry `3d27f7631`; hazards `b19830c53`; station obstacle `5d610e9de` | map designer + diagnostics | Mostly; telemetry is the outsider (F12) |
| Hazards (`HazardService`, data, shape) | `b19830c53`, `a4580125c`, perf `1cd8319a7`, `7220b4f6e` | hazard rules + perf | Yes |
| `Components/Environment` | atmosphere `6fc94dacc`, decor shading `eeb4a4043`, perf ×5 | rendering/perf | Yes |
| Save + network capture state | both copied per feature | save, network | No — copy changes twice (F8) |

## Proposal

### Target folders (approved tree)

| Folder | Namespace | Types |
|---|---|---|
| `Battle/Map` | `EmpireAtWar.Battle.Map` | `BattleMap`, `IBattleMapLoader`, `MapModel`, `IMapModelObserver`, `MapLayout`, spots, lanes, fields, `MapSize`, `IMapBoundsListener`, `BattleMapBuilder`, `MapObstacle`, `StationObstacle` (plan 06), new `MapLayoutRules` (F8) |
| `Battle/Map/Generation` | `…Map.Generation` | all `Generation/*`, `MapGenerationSettings`, `MapSizeSettings`, `MapArchetype(Kind)`, `PlanetMapProfile(Entry)`, `PlanetDecorationSet/Entry`, `RockLayerSettings`, `MapPlanetSeed` |
| `Battle/Map/Hazards` | `…Map.Hazards` | `Hazards/*`, `HazardService`, `IHazardService` |
| `Battle/Map/Planets` | `…Map.Planets` | `PlanetType`, `PlanetBiome`, `PlanetComponent`, `PlanetData`, `PlanetSpawner`, `PlanetSuperWeaponOrigin`, `IPlanetFactory` (plan 02) |
| `Battle/Map/Environment` | `…Map.Environment` | `Components/Environment/*`, `PlanetAtmosphere*`, applier |
| `Battle/Map/Capture` | `…Map.Capture` | `CaptureControl`, `CaptureRing`, `CaptureStrengthSampler`, `CaptureStrength(Builder)` (plan 03) |
| `Battle/Map/CaptureSites` | `…Map.CaptureSites` | site trio, data/settings/enums, `ICaptureSite*` service interfaces, `CaptureSiteService`, `SiteFacilityBuilder`, `ConstructingSitesSurvival`, `CaptureSiteAnnouncer`, `CaptureSitePointerQuery` |
| `Battle/Map/Zones` | `…Map.Zones` | zone trio, `ReinforcementZoneData`, `ReinforcementZoneService`, `IReinforcementZoneQueries`, `IReinforcementZoneSource`, `IRelayStatusEvents`, `RelayOwnershipChange` |
| `Battle/Map/Areas` (plan 06) | `…Map.Areas` | `BattleAreaService`, `IBattleAreaWriter`, `AsteroidSpawnBlockers`, `SpawnBlockerSource`, `StationFacingService` |
| `Battle/Vision` | `…Battle.Vision` | `OwnedCircle`, `OwnedCircleSet` (F11) |
| `Battle/Flow/Startup` (plan 04) | | `BattleMapLoader` (F13) |
| `Ui/Hud/CaptureSites` | `EmpireAtWar.Ui.Hud.CaptureSites` | `CaptureSiteBuildUi`, `CaptureSiteBuildUiController`, `ICaptureSiteBuildPresenter`, `SiteFacilityOptionView`, `CaptureSiteTooltipSource`, `ICaptureSiteBuildSelection` + new `CaptureSiteBuildSelection` |
| `Platform/Diagnostics` | | `BattleMapTelemetry` |

### Rename map

| Old | New |
|---|---|
| `CaptureSitesSystem` | `CaptureSiteService` (plain class) |
| `ReinforcementZonesSystem` | `ReinforcementZoneService` (plain class) |
| `IReinforcementZonesSystem` | `IReinforcementZoneQueries` |
| `TryGetDefaultZoneCenter` / `TryGetDefaultZoneExitPosition` | `TryGetHomeAreaCenter` / `TryGetHomeAreaExit` |
| `ICaptureSiteSaveState.SitePresenters` | `Sites` |
| `MapLayoutView` | `BattleMapBuilder` |
| `MapDecorationView` | fold into `BattleMapBuilder` |
| `CaptureRingView` | `CaptureRing` |
| `BattleAtmosphereView` | `BattleAtmosphere` |
| `HazardCloudView` | `HazardCloud` |
| `HazardEffectsView` | `HazardEntryCueSpawner` |
| ns `Views/Presenters/Models.ReinforcementZones` | `EmpireAtWar.Battle.Map.Zones` |
| `SiteFacilityCost` (optional) | `SiteFacilityDefinition` |

### Splits and merges

- Split `CaptureSitesSystem` (actor: local-player build UI) → `CaptureSiteBuildSelection` in `Ui/Hud/CaptureSites` owns world click, selected site, screen position, cancel focus, `BuildSelected` → `IPlayerCommandSink`. Service keeps sites, capture, construction rules, events, presence, network follow.
- Split AI telemetry out of both services (actor: AI diagnostics) → EnemyAi subscribes to status events.
- No merge of the two services: sites build facilities, relays gate spawning (A4). They already share `CaptureControl` + `CaptureStrengthSampler`.
- One snapshot per feature for save + network (actors save, network agree on format) — needs plans 17/18.

### Interfaces

- Delete: `IHazardEffectsView`, `HazardEffectsPresenter`, `IPlanetData`, `IModelObserver` base on `IMapModelObserver`, `TooltipHover` on `ICaptureSiteComponent`; `MapLayout : IMapModelObserver` if no caller (not verified).
- Keep (boundary or test seam): every interface in the Contracts table, `IReinforcementZoneComponent` (5 test fakes), `ICaptureSiteComponent`, `IBattleMapLoader`, `ISiteFacilityBuilder`.
- Add: `IPlanetFactory` (plan 02); Map-owned `ReinforcementZoneState`/`CaptureSiteState` snapshot struct for restore (F4).

### Dead code (0 production callers, grep)

- `CaptureSite` tooltip path (F2); status/capture canvases, `GetStatus`, billboard `LateUpdate`, hover computation (F3).
- `SpaceHazardData.Id` (0 reads; decided delete of `Id` properties).
- `PlanetBiome` has 0 consumers outside scope — used by profiles; keep.
- Asset: `Prefabs/View/CaptureSites/CoruscantCaptureSites.prefab`, `KaminoCaptureSites.prefab` — 0 GUID references in scenes/prefabs/assets (Addressables label use not checked).

### Order (waves)

1. Behaviour-neutral: F2, F3 (code + prefab), F18, F15, F7 namespaces, unused usings. Categories `Capture`, `Map`.
2. F4/F12: telemetry to events + Diagnostics; zone restore struct. Categories `Capture`, `EnemyAi`, `GameFlow`, `Networking`.
3. F1 split + plain classes + renames (scene edit on `SkirmishScope`). Categories `Capture`, `Ui`, `Composition`, `EnemyAi`, `Networking`, `GameFlow`.
4. F13 Flow → Map direction, F8 shared rules, F10 data fields. Categories `Map`, `GameFlow`, `Capture`; `MapGeneration` explicit run only when authorized.
5. Folder/namespace moves with Unity-aware moves.

### Affected test fixtures (not run)

- `Capture`: `CaptureControlTests`, `CaptureRingViewTests`, `CaptureSiteBuildUiTests`, `CaptureSiteModelTests`, `CaptureSiteTests`, `CaptureStrengthBuilderTests`, `CaptureStrengthSamplerTests`, `DefenseSatelliteContractTests`, `ReinforcementZoneModelTests`, `ReinforcementZonesSystemTests` (reflection on `_sizeRange`, `:637`).
- `Map`: `AsteroidFieldHeightTests`, `BattleMapLoaderHazardTests`, `CrowdedRosterRelayTests`, `DecorAsteroidBuilderTests`, `DecorAsteroidOcclusionTests`, `HazardHeightTests`, `HazardServiceTests`, `HazardZoneTests`, `MapArchetypeRuleTests`, `MapDecorationTests`, `MapPlanetRosterTests`, `MapSpaceDustTests`, `MapStationSlotTests`, `MatchNebulaTests`, `PlanetAtmosphereTests`, `PlanetCatalogTests`, `PlanetObstaclePresentationTests`, `SpaceHazardPresentationTests`, `StationAreaClearanceTests`; explicit `MapLayoutGeneratorTests`, `MapArchetypeGenerationTests` (`MapGeneration`/`MapExhaustive`).
- Others naming scope types: `EnemyAi` (11: `EnemyDecisionSchedulingTests`, `EnemyDefenseStrategyTests`, `EnemyPatrolMemoryTests`, `EnemyRecoveryAnchorTests`, `EnemySpotFacilityTests`, `EnemyStrategicDecisionModelTests`, `EnemyStrengthRatingTests`, `EnemyStructurePlacementServiceTests`, `EnemyUnitCommanderTests`, `TeamAiPictureLostZoneTests`), `GameFlow` (`BattleDefinitionTests`, `BattleSaveRepositoryTests`, `BattleSaveServiceTests`, `BattleVictoryModelTests`, `GameControllerTests`, `SurvivalCoopTests`, `SurvivalSpawnTests`), `Ui` (`EndGameLossCatalogTests`, `StructureStatusIconPresenterTests`, `StructureStatusIconSourcesTests`, `UiCanvasArchitectureTests`, `MiniMapCombatAlertTests`), `BattleInput` (`CameraNavigationTests`, `PlayerCommandSinkTests`, `PlayerOrderInputHandlerTests`, `TacticalMarkerRegistryTests`, `UnitOrderServiceTests`), `Navigation` (`ShipNavigationServiceTests`, `ShipTangentRouteBuilderTests`, `StationFacingServiceTests`, explicit `ShipArchetypeRouteSweepTests`), `Audio` (`FactionAnnouncementTests`, `FactionAudioDomainEventTests`), `Core`/`Composition` (`AuditSharedOperationsTests`, `EntityFactoryLifecycleTests`, `RealEntityCompositionTests`, `SerializedReferenceTests`, `UtilityGeometryTests`), `Economy` (`EconomyTuningTests`, `ReinforcementSpawnRuleTests`), `Ships` (`ShipSpawnPointsTests`), `Squadrons` (`SquadronTargetSelectorTests`), `Vision` (`FogDetectionEventTests`), `Support/TestHazards`.

## Risks

- `CaptureSitesSystem`/`ReinforcementZonesSystem` are serialized on `SkirmishScope` and referenced by `MapRegistrations`/`CaptureSitesModule`: converting to plain classes needs a scene/prefab edit and `ConfigureDisabled` must stop relying on `SetActive(false)`.
- Save and network match sites/zones by layout index. Any change to generation order, `CaptureSiteKind`/`SiteFacilityType`/`PlanetType` numbers, or the archetype branch breaks saves and joins (already accepted for count changes, `Map_Generation`).
- `MonoBehaviour` moves (`CaptureSiteComponent`, `ReinforcementZoneComponent`, `PlanetComponent`, environment) must keep script GUIDs (Unity-aware move). `MapGenerationSettings.planetPrefabs` retype loses references (F14).
- Removing the status canvases edits 2+ prefabs; `UiCanvasArchitectureTests`/`SerializedReferenceTests` may assert them.
- `CaptureStrengthSampler` and `OwnedCircleSet` snapshot are perf-tuned (`b090c7cb4`, `7220b4f6e`); F16 must be measured.
- Moving the loader to Flow touches `BattleStartupSequence` ordering (`LifecycleOrders`).

## Open questions

1. `OwnedCircle*` → `Battle/Vision` (this plan) or `Battle/Map/Areas` (plan 06)? Vision keeps one Vision → Map edge (`IMapBoundsListener`); accept it as the documented exception?
2. `BattleMapLoader` → `Battle/Flow/Startup` with plain generator inputs (this plan) — or keep it in Map and accept Map → Flow (`BattleDefinition`) as an exception?
3. Plain classes for the two services (remove `SkirmishScope` fields), or keep them as scene `MonoBehaviour`s and only rename?
4. Status canvases: delete (they have been off since 2026-11-01), or are they meant to return?
5. `SiteFacilityBuilder` switch → data now, or wait for plan 10's factory decision?
6. Should `MatchNebula.NebulaEnabled` stay static (visual-only)?
7. `CoruscantCaptureSites.prefab` / `KaminoCaptureSites.prefab`: delete if Addressables do not list them?

## todo answers

- `grep -rniE "todo"` over all 10 scope folders (working tree, 2026-12-02): **0 matches**. No `todo:review` or other `// todo` notes in this module.

## Possible defects (code read only; not reproduced)

| # | File | Issue |
|---|---|---|
| D1 | `CaptureSitesSystem.cs:201–205` (`ReplayHostChange`) | Online client raises `SiteLost` when an owned **empty** site is neutralised; the host does not (`CaptureSiteModel.TickCapture` raises only `Captured`). `CaptureSiteAnnouncer.HandleLost` then plays "mining destroyed" (mining) or "unit destroyed" (satellite) on the client only |
| D2 | `ReinforcementZonesSystem.cs:186–190` | Per-frame camera ray per zone for a hover flag the component ignores (wasted CPU, not wrong behaviour) |
| D3 | `SimulationDirector.cs:57–62` | Re-generates the Empty layout and updates only `SizeRange`; `MapModel` keeps the first layout's station positions. Wrong only if the simulation setup distance changes between resets — not verified |
| D4 | `MapDecorationPlacer.cs:20,26,28` | Unity `==` on `PlanetDecorationSet`/prefab and `set.name` run on the worker thread; other generation code uses `ReferenceEquals` for this. Works in shipped battles per [[Architecture/Map_Archetypes]]; `set.name` would throw only on an invalid entry. Not verified |

## Not verified

- Serena reference counts (all counts are whole-word grep; `CaptureSite`/`ReinforcementZone` may include comments).
- Whether anything uses `MapLayout` as `IMapModelObserver`.
- Satellite site prefab tooltip placement (mining prefab traced).
- Unused `using VContainer` (no compile run).
- Addressables references for the two legacy capture-site prefabs.
- Diagram step (needs the Editor).
- Stale docs, not edited: [[Architecture/Map_Archetypes]] and `Map_Generation` still say `PlanetView` (now `PlanetComponent`).
