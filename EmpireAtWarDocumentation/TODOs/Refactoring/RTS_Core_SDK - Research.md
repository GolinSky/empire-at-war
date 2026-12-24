---
category: Refactoring
status: todo
created: 2026-12-24
updated: 2026-12-24
tags:
  - sdk
  - package
  - architecture
  - research
---
# RTS Core SDK - Research

Plan → [[TODOs/Refactoring/RTS_Core_SDK]].

## Status of this note

- Survey facts stay valid. The `Buckets by folder` section answered an earlier design (thin package + copied templates), rejected by the user on 2026-12-24.
- Current design: all gameplay code in the package, games add content. Read the buckets as "what is content-free today" (package wave 1/2) vs "what names content or changes often" (templates), not as a file-move list.

## Added 2026-12-24 (after the decision)

- Literal uses of content members in prod code (uses / files): `ShipType` 55 / 9 · `SquadronType` 7 / 7 · `FactionType` 27 / 11 · `WeaponType` 3 / 3 · `PlanetType` 12 / 7 · `DefendPlatformType` 30 / 11 · `MiningFacilityType` 16 / 7 · `SuperWeaponType` 18 / 5 · `ResearchType` 11 / 6 · `ShipAbilityId` 77 / 9 · `HardPointType` 31 / 25 · `ShipClass` 231 / 76.
- `WeaponFamily` members tested in code: `WeaponProfileFactory` 4, `WeaponProfile` 4, `WeaponHardPoint` 3, `BomberTorpedoDamage` 2, `ArtilleryCapability` 1.
- `DamageType` members tested in code: 13 uses in 11 files (`SquadronHealthModel`, `LuckyShotAbility`, `HealthModel`, `UnitHullScorchBlasts`, `EnemyUnitCommander`, `WeaponProfile`, 4 ability settings, `CheatService`).
- `WeaponsData` lists: `families` (`WeaponFamilyRule`), `calibers`, `mounts`, `factionColors`, `weapons` (`WeaponDefinition`). `DamageMatrixData`: `DamageTypeProfile` list keyed by `DamageType` × `ShipClass`, `factionDamageScales`.
- `PlanetMapProfileEntry`: planet, archetype, biome, preview, decorations, seed override, extra relay/hazard pairs. `MapSpec(type, planet, size, seed)`.
- Shared non-code assets (files, no `.meta`): `Prefabs/Ui` 218 (155 in `Reinforcement`, per unit), `Prefabs/View` 81, `Prefabs/Vfx` 49, `Prefabs/Light` 2, `Prefabs/Models` 567 (content), `Art/Shaders` 66, `Scenes` 8, `Resources` 2, `Settings` 543.

## Method

- 2026-12-24: 5 Opus 5.6 agents, read-only, one slice each (foundation, units/combat, world/AI, platform/UI, content/tools). Nothing compiled or run.
- Main agent rechecked in source: entity contracts, `PlayerSlot`, `UnitTypeId`, Core imports, `internal` Core types, Mirror id line, enum sizes, address rules, `MapLayout` constructor, `asm:` entries, asmdef list, 30-day commit counts.
- Corrected: `ShipType` = 96 (one report said ~80; [[TODOs/Refactoring/Faction_Scalability]] says 81, out of date). Navigation/Vision bucket changed CORE → template (churn).
- Not verified: anything under `Likely, not verified`. File counts by grep are slightly high.

## Facts

- Runtime `.cs`: Battle 1,508 · Platform 387 · Ui 378 · Tutorial 94 · Composition 61 · Core 42. Editor 211 · Tests 553.
- Assemblies: 0 runtime asmdefs. Only `Tests/Benchmarks` (2). Everything is `Assembly-CSharp`; a package assembly cannot reference it.
- `EmpireAtWar` root namespace in 3,245 of 3,247 files, ~101 namespaces.
- `Core` imports no other project module (R1 = 0 exceptions). `DependencyExceptions.txt`: 69 lines.
- `internal` Core types used outside Core: `BattleProfilerMarkers` (23 files), `CleanupFailures` (10), `NativeArrayBuffer` (5). Only `InternalsVisibleTo`: `Battle/Combat/WeaponTargetSelectionJob.cs` → `Assembly-CSharp-Editor`.
- Cinemachine: in `manifest.json`, used by 0 scripts.

