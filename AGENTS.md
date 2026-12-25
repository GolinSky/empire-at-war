# Shared AI Agent Instructions

These instructions apply to every AI coding agent working in this repository, including Codex, Claude, Gemini, and Antigravity agents.

## Final Response

- End each task with a short, plain-language summary of what was done so the user can review it quickly. Include verification results or blockers only when relevant.

## Authority and Configuration Ownership

Apply project guidance in this order:

1. The active user request and system/developer instructions.
2. `AGENTS.md` for repository-wide policy and routing.
3. Live source, serialized assets, and current tool output.
4. Advisory vault notes and generated local artifacts.

- `.codex/config.toml` is the canonical Codex MCP and multi-agent defaults file.
- `.codex/agents-disabled/` stores inactive project-specific subagent roles. Built-in generic agents remain available.
- `.agents/mcp_config.json`, `.antigravity/mcp_config.json`, and `.gemini/mcp_config.json` mirror local MCP access for their respective agents.
- `graphify-out/` is generated local state and is never authoritative documentation.
- Codex reads this file directly; `CLAUDE.md` (Claude) and `GEMINI.md` (Gemini/Antigravity) import it with `@AGENTS.md`. Put shared policy here, not in those wrappers.

## Engineering Guidance Routing

- Before asset imports or Addressables changes, read `AssetPipeline/Guides/ADDRESSABLES_BUNDLE_GUIDE` through `empire-vault`.
- Before rendering, VFX, quality or profiling changes, read `Rules/BATTLE_PERFORMANCE_GUIDELINES` through `empire-vault`.
- Before adding, fixing or tuning unit emission (light overlay materials, hull `_EmissionMap`/`_EmissionColor`, light textures), read `AssetPipeline/Guides/UNIT_LIGHT_BRIGHTNESS` through `empire-vault`; tools in `Tools/ShipLights`.
- Before writing or changing tests, read `Rules/TEST_GUIDELINES` through `empire-vault`.
- Before writing or reviewing C#, read `Rules/CODE_RULES` through `empire-vault`.
- Before tuning or changing enemy AI behaviour (`Battle/EnemyAi`, AI data in `Assets/Settings/Data/AI`), read `Rules/ENEMY_AI_CHANGE_RULES` through `empire-vault`.
- Verify relevant guidance against live source, serialized assets and current output before applying it. Notes preserve dated evidence and scoped exceptions; the authority order above still applies.
- Attention flags and discovery: read `Rules/NOTE_FLAGS` and `Rules/DOCUMENTATION_ORGANIZATION`. Use vault `manage_tags` for tag changes; discover literal flags with `search_notes` and `searchFrontmatter: true`, then inspect actual tags.

## Penpot Project Scope

- Penpot work for this repository is restricted to the default project in the `EmpireAtWar` workspace. The verified workspace/project IDs and link are recorded in `Tools/Penpot/README.md` under `Allowed project`.
- Before reading or changing designs, verify that the connected file belongs to that exact workspace and project. Names, the default selection, and a working MCP token do not establish project membership.
- Match `penpot.currentFile.id` to the verified file before each mutation; reverify membership when the connected file changes. The Plugin API's current file name and ID alone do not identify its parent project.
- If the connection is missing, mismatched, or unverifiable, stop design operations and request a file from the allowed project. Never fall back to another project or workspace.
- Work in another Penpot project requires an explicit user instruction changing this scope.

## Obsidian Configuration Protection

- Never edit, rotate, redact, regenerate, untrack, ignore, delete, or otherwise change Obsidian configuration, credentials, certificates, ports, plugin state, or MCP authentication unless the user explicitly requests an Obsidian configuration change in the active request.
- Audits, reviews, documentation cleanup, MCP work, and general optimization requests do not grant permission to change Obsidian configuration. Report findings and wait for an explicit request.
- The local vault MCP server is `empire-vault`, backed by `EmpireAtWarDocumentation` over stdio. Do not start Obsidian or use the retired bearer-token REST bridge.

## Obsidian Writing Flow

Write Obsidian `.md` notes as engineering reference sheets: fast scanning, high information density, concise working knowledge.

### Content and Structure

- Prefer facts, decisions, rules, constraints, values, commands, paths, APIs, code, examples, edge cases, and TODOs.
- Remove introductions, conclusions, motivational text, filler, obvious statements, repeated explanations, unnecessary background, and long prose.
- Use a `# Topic` title. Include only useful sections: `Goal`, `Rules`, `Decision`, `Implementation`, `Important Values`, `Edge Cases`, `Files`, and `TODO`.
- Keep goals to 1–3 bullets; target 3–8 bullets per section and 1–2 lines per bullet. Split large sections. Usually limit heading depth to `###`.

### Writing Rules

- Use short sentences and one fact per bullet. Prefer bullets over paragraphs.
- Use concrete values with units, limits, current/target values, and costs where known. Preserve useful numbers; never replace them with vague warnings or invent missing values.
- Preserve exact filenames, class names, APIs, commands, and paths. Use inline code for identifiers.
- Prefer code examples over explanations of code. Add only necessary lifecycle, usage, or constraint context.
- Use `X → Y` for simple relationships, event chains, and edge-case outcomes.
- Use numbered steps for procedures.
- Show decisions explicitly: chosen option, `Why`, and `Avoid`. Separate facts/rules from reasons and solutions.

### Editing and Compression Pass

1. Preserve useful facts, important numbers, constraints, code, APIs, and file names.
2. Remove duplicate prose and compress long explanations.
3. Add missing edge cases supported by the source or verified behavior.
4. Ask of every sentence: “Does this contain information I may need later?” Delete it if not.
5. Convert paragraphs → bullets, sentences → values, explanations → code, and simple relationships → `A → B` where clearer.
6. Check for repetition and missing important numbers, filenames, classes, or APIs.
7. Keep short notes short; do not expand them into long documents.

When detailed research is necessary, separate it:

- `Topic.md` — concise working knowledge; keep it easy to scan.
- `Topic - Research.md` — detailed explanations and sources.

## Obsidian Plan Lifecycle

Plan maintenance is part of the task. When creating, executing, or completing a vault plan, update its note and backlog entry through `empire-vault` before the final response; do not wait for a separate cleanup request.

### Categories and Locations

