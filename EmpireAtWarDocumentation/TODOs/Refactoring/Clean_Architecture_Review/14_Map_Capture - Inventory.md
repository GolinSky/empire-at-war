---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 14 Map, Capture, Zones — Inventory

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/14_Map_Capture]]. Source read 2026-12-02 (working tree). Consumers = production files outside this scope that name the type (whole-word grep, not Serena); `T` = test files.

Verdict: `K` keep · `R` rename · `M` move · `S` split · `D` delete. Targets use the approved tree; namespace = folder (`EmpireAtWar.Battle.Map.*`, `EmpireAtWar.Ui.Hud.CaptureSites`).

## Entities/Map (root) — 32 files, ~1.6 k lines

| Type | Kind | Lines | Purpose | Consumers | Verdict → target |
|---|---|---:|---|---|---|
| `BattleMap` | class | 31 | published spawned map: layout + zone/site components + obstacles | 8 (MiniMap 3, ShipNavigation 2, SpawnBlocking, Tooltip, SpawnArea) | K → `Battle/Map`; add `Planet`, `Size` (F13) |
| `BattleMapLoader` | class, `INotifier<BattleMap>` | 126 | generate on worker → build → publish | composition | M → `Battle/Flow/Startup` (F13); drop `GameData` |
| `IBattleMapLoader` | interface | 11 | loader seam | `BattleStartupSequence` | K (feature boundary) |
| `BattleMapTelemetry` | static, dev-only IO | 104 | CSV of generated map | loader only | M → `Platform/Diagnostics`, observe `INotifier<BattleMap>` (F12) |
| `IMapModelObserver` | interface `: IModelObserver` | 14 | bounds + station positions | 21 (Enemy 6, ShipSpawning 2, BattleService 2, Camera, StationFacing, Tutorial…); 9 T fakes | K; drop `IModelObserver` base |
| `MapModel` | class (not `: Model`) | 24 | late-bound holder of `MapLayout` | composition; 4 T | K → `Battle/Map`; not an impure model (F5) |
| `MapLayout` | sealed class, implements `IMapModelObserver` | 72 | immutable generated layout | 5 (MiniMap 2, BattleService, 2 Editor); 14 T | K; drop `IMapModelObserver` if unused (not verified) |
| `MapLayoutView` | MonoBehaviour | 179 | frame-sliced spawn of relays, sites, fields, hazards, decor, border | composition 2, `SimulationDirector`, 3 Editor | R `BattleMapBuilder` (F6) |
| `MapDecorationView` | static | 14 | instantiate one decoration | `MapLayoutView` | R `MapDecorationSpawner` or fold into builder |
| `IMapBoundsListener` | interface | 9 | bounds plugin (fog) | `FogOfWarSystem`; 2 T | K (consumer-owned plugin, plan 15) |
| `MapSize` | enum | 9 | S/M/L | 28 (MainMenu 12, Game 10) | K `Battle/Map` |
| `MapArchetype` | ScriptableObject | 22 | archetype tuning | generation, Editor | M `Generation` |
| `MapArchetypeKind` | enum | 13 | 7 archetypes | Saves 1, Editor | M `Generation`; 26 prod switches (F10) |
| `MapGenerationSettings` | `Data` asset | 83 | all generation tuning + planet prefabs | 12 (composition 3, Saves, Factory, SpaceStation, Popups, MiniMap); 24 T | M `Generation`; move `planetPrefabs` out (F14) |
| `MapSizeSettings` | serializable | 123 | per-size tuning; `ForArchetype` copy | Saves 1; 11 T | M `Generation`; JSON hack for `Vector2Range` (F15) |
| `PlanetMapProfile`, `PlanetMapProfileEntry` | SO + serializable | 28 / 22 | planet → archetype/biome/decor | Editor 1 | M `Generation` |
| `MapPlanetSeed` | static | 19 | stable seed from `PlanetType` | profile entry | M `Generation` |
| `PlanetDecorationSet`, `PlanetDecorationEntry` | SO + serializable | 14 / 17 | decor prop table | generation | M `Generation` |
| `RockLayerSettings` | serializable | 19 | rock layer tuning | settings | M `Generation` |
| `PlanetAtmosphere`, `PlanetAtmosphereSettings` | serializable + SO | 26 / 27 | biome lighting | applier, Editor | M `Battle/Map/Environment` |
| `PlanetAtmosphereApplier` | class | 33 | apply biome on map load | composition | M `Environment`; read planet from `BattleMap` (F13) |
| `AsteroidField`, `FieldVolume`, `AsteroidSpot`, `AsteroidSize` | value types | 25 / 17 / 21 / 9 | layout pieces | generation, builder, decor renderer, nav | K `Battle/Map` |
| `MapLane`, `ZoneSpot`, `SiteSpot`, `MapDecorationSpot` | value types | 16 / 21 / 22 / 22 | layout pieces | Editor raster; 8 T | K `Battle/Map` |