## Content enums (identity)

| Enum | Values | Prod files | Saved / wire |
|---|---|---|---|
| `ShipClass` | 12 | 164 | asset int |
| `ShipType` | 96 | 107 | save int; request id = enum name; address `<ShipType>ShipView` |
| `FactionType` | 5 | 98 | save int; address `<Faction>SpaceStationView` |
| `SquadronType` | 46 | 80 | same as ships |
| `HardPointType` | 12 | 52 | asset int; wire |
| `DamageType` | 18 | 48 | asset int |
| `SuperWeaponType` | 3 | 45 | save + wire int |
| `ShipAbilityId` | 29 | 42 | save + wire int |
| `DefendPlatformType` | 11 | 41 | save int |
| `ResearchType` | 10 | 37 | save |
| `PlanetType` | 57 | 34 | save (map = planet + size + seed) |
| `MiningFacilityType` | 4 | 32 | save int |
| `WeaponType` | ~156 | 27 | asset int only |
| `WeaponFamily` | 15 | 11 | asset int |
| `GameMode` | 4 | 36 | save folder name |
| `BattleFeatures` | 5 | 20 | – |
| `MapArchetypeKind` | 7 | 12 | asset |
| `UiSlot` | 13 | – | fixed array index |
| `HintConditionId` | 89 | 5 | hint assets |

- Files naming `ShipClass|ShipType|SquadronType|FactionType`: Navigation 0/90 · Vision 0/35 · Core 0/42 · Composition 2/61 · Map 3/156 · Orders 6/132 · Health 6/79 · Abilities 15/132 · Economy 30/87 · Platform 33/387 · Ui 37/378 · Combat 38/108 · EnemyAi 58/295.
- `UnitTypeId` (`Battle/Entities/Shared/UnitTypeId.cs`, category + int) already wraps ship and squadron types → swap point for definition ids.

## Leaks in the future package contracts

| Type | Leak | Sites |
|---|---|---|
| `IEntityStatus` | `ShipClass ShipClass { get; }` on every entity | 40 prod files read `Status.ShipClass` |
| `PlayerSlot` | `FactionType`, `EnemyAiDifficulty` | 170 prod files name `PlayerSlot` |
| `EntityInstaller` | `HealthObserverFacade`, `MiniMapKind`, `SelectionType` | 1 file |
| `EntityBindings` | 18 serialized feature fields (`SFoils`, `Cloak`, `GravityWellEmitter`…) | template |
| `CombatModifiers` | one field set per ability; unused fleet-command constants | template |
| `LifecycleOrders` | constants name features (`SHIP_SFX_TICK`, `PLANETS_DISPOSE`) | template |
| `OrderedLifecycleCoordinator` | `Platform.Diagnostics.BattleSystemAttribution` | 1 file |
| `AssetLifetimeScope` | `ProjectScope`, `CachedAssetService` | 1 file |
| `Entity.cs`, `BattleOrchestrator`, `BattleStartupSequence` | unused `using` of Health / Ui (IL test cannot see them; an asmdef compile will) | 3 files |
| `UiService`, `UiPlacement`, `UiSlot` | this HUD's layout | Ui/Base |
| `Ui/Base` | 16 game files: `Popups/PlanetSelection*` (3), `Popups/SteamInvite*` (2), `UnitLabels`, 10 unit tooltip files | move out |
| `Ui/Base` | DOTween (`FadeUi`, `HudButtonAttention`, `UiRejectBlink`), MPUIKit (`UiHighlight`) | cut |