- Use one primary category: `Features`, `Bugs`, `Refactoring`, `Optimization`, `Tooling`, or `Documentation`. Choose by the plan's main outcome; preserve its filename.
- Active plans live in `TODOs/<Category>/`; plans waiting only for user acceptance live in `Review/<Category>/`; completed plans live in `Done/<Category>/`. Example: `TODOs/Bugs/Ship_Order_Fix.md` → `Review/Bugs/Ship_Order_Fix.md` → `Done/Bugs/Ship_Order_Fix.md`.
- Keep `<Topic> - Research.md` and any plan-specific supporting notes beside their plan. Leave shared reference notes in their existing locations.
- `TODOs/TODOs.md` remains the backlog index. Group active entries by category under `Active Tasks`; group review entries by category under `Awaiting Review`; group completed entries by category under `Done`. Active sections contain only unfinished work.

### Working Flow

1. Read the plan, its research companion, and its backlog entry before implementation. Verify recorded progress against live source; vault snapshots and checked boxes alone do not prove completion.
2. When creating or touching a plan, categorize it and place it in the matching active or completed folder. Use frontmatter `category` matching the folder and `status`: `todo`, `in-progress`, `blocked`, `review`, or `done`; preserve unrelated metadata.
3. During work, check off completed steps and record remaining work, blockers, and relevant verification evidence. Keep partially completed or unverified plans active; do not mark an entire plan done because one phase is finished.
4. Mark a plan `done` only when all agreed scope is complete and applicable verification is satisfied. Record `completed` as `YYYY-MM-DD` using the user's local date, plus a concise outcome and verification result. Never claim unrun tests passed.
   - **Review state.** When the code is complete and source-verified, the related tests ran and passed, no known bug remains, and only user acceptance is left (in-game, listening, visual approval), move the plan and companions to `Review/<Category>/` with `status: review` and `acceptance: pending-user`. Move its backlog entry to `Awaiting Review`, and add one line per open gate to `TODOs/User_Acceptance_Queue.md` linking the plan.
   - A failed related test or a known bug → the plan stays active in `TODOs/`.
   - A plan with unimplemented scope (missing ability, phase, asset or decision) stays active regardless of acceptance state.
   - When the user confirms a gate, remove its queue line. When no lines for that plan remain, set `status: done`, `acceptance: passed` and `completed`, then move it to `Done/<Category>/` and its entry to `Done`.
5. Before closure, extract or update reusable rules, known issues and verified solutions in canonical guidance; record destination links or an explicit “no reusable guidance” reason in the plan. A verified result may be extracted from an active plan; leave pending work with its owner. Before the final response, move the completed plan and its companions to `Done/<Category>/` using the vault MCP move tool. Move the entire backlog entry, including nested details, from the active section to `Done`; retain its checked checkbox and update its plan/research links. Do not leave an active duplicate or delete the completed record.
6. Search for links to moved paths and repair affected backlog, dashboard, and note links; do not assume a move rewrites links automatically. Read back the moved notes and index, confirm the old paths are absent, and verify affected links resolve.

### Edge Cases

- If work is reopened, move the plan and companions back to `TODOs/<Category>/`, restore an unchecked active backlog entry, update status, and remove the current `completed` field; preserve useful completion history in the note.
- A failed acceptance gate → move the plan from `Review/` back to `TODOs/`, or open a `Bugs` plan when the defect is narrow; remove the queue line and link the follow-up.
- Cancelled or superseded work is not completed work. Record that disposition explicitly and remove it from active tasks without claiming success.
- If completion is uncertain, keep the plan active and record what must be verified. Only reconcile plans related to the current task unless the user requests a broader backlog cleanup.
- If a vault write or move fails, report the exact unfinished maintenance in the final response. Never claim the plan was archived when only its checkbox or status changed.

## Unity Tooling

- Use Unity's official `unity` CLI command; do not call `unity-cli` or `unity-mcp-cli`.
- Use direct `unity` commands for project, Editor, build, package, and diagnostic operations.
- For interactive Editor automation through MCP, use the official Unity CLI bridge (`unity mcp`) backed by `com.unity.pipeline`; do not use the legacy Coplay/mcp-for-unity server.

## Diagrams

- Draw a UML diagram when explaining existing structure or proposing a change across 3+ types; skip it for one-class edits.
- `unity command diagram_generate --paths "<folder or .cs>[,…]" --name <name> --open rider|editor|browser|none` → class diagram from code. Narrow `--paths` when `typeCount` exceeds ~40.
- `unity command diagram_render --puml <file> --open …` → renders any agent-written `.puml`. `unity command diagram_open --name <name> --target …` → reopens one.
- Output: `Logs/Diagrams/<name>/<name>.puml|svg|png` (gitignored). Renderer: local `Tools/PlantUml` jar only; never send diagram text to the public PlantUML server.
- Proposed changes: mark `<<new>> #palegreen`, `<<changed>> #orange`, `<<removed>> #lightgray`. Read the PNG before showing it. Details: vault `Tooling/Diagrams`.

## Code Navigation: Serena

- Serena MCP is configured only for this repository in `.codex/config.toml`. Never install or register Serena in user/global Codex configuration.
- Use Serena for live C# symbol work: symbol/file overviews, definitions, callers and references, implementations, diagnostics, symbol-aware renames, and surgical symbol-body edits.
- Use built-in search/read/patch tools for non-code files, exact text searches, and small line-oriented edits. Use Unity tooling, not Serena, for scenes, prefabs, assets, Editor state, imports, serialization, and play/build operations.
- Serena uses one shared HTTP backend at `http://127.0.0.1:9122/mcp` for this exact checkout. `Tools/Serena/Start-Serena.ps1` starts it idempotently and activates `empire-at-war`; setup installs a per-user sign-in shortcut. If unavailable, run that launcher and inspect `.serena/service/` logs. Never switch the shared backend to another project or worktree; use a separate backend and endpoint for another checkout. See `Tools/Serena/README.md`.
- Do not run Serena onboarding or write Serena memories automatically. `AGENTS.md` is the source of durable agent instructions; use Serena memories only when the user explicitly requests them.

## C# Editing Workflow

