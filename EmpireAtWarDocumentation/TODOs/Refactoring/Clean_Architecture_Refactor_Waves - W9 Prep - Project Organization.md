---
category: Refactoring
status: in-progress
created: 2026-12-03
tags:
  - refactor-plan
  - prep
---
# W9 Prep — PROJECT_ORGANIZATION rewrite draft

Parent: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W9 Prep]]. Brief: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W9 Brief]]. Target: replace the whole body of [[Architecture/PROJECT_ORGANIZATION]] with the block below. Draft only; the note itself is unchanged.

## Changes vs today's note

- Scope line: "Layout: Type-first" → assets type-first, `Assets/Scripts` feature-first (C3, approved 2026-12-02).
- Removed: `Components/` = MVP View, `Services/` = MVP Presenter, `Entities/` = domain models + UI triplets (contradicted `AGENTS.md`; MVP is UI-only).
- Added: feature tree with namespaces, module rules pointer, "where does a new file go" table, `Core/README.md`, `Ui/Hud` folders, Composition.
- Assets (verified on disk 2026-12-03): `Art/Fonts`, model categories `Shields`, `Vfx`, `EmpireShips`, `RebellionShips`; `Audio/Voices` + `Audio/AudioMixer.mixer`; `Plugins/Mirror`; Texture3D nebula assets under `Art/Textures`; `Assets/UI Toolkit/UnityThemes`; scene lighting rule; `Resources` exceptions corrected (no `SceneContext.prefab` there).
- Kept unchanged: art naming rules 2–9, Addressables and `.meta` rules.
- **confirm after W4**: every `Platform/*`, `Ui/*`, `Tutorial/*`, `Composition/*` sub-folder and namespace; cheats home (H11); `Platform/Scenes` (H12).
- **confirm after W5-a**: `Facades/` sub-folders per feature (today all in `Battle/Entities/Shared/Facades`).

> [!warning] Live check 2026-12-03 at `455e50904` — fix the draft with these before applying
> - `Ui/Hud`: 10 folders, no `UnitTooltips`.
> - `Platform/Networking`: live sub-folders `Diagnostics/`, `Messages/`, `Online/` (+`Messages/`), `States/`; none of `Lobby/ Reconnect/ Replication/ Events/ Commands/ Steam/ Transport/`.
> - `Platform/Diagnostics`: `Performance/`, `Telemetry/`; no cheats (still `Entities/Cheats`, `Services/Cheats`, H11 open).
> - `Composition`: add `Lifecycle/` (namespace `EmpireAtWar.Lifecycle`); `Scopes/` has `Entities/`, `Players/`.
> - `Ui/Base/Navigation` namespace = `EmpireAtWar.Ui.Navigation`; `Ui/Menu` root, `Loading`, `Saves` = `EmpireAtWar.Ui.Menu`.
> - Battle sub-folders missing from the table: `Abilities/{Facades,Saves}`, `Combat/Facades`, `Economy/Saves`, `EnemyAi/{Controllers,Cooperation,Models,Strategy}`, `Flow/Saves`, `Health/{Data,Facades,HardPoints,Saves,Shield,Visuals}`, `Navigation/Facades`, `Orders/{Facades,Saves}`, `Vision/Facades`.
> - `Battle/Flow/Simulation/` holds 1 file. Facades per feature: done (W5-a).
> - Legacy folders still on disk: `Entities/{Cheats,CinematicCamera,TutorialUi}`, `Services/Cheats`.

## Draft (replacement body)

````md
# Project Organization Guide - Empire at War

- Assets: type-first. Root folder → asset type; sub-folder → domain/category.
- `Assets/Scripts`: feature-first. One folder per feature; module direction rules in root `AGENTS.md` → **Feature Tree and Module Rules**, enforced by `DependencyDirectionTests`.

## Asset Folders