- Cycles that stop wider splits: `Entities/Shared` ↔ Health, Combat, Orders, Vision, Economy, Map, Abilities. Combat → Entities 47 files, Combat → Health 31, Health → Entities 32, Health → Combat 12.
- 13 Battle/Platform files import `Composition` (10 unit factories/installers, `MapGenerationSettings`, `PlanetSpawner`, `SceneLoader`).

## Buckets by folder

### Package (wave 1)

- `Core/` all, except `LifecycleOrders` constants, `Profiling/BattleProfilerMarkers` (→ template), `Tweening/SequenceExtensions` (0 users → drop).
- `Composition/Lifecycle` (2); `AssetLifetimeScope`, `EntityScope`, `EntityScopeOwnership`; `EntityScopeSpawner`, `DynamicEntityInstaller` base; `IBattleMode`, `IBattleModule`, `BattleModules`; `AssetRegistrations`.
- `Battle/Entities/Shared`: `IEntity`, `IEntityFacade`, `IEntityLocator`, `EntityLocator`, `Entity`, `IViewEntity`, `ViewEntity`, `EntityComponentLifecycle`, `IUniqueIdGenerator`, `UniqueIdGenerator`, `IPooledEntityEvents`, `IDespawnable`, `IRespawnable`, `IEntityPoolActivation`, `IEntityScopeRelease`, `EntityBindType`, `IEntityTransformFacade`.
- `Battle/Players`: `PlayerId`, `TeamId`, `OwnerRelation`, `PlayerController`, `IPlayerRelations`, `IMatchSession`, `OfflineSession`.
- `Battle/Flow`: `BattleState`, `GameSpeed`, `BattleOutcome`, `BattleClock`, `IBattleStartupSequence`, `IBattleStartGate`, `ImmediateBattleStartGate`, `IBattleRestoreStep`, `IBattleRevealStep`, `IBattleResettable`, trimmed `BattleOrchestrator`.
- `Platform/Assets` (5 of 6): `AddressableHandleLoader`, `CachedAssetService`, `AssetMappingData`, interfaces.
- `Ui/Base` (~70 of 86): `BaseUi`, `UiController`, `UiService`, `UiCancelRouter`, popup stack, `ConfirmPopupService`, `TooltipService`/`TooltipModel`/`TooltipTrigger`, `Fade`, `SafeAreaHelper`, `HudFrame`.

### Package (wave 2, under D5)

- `Platform/Input` ~25 of 28 (rebinding, conflicts, locks, hit tests). Not: `PointerGestures`, generated `GameInputActions`.
- `Platform/Settings` service (data sections are template). `Platform/Camera` root (pan, zoom, clamp) after a bounds interface replaces `IMapModelObserver`.
- Audio: `AudioService`, `SfxProfile`, `RandomAudioClips`, `AnnouncementCooldowns`, `AudioSettingsApplier`, `UiSfxService`.
- Optional later: replication math (`NetIndexMap`, `NetworkTickClock`, `EntityKeyframe*`, `DeadReckoningSender`, `ClientReplicaBuffer`…) and `IReplicatedState` registry.

### Templates

