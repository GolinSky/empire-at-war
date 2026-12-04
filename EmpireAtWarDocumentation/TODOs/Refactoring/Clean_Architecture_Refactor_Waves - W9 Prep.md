---
category: Refactoring
status: in-progress
created: 2026-12-03
tags:
  - refactor-plan
  - prep
---
# Clean Architecture Refactor Waves — W9 Prep (drafts)

Parent: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves]] (`### W9 — Rules and documentation`). Companion: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W9 Prep - Project Organization]]. Brief: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W9 Brief]].

- Drafts only. Nothing in `AGENTS.md`, `Assets/`, `Tools/` or any existing vault note was changed. No Unity, no tests.
- Snapshot: `main` at `b5a2d5b95` (W4 step 14 `Battle/Flow` done; `Battle/EnemyAi` folder appearing; Ui, Tutorial, Platform, Composition commits pending). Target tree = plan + S1 Moves, not today's disk.
- Line numbers below refer to `AGENTS.md` as of `b5a2d5b95` (387 lines).
- Tags: **confirm after Wn** = text depends on that wave's outcome; **user** = needs a decision.

> [!warning] Live check 2026-12-03 at `455e50904` (after W4, W5, W6 1–11) — these win over the drafts below
> - `AGENTS.md` 402 lines; draft line numbers +15: 143→158, 153→168, 155→170, 178→193, 191–193→206–208, 207→228, 215→230, 220→235, 229–239→244–254, 261–263→276–278, 316–337→331–352, 341→356.
> - 1.1 R6: no `[Inject]` constructor left (`ShipAbilityService`, `EconomyModel` done). Standing exceptions: Combat ↔ Health and `HostedFactionLevel` lines do not exist; `DependencyExceptions.txt` has 74 entries (R2 23, R3 18, R4 3, R6 28, R7 2).
> - 1.1 namespaces: `Composition/Lifecycle` = `EmpireAtWar.Lifecycle`; `Ui/Base/Navigation` = `EmpireAtWar.Ui.Navigation`; `Platform/Networking/Online` = `EmpireAtWar.Platform.Networking`; `Core/Notifications/INotifier.cs` = bare `EmpireAtWar`.
> - 1.2: 66 facade interfaces now sit per feature (`Battle/Health/Facades/IDamageableFacade`); 3 left in `Battle/Entities/Shared/Facades`.
> - 1.5: `EntityMediator.cs` gone; raycast lookup = `SelectionQuery.cs:166` (`Battle/Orders/Selection`); `IEntityLocator` overloads removed.
> - 1.6: 4 lookups, not 3: + `Tutorial/Card/HintElementPreviewView.cs:23` `GetComponentsInChildren<Behaviour>`. `CachedAssetService` line 93. `Time.timeScale`: still 4 writers (`BattleOrchestrator`, `GameFlow`, `ClientReplicationReceiver`, `HostLeftBattleExit`) until W8-f.
> - 1.7: one tick fixture `BattleScopeTickOrderSnapshotTests` (`Composition`) holds Battle, Survival and Simulation tests.
> - 1.10: cheats still in `Entities/Cheats`, `Services/Cheats`, `Entities/TutorialUi/HintCheatPresenter` (H11 open; `Platform/Diagnostics/Cheats` does not exist); `Entities/CinematicCamera` still exists; `Battle/Flow/Simulation` holds only `SimulationBattleLauncher`.
> - 3.1: line 55 → `Platform/Networking/Online/{OnlineMatchService,OnlineLobby,ReconnectReservations,ReconnectSessionStore}.cs`; line 56 → all 4 files in `Platform/Networking/` root. `OnlineMatchService` split (W6-17) not done yet.
> - 3.2: line 198 → `Battle/EnemyAi/Strategy/…` (W6 12–15 not done; split names not live); line 200 → `Battle/Combat/Facades/IUnitCombatObserverFacade.cs`.
> - 3.3 `PlanetFactory` = `Composition/Entities/PlanetFactory.cs`. 3.5 audio jobs already in `Platform/Audio`. 3.6 scopes in `Composition/Scopes/Players/`.
> - 3.8: 37 reference notes confirmed (98 incl. TODOs/Review/Artifacts).
> - 4.1: ≈40 multi-type files; `GameData.cs`, `EntityMediator.cs` gone. 4.2: R6 item done; CO8 still 35 guards in 18 files.

## Needs the user (before W9 lands)

