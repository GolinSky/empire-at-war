# Project Organization Guide - Empire at War

- Assets: type-first. Root folder → asset type; sub-folder → domain/category.
- `Assets/Scripts`: feature-first. One folder per feature; module direction rules in root `AGENTS.md` → **Feature Tree and Module Rules**, enforced by `DependencyDirectionTests`.

- `Assets/Game` (2026-12-25): code only Empire at War needs (`Content` id constants, `Saves` old-save fixes, `DevBattles`, `Editor` art import and package build). Namespace `EmpireAtWar.Game.*`.
- Assemblies (2026-12-25): `Assets/Scripts` = `RtsCore`, `Assets/Scripts/Editor` = `RtsCore.Editor`, `Assets/Game` = `EmpireAtWar.Game`, `Assets/Game/Editor` = `EmpireAtWar.Game.Editor`, `Assets/Scripts/Tests/Editor` = `EmpireAtWar.Tests`. `RtsCore` cannot reference the game; the game registers through `GameInstaller`.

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
- `Textures/`: model textures `Textures/Models/<Category>/<Asset>/<Asset>_<PartOrSet>_<MapOrSource>[_Variant].<ext>`; VFX `Textures/Vfx/` (Texture3D nebula `.asset` files live here: they are textures, not config); UI `Textures/Ui/`; icons `Textures/Ui/Icons/{ShipIcon,SquadronIcon}/<Faction>/`; retained `Textures/Unclassified/`.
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

Folders verified on disk 2026-12-04 (after W8).

| Folder | Holds | Namespace |
|---|---|---|
| `Core/` | `Model`, `Data`, `MonoComponent<T>`, `Controller<T>` (`Controllers.cs`), `IModel`; `Attributes/`, `Collections/`, `Layers/`, `Lifecycle/`, `Math/`, `Notifications/`, `Pooling/`, `Profiling/`, `Timing/`, `Tweening/`. Rules: `Core/README.md` | `EmpireAtWar.Core`; `Core/Lifecycle` = `EmpireAtWar.Lifecycle` |
| `Battle/Entities/Shared/` | `IEntity`, `IEntityLocator`, `IViewEntity`, `EntityBindings`, `CombatModifiers`, `ShipType`, `SquadronType`; `Facades/`, `Markers/`, `Matchups/`, `Rendering/` (team colour), `Saves/` | `EmpireAtWar.Battle.Entities` |
| `Battle/Entities/{Ships,Squadrons,SpaceStations,DefendPlatforms,MiningFacilities,Structures}/` | unit/structure mediator, components, data, states, factory, installer | `EmpireAtWar.Battle.Entities.<Folder>` |
| `Battle/Players/` | `PlayerId`, roster, local player, sessions, relations, `FactionType` | `EmpireAtWar.Battle.Players` |
| `Battle/Combat/` | weapons, target selection batch and jobs; `Data/` (`TargetGroup`), `Facades/`, `Rating/` (force rating), `Shots/` | `EmpireAtWar.Battle.Combat` |
| `Battle/Health/` | health, hardpoints, shields; `Data/`, `Effects/` (explosions), `Facades/`, `HardPoints/`, `Repair/`, `Saves/`, `Shield/`, `Visuals/`, `Wreck/` | `EmpireAtWar.Battle.Health` |
| `Battle/Navigation/` | `Diagnostics/`, `Facades/`, `Formation/`, `NavMesh/`, `Routes/`, `Spacing/` | `EmpireAtWar.Battle.Navigation` |
| `Battle/Vision/` | vision, team contacts, owned circles; `Facades/`, `Fog/`, `Radar/` | `EmpireAtWar.Battle.Vision` |
| `Battle/Abilities/` | ship abilities; `AutoPower/`, `Effects/<Ability>/`, `Facades/`, `Saves/`, `SuperWeapons/` | `EmpireAtWar.Battle.Abilities` |
| `Battle/Orders/` | unit orders, pace; `Commands/`, `ControlGroups/`, `Facades/`, `FocusFire/`, `Saves/`, `Selection/`, `TacticalMarkers/` | `EmpireAtWar.Battle.Orders` |
| `Battle/Economy/` | wallet, income; `Factions/`, `Production/`, `Reinforcement/`, `Research/`, `Saves/` | `EmpireAtWar.Battle.Economy` |
| `Battle/Map/` | map load, spawn facing; `Areas/`, `Capture/`, `CaptureSites/`, `Environment/`, `Generation/`, `Hazards/`, `Planets/`, `Zones/` | `EmpireAtWar.Battle.Map` |
| `Battle/Flow/` | battle definition, `BattleOrchestrator`, `GameFlow`, outcome, clock, directors; `Saves/`, `Simulation/`, `Startup/` | `EmpireAtWar.Battle.Flow` |
| `Battle/EnemyAi/` | AI faction; `Controllers/`, `Cooperation/`, `Models/`, `Strategy/` | `EmpireAtWar.Battle.EnemyAi` |
| `Ui/Base/` | `BaseUi`, `UiController`, `UiService`, `UiSlot`; `Anchors/`, `Fade/`, `Navigation/`, `Popups/`, `Tooltip/`, `Widgets/` | `EmpireAtWar.Ui.Base[.<Folder>]`; `Navigation/` = `EmpireAtWar.Ui.Navigation` |
| `Ui/Hud/` | `CoreGame`, `Economy`, `Flow`, `Map`, `Notifications`, `Orders`, `PerformanceOverlay`, `Shared`, `ShipSelection`, `UnitOverlays` | `EmpireAtWar.Ui.Hud.<Folder>` |
| `Ui/Menu/` | `MainMenuOrchestrator`; one folder per screen (`Main`, `Online`, `Play`, `ServerBrowser`, `Settings`, `Simulation`, `SinglePlayer`, `Skirmish`, `Survival`, `Tutorial`); `Loading/`, `Saves/` | `EmpireAtWar.Ui.Menu.<Screen>`; root, `Loading/`, `Saves/` = `EmpireAtWar.Ui.Menu` |
| `Tutorial/` | `Card/`, `Guided/`, `Hints/` | `EmpireAtWar.Tutorial.<Folder>` |
| `Platform/` | `Analytics/`, `Assets/`, `Audio/`, `Camera/`, `Diagnostics/` (`Performance/`, `Telemetry/`, crash context, build info), `Graphics/`, `Input/`, `Networking/` (`Diagnostics/`, `Messages/`, `Online/` + `Online/Messages/`, `States/`), `Saves/`, `Scenes/`, `Settings/` | `EmpireAtWar.Platform.<Area>`; `Networking/Online` = `EmpireAtWar.Platform.Networking`; messages `.Networking.Messages`, `.Networking.Online.Messages` |
| `Composition/` | `Battle/` (modules, modes), `Entities/` (factories, dynamic installers), `Lifecycle/`, `Registrations/`, `Scopes/` (+ `Entities/`, `Players/`) | `EmpireAtWar.Composition`; `Lifecycle/` = `EmpireAtWar.Lifecycle` |
| `Editor/` | Editor tools by area (`Ship/`, `Squadron/`, `CaptureSites/`, `AI/`, `Balance/`, `BattleSimulator/`, …) | `EmpireAtWar.Editor[.<Area>]` |
| `Tests/Editor/<Category>/` | EditMode fixtures, one folder per test category; `Tests/Benchmarks/` | `EmpireAtWar.Tests.Editor` |