```mermaid
graph TD
    A["Assets/"] --> Art["Art/ - Visual assets"]
    A --> Audio["Audio/ - Music, SFX, voices, mixer"]
    A --> Plugins["Plugins/ - Core packages (Demigiant, Mirror)"]
    A --> Prefabs["Prefabs/ - Reusable GameObject prefabs"]
    A --> Scripts["Scripts/ - C# source (feature-first)"]
    A --> Settings["Settings/ - ScriptableObject data, URP, lighting, input"]
    A --> Scenes["Scenes/ - Scenes and their generated lighting"]
    A --> Sandbox["Sandbox/ - Prototypes (on demand)"]
    A --> ThirdParty["ThirdParty/ - Vendor assets"]
    A --> Addressables["AddressableAssetsData/ - Addressables config (do not alter)"]
    A --> Resources["Resources/ - Bootstrap only"]
```

### Art (`Assets/Art`)

- `Models/`: meshes (`.fbx`, `.obj`, `.dae`, `.blend`) + MTL companions. Path: `Models/<Category>/<Asset>/<Asset>.<ext>`. Also `Models/Shields/`, `Models/Vfx/` (effect meshes).
- `Materials/`: model materials `Materials/Models/<Category>/<Asset>/<Asset>_<PartOrSlot>[_Variant].mat`; wrecks `Materials/Wrecks/<Faction>/<UnitFolder>/<SourceMaterial>_Wreck.mat`; shared VFX `Materials/Vfx/`; retained `Materials/Unclassified/`.
- `Textures/`: model textures `Textures/Models/<Category>/<Asset>/<Asset>_<PartOrSet>_<MapOrSource>[_Variant].<ext>`; VFX `Textures/Vfx/` (Texture3D nebula `.asset` files live here, they are textures, not config); UI `Textures/Ui/`; icons `Textures/Ui/Icons/{ShipIcon,SquadronIcon}/<Faction>/`; retained `Textures/Unclassified/`.
- Icon and wreck factions: `Empire`, `Rebellion`, `Republic`, `Separatist`; shared wreck materials use `Shared`.
- `Fonts/`: font sources and TextMesh Pro SDF assets (`Fonts/CoreGameHud/`).
- `Animation/`: controllers, clips, avatar masks. `Shaders/`: shaders, HLSL, shader-only textures.

### Audio (`Assets/Audio`)

- `Music/`, `SFX/`, `Voices/`. `AudioMixer.mixer` sits at the `Audio` root.

### Prefabs (`Assets/Prefabs`)

- `Models/`: unit and structure prefabs (ships, platforms, stations, facilities).
- `Ui/`: screens, HUD, menus, popups, widgets. Screen prefab root carries its `XUi` class; the Addressables address = class name.
- `View/`: non-physical prefabs (lifetime scopes, installers, zones).
- `Vfx/`, `Light/`.

### Settings (`Assets/Settings`)

- `Data/<Feature>/`: game data ScriptableObjects (`Data/Factions/<Faction>/`, `Data/Ship/<Faction>/`, `HardPointHealthSettings.asset`).
- `Render Pipelines/`, `Lighting/` (reusable `.lighting`), `Input/`.
- Root exceptions: `VContainerSettings.asset`. `AssetMappingData.asset` and `UnitOrderSettings.asset` are pending a move to `Data/` ([[TODOs/Refactoring/Project_Organization_Followup]]).

### Scenes (`Assets/Scenes`)

- Scenes plus their generated `LightingData` and lightmaps. Reusable `.lighting` settings belong in `Settings/Lighting/`.

### Plugins, ThirdParty, Resources, Sandbox

- `Plugins/`: Demigiant (DOTween), Mirror.
- `ThirdParty/`: vendor packages (TextMesh Pro, MPUIKit, …). Do not reorganize vendor layouts.
- `Resources/`: `ProjectContext.prefab`, `DOTweenSettings.asset` only.
- `Sandbox/`: on demand; never commit empty prototype folders.
- `UI Toolkit/UnityThemes`: Unity-generated; leave in place.

## Scripts (`Assets/Scripts`)

