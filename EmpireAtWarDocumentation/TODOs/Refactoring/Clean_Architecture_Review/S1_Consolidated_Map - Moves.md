---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - synthesis
---
# S1 Consolidated Map — Moves (A folder map, C exceptions)

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/S1_Consolidated_Map]]. Analysis only. Source tree read 2026-12-02 at `9f1c7b852` + working tree. File counts = `*.cs` per folder (no `.meta`), `find`.

## Rules used

- Authority: [[TODOs/Refactoring/Clean_Architecture_Review]] decision sections → `Q1`–`Q8` recommendations → module notes `01`–`22` (evidence only).
- Folder names: `Battle/Entities/Ships` (user), `Battle/Entities/Squadrons` (wave draft default 7). Structure folders: see H8 in the parent.
- Namespace default (parent H7): one namespace per Battle feature (`EmpireAtWar.Battle.<Feature>`; sub-folders share it); Ui, Tutorial, Platform per folder as plans 17, 19, 20 propose. `EmpireAtWar.Lifecycle` kept (decision). The 36 `*Message` types keep their namespace until W8-j (Q6 wire rule).
- Waves: W1 delete, W2 Core + `Platform/Diagnostics`, W4 feature moves (order in [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves]]), W5 contract moves. Every move = Unity-aware move (`.meta` GUID kept).

## A Folder map

- **133 source folders, 2,127 files** (`BaseSystem` 29 · `Components` 279 · `Entities` 819 · `Services` 988 · `Utils` 12). Each folder appears once. "→ C" = some types leave the folder; see section C.

### BaseSystem (4 folders, 29 files)

| Folder (files) | Target | Namespace | Wave | Notes |
|---|---|---|---|---|
| `BaseSystem` root (13) | `Core/` | `EmpireAtWar.Core` | W2 (W1 deletes first) | delete `IFrameworkObject`, `IService`, `IController`, `IComponent`, `IModelObserver`, `Service` (D); keep `IModel`, `Model`, `Data`, `Controller`, `Controller<TModel>` (`Controllers.cs`), `MonoComponent`; → C: `IGameCommand` (→ `IGameFlow`, `Battle/Flow`), `IAssetService` (`Platform/Assets`) |
| `BaseSystem/DependencyInjection` (1) | `Battle/Entities/Shared` | `EmpireAtWar.Battle.Entities` | W2 | `EntityBindType`; plan 01 target; spec says Core → parent H12 |
| `BaseSystem/Patterns` (2) | split | — | W1 / W4 | `IVisitor<T>` deleted (D); `IBaseState` → `Battle/Entities/Ships/Orders/States` (rename `IShipState` not decided, H19) |
| `BaseSystem/Ui` (13) | `Ui/Base` | `EmpireAtWar.Ui.Base` | W4 (Ui) | → C: `IHudVisibilityObserver` → `Core` (Q6); `IUiCancelRouter`, `IUiCancelHandler` → `Platform/Input` (Q5); `UiPlacement` loses its screen map (per-screen `UiSlot`, Q6, W2) |

### Components (18 folders, 279 files)

| Folder (files) | Target | Namespace | Wave | Notes |
|---|---|---|---|---|
| `Components/AttackComponent` (25) | `Battle/Combat` (`Targeting/`, `Data/`) | `EmpireAtWar.Battle.Combat` | W4 Combat | `AttackData` → `TargetGroup` (B) |
| `Components/CombatModifiers` (4) | `Battle/Entities/Shared` | `EmpireAtWar.Battle.Entities` | W4 Combat commit | Q3 pure move; siblings follow (H13) |
| `Components/Construction` (1) | `Battle/Entities/Structures` | `…Battle.Entities.Structures` | W4 | `ConstructionComponent` (plan 10) |
| `Components/Environment` (12) | `Battle/Map/Environment` | `EmpireAtWar.Battle.Map` | W4 Map | presentation of map; `*View` names stay (plan 14 renames undecided, H19) |
| `Components/FogOfWar` (4) | `Battle/Vision/Fog` | `EmpireAtWar.Battle.Vision` | W4 Vision | → C: `SpawnBlockerSource` → `Battle/Map/Areas` |
| `Components/Hangar` (8) | `Battle/Entities/Squadrons/Hangar` | `…Entities.Squadrons` | W4 | plan 09 |
| `Components/Health` (38) | `Battle/Health` (+`Data`, `HardPoints`, `Shield`) | `EmpireAtWar.Battle.Health` | W4 Health | → C: `Overlays/` 15 types → `Ui/Hud/UnitOverlays`; `IHardPointHoverObserver` → `Battle/Orders` |
| `Components/Movement` (4) | `Battle/Navigation/Formation` | `EmpireAtWar.Battle.Navigation` | W4 Navigation | `FormationPoint` keeps its name (user); `FormationModel`/`BattleFormationModel` renames not decided (H19) |
| `Components/Obstacles` (3) | `Battle/Map` | `EmpireAtWar.Battle.Map` | W4 Map | plan 06/14; `IObstacleBoundsSource` C6 candidate (H19) |
| `Components/Radar` (6) | `Battle/Vision/Radar` | `EmpireAtWar.Battle.Vision` | W4 Vision | → C: `RadarContact` → `Battle/Navigation` as `ObstacleContact`; `LayerData` → `Core/Layers` |
| `Components/Repair` (1) | `Battle/Health/Repair` | `EmpireAtWar.Battle.Health` | W4 Health | — |
| `Components/Selection` (7) | `Battle/Orders/Selection` | `EmpireAtWar.Battle.Orders` | W4 Orders | Q5: marquee input + IMGUI view stay with Selection |
| `Components/Ship` (33) | `Battle/Entities/Ships` (`Movement/`, `Audio/`, `Visuals/`) | `…Entities.Ships` | W4 | → C: 5 route/kinematics types → Navigation; `ShipMoveComponent` stays; `ShipBattleMarker`, `ShipHullObstacle` stay (Q5) |
| `Components/Squadron` (29) | `Battle/Entities/Squadrons` (`Flight/`, `Health/`) | `…Entities.Squadrons` | W4 | → C: `Icon/` 14 types → `Battle/Entities/Shared/Markers`; `SquadronIconComponent` stays in Squadrons |
| `Components/TeamColor` (9) | `Battle/Entities/Shared/Rendering` (5) + `Platform/Graphics/Unit` (4) | `…Battle.Entities` / `EmpireAtWar.Platform.Graphics` | W4 | plan 19 only source; renderer features/passes → Graphics |
| `Components/Ui` (11) | `Ui/Base/Widgets` | `EmpireAtWar.Ui.Base` | W4 Ui | → C: `HeroCardPalette` → `Ui/Hud/Economy`; `TooltipHoverView`, `TooltipTrigger` → `Ui/Base/Tooltip` |
| `Components/ViewComponents` (52) | distributed | per target | W4 per feature | `Weapon` 24 → `Battle/Combat/Shots` except 5 → Abilities; `Health` 14 → `Battle/Health` except `WeaponHardPoint`, `MissileInterceptorHardPoint` → Combat, `FighterTorpedoHardPoint` → Squadrons, `IonStunView` → Abilities; `Squadron` 7 → `Squadrons/Visuals`; `Station` 4 → `Battle/Entities/SpaceStation`; `Wreck` 1 → `Health/Wreck`; `Rendering` (`DrawCircle`) → `Battle/Map`; `Selection` (`ISelectableView`) deleted (D) |
| `Components/Weapon` (32) | `Battle/Combat` | `EmpireAtWar.Battle.Combat` | W4 Combat | → C: `BattleTelemetry` → `Platform/Diagnostics/Telemetry` (W2); `TargetSelectionCapture`, `AttackSequenceDiagnostics` stay (decision) |