| Folder (files) | Tier | Note |
|---|---|---|
| `Battle/Entities/Ships` (80), `SpaceStations` (32) | starter | `Cloak`, `WeaponPowerBeacons` stay in game |
| `Battle/Combat` (108) + `Battle/Health` (79) | starter | one knot; `TargetSelectionBatch` + capture + `WeaponComponent` move together |
| `Battle/Orders` (132) | starter | `TacticalMarkers` (13) optional; superweapon/ability/site commands follow their feature |
| `Battle/Navigation` (90) | starter | flat-plane vehicles that turn; custom Burst navmesh (`com.andywiecko.burst.triangulator`) |
| `Battle/Vision` (35) | starter | 2 station-hull cuts |
| `Battle/Map` core + `Areas` | starter | `MapLayout`, `BattleMap`, `MapModel`, spot structs |
| `Composition` scopes, registrations, modes | starter | registration order is behaviour (`BattleScopeTickOrderSnapshotTests`) |
| `Ui/Hud`, `Ui/Menu` minimal set | starter | selection panel, orders bar, minimap, pause, end game, settings (24 files, 0 Battle refs), main menu, skirmish setup |
| `Editor/Ship` (14), `Editor/Ship/HardPoints` (11) | starter | bakers + placement window + validator |
| `Battle/Entities/Squadrons` (71) | optional | hangars; S-foils stay in game |
| `Battle/Abilities` root + `AutoPower` | optional | keep `ShipAbilitySettings.CreateAbility` + `IShipAbility`; samples: `StatModifierAbility`, `BoostWeaponPower`, `IonShot`, one beam |
| `Battle/Economy` (87) | optional | wallet/income interfaces could be package later |
| `Battle/Map/{Generation 33, Hazards 12, CaptureSites 29, Zones 11, Capture 5, Environment 14}` | optional | |
| `DefendPlatforms` (9), `MiningFacilities` (10), `Structures` (6) | optional | small "static unit" examples |
| `Battle/EnemyAi` (295, 45.8k lines) | optional | 89 files import concrete entities; unit choice is data (`FleetJobsData`); fits another space-fleet game |
| `Platform/Networking` (157) + `Platform/Saves` (39) | optional | host replication builds payloads from save DTOs → move together |
| `Tutorial` (94) | optional, late | `HintConditionFactory` is one switch with ~28 dependencies |
| `Editor/Balance` (57), `Editor/BattleSimulator` (29) | optional | tied to the data classes |
| `Platform/{Graphics 20, Diagnostics 25, Analytics 14, Scenes 5}` | optional (`Scenes` starter) | |

### Game only

- `Abilities/Effects` (~50 of 56), `Abilities/SuperWeapons` (19), `Map/Planets`, `Composition/DevBattles` (11), `Editor/AloImport` (23), `ShipIconGenerator`, nebula/hazard builders.
- `Platform/Saves/HangarStockMigration`, `BattleSaveValidator` per-ship tables, `InterfaceSfxData`, `MenuFactionSfxService`.
- Data: 96 `ShipData`, 46 `SquadronData`, 5 `FactionDefinition`, `WeaponsData` (153 rows), 131 wrecks, 106 hints, 57 planet prefabs.
- Size kept out: `Art` 3.5 GB, `ThirdParty` 1.4 GB, `Audio` 0.36 GB.

## Adding content today (edits needed)

| Content | Code edit | Registries / assets |
|---|---|---|
| Ship | `ShipType` | `ShipData`, `ShipsData`, `<Faction>Faction`, `ShipUiData`, `ReinforcementData`, `<Faction>FleetJobs`, view prefab at `<ShipType>ShipView`, 2 Addressables groups; optional `ShipSfxData`, wreck |
| Ship class | `ShipClass` + ~12 switch/table types | every damage-matrix row |
| Squadron | `SquadronType` | same minus `ShipsData` |
| Weapon | `WeaponType` only | 1 `WeaponsData` row + `WeaponHardPoint` + loadout re-bake |
| Weapon family | `WeaponFamily` + 5 code sites | `WeaponFamilyRule` row, audio row |
| Damage type | `DamageType` (+ special cases in `HealthModel`) | `DamageMatrixData` row |
| Projectile behaviour | new `ShotEffect` subclass | prefab |
| Ability | `ShipAbilityId` + settings class (+ `IShipAbility`) | `ShipAbilityCatalog` entry; no factory switch |
| Faction | `FactionType`, `TutorialPreset`, `MenuFactionSfxService`, protocol bump | 12 faction-keyed assets (see [[TODOs/Refactoring/Faction_Scalability]]) |
| Map | `PlanetType` | planet prefab, `MapGenerationSettings.planetPrefabs`, `PlanetMapProfiles` entry, UI preview |