- Edit and rename C# through Serena symbol tools: `replace_symbol_body`, `insert_before_symbol`, `insert_after_symbol`, `rename_symbol`, `safe_delete_symbol`. Use the built-in Edit tool only for small edits not tied to one symbol (`using` lines, attributes, comments).
- Never write ad-hoc Python, sed, awk or PowerShell rewrites of `.cs` files. One exception: bulk mechanical moves (folder moves, namespaces, `using` lines, qualified names) run through `Tools/Refactor/feature_move.py <spec>`.
  - Spec in `Tools/Refactor/specs/` → `--dry-run` and read the move/edit list → one real run → one `unity recompile --json`. `Tools/Refactor/run_specs.sh <spec>...` chains move → recompile → commit.
  - The same pass rewrites qualified names in `.txt`, `.md`, `.py` and `.ps1` under `Assets/Scripts` and `Tools`, and in `#else` branches.
  - After the run, check `git status` for half-moved folders (W4 steps 3, 15 and 16 needed fix-ups).
  - Symbol renames stay with Serena `rename_symbol`. The language server skips inactive `#if`/`#else` code and non-C# files: grep the old name there and fix by hand.
- Serena's C# server reloads a `.csproj` within seconds of Unity regenerating it (patched adapter, see `Tools/Serena/README.md`). New or moved `.cs` files become visible only after Unity imports them: add, move or delete files through Unity, then `unity recompile --json`, before a rename or reference search.
- Rename or references still miss a file → call `restart_language_server` (~2 min load); if the tool is missing, run `Tools/Serena/Stop-Serena.ps1` then `Tools/Serena/Start-Serena.ps1`.
- After a rename, compare its change count with a grep for the old name. Mismatch → fix the missed references and report it.
- After every C# edit: `unity recompile --json` (waits; returns `errors` with file/line), then `unity command console get --level error`. The console buffer can keep entries from an earlier compile; the recompile result is the truth.
- Never hand-edit `.meta`, `.unity` (scene) or `.prefab` files. Use Unity CLI `asset`, `prefab` and `scene` commands, or `PrefabUtility` / `EditorSceneManager` through `unity command script run`. Delete or move assets with `unity command asset delete|move` so `.meta` files follow.

## Code Navigation and Custom Roles

- Use Serena MCP for live C# symbol work: exact references, renames and edits.
- Use Graphify MCP (`mcp__graphify__*`, read-only) to orient, find subsystems, estimate impact (`affected`) and trace what connects A to B. Confirm with Serena `find_referencing_symbols` before any edit or rename; never treat the graph as proof that a reference is absent.
- The graph updates itself: a hidden per-user task runs stock `graphify watch` (~35 s after saves settle) and git hooks rebuild after commit, checkout, merge and rebase. Never run `graphify update`, restart the MCP server or add another watcher; `graph_stats` shows the build commit. Setup and recovery: `Tools/Graphify/README.md`.
- Project-specific custom subagent roles are disabled.


## Feature Tree and Module Rules

`Assets/Scripts` is feature-first: one folder per feature, its files together. Sub-folders only for a large feature (`Data/`, `States/`, `Facades/`, `Saves/`).

| Folder | Holds | Namespace |
|---|---|---|
| `Core/` | base types (`Model`, `Data`, `MonoComponent<T>`, `Controller<T>`), lifecycle, math, pooling, timing, layers | `EmpireAtWar.Core`; `Core/Lifecycle` = `EmpireAtWar.Lifecycle` |
| `Battle/<Feature>/` | `Entities/{Shared,Ships,Squadrons,SpaceStations,DefendPlatforms,MiningFacilities,Structures}`, `Players`, `Combat`, `Health`, `Navigation`, `Vision`, `Abilities`, `Orders`, `Economy`, `Map`, `Flow`, `EnemyAi` | one per feature (`EmpireAtWar.Battle.Combat`); entities `EmpireAtWar.Battle.Entities[.Ships]` |
| `Ui/{Base,Hud,Menu}/` | screens, widgets, tooltips, popups | per folder (`EmpireAtWar.Ui.Hud.Economy`); `Ui/Base/Navigation` = `EmpireAtWar.Ui.Navigation` |
| `Tutorial/` | `Hints`, `Guided`, `Card` | per folder (`EmpireAtWar.Tutorial.Hints`) |
| `Platform/<Area>/` | `Networking`, `Saves`, `Settings`, `Audio`, `Graphics`, `Input`, `Camera`, `Assets`, `Analytics`, `Diagnostics`, `Scenes` | per area (`EmpireAtWar.Platform.Networking`); messages `.Networking.Messages`, `.Networking.Online.Messages` |
| `Composition/` | VContainer scopes, installers, registrations, entity factories | `EmpireAtWar.Composition`; `Composition/Lifecycle` = `EmpireAtWar.Lifecycle` |

- Folder = module. `DependencyDirectionTests` reads compiled IL (method bodies included) against `Tests/Editor/Core/DependencyModules.txt`:
  - R1 `Core` names nothing outside `Core`.
  - R2 Only `Composition` names `Composition` types.
  - R3 `Battle` (except `Battle/EnemyAi`) names no `Ui`, `Tutorial`, `Battle/EnemyAi`, `Platform/Networking` or `Platform/Saves` type. Battle owns the interface; the outer module implements it (`IBattleStartGate`).
  - R4 `Platform` names no `Ui` type.
  - R5 Mirror only in `Platform/Networking`.
  - R6 Outside `Composition`, only MonoBehaviours and installers name VContainer types.
  - R7 `Model` subclasses name no `UnityEngine` type.
  - R8 Only `Assets/Game` names `Game` types.
- Assemblies: `Assets/Scripts` = `RtsCore` (reusable RTS code; cannot reference the game), `Assets/Scripts/Editor` = `RtsCore.Editor`, `Assets/Game` = `EmpireAtWar.Game` (+ `Assets/Game/Editor` = `EmpireAtWar.Game.Editor`), `Assets/Scripts/Tests/Editor` = `EmpireAtWar.Tests`. A new vendor reference is added to the asmdef that uses it.
- `Assets/Game/` (namespace `EmpireAtWar.Game.*`) holds code only Empire at War needs: unit, faction and planet id constants (`Known*`), old-save fixes (`ISaveMigrationStep`), dev battles, ALO import. Package code reaches it only through `GameInstaller` (`Composition`); this game's values live in data (`GameDefaultsData`, `GameFeaturesData`), never in `Assets/Scripts` code.
- Allowed: `Ui → Battle/Platform`, `Tutorial → Ui/Battle`, `Platform → Battle`, `Battle → Platform` (not Networking/Saves), anything → `Core`.
- `Tests/Editor/Core/DependencyExceptions.txt` only shrinks. A change that needs a new line stops and asks the user. Standing exceptions (`standing` in the line): `ControlGroupAssignmentFlow` → Ui popup and notifications; `FactionDefinition` → `FleetJobsData`.
- New file → its owner feature's folder and namespace; run `-TestName DependencyDirectionTests` with the feature's categories.