## Entities/Map/Generation — 30 files, ~3.6 k lines (pure algorithm)

All use only `UnityEngine` value types/`Mathf` (incl. `Mathf.PerlinNoise`) and `System.Random`; run on a worker thread and in EditMode tests without a scene.

| Type | Kind | Lines | Purpose | Verdict |
|---|---|---:|---|---|
| `MapLayoutGenerator` | class | 269 | Full-map entry; attempt loop; legacy vs archetype branch | K; `mapSize != Small` special case → data (F10) |
| `SurvivalLayoutGenerator` | class | 100 | Survival ring layout; names `BattleDefinition` | K; plain input (F13) |
| `EmptyLayoutGenerator` | static | 56 | simulation layout; names `SimulationSetup`, `IShipSpawnClearance` | K; `GetSpacing` → Flow (F13) |
| `PointOfInterestPlacer` | class | 254 | main relay, home sites, relay groups | K (200-line smell) |
| `AdditionalZonePlacer` | class | 277 | outer relay groups | K (smell; archetype switch) |
| `MainZonePlacer` | class | 97 | main relay + rings | K |
| `FreeSatellitePlacer` | class | 171 | neutral pads on lanes | K |
| `StationPlacer` | class | 225 | legacy corners + archetype sectors | K |
| `StationSlotGeometry` | static | 109 | archetype station slots | K |
| `StationAreaClearance` | static | 33 | home point team clearance | K |
| `LaneNetworkBuilder` | class | 175 | spanning tree + loops + mirrors | K |
| `LaneObstacleRouter` | static | 111 | detour lanes around blockers | K |
| `ArchetypeLaneRouter` | static | 53 | belt/twin-pass passes | K |
| `ArchetypeFieldPattern` | static | 61 | macro field stamps | K |
| `MainLineBlocker` | class | 222 | legacy shortcut blockers | K |
| `AsteroidFieldBuilder` | class | 73 | grow fields around lanes | K |
| `FieldDensity` | class | 212 | field noise + clearings | K |
| `FieldGrid` | class | 177 | field raster | K |
| `FieldVolumeCover` | static | 57 | circles covering a field | K |
| `SealedSpaceFiller` | class | 62 | fill walled-off space | K |
| `RockScatter` | class | 81 | decorative rocks | K |
| `DecorAsteroidBuilder` | class | 103 | exterior decor rocks | K |
| `HazardPlacer` | class | 246 | hazard spots per archetype | K (archetype switch, magic 0.31/0.36) |
| `HazardCloudGenerator` | static | 170 | lobe chains | K |
| `MapDecorationPlacer` | static | 74 | planet props | K |
| `MapLayoutFairness` | static | 150 | access fairness | K |
| `MapNode`, `MapNodeKind`, `MapStation`, `MapFeatureRadii` | data | 30 / 10 / 22 / 17 | internal nodes | K; `MapNodeKind` gap at 3 = removed `BattleSite` (F9) |