### Entities (45 folders, 819 files)

| Folder (files) | Target | Namespace | Wave | Notes |
|---|---|---|---|---|
| `Entities/BaseEntity` (83) | `Battle/Entities/Shared` | `EmpireAtWar.Battle.Entities` | W4, facades W5-a | facades move to owner features (W5-a, Facades note); → C: `Orders/` pace + order model → `Battle/Orders` |
| `Entities/BattleNotifications` (4) | `Ui/Hud/Notifications` | `EmpireAtWar.Ui.Hud.Notifications` | W4 Ui | Q5 |
| `Entities/Capture` (3) | `Battle/Map/Capture` | `EmpireAtWar.Battle.Map` | W4 Map | — |
| `Entities/CaptureSites` (19) | `Battle/Map/CaptureSites` | `EmpireAtWar.Battle.Map` | W4 Map | → C: build screen (4 types) → `Ui/Hud/Map`; dead tooltip path deleted (D) |
| `Entities/Cheats` (4) | parent H11 | — | W4 | panel stays in every build (user); folder unresolved |
| `Entities/CinematicCamera` (12) | parent H2 | — | W4 | outside HUD (user); home unresolved |
| `Entities/ControlGroups` (5) | `Ui/Hud/Orders` | `EmpireAtWar.Ui.Hud.Orders` | W4 Ui | Q5 Stay (tree) |
| `Entities/CoreGame` (9) | `Battle/Flow` | `EmpireAtWar.Battle.Flow` | W4 Flow | no UI types (spec "UI types → Ui" has none); `ISkirmishFlow`, `SkirmishStateModel` keep names (Q1) |
| `Entities/CoreGameUi` (5) | `Ui/Hud/CoreGame` | `EmpireAtWar.Ui.Hud.CoreGame` | W4 Ui | → C: `BattleOpponentLabels` → `Ui/Hud/Shared` |
| `Entities/DefendPlatform` (10) | `Battle/Entities/DefendPlatform` | parent H8 | W4 | plan 10 |
| `Entities/Economy` (6) | `Battle/Economy` | `EmpireAtWar.Battle.Economy` | W4 Economy | → C: `EconomyUi`, `EconomyUiController` → `Ui/Hud/Economy` |
| `Entities/EndGameUi` (5) | `Ui/Hud/Flow` | `EmpireAtWar.Ui.Hud.Flow` | W4 Ui | Q5 |
| `Entities/EnemyFaction` (74) | `Battle/EnemyAi` (concern sub-folders) | `EmpireAtWar.Battle.EnemyAi` | W4 EnemyAi | Q6 default layout by concern; → C: force rating (4) → `Battle/Combat/Rating`; `EnemyAiDifficulty` → `Battle/Players` |
| `Entities/Faction` (53) | `Battle/Economy` (`Production/`, `Research/`, `Factions/`) | `EmpireAtWar.Battle.Economy` | W4 Economy | → C: `Ui/` 16 → `Ui/Hud/Economy`; `ShipType` → Shared; `FactionType` → Players |
| `Entities/Fade` (2) | `Ui/Base/Fade` | `EmpireAtWar.Ui.Base` | W4 Ui | Q5 folder table |
| `Entities/FocusFireCounter` (2) | `Ui/Hud/Orders` | `EmpireAtWar.Ui.Hud.Orders` | W4 Ui | Q5 |
| `Entities/FogOfWar` (8) | `Battle/Vision/Fog` | `EmpireAtWar.Battle.Vision` | W4 Vision | `FogOfWarSystem` rename not decided (H19) |
| `Entities/Game` (48) | `Battle/Flow` (`Definition/`, `Outcome/`, `Survival/`, `Simulation/`) | `EmpireAtWar.Battle.Flow` | W4 Flow; W5-c | `GameData`, `OutcomeRule` deleted W5-c (D); setup saves stay here (Q6: feature-owned); → C: HUD types (7) → `Ui/Hud/Flow` |
| `Entities/Heroes` (4) | `Ui/Hud/Economy` | `EmpireAtWar.Ui.Hud.Economy` | W4 Ui | Q5 |
| `Entities/Loading` (3) | `Ui/Menu/Loading` | `EmpireAtWar.Ui.Menu` | W4 Ui | `SceneActivationFlow` keeps name (user); plan 04 `Platform/Scenes` home not decided |
| `Entities/MainMenu` (94) | `Ui/Menu/<Screen>` | `EmpireAtWar.Ui.Menu.<Screen>` | W4 Ui | `MainMenuOrchestrator` keeps name at `Ui/Menu`; → C: `SimulationBattleLauncher` → `Battle/Flow` |
| `Entities/Map` (70) | `Battle/Map` (+`Generation/`, `Hazards/`) | `EmpireAtWar.Battle.Map` | W4 Map | — |
| `Entities/Menu` (6) | `Ui/Hud/Flow` | `EmpireAtWar.Ui.Hud.Flow` | W4 Ui | `IPauseMenuRoute` deleted (D); `UserNotifierState`, `IUserStateNotifier` go with W8-e |
| `Entities/MiniMap` (28) | `Ui/Hud/Map` | `EmpireAtWar.Ui.Hud.Map` | W4 Ui | 4 legacy namespace roots end; `MiniMapData` split + `UnitMiniMapMarks` (E) |
| `Entities/MiningFacility` (12) | `Battle/Entities/MiningFacility` | parent H8 | W4 | plan 10 |
| `Entities/PerformanceOverlay` (3) | `Ui/Hud/PerformanceOverlay` | `EmpireAtWar.Ui.Hud.PerformanceOverlay` | W4 Ui | Q5 |
| `Entities/Planet` (7) | `Battle/Map/Planets` | `EmpireAtWar.Battle.Map` | W4 Map | — |
| `Entities/Players` (20) | `Battle/Players` | `EmpireAtWar.Battle.Players` | W4 Players | → C: `CaptureStrength`, `CaptureStrengthBuilder` → `Battle/Map/Capture`; `MatchRules` split not decided |
| `Entities/Popups` (9) | `Ui/Base/Popups` | `EmpireAtWar.Ui.Base.Popups` | W4 Ui | Steam invite / planet selection popups → `Ui/Menu` (plans 19, 20) |
| `Entities/Reinforcement` (10) | `Battle/Economy/Reinforcement` | `EmpireAtWar.Battle.Economy` | W4 Economy | → C: 7 screen types → `Ui/Hud/Economy` |
| `Entities/ReinforcementZones` (5) | `Battle/Map/Zones` | `EmpireAtWar.Battle.Map` | W4 Map | — |
| `Entities/Saves` (8) | `Ui/Menu/Saves` | `EmpireAtWar.Ui.Menu` | W4 Ui | plan 18 |
| `Entities/Ship` (34) | `Battle/Entities/Ships` (`Data/`, `Facades/`, `Orders/`, `States/`) | `…Entities.Ships` | W4 | → C: `Abilities/` 6 → `Battle/Abilities` |
| `Entities/ShipUi` (20) | `Ui/Hud/ShipSelection` | `EmpireAtWar.Ui.Hud.ShipSelection` | W4 Ui | `ShipDestroyFlow` keeps name; its Mirror leak is a W5-g fix |
| `Entities/SpaceStation` (22) | `Battle/Entities/SpaceStation` | parent H8 | W4 | `StationHullObstacle` stays (Q5) |
| `Entities/SpawnArea` (3) | split | — | W4 | `SpawnAreaOverlay`, `ISpawnAreaOverlay` → `Battle/Economy/Reinforcement` (Q5); `SpawnAreaGridModel` → `Battle/Entities/Ships/Spawning` (plan 05) |
| `Entities/Squadron` (24) | `Battle/Entities/Squadrons` | `…Entities.Squadrons` | W4 | `SquadronType` → Shared |
| `Entities/StructureStatusIcons` (7) | `Ui/Hud/Map` | `EmpireAtWar.Ui.Hud.Map` | W3 rename, W4 move | `SiteStatusIcon*` (B) |
| `Entities/SuperWeapon` (13) | `Battle/Abilities/SuperWeapons` | `EmpireAtWar.Battle.Abilities` | W4 Abilities | → C: 5 screen types → `Ui/Hud/Economy` |
| `Entities/TacticalMarkers` (6) | `Ui/Hud/Orders` | `EmpireAtWar.Ui.Hud.Orders` | W4 Ui; W6 split | `MarkerInputController` split (E): world pick → `Battle/Orders/TacticalMarkers` |
| `Entities/Tooltip` (25) | `Ui/Base/Tooltip` + `Ui/Hud/UnitTooltips` | `EmpireAtWar.Ui.Base.Tooltip` / `EmpireAtWar.Ui.Hud.UnitTooltips` | W4 Ui | `IEntityTooltipFacade` deleted W5-e (Q6 B); `TooltipIconEntry` → `Core` as `IconEntry` |
| `Entities/TutorialUi` (13) | `Tutorial/Card` | `EmpireAtWar.Tutorial.Card` | W4 Tutorial | → C: `TutorialAnchor`, `TutorialAnchorTracker` → `Ui/Base/Anchors`; `HintCheatPresenter` → cheats home (H11) |
| `Entities/UnitActions` (7) | `Ui/Hud/Orders` | `EmpireAtWar.Ui.Hud.Orders` | W4 Ui | → C: `UnitActionId`, `UnitActionTargetingModel` → `Battle/Orders`; child panel keeps `View` |
| `Entities/UnitOrderFeedback` (2) | `Ui/Hud/Orders` | `EmpireAtWar.Ui.Hud.Orders` | W4 Ui | keeps `IBattleMarkerLayer` (Q5) |
| `Entities/Units` (12) | `Battle/Entities/Shared` (+`Matchups/`) | `EmpireAtWar.Battle.Entities` | W4 | `MatchupRules` scoring stays with matchup data (Q6) |