- Legacy folders still on disk: `Entities/{Cheats,CinematicCamera,TutorialUi}`, `Services/Cheats` (homes held: H2, H11); `Services/{Enemy,SceneContext}` hold no `.cs`. Do not add files there.

### Where a new file goes

| Code | Folder |
|---|---|
| Part of one unit (entity component, its model and data interface) | `Battle/Entities/<Kind>/`, or the feature that owns the behaviour when several unit kinds share it (`Battle/Health/HealthComponent`) |
| Facade interface | the feature that owns the behaviour (`IDamageableFacade` → `Battle/Health/Facades`) |
| Battle-wide service | its feature folder (`Battle/Navigation/ShipNavigationService`) |
| Screen / HUD panel / widget | `Ui/Hud/<Folder>/` or `Ui/Menu/<Screen>/`; rules and authority stay in Battle |
| Wire, file, platform, engine settings | `Platform/<Area>/` |
| Registration, scope, installer, entity factory | `Composition/` (entity installers and factories stay beside their entity today) |
| Shared base type or pure helper with no feature | `Core/` (must not name any other module) |

- Sub-folders only for a large feature (`Data/`, `States/`, `Facades/`, `Effects/`, `Saves/`).
- One top-level type per file, file named after the type.
- `*Message` full type names are frozen since lobby protocol 5 (root `AGENTS.md` → Change Safety).
- VContainer is pinned to a git commit in `Packages/manifest.json` (`jp.hadashikick.vcontainer`); settings in `Assets/Settings/VContainerSettings.asset`. Scope and lifecycle rules: [[Architecture/VCONTAINER_LIFECYCLE]].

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