## Entities/Map/Hazards — 8 files, 542 lines

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---:|---|---|---|
| `HazardShape` | class, `IHazardSource` | 215 | baked signed-distance cloud | MiniMap 2, SpawnArea, 2 Editor; 11 T | K `Battle/Map/Hazards` |
| `HazardSpot`, `HazardLobe`, `HazardFrame` | structs | 98 / 71 / 40 | cloud geometry | generation | K |
| `SquaredDistanceTransform` | static | 77 | distance transform | `HazardShape` | K (generic; `Core` candidate) |
| `IHazardSource` | interface | 10 | `Contains` + data | ShipNavigation 5, Enemy 1; 8 T | K (2 impls incl. tests) |
| `SpaceHazardData` | `Data` asset | 22 | hazard rules + minimap/visual art | Tutorial, BattleNotifications, 2 Editor | K; `Id` string unused in prod → D (decided) |
| `HazardType` | enum | 8 | Nebula / IonStorm | 2 renderers + placer | K (F10) |

## Entities/Planet — 7 files, 251 lines

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---:|---|---|---|
| `PlanetType` | enum (57) | 63 | planet id; numeric values seed maps + saves | 25 (Game 9, MainMenu 6, Popups 3, Diagnostics 2) | K `Battle/Map/Planets`; never renumber |
| `PlanetBiome` | enum | 16 | atmosphere key | profiles | K |
| `PlanetComponent` | MonoBehaviour | 87 | rotation, `VisualTop`, `FitObstacle` | `PlanetFactory`, `PlanetScope` | K (docs still say `PlanetView`) |
| `PlanetData`, `IPlanetData` | `Data` + interface | 11 / 8 | orbit speeds | `PlanetScope` | K data; `IPlanetData` 1 impl, 0 T → D (C6) |
| `PlanetSpawner` | class | 31 | spawn planet on map load | composition | K; needs `IPlanetFactory` (plan 02) |
| `PlanetSuperWeaponOrigin` | MonoBehaviour | 35 | super-weapon fire origin | `PlanetScope` | K `Planets` (implements Abilities interface — correct D2) |

## Entities/Capture — 3 files, 342 lines (shared by sites + relays)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---:|---|---|---|
| `CaptureControl` | class | 87 | capture/neutralise rule | 2 models; 1 T | K → `Battle/Map/Capture` |
| `CaptureRingView` | MonoBehaviour | 129 | ring colour + blink | both components; Editor; 3 T | R `CaptureRing` (non-UI `View`) |
| `CaptureStrengthSampler` | class | 126 | sliced per-area strength sampling | both systems; 3 T | K; ships/squadrons push into it (F16) |