### Services (59 folders, 988 files)

| Folder (files) | Target | Namespace | Wave | Notes |
|---|---|---|---|---|
| `Services/Analytics` (16) | `Platform/Analytics` | `EmpireAtWar.Platform.Analytics` | W4 Platform | `[Squadrons]` log deleted W1 (decision) |
| `Services/Audio` (42) | `Platform/Audio` (`Ship/`, `Data/`, `Announcer/`, `Ui/`, `Music/`) | `EmpireAtWar.Platform.Audio` | W4 Platform | plan 21 layout |
| `Services/BattleNotifications` (14) | `Ui/Hud/Notifications` | `EmpireAtWar.Ui.Hud.Notifications` | W4 Ui | Q5; `ThreatNotifier` split (Q6, E) |
| `Services/BattleService` (10) | `Battle/Flow` | `EmpireAtWar.Battle.Flow` | W4 Flow | namespace `Services.Battle` today spans 2 folders (spec) |
| `Services/Camera` (11) | `Platform/Camera` | `EmpireAtWar.Platform.Camera` | W4 Platform | plan 12 |
| `Services/CaptureSites` (13) | `Battle/Map/CaptureSites` | `EmpireAtWar.Battle.Map` | W4 Map | → C: `CaptureSiteTooltipSource` → `Ui/Hud/Map`; `CaptureSiteBuildSelection` split stays here (Q5, E) |
| `Services/Cheats` (6) | parent H11 | — | W4 | includes range-debug types (plan 11 `RangeDebug`) |
| `Services/ControlGroups` (3) | `Battle/Orders/ControlGroups` | `EmpireAtWar.Battle.Orders` | W4 Orders | `ControlGroupAssignmentFlow` stays, standing exception (Q5 Q2 A) |
| `Services/Coroutine` (1) | deleted | — | W1 | `CoroutineService` + prefab component (D) |
| `Services/Diagnostics` (5) | `Platform/Diagnostics` | `EmpireAtWar.Platform.Diagnostics` | W2 | `ICrashContext` kept (decision) |
| `Services/Economy` (5) | `Battle/Economy` | `EmpireAtWar.Battle.Economy` | W4 Economy | — |
| `Services/Enemy` (72) | `Battle/EnemyAi` (concern sub-folders) | `EmpireAtWar.Battle.EnemyAi` | W4 EnemyAi | → C: force rating (4) → `Battle/Combat/Rating`; `ShipOrderTelemetry(+Source)` → Ships (H9); `PlacementThreatSnapshot` edge removed W5-f |
| `Services/Faction` (1) | `Battle/Economy/Production` | `EmpireAtWar.Battle.Economy` | W3 rename, W4 move | `FactionService` → `ProductionService` |
| `Services/Factory` (3) | `Composition/Entities` | `EmpireAtWar.Composition` | W4 last | `BaseFactory` rename not decided (H19) |
| `Services/Fade` (2) | `Ui/Base/Fade` | `EmpireAtWar.Ui.Base` | W4 Ui | `FadeService` deletion (plan 04) not decided (H19) |
| `Services/FleetCommand` (1) | deleted | — | W1 | `FleetCommandService` (D) |
| `Services/FogOfWar` (1) | `Battle/Vision/Fog` | `EmpireAtWar.Battle.Vision` | W4 Vision | — |
| `Services/Graphics` (9) | `Platform/Graphics` (+`Upscalers/`) | `EmpireAtWar.Platform.Graphics` | W4 Platform | — |
| `Services/Hazards` (4) | `Battle/Map/Hazards` | `EmpireAtWar.Battle.Map` | W4 Map | — |
| `Services/IdGeneration` (1) | `Battle/Entities/Shared` | `EmpireAtWar.Battle.Entities` | W2 | `IUniqueIdGenerator` kept; plan 01 vs spec Core → H12 |
| `Services/Input` (26) | `Platform/Input` | `EmpireAtWar.Platform.Input` | W4 Platform | receives `IUiCancelRouter`, `IUiCancelHandler` (Q5) |
| `Services/Layer` (2) | `Core/Layers` | `EmpireAtWar.Core` | W2 | + `LayerData` from Radar |
| `Services/Networking` (149) | `Platform/Networking` (plan 17 sub-folders) | `EmpireAtWar.Platform.Networking` | W4 Platform | `*Message` namespaces frozen to W8-j; → C: `*ReplicatedState` → features, `IBattleStartGate` → Flow; `ReplicaHealthFacade` stays |
| `Services/OwnedAreas` (2) | `Battle/Vision` | `EmpireAtWar.Battle.Vision` | W4 Vision | Q2 B; Q7 P76 |
| `Services/Player` (12) | `Battle/Players` | `EmpireAtWar.Battle.Players` | W4 Players | → C: `PlayerDisplayNames` → `Ui/Hud/Shared`; `HullDamageService`+settings → Health; `UnitHighlightService`+settings → Orders; `PlayerService`, `IStationSpawner` → SpaceStation |
| `Services/PlayerCommands` (20) | `Battle/Orders/Commands` | `EmpireAtWar.Battle.Orders` | W4 Orders | plan 12 |
| `Services/Pooling` (1) | `Core/Pooling` | `EmpireAtWar.Core` | W2 | `ViewPool`; plan 01 vs spec Combat → H12 |
| `Services/Popups` (8) | `Ui/Base/Popups` | `EmpireAtWar.Ui.Base.Popups` | W4 Ui | — |
| `Services/Radar` (8) | `Battle/Vision/Radar` | `EmpireAtWar.Battle.Vision` | W4 Vision | radar keeps scanning on clients (Q6) |
| `Services/Reinforcement` (18) | `Battle/Economy/Reinforcement` | `EmpireAtWar.Battle.Economy` | W4 Economy | drag + deploy input stay in Battle (Q5); `ReinforcementService` split (E); `SpawnType` deleted (D) |
| `Services/ReinforcementZones` (5) | `Battle/Map/Zones` | `EmpireAtWar.Battle.Map` | W4 Map | — |
| `Services/Repair` (5) | `Battle/Health/Repair` | `EmpireAtWar.Battle.Health` | W4 Health | repair target contract kept (decision) |
| `Services/Repository` (7) | `Platform/Assets` | `EmpireAtWar.Platform.Assets` | W4 Platform | → C: `BattleAssetPreload`, `BattleAssetWarmup` → `Battle/Flow/Startup` |
| `Services/Saves` (55) | `Platform/Saves` (+`Migrations/`) | `EmpireAtWar.Platform.Saves` | W4; W5-h | → C: `BattleClock` → Flow, `StructureKind` → Structures (W4); feature snapshot types → features (W5-h, Q6 B) |
| `Services/SceneContext` (1) | `Composition/Entities` | `EmpireAtWar.Composition` | W4 last | `DynamicEntityInstaller` |
| `Services/SceneService` (4) | `Platform/Scenes` | `EmpireAtWar.Platform.Scenes` | W4 | plan 02 vs spec Composition → H12 |
| `Services/Selection` (14) | `Battle/Orders/Selection` | `EmpireAtWar.Battle.Orders` | W4 Orders | `ISelectionSubject` + profiler probes kept (user) |
| `Services/Settings` (20) | `Platform/Settings` | `EmpireAtWar.Platform.Settings` | W4 Platform | Diagnostics toggle group W8-i |
| `Services/Ship` (2) | `Battle/Entities/Ships` (+`Movement/`) | `…Entities.Ships` | W4 | `IShipService` roster kept and trimmed (Q2) |
| `Services/ShipAbilities` (91) | `Battle/Abilities` (`AutoPower/`, `Effects/<Ability>/`) | `EmpireAtWar.Battle.Abilities` | W4 Abilities | 24 settings classes need `[MovedFrom]` (catalog `[SerializeReference]`); → C: `AutoPowerTelemetry` → `Platform/Diagnostics/Telemetry` |
| `Services/ShipNavigation` (39) | `Battle/Navigation` (`NavMesh/`, `Routes/`, `Spacing/`, `Diagnostics/`) | `EmpireAtWar.Battle.Navigation` | W4 Navigation | structure changes blocked by Unit_Behaviour steps 4a-2/4b/4c; moves allowed |
| `Services/ShipSpawning` (11) | `Battle/Entities/Ships/Spawning` | `…Entities.Ships` | W4 | `ShipSpawnPoints` AI part → EnemyAi (E) |
| `Services/SpawnBlocking` (6) | `Battle/Map/Areas` | `EmpireAtWar.Battle.Map` | W4 Map | types keep `BattleArea*` names |
| `Services/Squadron` (13) | `Battle/Entities/Squadrons` | `…Entities.Squadrons` | W4 | → C: `SquadronTelemetry` → `Platform/Diagnostics/Telemetry` |
| `Services/Station` (6) | split | — | W4 | `HostedFactionLevel` stays in `Composition` (decision); `StationRegistry`, `IStationRegistry` → SpaceStation; `IProductionAccess`, `SelfProductionAccess` → `Battle/Economy`; `HostedProductionAccess` → H19 |
| `Services/StationFacing` (2) | `Battle/Map` | `EmpireAtWar.Battle.Map` | W3 rename, W4 move | Q2 B; `SpawnFacingService` (B) |
| `Services/SuperWeapons` (9) | `Battle/Abilities/SuperWeapons` | `EmpireAtWar.Battle.Abilities` | W4 Abilities | → C: `OrbitalConstructionCancellation` → `Ui/Hud/Economy` |
| `Services/TacticalMarkers` (17) | `Battle/Orders/TacticalMarkers` | `EmpireAtWar.Battle.Orders` | W4 Orders | → C: 4 `AllyAiMarker*` → `Battle/EnemyAi` (H18) |
| `Services/TeamContacts` (2) | `Battle/Vision` | `EmpireAtWar.Battle.Vision` | W4 Vision | plan 03/15 |
| `Services/Timing` (14) | split | — | W2 | `ISlowTickable`, `ISlowTickService`, `SlowTickService`, `TimerPoolTick`, `BattleProfilerMarkers` → `Core/Timing`/`Core/Profiling`; 9 capture files → `Platform/Diagnostics/Performance` |
| `Services/Tooltip` (17) | `Ui/Base/Tooltip` | `EmpireAtWar.Ui.Base.Tooltip` | W4 Ui | Q5 |
| `Services/Tutorial` (87) | `Tutorial/Hints` (+`Conditions/`), `Tutorial/Guided` | `EmpireAtWar.Tutorial.Hints` / `.Guided` | W4 Tutorial | → C: `TutorialAnchorId` → `Ui/Base/Anchors`; `TutorialMode`, `GuidedTutorialRegistrations` → Composition; `JsonHintProgressRepository` → `Platform/Saves` |
| `Services/UiRouting` (1) | `Ui/Base` | `EmpireAtWar.Ui.Base` | W4 Ui | — |
| `Services/UnitExplosion` (15) | `Battle/Health/Effects` | `EmpireAtWar.Battle.Health` | W4 Health | → C: `UnitMuzzleBlasts`, `IMuzzleBlastPool`, `MuzzleBlastPool` → Combat |
| `Services/UnitOrders` (23) | `Battle/Orders` (+`FocusFire/`) | `EmpireAtWar.Battle.Orders` | W4 Orders | `OrderCursorService`, `IOrderCursorService`, `OrderCursor` stay (Q5) |
| `Services/UnitWreck` (4) | `Battle/Health/Wreck` | `EmpireAtWar.Battle.Health` | W4 Health | wreck prefab keys unchanged |
| `Services/VContainer` (45) | `Core/Lifecycle` (13) + `Composition` (32: `Scopes/`, `Battle/`, `Registrations/`) | `EmpireAtWar.Lifecycle` / `EmpireAtWar.Composition` | W2 / W4 last | `LifecycleOrders` kept; whole class traced before change (decision) |
| `Services/Versioning` (1) | `Platform/Diagnostics` | `EmpireAtWar.Platform.Diagnostics` | W2 | `BuildInfo` |
| `Services/Vision` (6) | `Battle/Vision` | `EmpireAtWar.Battle.Vision` | W4 Vision | → C: `VisionHullGeometry` → `Core` (`PlanarGeometry`); `EnemyBaseFogLift` → `Battle/Flow` |