## Architecture: Pick the Shape by What the Code Is

| Code | Shape | Reference |
|---|---|---|
| Part of one unit: movement, radar, health, weapons, cloak, unit visuals | Entity component | `ShipMoveComponent`, `CloakComponent` |
| Screen, panel or HUD the player reads or clicks | UI MVP | `EndGameUi` + `EndGameUiController` |
| Battle-wide logic shared by many entities | Service: plain class behind an interface | `IShipNavigationService` |
| One entity's API for other entities and abilities | Entity facade | `IGravityWellEmitterFacade` |

- MVP is for UI only. Never split an entity component, hardpoint, service or effect into Model/View/Presenter, and never give one a `View`, `Presenter` or `Controller` name.
- A map object follows the same shape: plain C# object + component (`CaptureSite` + `CaptureSiteComponent`, `ReinforcementZone` + `ReinforcementZoneComponent`).
- When two shapes fit, pick the one with fewer types.

## Code Rules

Summary. Reasons, examples and open sites: vault `Rules/CODE_RULES` (read before writing or reviewing C#).

- **Names state the role** in the game, not the pattern. `Orchestrator` = a scene's entry point only. `*System` = scene MonoBehaviour that owns many scene objects of one kind (`CaptureSitesSystem`, `FogOfWarSystem`); `*Service` = plain C# class behind an interface. No new `Manager`, `Helper`, `Director`, `Flow` or `Sequence` names. Facades `I<Capability>Facade`; effects `<Effect>Vfx`; screens `XUi` + `XUiController`; AI classes keep `Enemy`.
- **No magic strings:** keys, mixer parameters, shader properties and addresses are one `const` or `static readonly`, declared once.
- **Load by type:** no bare `GameObject` contracts and no runtime-built screens or widgets. Prefabs through `LoadComponent<T>` / `BeginPreloadComponent<T>`; spawn with `Instantiate<T>`.
- **Composition roots register;** creating runtime objects there is a justified exception, not the default.
- **Unity message methods** (`Awake`, `OnEnable`, `OnDestroy`, …) only set up and tear down the Unity object: no `async`, loading, flow or rules. Logic lives in plain C# (`IInitializable`, `ITickable`).
- **Gameplay timers read `BattleClock`;** `Time.time` only for visuals, audio, shader sync, telemetry and frame budgets.
- **`catch`** names a specific exception and states why ignoring it is safe; no empty `catch`.
- **Order:** prefer contracts that need none; otherwise declare it with `[LifecycleOrder]` + a `LifecycleOrders` constant. Never rely on registration order silently.
- **No speculative patterns:** a pattern, hook or interface needs a current caller.
- **The consumer owns the interface,** with only the members it needs (`ISelectableMarkers` → `Battle/Orders/Selection`).
- **Same actor → same feature folder; classes stay separate** (CCP). Never merge look-alikes that serve different actors.
- **Plain data leaves the battle:** saves, network messages, telemetry and menu → battle setup carry primitives, enums, `long` ids and Unity value types; never `IEntity`, models or components.
- **Growing content lives in data,** not enums, for new code.
- One top-level type per file; a generic and a non-generic type with the same name may share the file named after the non-generic type (`Controllers.cs`, `UnitRequest.cs`). Statics, enum maps, member order and braces: `Rules/CODE_RULES` → `Conventions`.

## UI: Model-View-Presenter

- **View:** `XUi : BaseUi` (`MonoBehaviour`). Renders state and forwards input to its presenter interface. No rules or flow.
- **Presenter:** `XUiController : UiController` (plain C#). Creates the view with `CreateUi<XUi>()`, handles user actions, owns show/hide and lifecycle. The view calls it through `IXPresenter` (`EndGameUi` → `IEndGamePresenter`).
- **Model:** pure C# with no `UnityEngine` types, only when the screen owns state or rules. Siblings read it through `IXModelObserver`.
- The view subscribes to the model observer; the presenter subscribes only when the reaction goes beyond the view.
- A static screen with no state is `XUi` + `XUiController` only.

## Entity Components

Reference: `ShipMoveComponent` + `ShipMoveModel` + `IShipMoveData`. Small: `RadarComponent`. No model: `CloakComponent`.

Flow: **Data → Model → Component → Entity (mediator)**.

1. **Data:** a read-only `IXData` interface with only the values this component needs. The entity's data asset implements it: `ShipData` for ships, `EntityComponentData` for stations, mining facilities and platforms. The installer exposes it: `builder.RegisterInstance(Data).As<IShipData, IShipMoveData, IRadarData>()`.
2. **Model:** `XModel : Model`, pure C#, no `UnityEngine` types. Constructor-injected (`IXData`, `CombatModifiers`, `PlayerId`). Owns the component's state and rules and exposes `IXModelObserver` for read-only access.
   - No model when the state already lives elsewhere: read it, do not mirror it. `CloakComponent` reads `CombatModifiers.IsCloaked`.
3. **Component:** one `MonoBehaviour`: `MonoComponent<XModel>`, or `MonoBehaviour, IMonoComponent` without a model. It owns `[SerializeField]` scene references and the Unity work (transforms, renderers, particles).
   - `[Inject] private void Construct(...)` only assigns dependencies and calls `SetModel(model)`.
   - `Initialize()` subscribes and registers. `Tick()` only for per-frame work.
   - `Release()` unsubscribes, unregisters and restores visuals, because views are reused. Guard it with `_isReleased` so a second call does nothing.
   - The entity sees `IXComponent` (no shared base interface): commands plus events.
4. **Registration:** give the component its own `EntityBindings` field (an array if there are several). The entity installer (`ShipInstaller`, `SpaceStationInstaller`, `MiningFacilityInstaller`) registers the model, then the component with `EntityFeatureBindings.RegisterComponent` or a shared `EntityFeatureBindings.RegisterX` helper.
   - Register optional features conditionally: `Data.Abilities.Contains(ShipAbilityId.Cloak)`, `LocalPlayer.IsFriendly(Owner)`.
   - `EntityBindings.Injectables` injects every entry for every viewer. Use it for always-present pieces (hardpoints, render state), never for an optional feature.
5. **Entity (mediator):** `Ship`, `SpaceStation` and `MiningFacility` connect their components, following **Entity Communication** below.
   - Inject the `IXComponent` interfaces in `Construct`.
   - Subscribe in `Initialize`: `_shipMoveComponent.HyperSpaceCompleted += _audioShipComponent.PlayHyperSpace;`.
   - Unsubscribe in `Release`, then release every component through `EntityComponentLifecycle`.
6. **From outside:** abilities and other entities reach the unit through facades or shared models, never through the component. `CloakAbility` sets `CombatModifiers`; `CloakComponent` reacts to `CombatModifiers.Changed`.

### Every Hardpoint Is a Target

- Every `HardPoint` on a unit prefab (weapons, point defense, engines, shields, hangars, tractor beams, everything) is listed in `HealthComponent.ShipUnits` and `EntityBindings.Injectables`, so it can be targeted and destroyed.
- Forbidden: hardpoints left out of health, indestructible hangars, flags or recipe fields that opt a hardpoint out of health. No exceptions, including on user import notes that ask for one; ask the user instead.
- A ship with no hangar bays has no `HangarComponent`; a carrier's hangar has a Hangar hardpoint.
- New health targets go at the end of `ShipUnits` (damage is routed by index), then rerun `ShipEngineGlowSetup.Apply` when an engine is added.
- Guard: `ShipPrefabCharacterizationTests.EveryUnitPrefab_EveryHardPointIsAHealthUnit` (`Ships`).

##  SOLID and GRASP Standards

- **Single Responsibility:** one reason to change per class. UI follows **UI: Model-View-Presenter**; units follow **Entity Components**.
- **Interfaces:** add one at a feature boundary or when 2+ implementations exist. A test fake counts only when the real class cannot run in an EditMode test (Unity scene objects, files, network, Steam, wall-clock time). Inside a feature, concrete classes are fine; a one-implementation interface there is a removal candidate, not a pattern to copy.
- **High Cohesion:** one feature = one folder + one namespace (**Feature Tree and Module Rules**).
- **Injection:** pure C# uses constructor injection and never names VContainer. `[Inject]` only on MonoBehaviours, as one `[Inject] private void Construct(...)`. Registrations live in installers and `Composition`. Unity references: `[SerializeField]`; lookups: **Explicit Component Binding**.
- Avoid god objects and oversized manager classes. Prefer focused services and ScriptableObjects for global configuration or shared data.
- If a class exceeds 200 lines, evaluate and suggest a focused refactor; do not refactor outside the requested scope without approval.

##  Preferred Design Patterns

Use patterns only when their complexity is justified:

- **Strategy:** Interchangeable behavior, such as distinct AI movement policies.
- **Observer:** models and components report through C# events or `System.Action`; use UniTask only when the workflow is genuinely asynchronous. Never use `UnityEvent`; use `System.Action` or C# events instead.
- **Factory:** Entity, prefab, or VFX creation when instantiation details should be encapsulated.

## Entity Communication

- **Between entities:** use only `IEntity`, `IEntityLocator`, and entity facades (`IEntityFacade`, resolved with `TryGetFacade` / `GetFacade`). `IEntity` holds no Unity types. Another entity's Transform comes from `IEntityTransformFacade`. A unit's own Transform is injected with `EntityBindType.ViewTransform`.
- **Inside an entity:** the entity class (for example `Ship` or `Squadron`) is the only object that connects its components.
  - The entity calls methods on its components' interfaces.
  - Components report to the entity through C# events or read-only observer interfaces.
  - A component may read a sibling through a narrow read-only interface, such as `IWeaponFacing` or `IRadarModelObserver`, but never commands it.
  - Components never use `SetMediator`-style callbacks and never inject their owning entity.
- **Ship state:** only `ShipOrderRunner` changes ship state. States report `IsComplete` and never switch states themselves.
- Raycast → entity: Selection resolves the hit collider with one `GetComponentInParent<IViewEntity>()` call (`Battle/Orders/Selection/SelectionQuery`). `IEntityLocator` takes ids and entities, never `Collider` or `RaycastHit`.

## Change Safety

- One commit is move/rename/delete only, or one behaviour change; never both. Move assets through Unity (`AssetDatabase.MoveAsset`) so `.meta` GUIDs stay; never rename serialized fields.
- Frozen (wire and saves): `*Message` full type names (Mirror ids hash `Type.FullName`; namespaces `EmpireAtWar.Platform.Networking.Messages` and `.Online.Messages` since lobby protocol 5), `UnitRequest.Id` strings, persisted enum ints, enum names used as save folders, replicated-state `Key` strings. Change them only with a `OnlineMatchService.LOBBY_PROTOCOL_VERSION` + app version bump or a save migration.
- Units load through `UnitCatalog` (`Assets/Settings/Data/Units/UnitCatalog.asset`): every ship and squadron needs a `<Name>ShipDefinition` / `<Name>SquadronDefinition` asset (stable `id`, `key`, icon, data, view, preview). A new unit is a definition asset added to `UnitCatalog`. A unit without one throws at spawn. Never change a definition's `id` or `key` (saved and sent). Guard: `UnitCatalogParityTests` (`Core`). Plan: vault `Review/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data`.
- A type rename also updates its load sites: UI prefab address (`CreateUi<T>()` loads by class name), class-name data assets, `[MovedFrom]` on `[SerializeReference]` settings, tool scripts and player-only `#else` code. Rename-safety tests (`Core`): `UiLoadKeyAddressablesTests`, `ClassNameDataAssetAddressablesTests`, `MirrorMessageIdSnapshotTests`, `ShipAbilityCatalogSerializeReferenceTests`.

## Hot Paths

- Jobs, Burst, native containers, struct-of-arrays layouts, batches and pools stay. Never replace them with managed objects, interfaces, events or per-entity calls.
- A move or rename keeps data layout, schedule site and call frequency. After moving a Burst type to a new namespace, recompile and ask the user for a Burst inspector check.
- No interface, observer or facade lookup on a batch or per-shot path (`TargetSelectionBatch` queues `WeaponComponent` directly). Hot facades keep their registration position.
- Order-0 tick callbacks run in registration order: registration changes keep `BattleScopeTickOrderSnapshotTests` (`Composition`; Battle, Survival and Simulation) unchanged.
- Conditions per optimized unit: vault `Rules/BATTLE_PERFORMANCE_GUIDELINES` → `Refactor conditions`.

## Unity Constraints & Error Handling

- Use PascalCase for types, methods, properties, and public members.
- Use `_camelCase` for private fields.
- **Constant Field Naming Style:** All `const` fields MUST use `UPPER_SNAKE_CASE` (e.g. `const string PREFAB_FOLDER = "...";`, `const float TWEEN_DURATION = 0.1f;` — all uppercase with underscores between words). Never use `PascalCase` or `camelCase` for `const` fields.
- **Explicit Component Binding:** no `GetComponent*`, `TryGetComponent`, `Find` or `FindObjectOfType`; use `[SerializeField]` fields or injection. Exceptions: the Selection raycast lookup (**Entity Communication**), `CachedAssetService` (component of a loaded prefab), `UiClickListener` (button click SFX).
- Only `BattleOrchestrator` writes `Time.timeScale`.
- **Avoid Silent Null References:** Never swallow null references, return silent dummy fallbacks, or mask missing mandatory dependencies using null-conditional operators (`?.`). Verify required UI setup and Inspector references in tests instead of adding routine null guards to production UI initialization.
- **No Constructor Null Guards:** Assign injected constructor dependencies directly (e.g. `_gameModel = gameModel;`). Never add `throw new ArgumentNullException` in constructors, including `?? throw` assignments or explicit `if` checks. Do not substitute `ArgumentNullException.ThrowIfNull`, guard helpers, assertions, or other exceptions for these constructor null guards.
- Resolve and cache Unity references during initialization, such as `Awake` or `Start`, or inject them explicitly.
- Use ScriptableObjects for shared configuration and data containers when appropriate.
- Respect Unity asset metadata: move or rename assets through Unity-aware tooling so their `.meta` files and references remain valid.
- Do not modify the structure of `Assets/AddressableAssetsData`.
- Keep `Assets/Resources` minimal and limited to bootstrap needs.

## Project Placement Summary

Read vault `Architecture/PROJECT_ORGANIZATION` (`empire-vault` `read_note`) before creating, moving or reorganizing folders. At minimum:

- Assets are type-first: `Art`, `Audio`, `Prefabs`, `Scenes`, `Settings` (ScriptableObject data). `Assets/Scripts` is feature-first (**Feature Tree and Module Rules**).
- Major packages in `Assets/Plugins`; other vendor assets in `Assets/ThirdParty`; prototypes in `Assets/Sandbox`; `Assets/Resources` for bootstrap only.

## UI/UX Recipe Manual

- `Assets/ThirdParty/MPUIKit` is optional; use it when needed. No mandatory conversion to MPUIKit.

When creating, modifying, or refactoring any UI prefab, component, or view:
- AI agents must read the **`UI_UX_GUIDELINES`** note in the Obsidian Vault in full on demand via the **Obsidian MCP** tool (`vault_read` or `read_note` / `search_notes` for note `"UI_UX_GUIDELINES"`) before touching UI code or prefabs.
- For new UI features, AI agents must also read the **`UI_CODE_BUILD_GUIDE`** note in the Obsidian Vault before writing code or creating prefabs.

## Code Simplicity

- Reference project types through file-level `using` directives. Use a file-level alias for name collisions such as project lifecycle interfaces and `VContainer.Unity`, or entity types that share their namespace name. Retain inline qualification when an alias is unavailable for an open generic or clearer for an identically named base type.
- Keep one source of truth for identifiers. Do not pass duplicate string names alongside typed, hashed, or otherwise canonical identifiers solely for validation or error messages.
- Do not wrap direct framework calls in helpers that only pre-check state and throw. Call the framework API directly and let required-state failures surface naturally.
- Add conditions and validation only when they change required behavior or are explicitly requested; do not add routine defensive checks around straightforward code.

## Serialized Field Naming

- Unity `[SerializeField]` fields use unprefixed `camelCase` so serialized property names remain stable.
- Preserve `[Header]` Inspector groups and their member order, including serialized auto-properties. Header grouping takes precedence over type-based field ordering.

## Test Maintenance With Every Change

- Every agent must review affected tests before finishing a code, prefab, scene, settings, asset, or tooling change. Use the category map below and `Tools/Jenkins/TEST_INVENTORY.md` to locate suites; search tests for changed symbols, serialized fields, asset paths, default values, and behavior contracts. Category membership alone is not enough.
- Update affected tests, fixtures, mocks, setup, and expected values in the same change when intended behavior or dependencies change. If existing tests remain correct, state which were reviewed and why no update was needed. Running only related tests does not excuse skipping test review or test edits.
- Tests use the public API. Reflection into private state only in state-corruption safety tests (vault `Rules/RUNTIME_STATE_SAFETY`); convert an older reflection test when its class is refactored.
- Preserve meaningful assertions. Fix production regressions in production code; change test expectations only when the intended contract changed or the test's assumption is demonstrably wrong. Never delete, ignore, mark explicit, weaken assertions, or bypass the CI gate merely to make a build pass.
- Never pin tuned balance values in tests. Tests that read shipped data (`Assets/Settings`, unit prefabs) must not assert exact health, shields, damage, DPS, speed, price, build time, capacity, unlock level, ability recovery/damage, income, research multipliers, yaw arcs, hardpoint counts, squadron sizes, or loadout counts. Assert wiring and relationships instead: data matches the prefab (loadout == mounts, member count == fighters), totals follow their formula, values are positive or in a valid range, and design intent holds (leader > wingman, a buff is > 1, a hero has `MaxCount` 1). When behavior depends on a tuned value, read it from the asset rather than repeating the number. Logic tests that build their own inputs may use literal numbers. Patterns and examples: vault `Rules/TEST_GUIDELINES`.
- Keep scheduler and performance-related correctness tests independent of machine speed: test limits, ordering, and eventual completion; do not assume a fixed number of cheap operations will consume a wall-clock budget.
- Before completion, inspect the source and test diff together for stale constructors, bindings, serialized names, values, and assertions. Report reviewed/updated fixtures and categories, verification performed, and tests not run. Do not describe source inspection as a passing test run.

## Jenkins Failure and Rebuild Policy

- The Windows Jenkins job builds committed `main` in an isolated worktree. The pipeline goes from snapshot preparation to the player build without running Unity tests. Local fixes take effect once committed to `main`.
- Before retrying a failed job, inspect its archived phase log and pinned `commit.txt`. For historical test failures, also inspect `EditMode-results.xml` and `EditMode.log`. Fix the cause or report the blocker before retrying.
- For packaging or publishing failures after a successful player build, inspect retained artifacts and documented recovery before requesting another Unity build. Publishing an existing successful build uses its archived ZIP.
- Do not change test gates, add automatic retries, or reconfigure Jenkins unless requested. See `Tools/Jenkins/README.md` for reports, provenance, and recovery.

## Local Test Execution Override (Codex and Claude)

- During work, run only the tests you created or changed and the fixtures or categories related to the change (see **Test Selection**). Run them through `Tools/Tests/Run-EditModeTests.ps1` with `-TestName` or `-Category`, following **Unity Test Safety**.
- Never run the full EditMode suite, an unfiltered runner call, the `EditorPlayMode` pass, or explicit/exhaustive sweeps unless the user asks for that run.
- A related test that fails → fix it or report it; the plan stays active.
- Report the fixtures and categories that ran and their results. Never imply that tests you did not run passed.

## Unity Test Safety

These rules apply whenever agents run Unity tests.

- Run tests only through `pwsh -File Tools/Tests/Run-EditModeTests.ps1` (`-Category <A>,<B>` or `-TestName <Fixture>`; no filter = full EditMode run plus the `EditorPlayMode` pass). It waits for a ready Editor, refuses Play Mode, active runs and dirty/untitled scenes, runs async, polls the parsed `status` field, cancels at 4 min (filtered) or 8 min (full run) and prints failure names. Exit `0` passed, `1` failures, `2` blocked.
- Exit `2` with an active run → another session is testing. Do not wait or retry; report the tests as not run.
- Fixed cost: ~15 s per pass, one pass per category. Prefer `-TestName <Fixture>` for one fixture; `-TestName` matches whole fixture or test names. The full suite takes ~5 min.
- Never run `test run` synchronously or right after a recompile, and never grep raw status JSON for "running" (test names match). Play Mode entries reload the domain and drop synchronous connections; a broken run can leave the Editor in Play Mode with an untitled scene.

1. Run `unity command scene list_open --json` before any Unity test command and inspect every open scene.
2. Dirty or untitled scenes can trigger Editor popups that require user interaction. Discard their unsaved changes without asking before running tests; the user explicitly authorizes this test-preparation step. Reload saved scenes from disk or replace untitled scenes using non-interactive Unity operations.
3. Inspect the open scenes again and confirm they are clean and no untitled scene remains before starting tests. Do not start tests while scene state is unknown or would trigger a save popup.
4. Never invoke dialog-producing APIs such as `EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo`, `EditorSceneManager.EnsureUntitledSceneHasBeenSaved`, `EditorUtility.DisplayDialog`, or `DisplayDialogComplex` in agent automation.
5. Start tests with `unity command test run --async-tests true` and poll `unity command test status` until completion, failure, cancellation, or timeout.
6. If a test command times out, do not retry immediately. Inspect `test status`, `editor status`, `console get`, and `Editor.log`, then confirm no previous test remains active.
7. Hung run limit: if a test-related background task has run ~10 minutes, or the Unity CLI stops responding (`editor status`/`test status`/`test cancel` time out) while tests run, stop the agent's background task immediately, attempt `unity command test cancel` once, do not start another run or keep polling, and report the blocker to the user.

## Test Selection

Run the tests for the areas a change touches, not the whole suite. Every EditMode fixture has a feature `[Category]`; `TestCategoryCoverageTests` fails on an untagged fixture.

- Runner: `pwsh -File Tools/Tests/Run-EditModeTests.ps1 -Category <A>,<B>` (one exact category per pass). One fixture: `-TestName <FixtureName>`. Do not call `unity command test run` directly; the flags below describe what the script passes and the explicit sweeps the user requests.
- Standard runs must use `--include-explicit false`, including full-suite runs and reruns after failures. Never enable explicit tests to diagnose ordinary failures or obtain a broader green result.
- `--include-explicit true` requires a nonempty, exact category filter for the intended sweep. Never combine it with an unfiltered run or a shared fixture-name filter that selects both quick and exhaustive instances.
- Exhaustive categories (`MapExhaustive`, `NavigationExhaustive`, and future `*Exhaustive` categories) require an explicit user request for that exhaustive run. Permission to run tests or the full suite does not authorize exhaustive sweeps. Run only the requested exhaustive category, once; do not widen scope on failure.
- Before an authorized run, state its mode, category/fixture, explicit-test setting, and whether it is quick or exhaustive. After failures, rerun only failing fixtures or affected categories; repeat the standard full suite only after fixes are complete when a full run is warranted.
- Use separate `--mode editor` and `--mode playmode` commands with `--async-tests true` (`--mode all` is allowed but mixes both results into one run). `test run` defaults to `editor`; it exits non-zero on a bad filter type, no matching tests, or any failure. Pipeline 1.0 enforces `--timeout` only for synchronous runs; the async runner ignores it: track elapsed time while polling, report overruns, and never start a replacement run until the previous run is confirmed stopped. Cancellation may wait for Unity's main thread.

| Changed path | Categories |
|---|---|
| `Battle/Map` (except `Areas`, `Capture`, `CaptureSites`, `Zones`) | `Map`; plus `MapGeneration` (explicit) when map generation changes |
| `Battle/Navigation`, `Battle/Map/Areas`, `Battle/Map/SpawnFacingService` | `Navigation`; `NavigationExhaustive` only on explicit user request |
| `Battle/Combat`, `Battle/Entities/Shared` (`CombatModifiers`), `Core/Pooling` | `Combat` |
| `Battle/Health`, `Ui/Hud/UnitOverlays` | `Health` |
| `Battle/Entities/Ships`, `Battle/Entities/SpaceStations`, `Battle/Entities/DefendPlatforms`, `Editor/Ship` | `Ships` |
| `Battle/Entities/Squadrons`, `Battle/Entities/Shared/Markers`, `Editor/Squadron` | `Squadrons` |
| `Battle/Abilities`, `Entities/Cheats`, `Services/Cheats` | `Abilities` |
| `Battle/Map/Capture`, `Battle/Map/CaptureSites`, `Battle/Map/Zones`, `Ui/Hud/Map` (capture-site build screen), `Editor/CaptureSites` | `Capture` |
| `Battle/Economy`, `Battle/Entities/MiningFacilities`, `Battle/Entities/Structures`, `Ui/Hud/Economy` | `Economy` |
| `Battle/EnemyAi`, `Editor/AI` | `EnemyAi` |
| `Battle/Vision` | `Vision` |
| `Battle/Orders`, `Ui/Hud/Orders`, `Platform/Input`, `Platform/Camera`, `Ui/Base/ISkirmishUiRoute` | `BattleInput` |
| `Ui` (except `Ui/Hud/Orders`), `Battle/Entities/Shared/Rendering`, `Tutorial` (no `Tutorial` category until a fixture exists), `Platform/Settings`, `Platform/Graphics` | `Ui` |
| `Platform/Audio` | `Audio` |
| `Platform/Networking` | `Networking` |
| `Battle/Flow`, `Battle/Players`, `Ui/Hud/Flow`, `Ui/Menu/Saves`, `Platform/Saves`, `Platform/Assets` | `GameFlow` |
| `Editor/Balance`, ship/squadron balance data in `Assets/Settings` | `Balance` |
| `Editor/BattleSimulator` | `Simulation` |
| `Core`, `Platform/Assets`, `Platform/Diagnostics`, `Platform/Scenes`, `Battle/Entities/Shared`, `Composition`, other shared infrastructure | `Core` |
| Entity installers, lifetime scopes, unit factories, pooling of real unit prefabs, battle save/restore composition | `Composition` (`RealEntityCompositionTests`, ~60 s) |

1. Before a feature, name the categories it touches from the table; add a fixture's own category when a test file changes.
2. While iterating, run only those categories.
3. `MapLayoutGeneratorTests` is explicit and excluded from standard runs. When map generation changes (`Battle/Map/Generation`, `Battle/Map/Hazards`, map settings assets) and tests are authorized, use `MapGeneration` (3 seeds) with `--include-explicit true`. `MapExhaustive` (all seeds, minutes) is optional and requires the separate exhaustive authorization above; never run it automatically before finishing.
4. Run the full EditMode suite only when the user asks.
5. Report which categories ran; never imply the full suite passed when only categories ran.

- `ShipArchetypeRouteSweepTests`: quick instance = `Navigation` (3 seeds, 6 routes per archetype/clearance); exhaustive instance = `NavigationExhaustive` (20 seeds, 24 routes). Both remain explicit. For an authorized quick sweep, use `--filter-type category --filter Navigation --include-explicit true`; this also includes ordinary Navigation tests but excludes the exhaustive instance. Never select this shared fixture name with explicit tests enabled.

- Tests that `yield return new EnterPlayMode()` also carry `[Category("EditorPlayMode"), Explicit(...)]`: standard runs skip them, the runner script runs them as a second pass.
- New fixtures: add one feature `[Category]`; add a new category only for a new feature area and add it to this table.
- New heavy sweeps: make the fixture explicit with a quick and a full instance, e.g. `[TestFixture(false, Category = "<Area>", Explicit = true)]` + `[TestFixture(true, Category = "<Area>Exhaustive", Explicit = true)]` (see `MapLayoutGeneratorTests`).

## Unity Asset Persistence

Unity assets must be fully imported and saved after every agent mutation. Never require the user to focus Unity, open an asset, press Ctrl+S, or manually save the project.

Never modify `.prefab`, `.unity` or `.meta` files directly on disk; use the Unity API steps below. When another serialized Unity asset is modified directly on disk, including `.asset`, `.mat`, `.controller`, `.anim`, or `.overrideController`:

1. Run `unity command script eval --code 'UnityEditor.AssetDatabase.Refresh();'`.
2. Re-serialize only the changed asset paths with `UnityEditor.AssetDatabase.ForceReserializeAssets(...)`, then call `UnityEditor.AssetDatabase.SaveAssets()`.
3. Check the Unity console for serialization or import errors.

Do not call `ForceReserializeAssets()` without an explicit asset-path collection unless project-wide reserialization is explicitly required.

For Unity API mutations:

- Mark modified ScriptableObjects and assets dirty with `EditorUtility.SetDirty(asset)` and call `AssetDatabase.SaveAssets()` in the same operation.
- Prefer `SerializedObject` and `SerializedProperty` where appropriate.
- For structural prefab changes, use `PrefabUtility.LoadPrefabContents`, save with `PrefabUtility.SaveAsPrefabAsset`, unload with `PrefabUtility.UnloadPrefabContents`, and call `AssetDatabase.SaveAssets()`.
- For scene changes, mark the scene dirty when necessary and save it with `EditorSceneManager.SaveScene(...)`.

After any Unity asset mutation, verify that Unity imported the change, the asset persisted to disk, no import or serialization errors remain, and no manual Editor interaction is required.

## Unity CLI Argument Rules

- Always pass Unity CLI parameters as `--parameter value`. Never use `parameter=value` or include the parameter name inside its value.
- For asset ObjectRef parameters, prefer explicit JSON such as `--controller '{"path":"Assets/Foo.controller"}'`.
- For scene objects, use JSON such as `--target '{"hierarchyPath":"/Player/Visual"}'`.
- Before using an unfamiliar Unity command, find it with `unity commands --grep <term>` and inspect its parameters with `unity command <group> <name> --help`. Do not guess parameter names or syntax.
- If an error contains a malformed resolved path such as `Assets/controller=Assets/...`, stop and correct argument serialization. Do not search for another asset, rename it, reimport it, or modify the project.

### Unity CLI Skill and Project Rules

- Generic Unity CLI usage (command names, groups, parameters, discovery) comes from Unity's official `unity-cli` skill, installed for Claude Code (`~/.claude/skills`), Codex (`~/.agents/skills`) and Antigravity (`~/.gemini/config/skills`). Load it before Unity CLI work. Update with `unity skill sync <client>`; check with `unity skill install --list`.
- With a shell, use `unity command`, not the Unity MCP server. MCP is for clients without a shell.
- Versions: package `com.unity.pipeline` `1.0.1`, CLI `unity` `1.2.0`. Recompile with `unity recompile --json`. 0.6 ungrouped names (`run_script`, `eval_file`, `run_tests`, `list_open_scenes`) are removed; old Tool READMEs, evidence files and `Done/` notes may still show them.
- Project `[CliCommand]` tools live in group `global` and keep their declared snake_case names and params: `unity command render_audit_capture --timeout_seconds 15`. MCP names: `mcp__unity__global_<name>`.
- Scripts parse `--json` output: it is the raw result, with no `success`/`data.result` wrapper. `script run` → `{"result": <entry return>, "diagnostics": [...]}`.
- Scripts check the exit code, never a `success` field: `6` command failure (including a throwing entry point), `2` bad parameter, `14` batch timeout, `130` cancelled `test status`.