## Entities/CaptureSites — 19 files, 1,069 lines

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---:|---|---|---|
| `CaptureSite` | plain object | 175 | site rules wrapper + render + **tooltip** | MiniMap 3, Networking 2, Saves | K shape; D tooltip path (F2) |
| `CaptureSiteComponent` | MonoBehaviour | 179 | ring, rocks, pointer colliders, **dead status canvas** | builder | K; D status canvas code (F3) |
| `ICaptureSiteComponent` | interface | 32 | site ↔ component | 1 impl + 1 T fake | K; drop `TooltipHover` |
| `CaptureSiteModel` | `: Model` | 98 | site state machine | 0 outside; T | K (pure) |
| `ICaptureSite` | interface | 24 | read-only site | 19 (Tutorial 6, TacticalMarkers 4, Enemy 4) | K (boundary) |
| `CaptureSiteData` | `Data` asset | 38 | costs, allowed facilities, per-kind settings | 11 (Enemy 2, EndGameUi, MiningFacility…) | K |
| `CaptureSiteSettings` | serializable | 13 | radius, duration, height | data | K; add range multiplier, footprint, order radius (F10) |
| `CaptureSiteKind` | enum | 8 | Mining = 0, Satellite = 2 | 16 (Tutorial 5, Enemy 4) | K; gap at 1 = removed Battle kind (F9) |
| `CaptureSiteState`, `CaptureSiteStatusTransition`, `CaptureSiteStatusChange` | enum / enum / struct | 10 / 12 / 24 | state + HUD change event | StructureStatusIcons, Saves, Tutorial | K |
| `SiteFacilityType` | enum | 14 | Mining, BattleAsteroid, 6 satellites | 22 (Enemy 8, Saves 2, PlayerCommands 2, Networking 2) | K (persisted) |
| `SiteFacilityTypeExtensions` | static | 19 | facility → `DefendPlatformType` | builder | D → data (F10) |
| `SiteFacilityCost` | serializable | 15 | icon, role, name, price, build time | UI, AI, EndGame | R `SiteFacilityDefinition` (optional) |
| `CaptureSitePointerQuery` | static | 24 | ray → nearest revealed site | 5 prod | K |
| `CaptureSiteBuildUi` | `BaseUi` | 178 | build card panel | controller | M → `Ui/Hud/CaptureSites` |
| `CaptureSiteBuildUiController` | `UiController` | 135 | build panel presenter | composition | M → `Ui/Hud/CaptureSites` |
| `ICaptureSiteBuildPresenter` | interface | 7 | view → presenter | 1 impl + T | M with UI |
| `SiteFacilityOptionView` | MonoBehaviour (UI widget) | 64 | one facility card | build UI | M → `Ui/Hud/CaptureSites` |

## Services/CaptureSites — 13 files, 769 lines

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---:|---|---|---|
| `CaptureSitesSystem` | scene MonoBehaviour + 13 interfaces | 403 | everything about live sites | composition 2, Networking 1 (concrete) | R `CaptureSiteService` + S (F1) |
| `ICaptureSiteDirectory` | interface | 12 | site list + changed | 17 (Tutorial 7, Enemy 4, TacticalMarkers 2) | K |
| `ICaptureSiteEvents` | interface | 14 | captured/lost/construction | TacticalMarkers, BattleNotifications | K |
| `ICaptureSitePresence` | interface | 12 | strengths, hostile presence | Enemy 3 | K |
| `ICaptureSiteConstruction` | interface | 10 | AI build by index | Enemy 1 | K |
| `ICaptureSiteSaveState` | interface | 10 | `SitePresenters` (concrete) | Saves, Networking takeover | R member `Sites`; return `CaptureSite` OK inside battle |
| `ICaptureSiteStatusEvents` | interface `: ICaptureSiteDirectory` | 10 | HUD status events | StructureStatusIcons | K |
| `ICaptureSiteBuildSelection` | interface | 16 | local build selection | build UI, Tutorial | M → `Ui/Hud/CaptureSites` with split (F1) |
| `ISiteFacilityBuilder` | interface | 18 | per-player pay + spawn | Player registry 2; 1 T | K (players boundary) |
| `SiteFacilityBuilder` | class | 112 | economy spend + facility factories; switch on type | composition | K; switch → data (F10); unused `using VContainer` |
| `CaptureSiteAnnouncer` | class | 73 | voice lines | composition | K |
| `CaptureSiteTooltipSource` | `IWorldTooltipSource` | 55 | world tooltip | composition | M → `Ui/Hud/CaptureSites` |
| `ConstructingSitesSurvival` | `IBattleSurvivalSource` | 24 | constructing sites count as alive | composition | K (D2 plugin) |