### Utils (7 folders, 12 files)

| Folder (files) | Target | Namespace | Wave | Notes |
|---|---|---|---|---|
| `Utils/Attributes` (1) | `Core/Attributes` | `EmpireAtWar.Core` | W2 | — |
| `Utils/Collections` (1) | `Core/Collections` | `EmpireAtWar.Core` | W2 | `NativeArrayBuffer` (native code: layout unchanged) |
| `Utils/Conversion` (1) | `Core/Math` | `EmpireAtWar.Core` | W2 | — |
| `Utils/Math` (3) | `Core/Math` | `EmpireAtWar.Core` | W2 | → C: `VelocitySmoothing` → `Platform/Camera` |
| `Utils/Notifications` (3) | `Core/Notifications` | `EmpireAtWar.Core` | W2 | `INotifier`, `IObserver` keep names (decision) |
| `Utils/Random` (2) | `Core` | `EmpireAtWar.Core` | W2 | → C: `RandomAudioClips` → `Platform/Audio`; `RandomFromArray` merge (plan 01) not decided |
| `Utils/Tweening` (1) | `Core/Tweening` | `EmpireAtWar.Core` | W2 | — |

### Resulting `Ui/Hud` folders (Q5, 11)

`CoreGame` · `ShipSelection` · `Map` (MiniMap, `SiteStatusIcon*`, capture-site build screen, `CaptureSiteTooltipSource`) · `UnitOverlays` · `Orders` (unit actions, order feedback, control-group strip, focus-fire counter, marker radial, world marks) · `Economy` (production, build queue, super-weapon screen, `OrbitalConstructionCancellation`, credits, reinforcement panel, heroes) · `Flow` (end game, pause, simulation/survival HUD, `BattleDuration`) · `Notifications` · `UnitTooltips` · `PerformanceOverlay` · `Shared` (`BattleOpponentLabels`, `PlayerDisplayNames`).