| Folder | Holds | Namespace |
|---|---|---|
| `Core/` | `Model`, `Data`, `MonoComponent<T>`, `Controller<T>`, `IModel`; `Lifecycle/`, `Math/`, `Pooling/`, `Timing/`, `Layers/`, `Profiling/`, `Collections/`, `Notifications/`, `Tweening/`, `Attributes/`. Rules: `Core/README.md` | `EmpireAtWar.Core`; `Core/Lifecycle` = `EmpireAtWar.Lifecycle` |
| `Battle/Entities/Shared/` | `IEntity`, `IEntityLocator`, `EntityBindings`, `CombatModifiers`, `ShipType`, `SquadronType`, `Markers/`, `Matchups/`, `Rendering/` (team colour) | `EmpireAtWar.Battle.Entities` |
| `Battle/Entities/{Ships,Squadrons,SpaceStations,DefendPlatforms,MiningFacilities,Structures}/` | unit/structure mediator, components, data, states, facades | `EmpireAtWar.Battle.Entities.<Folder>` |
| `Battle/Players/` | `PlayerId`, roster, local player, sessions, relations, `FactionType` | `EmpireAtWar.Battle.Players` |
| `Battle/Combat/` | weapons, targeting (`TargetGroup`), `Shots/`, `Data/`, `Rating/` (force rating) | `EmpireAtWar.Battle.Combat` |
| `Battle/Health/` | health, shields, hardpoints, `Repair/`, `Effects/` (explosions), `Wreck/` | `EmpireAtWar.Battle.Health` |
| `Battle/Navigation/` | `NavMesh/`, `Routes/`, `Spacing/`, `Formation/`, `Diagnostics/` | `EmpireAtWar.Battle.Navigation` |
| `Battle/Vision/` | `Fog/`, `Radar/`, vision, team contacts, owned circles | `EmpireAtWar.Battle.Vision` |
| `Battle/Abilities/` | ship abilities, `AutoPower/`, `Effects/<Ability>/`, `SuperWeapons/` | `EmpireAtWar.Battle.Abilities` |
| `Battle/Orders/` | unit orders, pace, `Commands/`, `Selection/`, `ControlGroups/`, `FocusFire/`, `TacticalMarkers/` | `EmpireAtWar.Battle.Orders` |
| `Battle/Economy/` | wallet, income, `Production/`, `Research/`, `Factions/`, `Reinforcement/` | `EmpireAtWar.Battle.Economy` |
| `Battle/Map/` | map load, `Generation/`, `Hazards/`, `Planets/`, `Environment/`, `Areas/`, `Capture/`, `CaptureSites/`, `Zones/`, spawn facing | `EmpireAtWar.Battle.Map` |
| `Battle/Flow/` | battle definition, orchestrator, outcome, clock, `Simulation/`, `Startup/` | `EmpireAtWar.Battle.Flow` |
| `Battle/EnemyAi/` | AI faction, strategy, task forces, wings (concern sub-folders) | `EmpireAtWar.Battle.EnemyAi` |
| `Ui/Base/` | `BaseUi`, `UiController`, `UiService`, `UiSlot`, `Navigation/`, `Tooltip/`, `Popups/`, `Fade/`, `Widgets/`, `Anchors/` | per folder (`EmpireAtWar.Ui.Base`) |
| `Ui/Hud/` | `CoreGame`, `ShipSelection`, `Map`, `UnitOverlays`, `Orders`, `Economy`, `Flow`, `Notifications`, `UnitTooltips`, `PerformanceOverlay`, `Shared` | `EmpireAtWar.Ui.Hud.<Folder>` |
| `Ui/Menu/` | `MainMenuOrchestrator`, one folder per screen, `Loading/`, `Saves/` | `EmpireAtWar.Ui.Menu[.<Screen>]` |
| `Tutorial/` | `Hints/`, `Guided/`, `Card/` | `EmpireAtWar.Tutorial.<Folder>` |
| `Platform/` | `Networking/` (+ `Lobby/`, `Reconnect/`, `Replication/`, `Events/`, `Commands/`, `Messages/`, `Steam/`, `Transport/`, `Diagnostics/`), `Saves/`, `Settings/`, `Audio/`, `Graphics/`, `Input/`, `Camera/`, `Assets/`, `Analytics/`, `Diagnostics/` (perf capture, crash, telemetry, cheats), `Scenes/` | `EmpireAtWar.Platform.<Area>[.<Sub>]` |
| `Composition/` | `Scopes/`, `Battle/` (modules, modes), `Registrations/`, `Entities/` (factories, dynamic installers) | `EmpireAtWar.Composition` |
| `Editor/` | Editor tools by area (`Ship/`, `Squadron/`, `CaptureSites/`, `AI/`, `Balance/`, `BattleSimulator/`, …) | unchanged |
| `Tests/Editor/<Category>/` | EditMode fixtures, one folder per test category; `Tests/Benchmarks/` | unchanged |