> [!done] Answered 2026-12-03 (user): 1 allow all 3 lookups (draft 1.6 as written); 2 `Orchestrator` = scene entry point confirmed, `RenderAuditOrchestrator` → rename `RenderAuditCaptureTool`; 3 `TutorialDirector` kept (agent's call, user delegated); 6 scripted path rewrite approved; 7 copy Q7 conditions into `Rules/BATTLE_PERFORMANCE_GUIDELINES` approved. **Still open: 4, 5, 8.**

1. **Lookup exception is not "one".** Production code has 3 lookups, not 1: `EntityMediator.cs:74` `GetComponentInParent<IViewEntity>` (the approved raycast exception), plus `TryGetComponent` in `CachedAssetService.cs:94` (component from a loaded prefab, by type) and `UiClickListener.cs:81–82` (global button click SFX). Draft 1.6 lists all three; choose: allow the two `TryGetComponent` sites as named exceptions, or schedule their removal.
2. **`Orchestrator` "one per app".** Only scene entry points carry the word (`MainMenuOrchestrator`, `BattleOrchestrator`). App flow is `GameFlow` (approved name). Editor has `RenderAuditOrchestrator`. Draft says "a scene's entry point"; confirm, and say whether `RenderAuditOrchestrator` (Editor tool) is exempt or renamed.
3. **`TutorialDirector`** exists and is not in the kept-names list (`SimulationDirector`, `SurvivalWaveDirector` are). Draft keeps it; confirm.
4. **Q8 implicit rules 2–6, 8–17** (extension-method style, no magic strings, game clock for timing, no nested classes, no speculative patterns, no empty catch, …) were derived from markers but never approved. Draft includes only the 4 decided conventions. Add any others?
5. **Optional decided rules not in the W9 list** (C4 plain data at boundaries, C7 reflection only in state-corruption tests, C12 merge only code that changes together, "test fake = second implementation", "picking contract follows its consumer"). Draft 1.11 offers them as 5 bullets; include or drop.
6. **37 other vault notes** still name legacy script paths (`Assets/Scripts/{Services,Entities,Components,BaseSystem,Utils}/…`), e.g. `GameDesign/Capture_And_Structures` 12, `GameDesign/Visibility` 9, `Architecture/SELECTION_SYSTEM` 8, `Rules/BATTLE_PERFORMANCE_GUIDELINES` 4. W9 names only 6. Proposal: one scripted path rewrite in W9 from `DependencyModules.txt` + S1 Moves (old folder → new folder), after W4 ends; type-level exceptions fixed by hand. Approve scope?
7. **Hot-path source of truth.** AGENTS should not link a plan note that moves to `Done/`. Proposal: copy Q7's binding conditions into `Rules/BATTLE_PERFORMANCE_GUIDELINES` (new `## Refactor conditions` section) and point AGENTS there.
8. **Plans to fold** (section 4): approve the dispositions (close two, narrow one), and decide method-level null guards (remove in W7, or only when a file is touched).

## 1 AGENTS.md drafts

### 1.0 Size

- Today 387 lines. Estimated after W9: ~425 (+38).
- Grows: new `Feature Tree and Module Rules` (+24), `Naming` (+10), `Change Safety` (+5), `Hot Paths` (+6), conventions (+5).
- Shrinks: `Project Placement Summary` (11 → 7), line 153 folded into `Naming` (−1), SOLID `Dependency Inversion` / `High Cohesion` / `Explicit Dependencies` replaced by shorter lines (−1), `Test Selection` table same row count with shorter cells (−0; `Ui` row 1 line instead of 18 paths).
- Cut candidates if a tighter file is wanted: optional block 1.11 (−5), `Change Safety` rename-hazard bullet (−1; the rename-safety tests enforce it).

### 1.1 New section — insert before line 143 `## Architecture: Pick the Shape by What the Code Is`

Namespace and sub-folder details: **confirm after W4** (Ui, Tutorial, Platform, Composition commits; `Platform/Scenes` and cheats home are H12/H11 defaults).

```md
## Feature Tree and Module Rules

`Assets/Scripts` is feature-first: one folder per feature, its files together. Sub-folders only for a large feature (`Data/`, `States/`, `Facades/`).

| Folder | Holds | Namespace |
|---|---|---|
| `Core/` | base types (`Model`, `Data`, `MonoComponent<T>`, `Controller<T>`), lifecycle, math, pooling, timing, layers | `EmpireAtWar.Core`; lifecycle keeps `EmpireAtWar.Lifecycle` |
| `Battle/<Feature>/` | `Entities/{Shared,Ships,Squadrons,SpaceStations,DefendPlatforms,MiningFacilities,Structures}`, `Players`, `Combat`, `Health`, `Navigation`, `Vision`, `Abilities`, `Orders`, `Economy`, `Map`, `Flow`, `EnemyAi` | one per feature (`EmpireAtWar.Battle.Combat`); entities `EmpireAtWar.Battle.Entities[.Ships]` |
| `Ui/{Base,Hud,Menu}/` | screens, widgets, tooltips, popups | per folder (`EmpireAtWar.Ui.Hud.Economy`) |
| `Tutorial/` | hints, guided tutorial, tutorial card | per folder (`EmpireAtWar.Tutorial.Hints`) |
| `Platform/<Area>/` | `Networking`, `Saves`, `Settings`, `Audio`, `Graphics`, `Input`, `Camera`, `Assets`, `Analytics`, `Diagnostics`, `Scenes` | per folder (`EmpireAtWar.Platform.Networking`) |
| `Composition/` | VContainer scopes, installers, registrations, entity factories | `EmpireAtWar.Composition` |

- Folder = module. `DependencyDirectionTests` reads compiled IL (method bodies included) against `Tests/Editor/Core/DependencyModules.txt`:
  - R1 `Core` names nothing outside `Core`.
  - R2 Only `Composition` names `Composition` types.
  - R3 `Battle` (except `Battle/EnemyAi`) names no `Ui`, `Tutorial`, `Battle/EnemyAi`, `Platform/Networking` or `Platform/Saves` type. Battle owns the interface; the outer module implements it (`IBattleStartGate`).
  - R4 `Platform` names no `Ui` type.
  - R5 Mirror only in `Platform/Networking`.
  - R6 Outside `Composition`, only MonoBehaviours and installers name VContainer types.
  - R7 `Model` subclasses name no `UnityEngine` type.
- Allowed: `Ui → Battle/Platform`, `Tutorial → Ui/Battle`, `Platform → Battle`, `Battle → Platform` (not Networking/Saves), anything → `Core`.
- `DependencyExceptions.txt` only shrinks. A change that needs a new line stops and asks the user. Standing exceptions: Combat ↔ Health damage vocabulary; `ControlGroupAssignmentFlow` → Ui popup; `FactionDefinition` → `FleetJobsData`; `HostedFactionLevel` readers.
- New file → its owner feature's folder and namespace; run `-TestName DependencyDirectionTests` with the feature's categories.
```

- Standing-exception list: **confirm after W5** (W5 end shrinks the list to the approved set; any other surviving line must be named here or removed).
- R6 today has 2 pure C# classes with `[Inject]` constructors (`ShipAbilityService.cs:55`, `EconomyModel.cs:30`) → **confirm after W5-i** that they are gone.

### 1.2 Replace line 153 and add a `Naming` section after line 155

Old (line 153):

> - Remaining non-UI `*View` classes (`MapLayoutView`) are legacy names; spawned effects use the `Vfx` suffix (`HarmonicBombVfx`): do not copy them; rename only when asked.

New (line 153):

```md
- Remaining non-UI `*View` classes (`MapLayoutView`, `HazardCloudView`) are legacy names: do not copy them; rename only when asked.
```

New section after line 155 (`- When two shapes fit, pick the one with fewer types.`):

```md
## Naming

- `Orchestrator` = a scene's entry point: `MainMenuOrchestrator`, `BattleOrchestrator`. Use the word for nothing else.
- No new `Director`, `Flow` or `Sequence` role names. Kept: `GameFlow`, `SimulationDirector`, `SurvivalWaveDirector`, `TutorialDirector`, `BattleStartupSequence`, `CinematicShotSequencer`, `ControlGroupAssignmentFlow`, `ShipDestroyFlow`, `SceneActivationFlow`.
- Facades: `I<Capability>Facade` + `<Capability>Facade` (`IDamageableFacade`, `HighlightFacade`). `Observer` = read-only (`IDamageObserverFacade`); `Replica` last for network hooks (`IDeathReplicaFacade`); `Save` for save hooks (`IUnitSaveFacade`).
  - No `Entity` prefix (except `IEntityTransformFacade`). No `Ship` prefix when another unit kind implements it (`IAbilityCasterFacade`).
  - The interface lives in the feature that owns the behaviour (`IDamageableFacade` → `Battle/Health`).
- Spawned effects: `<Effect>Vfx` (`HarmonicBombVfx`). Widgets inside a screen: `XView` (`ShipAbilityButtonView`). Screens: `XUi` + `XUiController`.
- AI classes keep the `Enemy` prefix.
```

- Facade placement bullet: **confirm after W5-a** (today all 64 interfaces sit in `Battle/Entities/Shared/Facades`).
- Open name items not to encode: H1 overlays, H2 `CinematicCameraPresenter`, H3–H6, H17 (`*System → *Service`) — held by the user.

### 1.3 Entity Components — fix stale line 178

Old:

> - The entity sees `IXComponent : IComponent`: commands plus events.

New (`IComponent` was deleted in W1, commit `440052540`):

```md
   - The entity sees `IXComponent` (no shared base interface): commands plus events.
```

### 1.4 SOLID and GRASP — replace lines 191–193

Old 191: `- **Dependency Inversion:** depend on interfaces such as …, not on concrete classes.`
Old 192: `- **High Cohesion:** Keep code belonging to one system, such as Inventory, together …`
Old 193: `- **Explicit Dependencies:** Use constructor injection for pure C# classes. … Avoid using GetComponent, …`

New:

```md
- **Interfaces:** add one at a feature boundary or when 2+ implementations exist (a test fake counts). Inside a feature, concrete classes are fine; a one-implementation interface there is a removal candidate, not a pattern to copy.
- **High Cohesion:** one feature = one folder + one namespace (**Feature Tree and Module Rules**).
- **Injection:** pure C# uses constructor injection and never names VContainer. `[Inject]` only on MonoBehaviours, as one `[Inject] private void Construct(...)`. Registrations live in installers and `Composition`. Unity references: `[SerializeField]`; lookups: **Explicit Component Binding**.
```

- Why: C6 (interface rule), C2 (`[Inject]` rule). The old line 191 told agents to always add interfaces; 454 interfaces exist, many one-implementation pairs.

### 1.5 Entity Communication — add after line 207

```md
- Raycast → entity: Selection resolves the hit collider with one `GetComponentInParent<IViewEntity>()` call. `IEntityLocator` takes ids and entities, never `Collider` or `RaycastHit`.
```

- **confirm after W5-a**: today the call sits in `Battle/Entities/Shared/EntityMediator.cs:74` and `IEntityLocator` still has the `Collider`/`RaycastHit` overloads. After W5-a: file path in Selection, overloads gone.

### 1.6 Unity Constraints — replace line 220 (Explicit Component Binding)

Old:

> - **Explicit Component Binding:** Avoid using `GetComponent`, `GetComponentsInChildren`, `GetComponentInParent`, `Find`, or `FindObjectOfType`. Use explicit `[SerializeField]` fields …

New:

```md
- **Explicit Component Binding:** no `GetComponent*`, `TryGetComponent`, `Find` or `FindObjectOfType`; use `[SerializeField]` fields or injection. Exceptions: the Selection raycast lookup (**Entity Communication**), `CachedAssetService` (component of a loaded prefab), `UiClickListener` (button click SFX).
- Only `BattleOrchestrator` writes `Time.timeScale`.
```

- Exceptions 2–3: **user** (item 1). `Time.timeScale` line: **confirm after W8-f** (4 writers today).

### 1.7 New sections — insert after `## Entity Communication` (before line 215)

```md
## Change Safety

- One commit is move/rename/delete only, or one behaviour change; never both. Move assets through Unity (`AssetDatabase.MoveAsset`) so `.meta` GUIDs stay; never rename serialized fields.
- Frozen (wire and saves): `*Message` full type names (Mirror ids hash `Type.FullName`), `UnitRequest.Id` strings, persisted enum ints, enum names used as save folders, replicated-state `Key` strings. Change them only with a protocol + app version bump or a save migration.
- A type rename also updates its load sites: UI prefab address (`CreateUi<T>()` loads by class name), class-name data assets, `[MovedFrom]` on `[SerializeReference]` settings, tool scripts and player-only `#else` code. Rename-safety tests: `UiLoadKeyAddressablesTests`, `ClassNameDataAssetAddressablesTests`, `MirrorMessageIdSnapshotTests`, `ShipAbilityCatalogSerializeReferenceTests` (`Core`).

## Hot Paths

- Jobs, Burst, native containers, struct-of-arrays layouts, batches and pools stay. Never replace them with managed objects, interfaces, events or per-entity calls.
- A move or rename keeps data layout, schedule site and call frequency. After moving a Burst type to a new namespace, recompile and ask the user for a Burst inspector check.
- No interface, observer or facade lookup on a batch or per-shot path (`TargetSelectionBatch` reads `WeaponComponent` arrays directly). Hot facades keep their registration position.
- Order-0 tick callbacks run in registration order: registration changes keep `BattleScopeTickOrderSnapshotTests` unchanged.
- Conditions per optimized unit: vault `Rules/BATTLE_PERFORMANCE_GUIDELINES` → `Refactor conditions`.
```

- `*Message` bullet: **confirm after W8-j** (namespaces change once with protocol 4 → 5 + app version bump; the frozen rule then reads "full type names").
- Last bullet: **user** (item 7). Until then point at `TODOs/Refactoring/Clean_Architecture_Review/Q7_CPU_Hot_Path_Protection`.
- Tick-order bullet: **confirm after W5-j** (Survival and Simulation snapshots added; name them if they are separate fixtures).

### 1.8 Project Placement Summary — replace lines 229–239

```md
## Project Placement Summary

Read vault `Architecture/PROJECT_ORGANIZATION` (`empire-vault` `read_note`) before creating, moving or reorganizing folders. At minimum:

- Assets are type-first: `Art`, `Audio`, `Prefabs`, `Scenes`, `Settings` (ScriptableObject data). `Assets/Scripts` is feature-first (**Feature Tree and Module Rules**).
- Major packages in `Assets/Plugins`; other vendor assets in `Assets/ThirdParty`; prototypes in `Assets/Sandbox`; `Assets/Resources` for bootstrap only.
```

- Removes the stale "preserving the `Components`, `Entities`, `Services` … separation" bullet and the retired "Obsidian MCP `vault_read`" wording. 11 → 7 lines.

### 1.9 C# File Organization — replace lines 261–263

```md
## C# File Organization and Conventions

- One top-level type per file, named after the type. No `*Contracts.cs` groups. Generic + non-generic pairs may share a file named after the non-generic type (`Controllers.cs`).
- Static methods: `private static` pure helpers are fine in instance classes. `public static` only for named constructors (`Create`, `From`, `Parse`, `ShipRoutePiece.Line`) and `internal` test hooks. The same helper body in 2+ classes → one shared static helper or extension method.
- Enums: one mapping per enum (the data catalog if one exists, else one `XLabels` / `XAssetKeys` class). Parallel enums use one explicit map, never offset arithmetic.
- Member order: consts → static readonly → `[SerializeField]` (Header groups kept) → injected readonly → mutable state → events → properties → constructor / `Construct` → lifecycle → public → private. A private helper may sit below its first caller. Apply to files you touch.
- Braces on every body, one-line `if`/`else`/loops included.
```

- Braces: **confirm after W0-e** (formatting commit still open; without it, mixed style remains until a file is touched).
- Generic-pair bullet: matches the Type_File_Split decision-gate default (section 4.1); **user** may drop it.

### 1.10 Test Selection — replace table lines 316–337

Paths after W4; categories unchanged. **confirm after W4** (Ui/Hud, Platform, Composition, cheats home H11, `Platform/Scenes` H12). Category checks done 2026-12-03 against fixtures: `HardPointOverlayPresenterTests`/`HealthOverlayAnchorTests` → `Health`; `CaptureSiteBuildUiTests` → `Capture`; `TeamColorViewPrefabTests`, `SettingsDataTests` → `Ui`; `CinematicCameraModelTests`, `ControlGroupInputTests` → `BattleInput`; `CheatPresenterTests` → `Abilities`; `SimulationGameplayTests` → `Simulation`; `TelemetryLogTests`, `BattlePerformanceCaptureReportTests` → `Core`.

```md
| Changed path | Categories |
|---|---|
| `Battle/Map` (except `Areas`, `Capture`, `CaptureSites`, `Zones`) | `Map`; plus `MapGeneration` (explicit) when map generation changes |
| `Battle/Navigation`, `Battle/Map/Areas`, `Battle/Map/SpawnFacingService` | `Navigation`; `NavigationExhaustive` only on explicit user request |
| `Battle/Combat`, `Battle/Entities/Shared` (`CombatModifiers`), `Core/Pooling` | `Combat` |
| `Battle/Health`, `Ui/Hud/UnitOverlays` | `Health` |
| `Battle/Entities/Ships`, `Battle/Entities/SpaceStations`, `Battle/Entities/DefendPlatforms`, `Editor/Ship` | `Ships` |
| `Battle/Entities/Squadrons`, `Battle/Entities/Shared/Markers`, `Editor/Squadron` | `Squadrons` |
| `Battle/Abilities`, cheats (`Platform/Diagnostics/Cheats`) | `Abilities` |
| `Battle/Map/Capture`, `Battle/Map/CaptureSites`, `Battle/Map/Zones`, `Ui/Hud/Map` (capture-site build screen), `Editor/CaptureSites` | `Capture` |
| `Battle/Economy`, `Battle/Entities/MiningFacilities`, `Battle/Entities/Structures`, `Ui/Hud/Economy` | `Economy` |
| `Battle/EnemyAi`, `Editor/AI` | `EnemyAi` |
| `Battle/Vision` | `Vision` |
| `Battle/Orders`, `Ui/Hud/Orders`, `Ui/Base/Navigation` (UI routes), `Platform/Input`, `Platform/Camera` | `BattleInput` |
| `Ui`, `Tutorial` (no `Tutorial` category until a fixture exists), `Platform/Settings`, `Platform/Graphics`, `Battle/Entities/Shared/Rendering` | `Ui` |
| `Platform/Audio` | `Audio` |
| `Platform/Networking` | `Networking` |
| `Battle/Flow`, `Battle/Players`, `Platform/Saves`, `Ui/Hud/Flow`, `Ui/Menu/Saves` | `GameFlow` |
| `Battle/Flow/Simulation`, `Editor/BattleSimulator` | `Simulation` |
| `Editor/Balance`, ship/squadron balance data in `Assets/Settings` | `Balance` |
| `Core`, `Composition`, `Battle/Entities/Shared`, `Platform/{Assets,Analytics,Diagnostics,Scenes}` | `Core` |
| Entity installers, lifetime scopes, unit factories, pooling of real unit prefabs, battle save/restore composition | `Composition` (`RealEntityCompositionTests`, ~60 s) |
```

- Also replace the `MapGeneration` path in numbered item 3 (line 341): `Battle/Map/Generation`, `Battle/Map/Hazards` — already final; no change.
- Removed paths: `Components/*`, `Entities/*`, `Services/*`, `Core/Pooling` kept. Old `Core` row's `Services/VContainer`, `Services/SceneContext`, `Services/Factory`, `Services/Timing` → `Composition`, `Core/Timing`.
- Moved rows: `Entities/Game`/`CoreGame` → `Battle/Flow`; `Entities/Saves` → `Ui/Menu/Saves`; `Services/Repository` → `Platform/Assets` (was in `GameFlow` and `Core`; kept in `Core` only — **user** may want `GameFlow` too).
- `Ui` row: `Ui` covers every `Ui/*` folder; a HUD folder also runs its feature category from the rows above (`Ui/Hud/Economy` → `Ui`, `Economy`).

### 1.11 Optional block (decided rules not in the W9 list) — **user** (item 5)

Insert under `## Entity Communication` and `## Test Maintenance With Every Change`:

```md
- Data that leaves the battle (save file, network message, telemetry, menu → battle setup) is plain data: primitives, enums, ids (`long` entity ids), Unity value types. No `IEntity`, model or component references.
- Merge two pieces of code only when they always change together; name the actor before merging.
- A picking contract belongs to its consumer (Selection), not to the type that draws the geometry.
- Tests: reflection into private state only for state-corruption safety tests (`Rules/RUNTIME_STATE_SAFETY`). Other tests use the public API; convert old reflection tests when their class is refactored.
- A test fake counts as a second implementation when deciding whether an interface may stay.
```

### 1.12 Lines reviewed, no change

- Entity Components steps 1–6 (except 178), UI MVP, Entity Communication (except the addition), Serialized Field Naming, Test Maintenance, Unity Test Safety, Jenkins, Unity CLI: no stale names found. `EntityFeatureBindings`, `EntityComponentLifecycle`, `ShipOrderRunner`, `EndGameUi` + `EndGameUiController`, `IGravityWellEmitterFacade`, `IShipNavigationService` all exist.

## 2 PROJECT_ORGANIZATION rewrite

→ [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W9 Prep - Project Organization]] (full replacement text + change list).

## 3 Stale notes — statements and corrections

### 3.1 [[Architecture/Multiplayer_Reconnect]]

| Line | Stale | Corrected text |
|---|---|---|
| 26 | `Protocol revision: OnlineMatchService.RECONNECT_PROTOCOL = 1` | `Protocol revision: OnlineMatchService.LOBBY_PROTOCOL_VERSION = 4` (no `RECONNECT_PROTOCOL` exists, 2026-12-03); both peers need the same value. **confirm after W8-j** (→ 5, with app version bump; Steam lobby discovery filters by `Application.version`, `SteamPlatform.cs:161`). |
| 55 | `Assets/Scripts/Services/Networking/Online/{OnlineMatchService,OnlineLobby,ReconnectReservations,ReconnectSessionStore}.cs` | `Assets/Scripts/Platform/Networking/{OnlineMatchService.cs, Lobby/OnlineLobby.cs, Reconnect/{ReconnectReservations,ReconnectSessionStore}.cs}` — **confirm after W4** (plan 17 sub-folders); after **W6** `OnlineMatchService` splits into `OnlineTransport`, `LobbyHost`, `LobbyClient`, `OnlineBattleLauncher`, `ReconnectHost`, `ReconnectClient` + facade → list the reconnect pair. |
| 56 | `Services/Networking/{HostBattleStartGate,HostUnitOrderSender,OnlineBattleLifetime,HostLeftBattleExit}.cs` | `Platform/Networking/Replication/HostBattleStartGate.cs`, `Platform/Networking/Events/HostUnitOrderSender.cs`, `Platform/Networking/{OnlineBattleLifetime,HostLeftBattleExit}.cs` — **confirm after W4**. |
| 57 | `Entities/MainMenu/Online/`, `Entities/Loading/`, `Services/SceneService/SceneService.cs` | `Ui/Menu/Online/`, `Ui/Menu/Loading/`, `Platform/Scenes/SceneService.cs` — **confirm after W4** (H12 default). |
| 5–7 | `verified: 2026-11-15` | Set to the W9 date; verification text: "paths and protocol constant re-read after the refactor; two-PC gates unchanged". |

- Still correct: line 35 (`SceneService` → `OnlineMatchService` cycle avoided via `OnlineRecoveryProgress`), all Rules/Values/Edge Cases (not re-traced; no refactor wave changes them).

### 3.2 [[Architecture/Enemy_AI_Objectives]]

| Line | Stale | Corrected text |
|---|---|---|
| 18 | "…isolated damage does not refresh the latch; hidden attackers supply no live target or updated position." | "…isolated damage does not refresh the latch. Exception (kept on purpose, commit `136268bb2`, user decision Q6-1 A 2026-12-02): while the AI's own station took damage in the last `DAMAGE_REVEAL_SECONDS = 5` s, every hostile unit attacking it enters team intel with live position, hull and shields, even when unseen. Cloaked units excluded. Allied AIs get it through team intel. Humans get a similar but shorter signal from the per-shot firing reveal." |
| new `## Known AI advantages` (after Rules) | — | "- AI reads friendly/hostile strength at every capture site and zone, and 'hostile units present', through fog (`EnemySiteObjectives`, `TeamAiPicture`, `EnemyDefenseSnapshotBuilder`, `EnemySiteConstructionController`). - AI reads the income of every hostile mine, hidden ones included (`EnemyZoneObjectiveCollector`), and learns when a remembered unseen mine dies (`EnemySquadronCommander`). - Kept on purpose (user, Q6-2 A): AI tuning used this knowledge. Changing it = AI behaviour change + retuning." |
| 198 | `Assets/Scripts/Services/Enemy/{EnemyStrategicContextBuilder,EnemyTaskForceExecutor,EnemyCaptureObjective}.cs` | `Assets/Scripts/Battle/EnemyAi/<concern>/…` — **confirm after W4** (EnemyAi concern sub-folders) and **after W6** (`EnemyStrategicContextBuilder` → 10 classes; `EnemyTaskForceExecutor` → `EnemyDefenseOrders`, `EnemyCaptureOrders`, `EnemyStrikeOrders`, `EnemyBodyCohesion`, `EnemyTaskForceCommander`). |
| 199 | `Entities/EnemyFaction/Models/EnemyStrategicDecisionModel.cs` | `Battle/EnemyAi/Models/EnemyStrategicDecisionModel.cs` (folder `Battle/EnemyAi/Models` exists on disk 2026-12-03) — **confirm after W4**. |
| 200 | `Entities/BaseEntity/EntityFacades/IUnitCombatObserverFacade.cs` | today `Battle/Entities/Shared/Facades/IUnitCombatObserverFacade.cs`; **after W5-a** `Battle/Combat/IUnitCombatObserverFacade.cs`. |

- Line numbers in Q6 (`EnemyStrategicContextBuilder.cs:3733`) have drifted (constant now at `:233`, use at `:3723`); the corrected text names symbols, not lines.
- `verified:` frontmatter → W9 date; verification: "fog exceptions re-read against source; behaviour unchanged".

### 3.3 [[Architecture/Map_Archetypes]]

| Line | Stale | Corrected text |
|---|---|---|
| 26 | `PlanetView.FitObstacle` | `PlanetComponent.FitObstacle` (`Battle/Map/Planets/PlanetComponent.cs:26`) |
| 39 | `PlanetFactory.Create clamps PlanetView.VisualTop` | `PlanetFactory.Create clamps PlanetComponent.VisualTop` (`PlanetFactory`: today `Services/Factory/PlanetFactory.cs`; **confirm after W4** Composition commit → `Composition/Entities/PlanetFactory.cs`) |
| 63 | `Assets/Scripts/Entities/Map/Generation/` | `Assets/Scripts/Battle/Map/Generation/` |

- Still correct: `MapDecorationView`, `MapLayoutView.fieldRoot` (renames held, H19), `Editor/MapArchetypePreviewBuilder.cs`, `Art/Textures/Ui/MapPreviews/`, `Tests/Editor/Map/MapArchetypeGenerationTests.cs`.

### 3.4 [[Architecture/Map_Generation]]

| Line | Stale | Corrected text |
|---|---|---|
| 76 | `Assets/Scripts/Entities/Map/Generation/` | `Assets/Scripts/Battle/Map/Generation/` |
| 77 | `Assets/Scripts/Entities/Map/{MapLayoutView,MapGenerationSettings,MapSizeSettings,ZoneSpot}.cs` | `Assets/Scripts/Battle/Map/{MapLayoutView,MapGenerationSettings,MapSizeSettings,ZoneSpot}.cs` |

- Still correct: line 17 (`MapFeatureRadii` now `Battle/Map/Generation/MapFeatureRadii.cs`), 78 (zone prefabs), 80 (both test files exist). No `PlanetView` mention in this note (S1 batch-4 report covered both map notes; only Archetypes has it).

### 3.5 [[Rules/UNITY_JOBS_AND_THREADING_RULES]]

Replace `## Existing project Jobs usage` (lines 95–98):

```md
## Existing project Jobs usage

- Reference pattern: `Battle/Combat/WeaponTargetSelectionJob.cs` (`[BurstCompile]`, `IJobParallelFor`). `TargetSelectionBatch` (owned by `CombatAttackCoordinator`) grows `Persistent` buffers with `NativeArrayBuffer.EnsureCapacity`, schedules and completes in the same frame, applies results with an owner generation check, and disposes in `Dispose()`. Non-finite input → `Result.RequiresSerialFallback` → serial path.
- `AttackDueJob` no longer exists.
- Job structs by feature (2026-12-03, 29 files): `Battle/Navigation` 11 (`NavMesh/*` 9, `Routes/ShipTangentRouteJob`, `Spacing/ShipSpacingJob`), `Battle/Vision` 7 (`Fog/*` 5, `Radar/*` 2), `Battle/Combat` 5, `Battle/Entities/Squadrons/Visuals` 2, `Battle/Entities/Shared/Markers/SquadronGroupingJob`, `Battle/Health/Visuals/ShieldSurfaceClipJob`, `Services/Audio` 2 (→ `Platform/Audio`, **confirm after W4**).
- Refactors keep every job, Burst path and native buffer (root `AGENTS.md` → Hot Paths).
```

- Line 56 `WeaponTargetSelectionJob.RequiresSerialFallback` → `WeaponTargetSelectionJob.Result.RequiresSerialFallback` (field of the result struct).
- Line 8 (`EmpireAtWar.Lifecycle`), line 35 owner examples, line 57 `ShipTangentRouteJob.Failure`, line 80 (`IOrderedDisposable`/`ILateDisposable`): still correct.
- Remove Q7's "stale rule note, not edited" remark in `Clean_Architecture_Review` once fixed.

### 3.6 [[TODOs/Refactoring/Faction_Scalability]]

| Line | Stale | Corrected text |
|---|---|---|
| 19 | "`ShipType` (21) / `SquadronType` (9) list all units of all factions." | "`ShipType` (81 values) / `SquadronType` (41 values, blocks 0/100/200/300 per faction) list all units of all factions (2026-12-03). Both in `Battle/Entities/Shared`; `FactionType` (4) in `Battle/Players`." |
| 20 | "Drift: `StealthCorvette` in enum only; `StarDestroyer1/2` not buyable." | "Drift (2026-10-05) out of date: `StealthCorvette` now has `StealthCorvetteShipData` + wreck data; no `StarDestroyer1/2` members exist. Re-check buyability before Phase 2." |
| 22, 29 | "Hardcoded `ShipType.Resolute` (one per player, fleet-command aura)…" / "Resolute → definition flags `uniquePerPlayer`, `fleetCommander`." | "`FleetCommandService` (the aura) was unregistered 2026-11-15 and deleted in W1 (commit `f611ca0a8`). No fleet-command aura exists in game; `CombatModifiers.SetFleetCommand` + 6 `FLEET_COMMAND_*` constants remain, test-only (kept by user). Per-player limit = `FactionData.MaxCount`. → `fleetCommander` flag has no consumer: drop it from the decision unless the aura returns (**user**)." |
| 47 | "Cross-faction lookups (`HeroUiController`, `ShipUiController`, tooltips, cheats) → `FactionCatalog`" | names still valid; folders → `Ui/Hud/Economy` (heroes), `Ui/Hud/ShipSelection` (**confirm after W4**). |
| 46 | "`FactionRoster` bound per player in `PlayerCoreInstaller` / `AiPlayerInstaller`" | "`FactionRoster` registered per player in `HumanPlayerScope` / `AiPlayerScope` (`Services/VContainer/Scopes/Players/`; → `Composition` after W4)." |
| 52 | "`SuperWeaponPresenter`/`CheatView` still loop all `SuperWeaponType`" | "`SuperWeaponUiController` (renamed W3) / `CheatView` …" (loop itself not re-checked). |
| 64 | "Fleet-command aura still Republic-only (`FleetCommandService.cs:54`)." | Delete; replace with "Fleet-command aura removed (dead code, W1)." |

- Add under `## Steps`: "Economy refactor waves C, D (plan 13) run with Phase 2, Phase 3. Refactor note: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves]] → `Blocked by other plans`."

### 3.7 [[Review/Refactoring/Hardpoint_Health_From_Hull_Plan]]

| Where | Stale | Corrected text |
|---|---|---|
| frontmatter | `created: "2026-10-29\r"` | `created: 2026-10-29` |
| Decision, Execution Decisions, TODO line 1 | `R = 1.15` | "`R = 1.15` at implementation; **live value `budgetRatio = 1.35`** since commit `1f862e888` (2026-11-13, `Assets/Settings/Data/HardPointHealthSettings.asset`). Worked examples below use 1.15 (historical)." |
| Decision "~13% of hardpoint HP still alive at death" | derived from 1.15 | "≈26% at `R = 1.35` (1 − 1/1.35)" — arithmetic, not measured. |
| Execution Decisions "Scope: ships only. Structures retain `EntityComponentData` flat health and `hardPointScale`." | superseded | "Ships: `budgetRatio` 1.35. Stations and defend platforms (`ShipClass.Structure`): `structureBudgetRatio` 2.0, commit `03fb50036` (2026-11-30), `HardPointHealthBudget.cs:48`. Mining facilities: not traced." |
| Verification Review "61/61 ships Σ/hull ≥ 1.15 (range 1.15–2.00)" | 1.15 data | keep as dated 2026-10-29 evidence; add "Not re-run at 1.35." |
| Files | `Components/Health/HealthModel.cs`, `Components/Health/HardPoints/HardPointModel.cs`, `Components/Health/Data/{HardPointHealth,IHealthData,ResearchHealthData}.cs`, `Components/ViewComponents/Health/HardPoint.cs`, `Entities/Ship/Data/ShipData.cs` | `Battle/Health/HealthModel.cs`, `Battle/Health/HardPoints/{HardPointModel,HardPointHealthBudget}.cs`, `Battle/Health/Data/{HardPointHealth,IHealthData,ResearchHealthData,HardPointHealthSettings}.cs`, `Battle/Health/Visuals/HardPoint.cs`, `Battle/Entities/Ships/Data/ShipData.cs`. Editor paths unchanged (verified on disk). |

- Plan stays in `Review/` (user skirmish/tuning gate open); corrections only.

### 3.8 Notes outside the W9 list with the same problem

- 37 reference notes name legacy script paths (user item 6). Largest: `GameDesign/Capture_And_Structures` 12, `GameDesign/Visibility` 9, `GameDesign/{Save_And_Load,Economy,Abilities_And_Superweapons}` 8, `Architecture/SELECTION_SYSTEM` 8, `GameDesign/{Production_And_Research,Modes_And_Victory,Commands_And_Controls,Combat}` 7, `Rules/WEAPON_EFFECTIVE_DPS_LIMITATIONS` 6.
- `Architecture/VCONTAINER_LIFECYCLE` (linked from PROJECT_ORGANIZATION): folder names `Services/VContainer/…` → `Composition/…` + `Core/Lifecycle` — not checked line by line.

## 4 Plans to fold or close

### 4.1 [[TODOs/Refactoring/Type_File_Split_And_Placement]]

- Done:
  - Step 3 (lane 2e, 2026-10-09): empty folders, loose files, `Components/Commands` removal.
  - CO7 fully done. `BaseSystem` folders gone (W2 → `Core`, `Ui/Base`); `Views.cs` gone; `IGameCommand` → `IGameFlow` (`Battle/Flow`).
  - W0-a dependency test now indexes every type per file, so a multi-type file no longer hides a module edge.
- Still open:
  - ≈44 production files with >1 top-level type (regex count 2026-12-03; was 77). Largest: `EnemyStrategicDecisionModel.cs` 4, `ShipNavigationService.cs` 4, `ISkirmishUiRoute.cs`, `EnemyUnitCommander.cs`, `EnemyProductionDecisionModel.cs`, `SelectionComponent.cs`, `MarqueeSelectionModel.cs`, `MapObstacleContactProvider.cs` 3 each; `EntityMediator.cs` (`IEntityLocator` + `EntityLocator`); `GameData.cs`, `MiniMapData.cs`, `SceneData.cs` (observer inside data).
  - Decision gate (split interface + implementation pairs) never answered. C6 makes many one-implementation interfaces removal candidates → split only pairs whose interface survives.
- Fold:
  - Files a later wave rewrites anyway → that wave: `GameData.cs` (W5-c deletes), `EnemyUnitCommander`, `ShipNavigationService` (blocked plan), the 4 big AI files (W6), `MiniMapData` (W6 split), `MarqueeSelectionModel`/`SelectionComponent` (W5-e).
  - The rest → new W7 step "split remaining multi-type files (move only, one commit per feature)". Rule from the plan kept: the serialized class keeps the original file/GUID.
- Disposition: **close as superseded** (status `done` is wrong: not all scope done). Record "superseded by Clean_Architecture_Refactor_Waves W5–W7; CO7 done 2026-10-09"; move to `Done/Refactoring/` with `status: superseded`? The lifecycle allows only the listed statuses → use `status: done` + an explicit "Superseded, not completed" line, or keep `todo` until W7 ends. **user** (item 8).

### 4.2 [[TODOs/Refactoring/Injection_And_Guard_Conventions]]

- Done:
  - CO5 (property/field injection): 0 `[Inject]` properties or fields left; every MonoBehaviour injects through `[Inject] private void Construct(...)` (Zenject → VContainer migration did option A). `ShipData.ShipType` / `SquadronData.SquadronType` `[Inject]` gone.
  - The rule itself is decided (C2) and goes into AGENTS (draft 1.4).
- Still open:
  - 2 pure C# classes carry `[Inject]` on a constructor (`ShipAbilityService.cs:55`, `EconomyModel.cs:30`; `EconomyModel` has a second ctor) → R6, already W5-i scope.
  - CO8: 35 method-level `throw new ArgumentNullException` in 18 production files (was 39). Largest: `FormationModel` 5, `EnemyAiScheduler` 4, `ShipNavigationService` 4, `EnemyUnitCommander` 3. 0 tests assert `ArgumentNullException`.
- Fold:
  - `[Inject]` ctor → W5-i (no change needed to the wave).
  - CO8 → option A: new W7 step "remove method-level null guards where the next line dereferences" (one commit; behaviour differs only on a null argument: `NullReferenceException` instead of `ArgumentNullException`). Option B: no step; AGENTS `Code Simplicity` already forbids routine guards → remove when a file is touched. **user** (item 8). Default B (fewer commits; `ShipNavigationService` is blocked by another plan).
- Disposition: **close** after the CO8 choice; record "CO5 done (VContainer migration); CO8 → W7 or on-touch".

### 4.3 [[TODOs/Refactoring/Project_Organization_Followup]]

- Done by W9: step 1 (guide update) = the PROJECT_ORGANIZATION rewrite in the companion note (documents `Core` instead of BaseSystem/Utils, removes the MVP split, adds `Art/Fonts`, `Audio/Voices`, mixer, Texture3D, scene lighting rules).
- Re-checked 2026-12-03 (asset findings, not refactor scope):
  - Still misplaced: `Art/Models/RepublicShips/Venator/Materials` 3 materials; `Art/Models/SpaceStations/SpaceStationModular/Materials` 6; `Art/Models/RepublicShips/Vwing/Textures` 4 images (was 7); `Scenes/Planets/{Corusant,Kamino}/New Lighting Settings.lighting`; `Settings/AssetMappingData.asset`, `Settings/UnitOrderSettings.asset` at `Settings` root.
  - Changed: `Art/Models/SeparatistShip` now holds a `republic assault ship` folder (not only `Thumbs.db`); `Settings/Data/Balance/Presets` no longer present; `Resources` = `ProjectContext.prefab` + `DOTweenSettings.asset` only.
  - New: 6 tracked `Assets/TestResults_2026112*_*.xml` / `_20261201_*.xml` (+ `.meta`) in the `Assets` root (test runner output).
- Fold: nothing into the code waves (these are asset moves; waves move code only).
- Disposition: **keep active, narrowed** to steps 2–7 (asset manifest, moves, hygiene). Mark step 1 done with a link to the W9 rewrite; add the `TestResults_*.xml` item to step 5. `status: todo`.

## 5 Confirm-after list

| Wave | Items in these drafts |
|---|---|
| W0-e | braces rule wording (1.9) |
| W4 | namespaces of `Core`, `Ui`, `Tutorial`, `Platform`, `Composition`; Ui/Hud 11 folders; cheats home (H11 → `Platform/Diagnostics/Cheats`); `Platform/Scenes` (H12); category table (1.10); Multiplayer and Enemy AI file paths; `PlanetFactory` home; PROJECT_ORGANIZATION tree |
| W5-a | facade placement bullet; raycast lookup file; `IEntityLocator` overloads; `IUnitCombatObserverFacade` path |
| W5-i | R6 `[Inject]` constructors gone |
| W5-j | tick-order snapshot fixture names |
| W5 end | standing dependency exceptions list |
| W6 | `OnlineMatchService` split names; Enemy AI split file names |
| W8-f | `Time.timeScale` single writer |
| W8-j | `*Message` frozen rule wording; protocol 4 → 5 in Multiplayer note |