## C Exceptions to the folder map

- **94 rows** in 6 groups: C1 63 · C2 7 (21 types) · C3 9 · C4 15 · C5/C6 notes. "From" = current folder; types without a row follow section A.

### C1 Battle feature exceptions (decided)

| Type | From | To | Wave | Source |
|---|---|---|---|---|
| `ShipRoute` | `Components/Ship/Movement` | `Battle/Navigation/Routes` | W4 Navigation | decision (Q2); Q7 P34 |
| `ShipRoutePiece` | `Components/Ship/Movement` | `Battle/Navigation/Routes` | W4 Navigation | Q2; **Burst job element**: `readonly struct`, same 4 members; check `ShipTangentRouteJob` compiles (Q7 P34) |
| `ShipRouteSpeedProfile` | `Components/Ship/Movement` | `Battle/Navigation/Routes` | W4 Navigation | Q2 |
| `ShipRotationKinematics` | `Components/Ship/Movement` | `Battle/Navigation/Routes` | W4 Navigation | Q2 |
| `ShipAvoidancePlanner` | `Components/Ship/Movement` | `Battle/Navigation/Routes` | W4 Navigation | Q2 |
| `ShipMoveComponent` + rest of `Movement/` (11) | `Components/Ship/Movement` | `Battle/Entities/Ships/Movement` (stays with Ships) | W4 | decision (Q2: 20 of 30 commits touch orders) |
| `PaceCluster`, `PaceClusterBuilder`, `PaceMemberCandidate`, `PaceClusterTuning` | `Entities/BaseEntity/Orders` | `Battle/Orders` (beside `PaceClusterMergeService`) | W4 Orders | decision ↺ (Q2 A) |
| `MovePace`, `UnitOrderModel`, `UnitOrderType`, `UnitOrderTypeExtensions`, `AttackMoveEngagement` | `Entities/BaseEntity/Orders` | `Battle/Orders` | W4 Orders | plan 03; Q2 (`MovePace` stays with Orders) |
| `CombatModifiers` | `Components/CombatModifiers` | `Battle/Entities/Shared` | W4 Combat commit | decision (Q3, pure move) |
| `UnitCombatProfile`, `ForceComposition`, `CombatMatchup`, `IShipClassMatchups` | `Entities/EnemyFaction/Models/Combat` | `Battle/Combat/Rating` (ns `EmpireAtWar.Battle.Combat`) | W4 Combat / W5-f | decision 11–12; plans 11, 16A |
| `UnitCombatProfileCatalog`, `UnitCombatProfileFactory`, `ForceCompositionBuilder`, `AbilityDamageRate` | `Services/Enemy` | `Battle/Combat/Rating` | W4 / W5-f | decision 11–12; plan 16B (`ForceRater` split not decided) |
| `MatchupRules` | `Entities/Units/Matchups` | stays with matchup data (`Battle/Entities/Shared/Matchups`) | W4 | Q6 default |
| `BattleClock` | `Services/Saves` | `Battle/Flow` | W4 Flow | decision (Q6 Saves); plan 18 |
| `StructureKind` | `Services/Saves` | `Battle/Entities/Structures` | W4 | decision (Q6); plan 10/18 |
| `IHardPointHoverObserver` | `Components/Health/Overlays/HardPoints` | `Battle/Orders` | W4 Orders | Q5 (picking contract follows consumer) |
| `OwnedCircle`, `OwnedCircleSet` | `Services/OwnedAreas` | `Battle/Vision` | W4 Vision | Q2 B; Q7 P76 (keep `Time.frameCount` key) |
| `VisionHullGeometry` (function) | `Services/Vision` | `Core` `PlanarGeometry` | W2/W4 | plan 15 F4; Q2 |
| `SpawnBlockerSource` | `Components/FogOfWar` | `Battle/Map/Areas` | W4 Map | plans 06, 14, 15 agree |
| `RadarContact` (→ `ObstacleContact`) | `Components/Radar` | `Battle/Navigation` | W3/W4 | decision |
| `LayerData` | `Components/Radar` | `Core/Layers` | W2 | plans 01, 15 |
| `HostedFactionLevel` | `Services/Station` | stays `Composition` | W4 last | decision; standing R2 exception |
| `ShipType` | `Entities/Faction/Model` | `Battle/Entities/Shared` | W4 | plans 05, 13 agree |
| `SquadronType` | `Entities/Squadron` | `Battle/Entities/Shared` | W4 | plan 09 |
| `FactionType` | `Entities/Faction/Model` | `Battle/Players` | W4 | plan 13 |
| `EnemyAiDifficulty` | `Entities/EnemyFaction/Models` | `Battle/Players` | W4 | plan 16A; name kept (H15) |
| `AllyAiMarkerSource`, `AllyAiMarkerEmitter`, `AllyAiMarkerObjective`, `AllyAiMarkerDecision` | `Services/TacticalMarkers` | `Battle/EnemyAi/Cooperation` | W4 EnemyAi | plans 12, 16A/B; wave draft |
| `ShipOrderTelemetry`, `ShipOrderTelemetrySource` | `Services/Enemy` | `Battle/Entities/Ships/Orders/Telemetry` | W5-f | plans 05, 16B (H9) |
| `SimulationBattleLauncher` | `Entities/MainMenu/Simulation` | `Battle/Flow/Simulation` | W4 Flow | plans 04, 20 |
| `BattleAssetPreload`, `BattleAssetWarmup` | `Services/Repository` | `Battle/Flow/Startup` | W4 Flow | plans 02, 04 |
| `IBattleStartGate`, `ImmediateBattleStartGate` | `Services/Networking` | `Battle/Flow` | W5-g | plans 04, 17 |
| `PlayerFactoryLookup` | `Services/BattleService` | `Battle/Players` | W4 | decision (04); `PlayerUnitFactories` stays concrete (decision 01–03), home with it |
| `EnemyBaseFogLift` | `Services/Vision` | `Battle/Flow` | W4 | plan 15 |
| `CaptureStrength`, `CaptureStrengthBuilder` | `Entities/Players` | `Battle/Map/Capture` | W4 Map | plans 03, 14 |
| `HullDamageService`, `HullDamageSettings` | `Services/Player` | `Battle/Health` | W4 Health | plan 03 |
| `UnitHighlightService`, `UnitHighlightSettings` | `Services/Player` | `Battle/Orders/Selection` | W4 Orders | plan 03 |
| `PlayerService`, `IStationSpawner` | `Services/Player` | `Battle/Entities/SpaceStation` | W4 | plan 03 (rename `StationSpawner` not decided) |
| `StationRegistry`, `IStationRegistry` | `Services/Station` | `Battle/Entities/SpaceStation` | W4 | plan 10 |
| `IProductionAccess`, `SelfProductionAccess` | `Services/Station` | `Battle/Economy` | W4 | plan 10 |
| `ShipAbilitySlot`, `ShipAbilityState`, `ShipAbilityFacade`, `ICompositeBeamFacade`, `CompositeBeamFacade`, `ShipAutoPowerFacade` | `Entities/Ship/Abilities` | `Battle/Abilities` | W4 Abilities | plans 05, 11 (breaks Ship ↔ Abilities cycle) |
| `GravityWellEmitter`, `GravityWellView`, `HarmonicBombView`, `IonPulseView`, `IIonPulseView` | `Components/ViewComponents/Weapon` | `Battle/Abilities/Effects` | W4 Abilities | plans 07, 11 |
| `IonStunView` | `Components/ViewComponents/Health` | `Battle/Abilities/Effects` | W4 Abilities | plans 07, 08 |
| `WeaponHardPoint`, `MissileInterceptorHardPoint` | `Components/ViewComponents/Health` | `Battle/Combat` | W4 Combat | plans 07, 08 |
| `FighterTorpedoHardPoint` | `Components/ViewComponents/Health` | `Battle/Entities/Squadrons/Visuals` | W4 | plans 07, 09 |
| `UnitMuzzleBlasts`, `IMuzzleBlastPool`, `MuzzleBlastPool` | `Services/UnitExplosion` | `Battle/Combat` | W4 Combat | plan 08 |
| `IWeaponFireEvents` | `Components/Weapon` | stays `Battle/Combat` | W4 | plan 08 F14 |
| `TargetSelectionCapture`, `AttackSequenceDiagnostics` | `Components/Weapon` | stay `Battle/Combat` | W4 | decision (07–08) |
| `BattleTelemetry` | `Components/Weapon` | `Platform/Diagnostics/Telemetry` | W2 | plan 07; wave draft W2 |
| `AutoPowerTelemetry` | `Services/ShipAbilities` | `Platform/Diagnostics/Telemetry` | W2 | plan 11 |
| `SquadronTelemetry` | `Services/Squadron` | `Platform/Diagnostics/Telemetry` | W2 | plan 09 |
| `*ReplicatedState` (9 in `States/` + root) | `Services/Networking` | owning features (Economy, Map, EnemyAi, Flow) | W5-h | Q6 default; `Key` strings + snapshot field names frozen |
| `HardPointHealthObserver`, `StationLevelComponent`, `StationLevelArt`, `StationMount` | `Components/ViewComponents/Station` | `Battle/Entities/SpaceStation` | W4 | plans 07, 10 |
| `DrawCircle` | `Components/ViewComponents/Rendering` | `Battle/Map` | W4 Map | plan 07 |
| `IGameCommand` (→ `IGameFlow`) | `BaseSystem` | `Battle/Flow` | W2 | decision |
| `IHudVisibilityObserver` | `BaseSystem/Ui` | `Core` | W2/W5-e | Q6 default |
| `IUiCancelRouter`, `IUiCancelHandler` | `BaseSystem/Ui` | `Platform/Input` (beside `ICancelInput`) | W5-e | Q5 Battle → Ui table |
| `IAssetService` | `BaseSystem` | `Platform/Assets` | W4 | plan 01 (owner) |
| `RandomAudioClips` | `Utils/Random` | `Platform/Audio` | W4 | plan 01 |
| `VelocitySmoothing` | `Utils/Math` | `Platform/Camera` | W4 | plan 01 |
| `TooltipIconEntry` (→ `IconEntry`) | `Entities/Tooltip` | `Core` | W3/W5-e | Q5 Battle → Ui table; plan 13 |
| `TutorialMode`, `GuidedTutorialRegistrations` | `Services/Tutorial/Guided` | `Composition` | W4 | plan 20 |
| `JsonHintProgressRepository` | `Services/Tutorial` | `Platform/Saves` | W4 | plan 20/18 |
| `MiniMapFogMask` | `Entities/MiniMap` | stays MiniMap (`Ui/Hud/Map`) | W4 | plan 15 |
| `FogModule` | `Services/VContainer/Battle/Modules` | stays `Composition` | W4 | plan 15 |