## Entities/ReinforcementZones + Services/ReinforcementZones — 10 files, 666 lines

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---:|---|---|---|
| `ReinforcementZone` | plain object (ns `Presenters.*`) | 75 | relay wrapper + render | Enemy 14, MiniMap 3 (concrete) | K shape; ns → `Battle.Map.Zones` |
| `ReinforcementZoneComponent` | MonoBehaviour (ns `Views.*`) | 123 | ring + **dead capture canvas** | builder, `BattleMap` | K; D canvas code (F3) |
| `IReinforcementZoneComponent` | interface (ns `Views.*`) | 21 | zone ↔ component | 1 impl + 5 T fakes | K |
| `ReinforcementZoneModel` | `: Model` (ns `Models.*`) | 32 | relay capture | T | K (pure) |
| `ReinforcementZoneData` | `Data` asset (ns `Models.*`) | 28 | capture speed, home radius, relay/asteroid spawn-block | 4 (SpawnBlocking, ShipSpawning, Cheats) | K; `AsteroidSpawnBlockMargin` → areas data (optional) |
| `ReinforcementZonesSystem` | scene MonoBehaviour | 315 | relays + home areas | composition 2, Saves, Networking (concrete), MiniMap | R `ReinforcementZoneService` + plain class (F1) |
| `IReinforcementZonesSystem` | interface | 26 | ownership event + home/capture queries | 9 (Enemy 4, UnitOrders, TacticalMarkers, ShipSpawning, Cheats, Notifications) | R `IReinforcementZoneQueries`; `DefaultZone` → `HomeArea` |
| `IReinforcementZoneSource` | interface | 14 | zones + strengths | 14 (Enemy 12) | K |
| `IRelayStatusEvents` | interface | 10 | relay HUD events | StructureStatusIcons | K |
| `RelayOwnershipChange` | struct | 22 | HUD event | StructureStatusIcons | K |

## Services/OwnedAreas, Services/Hazards — 6 files, 352 lines

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---:|---|---|---|
| `OwnedCircle`, `OwnedCircleSet` | class | 27 / 115 | owned circles + per-frame snapshot | Vision, SpawnBlocking (+ UnitOrders, FogOfWar, SpawnArea, MiniMap read `OwnedCircle`) | M → `Battle/Vision` (F11; differs from plan 06) |
| `HazardService` | class | 163 | membership → `CombatModifiers` suppression; hazard queries | composition | K `Battle/Map/Hazards` |
| `IHazardService` | interface | 17 | hazard queries + `Entered` | 9 (Tutorial 2, Reinforcement 2, ShipSpawning, ShipNavigation, Enemy, Notifications) | K |
| `HazardEffectsPresenter` | class | 20 | wire `Entered` → view | composition | D (fold into view; non-UI presenter) |
| `IHazardEffectsView` | interface | 10 | cue spawner seam | 1 impl, 0 T | D (C6) |

## Components/Environment — 12 files, 990 lines (presentation)

| Type | Kind | Lines | Purpose | Verdict |
|---|---|---:|---|---|
| `BattleAtmosphereView` | MonoBehaviour | 22 | sun, ambient, grade volume | M `Battle/Map/Environment`; R `BattleAtmosphere` |
| `DecorAsteroidRenderer` + `DecorAsteroidCell`, `DecorAsteroidMesh`, `DecorAsteroidOcclusion` | MonoBehaviour + helpers | 187 / 54 / 26 / 73 | instanced exterior rocks | M `Environment` |
| `HazardCloudView` | MonoBehaviour | 251 | cloud sheets + ion arcs | M; R `HazardCloud` |
| `HazardEffectsView` | MonoBehaviour | 20 | spawn entry cue | M; R `HazardEntryCueSpawner`; subscribe itself |
| `HazardEntryCue` | MonoBehaviour | 52 | short ring/arc cue | M |
| `MapSpaceDust` | MonoBehaviour | 35 | dust shader bounds | M |
| `MatchNebula` + `NebulaImpostor` | MonoBehaviour + class | 111 / 130 | nebula variant + impostor bake | M; static mutable `NebulaEnabled`, `_previousVariant` (F17) |
| `PerformantPostProcessing` | MonoBehaviour | 29 | quality-0 volume toggle | M (or `Platform/Graphics`) |