- Ship prefab contract: `Ship`, `EntityBindings`, `ShipMoveComponent`, `SelectionComponent`, `RadarComponent`, `HealthComponent`, `FogVisibilityComponent`, `UnitRenderStateComponent`, `WeaponComponent` + `WeaponHardPoint`s, `HardPoint`s, `Shield`, audio components. Every `HardPoint` in `HealthComponent.ShipUnits` and `Injectables`.
- `BattleAssetPreload` loads 16+ catalogs for every battle, data for every `DefendPlatformType` and 3 hardcoded mining types → a game cannot skip those features today.

## Levels

- No hand-authored level exists. One battle scene (`Assets/Scenes/Battle/Battle.unity`). `BattleMapLoader` picks `MapLayoutGenerator` / `SurvivalLayoutGenerator` / `EmptyLayoutGenerator` by `MapType`; all return `MapLayout`.
- `MapLayout` constructor = the level contract: start position per player, zones (`ZoneSpot`), sites (`SiteSpot`), lanes, obstacle fields (`AsteroidField`), bounds (`Vector2Range`), planet position, hazards, decoration, edge margin. Nav data is built at runtime.
- Saves restore capture sites by index → site order must stay stable.
- Likely, not verified: online clients rebuild the map from match settings → authored levels need a level id in lobby data.

## Hot paths

- `WeaponTargetSelectionJob`: no content enum; binary strikecraft flag (slot flag bit 2), `Preference` int, range, yaw.
- Content-free jobs: `TargetSlotPositionJob`, `TargetOriginReadJob`, `BoltParticleJob`, navmesh jobs, `ShipTangentRouteJob`, `ShipSpeedPlanJob` (structs hold hull box, speed, acceleration, span).
- `TargetSelectionBatch` holds concrete `WeaponComponent`; `TargetSelectionCapture` calls `ShipClass.IsStrikecraft()` → stays with the Combat template, no interface.

## Third party

| Dependency | Layout | Package may use it |
|---|---|---|
| VContainer, Addressables, Collections, Burst, Mathematics, Input System, uGUI/TMP | UPM | yes |
| `com.script-utils.{math,time,layer,dotween,editor-serialization}` | owner's git packages, `package.json` + root asmdef + loose `.cs`, no `Runtime/`/`Tests/` | math, time yes. Verified in `Library/PackageCache`: file `ScriptUtils.Math.asmdef` declares assembly name `ScriptUtils.Zenject`; layer declares `ScriptsUtils.Layer` (typo). Fix the names in the `ScriptUtilities` repo before the package references them |
| Mirror 96.11.3 + FizzySteamworks (`Assets/Plugins/Mirror`) | asmdefs, MIT | no; Networking template only |
| DOTween (`Assets/Plugins/Demigiant`) | DLL + loose `Modules/*.cs`, no asmdef | no |
| MPUIKit, SCI-FI UI Pack | vendor/paid | no; licence check before any template copy |

## Tests and tooling

- 487 EditMode fixtures; ~289 logic, ~198 read shipped assets (regex heuristic). ~50 logic fixtures name game enum members.
- Move with the package: `Core` lifecycle/locator/id/slow-tick/`CachedAssetService` tests, `Support/` fakes (12), `DependencyDirectionTests` + `Core/Dependencies`, `TestCategoryCoverageTests`.
- 143 test files use reflection; package tests need public-API access or their own `InternalsVisibleTo`.
- Travels with the starter project: `Tools/Tests/Run-EditModeTests.ps1`, `Tools/Refactor/feature_move.py` (has `EmpireAtWar` literals), `Tools/Serena`, `Tools/Graphify`, `Tools/PlantUml`, `.editorconfig`, trimmed `AGENTS.md`.

## Likely, not verified

- Making the 3 `internal` Core types public is enough for Core to compile alone.
- Mirror's weaver processes a package assembly that references Mirror.
- Burst jobs compile unchanged in a package assembly.
- DOTween modules compile into `Assembly-CSharp-firstpass`.
- Only a trial asmdef compile proves the package file list.