### C2 Q5 "Move to Ui" (21 types)

| Type(s) | From | To | Wave | Source |
|---|---|---|---|---|
| `HealthOverlayPresenter`, `HealthOverlayView`, `IHealthOverlayView` | `Components/Health/Overlays/Health` | `Ui/Hud/UnitOverlays` | W4 Ui | Q5 (rename open, H1) |
| `HardPointOverlayPresenter`, `HardPointOverlayModel`, `HardPointOverlayView`, `IHardPointOverlayView`, `HardPointOverlayData`, `HardPointOverlayEntry`, `HardPointMarkerData`, `HardPointMarkerLayout`, `HardPointMarkerView`, `HardPointIconImage`, `HardPointTargetRing`, `IHardPointOverlayLayout` | `Components/Health/Overlays/HardPoints` | `Ui/Hud/UnitOverlays` | W4 Ui | Q5 |
| `OrbitalConstructionCancellation` | `Services/SuperWeapons` | `Ui/Hud/Economy` | W4 Ui | Q5 |
| `CaptureSiteTooltipSource` | `Services/CaptureSites` | `Ui/Hud/Map` | W4 Ui | Q5 |
| `PlayerDisplayNames` | `Services/Player` | `Ui/Hud/Shared` | W4 Ui | Q5 (overrules plan 17 `Battle/Players`) |
| `TutorialAnchor`, `TutorialAnchorTracker` | `Entities/TutorialUi` | `Ui/Base/Anchors` | W4 Ui | Q5, Q6, plan 20 (names, GUIDs, enum values kept) |
| `TutorialAnchorId` | `Services/Tutorial` | `Ui/Base/Anchors` | W4 Ui | same |