### Where a new file goes

| Code | Folder |
|---|---|
| Part of one unit (entity component, its model and data interface) | `Battle/Entities/<Kind>/`, or the feature that owns the behaviour when several unit kinds share it (`Battle/Health/HealthComponent`) |
| Facade interface | the feature that owns the behaviour (`IDamageableFacade` → `Battle/Health`) |
| Battle-wide service | its feature folder (`Battle/Navigation/ShipNavigationService`) |
| Screen / HUD panel / widget | `Ui/Hud/<Folder>/` or `Ui/Menu/<Screen>/`; rules and authority stay in Battle |
| Wire, file, platform, engine settings | `Platform/<Area>/` |
| Registration, scope, installer, entity factory | `Composition/` (entity installers stay beside their entity) |
| Shared base type or pure helper with no feature | `Core/` (must not name any other module) |

- Sub-folders only for a large feature (`Data/`, `States/`, `Facades/`, `Effects/`).
- One top-level type per file, file named after the type.
- `*Message` types keep their old namespaces until the protocol bump (root `AGENTS.md` → Change Safety).
- VContainer `1.19.0` is pinned in `Packages/manifest.json`; settings in `Assets/Settings/VContainerSettings.asset`. Scope and lifecycle rules: [[Architecture/VCONTAINER_LIFECYCLE]].

## Placement & Naming Rules (assets)

1. **Type-first**: asset placement follows type at the root (`Art/Models`, `Art/Materials`, `Art/Textures`).
2. **Model categories** under `Art/Models`, `Art/Materials/Models`, `Art/Textures/Models`:
   - `EmpireShips`, `RebellionShips`, `RepublicShips`, `SeparatistShips`: faction vessels.
   - `SpaceStations`, `DefendPlatforms`, `Asteroids`, `Planets`, `Cannons`, `Shields`, `Vfx`, `Other`.
3. **Material naming**: `<Asset>_<PartOrSlot>[_Variant].mat` (`Acclamator_Slot00.mat`, `Arquitens_Hull_Republic.mat`).
4. **Wreck material naming**: `<SourceMaterialName>_Wreck.mat` under `Art/Materials/Wrecks/<Faction>/<UnitFolder>/`.
5. **Texture naming**: `<Asset>_<PartOrSet>_<MapOrSource>[_Variant].<ext>` (`Asteroid_01_Surface_Albedo.jpg`).
6. **Map tokens**: `Albedo`, `Normal`, `Emissive`, `Metallic`, `Roughness`, `Height`, `Specular`, `Opacity`, `AO`, `MetallicSmoothness`, `Occlusion`.
7. **Neutral identifiers**: keep `Slot00`, `Set01`, `Imported` while geometry roles are unverified.
8. **Addressables**: never alter `Assets/AddressableAssetsData/` structure.
9. **Metadata**: move and rename only through Unity (`AssetDatabase.MoveAsset`) so `.meta` GUIDs and references stay.
````

## Notes for the editor applying this

- The Scripts table lists sub-folders seen on disk at `b5a2d5b95` for Battle features; Ui/Platform/Composition/Tutorial sub-folders come from S1 Moves (plan targets) → re-list from disk after W4.
- `SeparatistShip` (singular) under `Art/Models` is debris tracked by the Follow-up plan; the guide does not list it.
- `Assets/TestResults_*.xml` in the `Assets` root are not covered by any rule; Follow-up step 5 decides.