### C3 Q5 screens that relocate with no code change (Stay, tree)

| Type(s) | From | To |
|---|---|---|
| `FactionUi`* trio + 13 widgets (`FactionUnitUi`, `FactionTypeFilterButton`, `FactionProductionMenus`, `IFactionProductionMenusProvider`, `ResearchBuffIcon`, `ResearchTooltipContent`, `ShipBuildUi`, `ShipBuildUiController`, `IShipBuildPresenter`, `IBuildQueueCancelObserver`, `BuildPipelineView`, `PipelineView`, `LargeResearchTiles`) | `Entities/Faction/Ui` | `Ui/Hud/Economy` |
| `EconomyUi`, `EconomyUiController` | `Entities/Economy` | `Ui/Hud/Economy` |
| `ReinforcementUi`, `ReinforcementUiController`, `IReinforcementPresenter`, `IReinforcementPanelObserver`, `SpawnShipUi`, `IReinforcementVisitor`, `ISpawnShipUi` | `Entities/Reinforcement` | `Ui/Hud/Economy` |
| `SuperWeaponPresenter`, `SuperWeaponsView`, `ISuperWeaponsView`, `ISuperWeaponsViewProvider`, `SuperWeaponButton` | `Entities/SuperWeapon` | `Ui/Hud/Economy` |
| `HeroCardPalette` | `Components/Ui` | `Ui/Hud/Economy` |
| `CaptureSiteBuildUi`, `CaptureSiteBuildUiController`, `ICaptureSiteBuildPresenter`, `SiteFacilityOptionView` | `Entities/CaptureSites` | `Ui/Hud/Map` |
| `UnitActionsPresenter`, `UnitActionsView`, `IUnitActionsView`, `IUnitActionsViewProvider`, `UnitActionButton` | `Entities/UnitActions` | `Ui/Hud/Orders` |
| `SimulationHudUi`, `SimulationHudUiController`, `ISimulationHudPresenter`, `SurvivalHudUi`, `SurvivalHudUiController`, `ISurvivalHudPresenter`, `BattleDuration` | `Entities/Game` | `Ui/Hud/Flow` |
| `BattleOpponentLabels` | `Entities/CoreGameUi` | `Ui/Hud/Shared` |

- Wave W4 (Ui commit), W3 for the renamed ones (B). Only `FactionUi → ProductionUi` changes an Addressables key.

### C4 Q5 "kept in Battle" (48 per Q5; 46 listed here + split pieces)

| Type(s) | Stays in | Reason (Q5) |
|---|---|---|
| `BattleMarkerLayer`, `BattleMarker`, `BattleMarkerProjection`, `IBattleHull`, `IBattleMarker`*, `IBattleMarkerLayer`* | `Battle/Entities/Shared/Markers` (from `Components/Squadron/Icon`) | Q5 Q1 B; *split: picking part → Selection `ISelectableMarker(s)` |
| `SquadronIconGrouping`, `SquadronGroupingJob`, `SquadronClusterPlacement`, `SquadronClusterState`, `SquadronClusterLayout`, `SquadronMarkerAnchor`, `ScreenSpring`, `SquadronFrameMeshEffect` | `Battle/Entities/Shared/Markers` | Burst job untouched; check `[BurstCompile]` discovery after the namespace move |
| `SquadronIconComponent` | `Battle/Entities/Squadrons` | unit visual = entity component |
| `ShipBattleMarker`, `ShipHullObstacle` | `Battle/Entities/Ships` (from `Components/Ship/Selection`) | unit visual; hull geometry owner = spawning |
| `StationHullObstacle` | `Battle/Entities/SpaceStation` | same |
| `MarqueeSelectionPresenter` (→ `MarqueeDragInput`), `IMarqueeSelectionPresenter`, `MarqueeSelectionView`, `IMarqueeSelectionView`, `MarqueeSelectionModel`, `MarqueeRectangle`, `MarqueePoint` | `Battle/Orders/Selection` | input + selection vocabulary |
| `SpawnAreaOverlay`, `ISpawnAreaOverlay`, `ReinforcementFacing`, `IReinforcementDeployInput`, `ReinforcementDeployInput` | `Battle/Economy/Reinforcement` | snapping and deploy input are gameplay |
| `ReinforcementService` → `ReinforcementDragPlacement` + `ReinforcementDeployment` | `Battle/Economy/Reinforcement` | split inside Battle (E) |
| `ICaptureSiteBuildSelection` + new `CaptureSiteBuildSelection` | `Battle/Map/CaptureSites` | world click + submit (E) |
| `ControlGroupAssignmentFlow` | `Battle/Orders/ControlGroups` | key input + rules; standing dependency-test exception |
| `OrderCursorService`, `IOrderCursorService`, `OrderCursor` | `Battle/Orders` | click rules beside the click handler |
| `UnitActionId`, `UnitActionTargetingModel` | `Battle/Orders` | order vocabulary; wire byte (give explicit values before moving, plan 12) |
| new `TacticalMarkerTargetPicker` (from `MarkerInputController`) | `Battle/Orders/TacticalMarkers` | world pick (E) |
| `IHardPointHoverObserver` | `Battle/Orders` | C1 |
| Cinematic camera (12 files) | camera feature (H2) | user decision: outside HUD |

### C5 Marker layer

- 14 of 15 `Components/Squadron/Icon` types → `Battle/Entities/Shared/Markers` (ns `EmpireAtWar.Battle.Entities`); `SquadronIconComponent` → Squadrons. Layer also registered `.As<ISelectableMarkers>()`; hit math (`ContainsScreenPoint`, `OverlapsMarquee`) → `SelectionQuery`. `UnitOrderFeedbackUiController` keeps `IBattleMarkerLayer`. Wave: move W4 (Squadrons commit), interface split W5-e. Tests: `SelectionQueryTests:239,288` pin displayed-rect semantics.

### C6 Gaps noticed while mapping

- `Entities/CoreGame` holds no UI type; the spec's "UI types → Ui" note is moot.
- Spec says `Services/TacticalMarkers` has 3 AI files; source has 4 `AllyAiMarker*` types (H18).
- Interfaces declared inside another type's file (one-type-per-file split needed on move): `IAttackDataFactory`, `IPlayerFactionModelObserver`, `IFactionService`, `IStationFacingService`, `IMarqueeSelectionPresenter`, `IHealthOverlayView`, `IEnemyAiDebugInfo`, `IPlayerService`, `ICoroutineService`.
