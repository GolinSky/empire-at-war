---
category: Refactoring
status: in-progress
created: 2026-12-02
tags:
  - architecture
  - clean-architecture
  - refactor-plan
  - flag/important
---
# Clean Architecture Refactor — Waves (draft for approval)

> [!info] Approved and in progress (W0–W3 done, W4 running). Agents do not stop to ask before a wave; they stop only for the items marked "ask" below.
> Source of decisions: [[TODOs/Refactoring/Clean_Architecture_Review]] (sections `Decisions after the follow-up pass`, `Fixed rules and verified corrections`). Module notes `01`–`22` are evidence only; where they disagree with those sections, the sections win. The exact old → new list per type: [[TODOs/Refactoring/Clean_Architecture_Review/S1_Consolidated_Map]] (being compiled; W1, W3, W4 may not start before it exists and is checked).

## Goal

- Reach the approved feature-first tree with one-way rules between `Core`, `Battle`, `Ui`, `Platform`, `EnemyAi`, `Tutorial`, `Composition`.
- **Do not change current business logic.** Game behaviour stays identical except the few behaviour changes the user approved, each alone in W8.
- Keep every Job, Burst path, native container, batch and pool as it is.

## Rules for every wave

- A wave is **move/rename/delete only** or **one behaviour change**. Never both in one commit.
- One wave = one or more small commits on `main`; each commit compiles. Test timing: W0–W4 as written in their sections; **from W5 on, see `Speed rules (W5 onward)`**. No full suite unless the user asks.
- Moves go through Unity-aware operations so `.meta` GUIDs stay. Serialized field names never change.
- Before touching a unit listed in [[TODOs/Refactoring/Clean_Architecture_Review/Q7_CPU_Hot_Path_Protection]]: apply its guard rails; struct layout, schedule site and call frequency stay identical.
- Type renames check the 10 rename hazards (plan 22): UI and data-asset addresses by class name, `[SerializeReference]` catalogs (`[MovedFrom]`), Mirror ids, tool scripts, player-only `#else` branches.
- The game's 33 Mirror message types (count pinned by `MirrorMessageIdSnapshotTests`, commit `76f8ca210`; earlier notes said 36) keep name and namespace until W8-j.
- Strings that travel on the wire or into saves are frozen: `UnitRequest.Id` (sent by `CancelPurchaseCommand`, `PlayerCommandSerialization.cs:113–116`), enum names used as save folder names, enum ints.
- The dependency-test exception list only shrinks. A wave that needs a new exception stops and asks.
- In-game, two-PC and Burst-inspector checks are the user's; each wave lists them. Agents do not enter Play Mode.
- After each wave: update this note (checkbox + evidence) and the backlog entry.

## Prep notes (written during W4, symbol-based; re-check paths after W4)

- W5: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W5 Prep]] — checklist per step, order 0–12, W5-j snapshot spec; corrections to the W5 text listed there.
- W6: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W6 Prep]] + [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W6 Prep - Classes]] — 17-step order; open: `UnitMiniMapMarks` → W8?, `OnlineMatchService` 3- vs 7-piece split, exception retargeting, H15 AI role words.
- W8-d: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W8-d Prep]] (decided: Option A).
- W9: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W9 Prep]] + [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W9 Prep - Project Organization]].
- Briefs (live names at `455e50904`; Open items wait for the user): [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W7 Brief]] · [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W8 Brief - 1]] + [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W8 Brief - 2]] · [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W9 Brief]].

## Speed rules (W5 onward; user 2026-12-03)

Why: W4 took ~2 h, mostly fixed test cost (~15 s per category pass + ~60 s `Composition`) paid after every step. Avoid: per-step test runs, per-step evidence writing, mid-wave user checks.

1. **Per step:** edit → `unity` recompile → fix compile errors → commit. No EditMode runs, no dependency test, no evidence in this note.
2. **End of wave, once:** one runner call with the union of the wave's categories + `Composition` + `DependencyDirectionTests` (`Run-EditModeTests.ps1 -Category A,B,…` then `-TestName DependencyDirectionTests`). Fix every failure in a follow-up commit; rerun only the failing categories.
3. A step whose compile breaks unrelated code → fix in the same step; never leave `main` uncompilable (Jenkins builds `main`).
4. **Dependency exceptions:** regenerate once at wave end from `Logs/DependencyCheck/DependencyExceptions.proposed.txt`; a *new* violation still stops and asks.
5. **Evidence:** one block per wave at the end: commit range, categories + pass counts, open user checks. No per-step evidence paragraphs.
6. **User checks:** collected per wave into one list at wave end (one skirmish, one online session if networking or saves were touched). No mid-wave stops.
7. **Test edits ride with the code:** reflection/fake/fixture updates go in the same commit as the code they follow; no separate test-only commits.
8. **Bulk mechanical edits:** folder moves, namespaces, usings → one `Tools/Refactor/feature_move.py <spec>` pass + one recompile (`AGENTS.md` → `C# Editing Workflow`). Symbol renames → Serena `rename_symbol`, batched, then one recompile + grep of `#else` branches and non-C# files. No file-by-file recompiles.
9. **New `.cs` files:** run `AssetDatabase.Refresh()` before the recompile. If a new fixture is not found by the runner ("filter matched no tests"), the file was imported mid-compile: rename it with `AssetDatabase.MoveAsset` and back, then recompile (seen 2026-12-03 in W2).
10. `Tools/Jenkins/TEST_INVENTORY.md` rows for new fixtures: once, in W9.

## Code conventions decided (apply when a file is touched, except braces)

- Static methods: `private static` pure helpers are allowed in instance classes; `public static` only for named constructors (`Create` / `From` / `Parse`) and `internal` test hooks. ~127 methods in 83 files move. User's aim is reuse: when the same helper body exists in two or more classes, it becomes one shared static helper or extension method (W7).
- Enums: one mapping per enum (the data catalog where one exists, otherwise one labels/keys class); parallel enums get one explicit map, no offset arithmetic (~35 files, W7).
- Member order: consts → static readonly → `[SerializeField]` (Header groups and their order preserved) → injected readonly → mutable state → events → properties → constructor / `Construct` → lifecycle → public → private. Private helpers may sit below their first caller.
- Braces on every body: one formatting-only commit in W0.

## Waves

### W0 — Safety net (tests and tooling only; no production change)

- [x] W0-a Dependency test (Mono.Cecil, method-body level; pin Cecil in `manifest.json`), type → module map, exception list (fails on a new violation and on a stale entry). Spec: [[TODOs/Refactoring/Clean_Architecture_Review/22_Tests_Editor - Dependency Test Spec]], with two corrections:
  - Index **every type declaration** in each source file and match it against the compiled assembly. Do not derive one type per file name (`Controllers.cs` holds 2 types; `EntityMediator.cs` holds `IEntityLocator` + `EntityLocator`). Fail when a compiled type has no module.
  - Follow **generic method arguments** in call instructions (`CreateUi<FactionUi>()`), not only field, parameter and local types.
  - Evidence 2026-12-02, commit `5d7f93623` (tests and tooling only; no production change):
    - `com.unity.nuget.mono-cecil` 1.11.6 pinned in `manifest.json` (lock depth 1 → 0).
    - Fixture `DependencyDirectionTests` (`Tests/Editor/Core`, `Core`); helpers in `Tests/Editor/Core/Dependencies/` (one type per file): `SourceTypeScanner` (lexer: every top-level type per file, generic arity, file-scoped namespaces, delegates), `SourceTypeIndex` (Assets/Scripts = project; other Assembly-CSharp sources = `External`), `ModuleMap`, `IlEdgeReader` + `TypeReferenceCollector` (Cecil, `InMemory`; signatures, attributes incl. `typeof`/enum args, bodies: locals, catch types, type/method/field operands, `GenericInstanceMethod` arguments, generic instances expanded; nested + compiler-generated folded into the outermost type), `DependencyRules` (R1–R7), `DependencyExceptionList`.
    - Data: `DependencyModules.txt` (folder prefix + type lines from S1 Moves A + C1–C3; defaults for H2 cinematic camera → `Platform/Camera`, H11 cheats → `Battle/Abilities`, H12 per Moves note, H19 `HostedProductionAccess` → `Battle/Economy`). Types deriving `BaseUi`/`UiController` in a `Battle/*` folder → `Ui/Hud` (0 hits today). `DependencyExceptions.txt` generated from the first run.
    - Mapped: 2,182 project types + 50 third-party, 0 unmapped, 0 map errors. Generated types skipped: compiler, Burst, Unity source-gen, Mirror weaver (`Mirror.GeneratedNetworkCode`).
    - First list: **214 edges**, 7 standing (`FactionDefinition → FleetJobsData`; 6 `ControlGroupAssignmentFlow` → Ui popup/notification types). R1 1 · R2 25 (15 types) · R3 120 (44 types) · R4 9 (5) · R5 1 (`ShipDestroyFlow → NetworkClient`) · R6 56 (30) · R7 2 (`RadarModel`, `SelectionModel`). R1's only edge: `OrderedLifecycleCoordinator → BattleSystemAttribution` (Core → Platform/Diagnostics). `HostedFactionLevel`: only Composition reads it → 0 standing R2 lines.
    - Each run writes `Logs/DependencyCheck/summary.txt` (counts per rule, per module) and `DependencyExceptions.proposed.txt` (list as of today, comments kept) for rename waves.
    - Runs via `Run-EditModeTests.ps1 -TestName`: `DependencyDirectionTests` 4/4 passed (incl. self-checks: generic method argument edge; multi-type file scan); analysis 1.4–2.1 s, test pass ~1–2 s + fixed runner cost. Negative check: removed line → "new violation", fake line → "stale" (file restored). `TestCategoryCoverageTests` 1/1. No console errors.
    - Not done: `Tools/Jenkins/TEST_INVENTORY.md` row (file carries uncommitted W0-d edits).
- [x] W0-b Rename-safety tests. Test the **actual load sites**, not class hierarchies:
  - every type passed to `UiService.CreateUi<T>()` and every key in the UI preload list resolves to an Addressables entry (not "every `BaseUi` subclass": `LoadingUi` comes from its scene and is injected, `LoadingUiController.cs:14`);
  - every data-asset type registered by class name resolves (`AssetRegistrations.cs:11`);
  - Mirror message-id snapshot (name → id), no collisions;
  - every `[SerializeReference]` entry in the ability catalog resolves.
  - Evidence 2026-12-02, commit `76f8ca210` (tests only, `Tests/Editor/Core`, category `Core`):
    - `UiLoadKeyAddressablesTests`: scans production source for `CreateUi<T>()` (skips forwarding `TUi`) → prefab root carries `T`; preload keys = `BattleAssetPreload.UI_KEYS` (reflection) + `BeginPreload<GameObject>(nameof(X) | "XUi")` sites → key still names a class and the prefab root carries it.
    - `ClassNameDataAssetAddressablesTests`: `RegisterShared<T>` + `Load/BeginPreload<T>(nameof(T))` sites → asset of type `T`.
    - `MirrorMessageIdSnapshotTests`: 33 `Assembly-CSharp` messages FullName → id snapshot; no id collision across runtime assemblies (game + Mirror + add-ons).
    - `ShipAbilityCatalogSerializeReferenceTests`: `SerializationUtility.GetManagedReferencesWithMissingTypes` empty; every catalog entry has `Settings`.
    - Shared helper `RenameSafetyLookup` (mapping → Addressables entry, same resolution as `AddressableHandleLoader`).
    - Runs: each fixture via `Run-EditModeTests.ps1 -TestName` → 2/2, 1/1, 2/2, 2/2 passed; `TestCategoryCoverageTests` 1/1; no console errors. Not done: `Tools/Jenkins/TEST_INVENTORY.md` rows (file carries uncommitted W0-d edits).
- [x] W0-c Characterization tests: every ship's weapons are targetable (all ships); every ship's hangar bays are set; battle-scope tick order snapshot (order-0 services, PostTick order).
  - Evidence 2026-12-02, commit `691b7baf4` (tests only, no production change):
    - `ShipPrefabCharacterizationTests` (`Tests/Editor/Ships`, `Ships`): walks every `ShipsData` entry → `ShipData` (GUID) + `"<ShipType>ShipView"` (Addressables via `RenameSafetyLookup`). 81 ships.
      - `EveryShip_EveryWeaponHardPointIsATargetableHealthUnit`: each `WeaponComponent.hardPoints` mount ∈ union of `Bindings.Health[].ShipUnits`.
      - `EveryShipWithHangarBays_HasAHangarWiredToItsBays` (47 carriers): `Bindings.Hangar` set; `launchPoint` set; `bayLaunchPoints` 0 or = bay count; when `isDestroyable`: `hangarHardPoint` and every `bayHardPoints` entry is a `Hangar` health unit, count 0 or = bays (mirrors `HangarComponent.Initialize` throws).
    - `BattleScopeTickOrderSnapshotTests` (`Tests/Editor/Core`, `Composition`): builds the real Skirmish duel battle scope (same setup as `RealEntityCompositionTests`), reads `OrderedLifecycleCoordinator._tickables/_postTickables`. Snapshot: 54 order-0 Tick callbacks in registration order (`BattleClock` 19th, `EnemyAiScheduler` 8th, `BoltFlightBatch` → `ShotPoolPrewarmer` → … → `IncomingMissileRegistry`, `RadarScanService` 51st); PostTick = `PlayerAutoPowerService`, `BoltFlightBatch`, `FighterPoseBatch` (all order 0). `ShipSfxService` stays at Tick `SHIP_SFX_TICK` 1000, not in PostTick. Not covered: BattleSimulation/Survival modes, player-only `BattleCrashContextTracker`.
    - Runs via `Run-EditModeTests.ps1 -TestName`: `ShipPrefabCharacterizationTests` 2/2, `BattleScopeTickOrderSnapshotTests` 1/1, `TestCategoryCoverageTests` 1/1 passed; no console errors. No failure on today's code.
    - Not done: `Tools/Jenkins/TEST_INVENTORY.md` rows (file carries uncommitted edits).
- [x] W0-d Test hygiene: category fixes (`TargetSelectionCaptureTests`; rows for tutorial, station, status icons); refresh `Tools/Jenkins/TEST_INVENTORY.md`; un-pin `ShipAbilityCatalogTests:45`.
  - Evidence 2026-12-02 (uncommitted): `TargetSelectionCaptureTests` `Capture` → `Combat` (one category); AGENTS rows `Services/Station`+`Components/Construction` → `Economy`, `Entities/StructureStatusIcons`+`Services/Tutorial` → `Ui` (no tutorial fixture exists, so no `Tutorial` category); inventory 435/483 files; IonPulse test reads `WaveSpeed` from the asset (default-equals-asset check removed); `ShipAbilityCatalogTests` 5/5, `TargetSelectionCaptureTests` 15/15 passed.
- [ ] W0-e Formatting-only commit: braces on every body (6,931 bodies, 827 files), added to `.git-blame-ignore-revs`. **Approved.** Lands before W1.
- Verify: new fixtures pass; `Core` category. User: nothing.

### W1 — Delete dead code (delete only)

- W1 done 2026-12-02 (13 commits `3d0021756` … `f14298a9b`); every step compiled and its categories passed. Open items at the end of this section.
- [x] Dead base types: `IFrameworkObject`, `IService`, `IController`, `IComponent`, `Service`, and only the `Id` properties that implement `IFrameworkObject.Id` (plus `MonoComponent.Id`). **Not** every `string Id`: 41 declarations exist and some are real ids (hint and lesson ids, the serialized `SpaceHazardData.Id`).
- W1 blockers found by the map (each needs its own small step, tests included): `IReinforcementVisitor` derives `IVisitor<T>` → rename/replace it in the same commit; `MoveTo(Vector2)` and the 2 dead defense-spawn methods are implemented by test fakes → fakes change with them; `SelectionType.Terrain` is still read in `SelectionSfx.cs:60` → not dead, keep.
  - **Keep** `IModel` and **`IModelObserver`** (`IModel : IModelObserver`, `BaseSystem/IModel.cs:3`; 16 files name `IModelObserver`), `Model`, `MonoComponent<TModel>`, `IMonoComponent`, `Data`, `Controller`, `Controller<TModel>`.
  - Step 10 evidence, commit `440052540`: 5 types deleted; removed from 22 interface + 27 class base lists (4 test fakes derived `Service`). `Id` deleted only where it served `IFrameworkObject` (Serena: 0 readers): `Controller.Id`, `MonoComponent.Id`, `EntityView.Id` + 5 entity overrides, `AudioShipComponent`, `AudioDialogShipComponent`, `BattleVictoryService`, `CameraService`, `EnemyUnitCommander`, 41 one-line fake `Id`s (compile proved none required). Real ids untouched. 18 categories, 5,286/5,286 passed.
  - AGENTS.md still says `IXComponent : IComponent` (Entity Components, step 3) → fix in W9.
- [x] `FleetCommandService` and the constants only it uses. **Keep `HealthModel.RefreshStatModifiers` (`:106`) and the hull/shield multipliers on `CombatModifiers`**: live research still drives them. Delete a multiplier only after Serena shows Fleet Command was its single writer.
  - Step 9 evidence, commit `f611ca0a8`: `FleetCommandService` deleted (never registered). Kept on purpose: `CombatModifiers.SetFleetCommand`, the 6 `FLEET_COMMAND_*` constants and the multiplier branches. Their only production writer is gone, so they are now unreachable outside tests (8 test sites). Removing them deletes those test cases and touches per-hit getters (Q7 P52) → user decision.
- [x] `IVisitor<T>`; `CoroutineService`; `IPauseMenuRoute`; `ISelectableView`; `IMoveFacade.MoveTo(Vector2)` (+ `ICameraService` from `ShipOrderRunner`, `Squadron`); `EconomyData.StartMoneyAmount`; dead `CaptureSite` tooltip path; other 0-caller items confirmed in S1.
  - Step 8 evidence, commit `60662d044`: `CoroutineService` + `ICoroutineService` deleted; its child GameObject removed from `ProjectContext.prefab` via `PrefabUtility`, prefab reserialized. Core, Composition, GameFlow, Navigation, Combat 1,328 passed (with step 9).
  - Step 7 evidence, commit `47cc7761a`: serialized fields deleted + assets reserialized: `EconomyData.StartMoneyAmount` (+ data-only `EconomyModel(EconomyData)` ctor, balance-tool row; start money comes from `BattleDefinition.StartingMoney`), `FogOfWarSystem.mapCenter`, `SpaceHazardData.Id`, `FactionAnnouncerSet.miningLost`, `InterfaceSfxData.abilityActivated`, `ShipVoiceSet.damage`. `SceneContext.prefab` also gained the never-written `hullBlastLimits` block (values = code defaults). 785 passed.
  - Step 6 evidence, commit `4a457494d` (+ `82ae44246`: tracked Rider `.idea` files in the emptied `ViewComponents/Selection` folder): `HealthModel.OnFullyRepaired`, `IHealthComponent.Equal` + 2 impls, `MarqueeSelectionUtility` + fixture, `EnemyCaptureObjective.HostileStrength` + ctor param, `IFactionService.ChangeSelection` (+ impl), `KeyframeChunker.Split` 1-arg, `EnemyRecoveryPolicyStub`. Interface-only (class method kept because a test uses it as a step): `IFactionService.CloseSelection`, `IPlayerFactionModelObserver.IsUniqueReserved`. 2,919 passed.
  - Step 5 evidence, commit `bd02b3fd2`: `IShipSpawnPoints.TryGetDefenseSpawnPosition`, `TryGetBestDefenseSpawnPosition` + impls; fakes updated (the recording fake keeps them as private helpers so recorded calls stay the same); 2 `ShipSpawnPointsTests` cases that tested only them deleted. 1,898 passed.
  - Step 4 evidence 2026-12-02, commit `028a6ba63`: deleted `IMoveFacade.MoveTo(Vector2)` + impls (`ShipOrderFacade`, `SquadronOrderFacade`, `ShipOrderRunner`, `Squadron`) + `ICameraService` field/parameter in `ShipOrderRunner` (ctor) and `Squadron` (`Construct`). Serena: 0 callers; every 1-arg `MoveTo` call passes `Vector3`, so none rebinds via implicit `Vector2 → Vector3`. Fakes changed: `UnitOrderServiceTests`, `UnitActionsPresenterTests`, `PlayerOrderInputHandlerTests`, `HazardServiceTests`; `ShipPursuitTests` (14) and `ShipStopTests` drop the `null` camera arg. Compile clean. `Ships` 647, `Squadrons` 270, `Core` 161, `BattleInput` 507, `Map` 139, `Navigation` 473, `Composition` 41 — all passed.
  - Step 3 evidence 2026-12-02, commit `761a31200`: deleted `IVisitor<T>` (+ empty `BaseSystem/Patterns/Visitor` folder). Its only user `IReinforcementVisitor` now declares `Handle(ISpawnShipUi)` itself (same signature; still called by `SpawnShipUi`); `ReinforcementUi` and the `ShipReinforcementUiPrefabTests` fake needed no change. Compile clean. `Economy` 149, `Ui` 441, `Core` 161 — all passed.
  - Step 2 evidence 2026-12-02, commit `425f8f992`: deleted `IPauseMenuRoute` (`PauseMenuRouteUiController` now names `IUiRoute` directly, so `AsImplementedInterfaces` still exposes it), `IEnemyAiDebugInfo.DecisionChanged` (event + impl + raise; 0 subscribers), `TeamAiPictureRegistry.RefreshAll`, `TeamAiPicture.SetRepresentativePlayer`. Serena + grep: 0 references in production, Tests, Editor. Compile clean. `Ui` 441, `BattleInput` 507, `EnemyAi` 945, `Core` 161 — all passed.
  - Step 1 evidence 2026-12-02, commit `3d0021756`: deleted `ISelectableView` (and the empty `Components/ViewComponents/Selection` folder + its `DependencyModules.txt` line), `SpawnType`, `IPlayerService`, `IEnemyService` (and their entries in the `PlayerService`/`EnemyService` base lists). Serena + grep: 0 references in production, Tests, Editor. Compile clean. `Core` 161, `Combat` 415, `Economy` 149, `GameFlow` 238, `EnemyAi` 945 — all passed.
- [x] 75 unused `using VContainer` lines; `[Squadrons]` diagnostics log.
  - Step 11 evidence, commit `31e28ea6d`: `[Squadrons]` log + its `SquadronRegistry`/`_battle` fields deleted from `PerformanceAnalyticsSampler`; reflection assert in `RealEntityCompositionTests` removed with the field. `SquadronRegistry.GetLivingCount`/`GetLivingCraftCount` now test-only. Core, Composition 202 passed.
  - Step 12 evidence, commit `f14298a9b`: **79** unused `using VContainer;` removed (compiler-driven: removed from all 165, restored in the 86 that failed). No remaining file names `IObjectResolver`/`IContainerBuilder`/`[Inject]`.
- W1 kept by user decision 2026-12-02 (do not delete in later waves without a new request):
  - `CaptureSite` tooltip path: S1/plan 14 say the hover trigger sits under the inactive `StatusCanvas`. Prefab check 2026-12-02: `CaptureSiteComponent.tooltipHover` is on the site root in all 4 capture-site prefabs, not under the canvas → not proven dead. Kept.
  - `AutoPowerCombatSnapshot.Decide` (S1 row 25): its only caller is the precondition guard in `RealEntityCompositionTests` auto-power fixture. Kept.
  - Fleet Command remnants on `CombatModifiers` (see above).
  - W0-e (braces commit) had not landed before W1; user asked for W1 directly.
- Not here: arc-tracking mode (W8-k), status canvases (optional CPU win).
- Verify: compile; categories of each touched folder. Each deletion re-checked with Serena for 0 references, including `Tests` and `Editor` (reviews used grep).

### W2 — Core (move only)

- W2 done 2026-12-03 (4 commits `1ed9d8ff4`, `e88346c86`, `146c9f0af`, `367073d7d`); in-game checks pending (see `User:` line). All moves via `AssetDatabase.MoveAsset` (GUIDs kept); **namespaces unchanged** (legacy roots go in W4, as W4 says).
- [x] `BaseSystem` + `Utils` → `Core/`; lifecycle interfaces, `LifecycleOrders`, `LifecycleTickGate` → `Core/Lifecycle` (namespace `EmpireAtWar.Lifecycle` kept).
  - Step 1, `1ed9d8ff4`: `BaseSystem` root, `Utils`, `IHudVisibilityObserver` → `Core`; 7 lifecycle interfaces, `LifecycleOrderAttribute`, `LifecycleOrders`, `LifecycleTickGate`, `CleanupFailures` → `Core/Lifecycle` (`CleanupFailures` keeps its 2 R6 lines; split per plan 02 not done). `Services/Layer` + `LayerData` → `Core/Layers`; `ViewPool` → `Core/Pooling`; slow tick + `TimerPoolTick` → `Core/Timing`; `BattleProfilerMarkers` → `Core/Profiling`.
  - Same commit, S1 targets taken early so `BaseSystem`/`Utils` empty out: `BaseSystem/Ui` → `Ui/Base`; `IAssetService` → `Platform/Assets`; `VelocitySmoothing` → `Platform/Camera`; `RandomAudioClips` → `Platform/Audio`; `EntityBindType`, `UniqueIdGenerator` → `Battle/Entities/Shared`; `IBaseState` → `Entities/Ship/StateMachine` (beside its users; goes with Ships in W4). `Utils/README.md` → `Core/README.md`.
  - `OrderedLifecycleCoordinator` + `RegisterLifecycle` stay in `Services/VContainer/Lifecycle` (Composition) → 12 exception lines gone; **R1 (Core → above) = 0**. `DependencyModules.txt` gained `folder` lines for the final tree.
  - Core 161, Composition 41 passed; `DependencyDirectionTests` 4/4.
- [x] `IGameCommand → IGameFlow`, moved to `Battle/Flow`. `UiPlacement` leak fixed by per-screen `UiSlot` (27 overrides) so `Core` / `Ui/Base` names no concrete screen.
  - Step 2, `e88346c86`: `IGameFlow` keeps namespace `EmpireAtWar.Commands.Game`; 3 unused usings dropped; 4 tool scripts in `Tools/` updated. Implementations (`GameController`, `OnlineHostGameCommand`) and field names not renamed (W3).
  - `UiSlot` enum (13 values) + `BaseUi.Slot` (default `UiSlot.Default`) + 27 overrides, 0 prefab edits. `IUiPlacement.GetParent(UiSlot)`; the parent array is resolved once on first call, as the old type map was (ship/faction layouts swap scroll content later). `CaptureSiteBuildUiController` asks for `UiSlot.MiniMap`.
  - `UiCanvasArchitectureTests.UiPlacement_PreservesEveryScreenParent` reads each screen's `Slot`; +13 cases → all 37 former map entries covered.
  - Ui 454, GameFlow 238, Networking 139, Core 161, Capture 125, Composition 41 passed.
- [x] `Platform/Diagnostics` created: perf capture, crash context, build info, telemetry writers behind one sink; `BattleTelemetry` out of Combat. Timing ↔ Analytics ↔ Combat cycle cut (3 threshold fields). CSV column order unchanged (`group_splits.py` reads by position).
  - Step 3, `146c9f0af`: `Services/Diagnostics`, `BuildInfo` → `Platform/Diagnostics`; 9 capture files + `FrameTimeHistogram`, `BattleFpsHistory` → `Platform/Diagnostics/Performance` (Timing ↔ Analytics cycle now inside one folder); `BattleTelemetry`, `AutoPowerTelemetry`, `SquadronTelemetry` → `Platform/Diagnostics/Telemetry`.
  - Cycle cut: `CombatWorkload` carries `TargetThreshold`, `TargetBatchSize`, `DueThreshold` (not sampled; `WriteTo` and CSV columns unchanged); the summary takes them at capture stop. Edge: a capture with no combat workload at all now prints 0 for the 3 summary thresholds.
  - Core 161, Combat 415, Abilities 308, Squadrons 270, Composition 41 passed; dependency test 4/4, no list change.
  - Step 4, `367073d7d` (user asked 2026-12-03; user checks CSVs in game): one sink for the 7 writers.
    - `TelemetryLog` (`Platform/Diagnostics/Telemetry`): buffered CSV, 10 s unscaled flush, flush on quit and on leaving Play Mode, new file per single scene load, header on file creation. Options: stop-and-warn on IO failure; keep newest N files.
    - Streaming writers on it: `AutoPowerTelemetry`, `SquadronTelemetry`, `ShipOrderTelemetry`, `EnemyAiTelemetry` (keeps IO-failure stop + release prune of 20 `_ai.csv`). Suffix, header, row format and per-file reset state unchanged.
    - `TelemetryFiles`: one folder/name rule `persistentDataPath/BattleTelemetry/<scene>_<yyyyMMdd_HHmmss><suffix>` for those 4 + `BattleTelemetry`, `BattleMapTelemetry`, `NetworkStatsCollector` (its `NetworkStatsFiles` stream writers unchanged).
    - Tests: `TelemetryLogTests` (Core, new) 4/4; dependency test 4/4; Core 165, EnemyAi 945, Networking 139, Map 139, Abilities 308, Squadrons 270, Combat 415 passed.
    - Pending user: one skirmish (and one online match for `_net.csv`) → files appear with the same names, headers and columns as before the change.
- Verify: `Core`, `Composition`. Exception list: `Core → above` reaches 0. ✔ (R1 = 0; 202 edges listed.)
- User: open main menu, a skirmish HUD (production panel, ship panel, minimap, pause, popups) and confirm every screen sits where it did; run one perf capture and check `target_job_threshold` etc. in the summary.

### W3 — Type renames in place (rename only)

- W3 done 2026-12-03 (8 commits `38460d3e0` … `b6a5a2176`); in-game check pending (see `User:` line). Method: whole-word text rename over every `.cs`/`.txt`/`.py`/`.ps1`/`.md` in `Assets/Scripts` + `Tools` (excl. `Tools/AloImport/.state`), so player-only `#else` branches, tool scripts, `DependencyModules.txt`/`DependencyExceptions.txt` and `TEST_INVENTORY.md` follow; `git mv` of `.cs` + `.meta` (GUIDs kept). Folders and namespaces unchanged (W4). Every step: `unity recompile` clean, then its categories passed.
  - Step 1 `38460d3e0` flow: `GameFlow`, `BattleOrchestrator`, `BattleScope`, `EliminationOutcomeRule`, `BattleOutcomeService` (+ fixtures `GameFlowTests`, `BattleOrchestratorTests`, `EliminationOutcomeRuleTests`, `BattleOutcomeServiceTests`; tick-order snapshot string). GameFlow 238, Core 165, Composition 41, Ui 454, Networking 139, Ships 645, BattleInput 503.
  - Step 2 `ac345ebc2`: `TargetGroup`, `TargetGroupFactory`, `ITargetGroupFactory`, `ObstacleContact`. `ClientAttackDataFactory` kept (H6 held); fields like `_mainAttackData` unchanged. Combat 415, Navigation 473, Health 473, Squadrons 270, Core, EnemyAi 945.
  - Step 3 `f71eefbac`: `SpawnFacingService`, `ISpawnFacing`, `CenteredSpawnFacing`; 7 `SiteStatusIcon*` types (enum values kept) + 5 fixtures. Ui, Navigation, Capture 125, Economy 149, Map 139, Core.
  - Step 4 `51f3d77d8`: `ProductionUi`, `ProductionUiController`, `IProductionPresenter`, `ProductionModel`, `IProductionModelObserver`, `ProductionService`, `IProductionService`. Same commit: Addressables address `FactionUi → ProductionUi` (`AssetGroups/Ui.asset`), `AssetMappingData` key, `BattleAssetPreload.UI_KEYS`, prefab `Prefabs/Ui/Factions/FactionUi.prefab → ProductionUi.prefab` (GUID kept; 1-line diff: root name). Economy, Ui, Core (UI load-key tests), EnemyAi, Networking, GameFlow, BattleInput, Composition.
  - Step 5 `7709a500a`: 11 `*Vfx` (`MuzzleFlashVfx`, `ImpactVfx`, `IImpactVfx`, `IonPulseVfx`, `IIonPulseVfx`, `HarmonicBombVfx`, `GravityWellRingVfx`, `ShockwaveVfx`, `UnitExplosionVfx`, `UnitWreckVfx`, `IonStunFieldVfx`) + `ImpactEffects`. Tool strings (`UnitHelperMeshStripper` lists, `Tools/Blender/*/Verify.cs` `Config(…,"UnitWreckVfx")`) follow the type name. `AGENTS.md` legacy-`View` line updated. Combat, Health, Abilities 308, Ships, Squadrons, Core, Composition.
  - Step 6 `057f15f21`: `MarqueeDragInput` (interface `IMarqueeSelectionPresenter` + `FakeMarqueeSelectionPresenter` kept: H4 held), `SuperWeaponUiController`, `MiniMapTacticalMarks`, `UnitActionsUiController` (+ fixture), `PauseMenuUiController`. Ui, BattleInput, Abilities, Core, Composition.
  - Step 7 `a09f45bd9`: 11 widget `*View` (`ShipAbilityBarView`, `ShipAbilityButtonView`, `ShipAutoPowerButtonView`, `ShipDestroyMenuView`, `ShipSelectionGroupView`, `ShipStateView`, `FactionUnitView`, `HeroIconView`, `SimulationFleetRowView`, `SpawnShipView`, `EndGameLossRowView`) + `TooltipIconEntry → IconEntry`. Prefab `ShipAbilityButtonUi.prefab → ShipAbilityButtonView.prefab` (no address; GUID kept). `ISpawnShipUi` kept (H19). Read-back: `TooltipIconData.asset` 158 `icons` entries, sprites set. Ui, Economy, Abilities, BattleInput, GameFlow, Core.
  - Step 8 `b6a5a2176`: all 16 approved facade renames (list below) + fixture `HighlightFacadeTests`. Combat, Health, Abilities, Squadrons, BattleInput, EnemyAi, Vision 82, Ships, Capture, Economy, Networking, Core, GameFlow, Ui, Composition — all passed.
  - Residual scan: 0 old names left in `Assets/Scripts` and `Tools` code/text.
  - Not renamed (held): H1 overlays, H2 `CinematicCameraPresenter`, H3 `TutorialSetupHintsController`, H4 `IMarqueeSelectionPresenter`, H5 `OnlineHostGameCommand`, H6 `ClientAttackDataFactory`. Test helpers containing old words (`FindFiredIonPulseView`, `AttackDataStub`) kept.
  - Hazards: profiler/attribution marker names change (H7) for `BattleOrchestrator`, `BattleOutcomeService`, `SiteStatusIconPresenter`, `ProductionUiController`, `ProductionService`, `MarqueeDragInput`, `SuperWeaponUiController`, `MiniMapTacticalMarks`, `UnitActionsUiController`, `PauseMenuUiController` → compare captures by new name. `m_EditorClassIdentifier` in 141 prefab/asset files still shows old class names (cosmetic; Unity rewrites on next save; GUID binding unaffected). Player-only `#else` code renamed by text but not compiled here → next Jenkins player build is the check (H9).
- [x] Approved renames that do not move folders: `GameController → GameFlow`, `SkirmishOrchestrator → BattleOrchestrator`, `SkirmishScope → BattleScope`, `BattleVictoryModel → EliminationOutcomeRule`, `BattleVictoryService → BattleOutcomeService`, `AttackData → TargetGroup`, `RadarContact → ObstacleContact`, `ISquadron → ISquadronFacade`, `StationFacingService → SpawnFacingService`, `StructureStatusIcons → SiteStatusIcon*`, `Faction* → Production*` (with Addressables address + preload entry in the same commit), `<Effect>Vfx` (11 + `ImpactEffects`), the 5 misnamed `UiController` subclasses, widget `View` suffix (11).
- [x] Facade renames — **approved by the user 2026-12-02** after seeing the list ([[TODOs/Refactoring/Clean_Architecture_Review/S1_Consolidated_Map - Facades]]):
  - `ISquadron → ISquadronFacade`. (The `IWeaponReachFacade` merge is dropped; `IWeaponReachFacade` and `IUnitCombatObserverFacade` both stay.)
  - `IEntityDestroyFacade → IDestroyFacade`; `IEntityHighlightFacade → IHighlightFacade`; `UnitHighlightFacade → HighlightFacade`; `IEntitySelectionFacade → ISelectionFacade`; `IEntitySelectionObserverFacade → ISelectionObserverFacade`; `IHangarCommand → IHangarFacade`; `IReplicaDeathFacade → IDeathReplicaFacade`; `HealthReplicaDeathFacade → DeathReplicaFacade`; `IShipAbilityFacade → IAbilityCasterFacade` (67 files, all members kept); `IShipAbilityCastFacade → IAbilityCastFacade`; `ShipCombatObserverFacade → UnitCombatObserverFacade`; `ShipVisionFootprint → ShipVisionFootprintFacade`; `ShipMarqueeHull → ShipMarqueeHullFacade`.
  - `IHealthFacade → IDamageableFacade` (it applies damage; 18 files) and `IHealthDamageFacade → IDamageObserverFacade` (read-only damage events; 5 files). User confirmed 2026-12-02: the earlier `IHealthFacade → IDamageObserverFacade` was a typing mistake; the list as proposed is approved.
- Verify: rename-safety tests; categories per rename. User: open each renamed screen once in game.

### W4 — Feature folders (move only, one feature per commit)

- W4 done 2026-12-03: 22 feature commits `c94c97a53` (Vision) … `237c73232` (Core) + fix-ups `92002fe11`, `630ad3474`, `b28d516e2`, wrap-up `a873e4a49`, `a6ec20976`. Compile clean at every commit. In-game checks pending (see `User:` line below).
  - Tool: `Tools/Refactor/feature_move.py <spec>` (namespace + `using` + qualified-name rewrite, one pass, ~7 s) → `Tools/Refactor/UnityBatchMove.cs` (`AssetDatabase.MoveAsset` batch, GUIDs kept, ~10 s per 100 files) → `Tools/Refactor/run_specs.sh` (move → `unity recompile` → commit). Specs: `Tools/Refactor/specs/01_vision.txt` … `22_core.txt`.
  - Namespaces: `EmpireAtWar.Battle.<Feature>`; `…Battle.Entities` (Shared, markers, `CombatModifiers`), `…Entities.{Ships,Squadrons,SpaceStations,DefendPlatforms,MiningFacilities,Structures}`; `EmpireAtWar.Ui.Base[.Tooltip|.Popups|.Anchors]`, `Ui.Hud.<Folder>`, `Ui.Menu[.<Screen>]`; `Tutorial.{Hints,Guided,Card}`; `Platform.<Area>`; `Composition`; `Core`.
  - Kept on purpose: 33 Mirror `*Message` types (namespace frozen to W8-j); `EmpireAtWar.Lifecycle`; root-namespace `INotifier`/`IObserver<T>` (in `EmpireAtWar.Core` they clash with `System.IObserver<T>` in ~25 files).
  - `[MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities")]` on the 24 ability settings classes; `ShipAbilityCatalog.asset` not reserialized (loads via `MovedFrom`; catalog test passes).
  - Left in old folders (held): `Entities/Cheats`, `Services/Cheats`, `HintCheatPresenter` (H11); `Entities/CinematicCamera` (H2); `ShipOrderTelemetry(+Source)` in `Services/Enemy` (W5-f, H9). `VisionHullGeometry` moved to `Core/Math` without the `PlanarGeometry` merge (merge is not move-only). `UnitActionId` has no explicit enum values yet (plan 12 asks for them; code change). `Entities/Tooltip` went to `Ui/Base/Tooltip` whole (Base vs `Ui/Hud/UnitTooltips` split not done).
  - Tests: once at the end, 20 categories (Core, Composition, Map, Navigation, Combat, Health, Ships, Squadrons, Abilities, Capture, Economy, EnemyAi, Vision, BattleInput, Ui, Audio, Networking, GameFlow, Balance, Simulation): 5,873 run, 1 failed (`MenuFactionAudioTests` hard-coded the old `MainMenuScope.cs` path) → fixed, fixture 10/10. Dependency test 4/4 (module map: final-tree folder lines, 59 stale lines removed). Exception list unchanged except full-name updates.
  - Hazards: Mirror RPC/command hashes use full method names → old and new builds can't play each other (same as any version bump). `m_EditorClassIdentifier` strings in prefabs show old namespaces (cosmetic). Player-only `#else` code renamed by text, not compiled here → next Jenkins build is the check. Burst jobs changed namespace only.
  - Process lesson (user, 2026-12-03): the first 13 commits ran tests after every commit (~1.5 h). Speed rules below apply; moves go through Unity batch, not per-file `git mv` (it collided with another git user and left half-moved commits, fixed in `92002fe11`, `630ad3474`).

- Order (least depended-on first): `Battle/Vision` → `Battle/Navigation` (+ the 5 route/kinematics types; `ShipMoveComponent` stays in Ships) → `Battle/Health` → `Battle/Combat` (+ `CombatModifiers` → `Battle/Entities/Shared`, `Battle/Combat/Rating`) → `Battle/Entities/{Shared,Ships,Squadrons,Structures}` → `Battle/Players` → `Battle/Abilities` → `Battle/Orders` (pace types here) → `Battle/Economy` → `Battle/Map` (spawn facing, spawn blocking) → `Battle/Flow` → `Battle/EnemyAi` (both AI folders + `AllyAiMarker*`) → `Ui/{Base,Hud (11 folders),Menu}` → `Tutorial/` → `Platform/{Saves,Settings,Audio,Graphics,Input,Camera,Networking}` → `Composition/`.
- One namespace per feature (`EmpireAtWar.Battle.Combat`, `…Entities.Ships`, `…Entities.Squadrons`). Legacy roots (`EmpireAtWar.Models`, `.Controllers`, `.Views`, `.Presenters`, `.Mvc`) disappear here. Exception: the `*Message` types keep their namespace.
- `ViewComponents` (52 files) and `Components/TeamColor` are distributed to their features in the matching commit.
- HUD: only the Q5 verdicts. 84 screens/widgets move folders with no code change; 48 types stay with Battle.
- Folder-level detail: S1 `Moves` note (133 folders, 2,127 files; 48 folders send some types elsewhere; 94 type-level exceptions, incl. `OwnedCircle*` → Vision, all 4 `AllyAiMarker*` types → EnemyAi, the whole `CombatModifiers` folder → Shared).
- `[SerializeReference]` types (24 ability settings classes) get `[MovedFrom]` in the same commit as their namespace change.
- Verify: per commit, the feature's categories + `Composition`. User: Burst inspector check after Vision, Navigation, Combat, Squadrons commits; one skirmish smoke after every third commit.
  - Pending user (W4, batched): Burst inspector shows the fog, radar, NavMesh/spacing/route and squadron grouping jobs; one skirmish (HUD, abilities incl. super weapons, AI); open the main menu screens; one online match (Mirror messages kept their namespaces).

### W5 — Contracts (signature changes, no behaviour change)

- W5 status 2026-12-03 (all but the W5-h remainder): 27 commits `95a1f8bfb` (W5-j0) … `937a9a941` (test fixes), compile clean at every commit.
  - Tests: one partial wave-end run, before the fake fixes. Composition 43/43, Capture 125, Economy 149, GameFlow 238, Map 139, Networking 139 passed. Failing then: EnemyAi 111, Navigation 62, Abilities 30, Audio 18, BattleInput 16, Health 5, Combat 4, Core 3 (mostly W5-b fakes without the health facade; fixed in `937a9a941`, not rerun). Ships, Simulation, Squadrons, Ui, Vision not reached (Ships pass hit the 4-min cap). **Rerun the categories before closing W5** (user stopped test runs).
  - Dependency list regenerated: 202 → 78 lines (74 edges, 7 standing). 2 new lines `EntityFeatureBindings -> VContainer.IObjectResolver(Extensions)`: the user-chosen factory lambdas (`WeaponModel`, `ResearchHealthData`); same type already listed for container use.
  - Fix found by the user in a battle: `ResearchHealthData` as `IHealthData` with `WithParameter<IHealthData>` → VContainer circular-dependency error at entity spawn (its cycle check ignores `WithParameter`). Fixed with a factory registration (`dedae305e`). Rule: never register a decorator `As<I>()` that takes an `I` through `WithParameter`; use a factory.
  - Deviations from the text: `AiWorldSnapshot`, `UnitStrengthMark` kept their names; zone-owner rows written by battle code through `AiTelemetryLog` (no AI-side recorder: row order unchanged); hint optional features via `TryResolve` in `HintRegistrations` (an `IReadOnlyList<T>` resolves empty in the human-player child scope); reinforcement button reference moved onto the `ReinforcementUi` prefab (only reader; no new data asset); 9 of 12 `IsPlayerMatch` sites (3 read `BattleResult`/`IGameModelObserver`); `WithLocalList<T>` helper skipped; capture-site prefabs still carry an unused `TooltipHoverView`.
  - Open (W5-h): Saves-side load handoff + `IPendingBattleLoad` (exception line renamed `BattleSession -> BattleSave` until then), `BattleSaveValidator` migrator/validator split, golden v4/v5 fixtures.
  - User checks (one list): one skirmish — tooltips for ships, squadrons, platforms, mining facilities, stations; capture-site hover (incl. over the site icon); hazard tooltip while dragging reinforcements; carrier squadrons guard their carrier; fade at start. One Battle Simulation restart (and setup screen pause). One Survival wave. One online session: lobby seats, save/load, reconnect, ship self-destruct while disconnected. `_ai.csv`: zone-owner and human economy rows present.
- [x] W5-a Facades move from `BaseEntity` to their features; raycast lookup → Selection (one documented `GetComponentInParent`); `IEntityLocator` loses `Collider` / `RaycastHit` overloads.
- User decisions 2026-12-03 (override the W5 prep defaults Q2–Q4):
  - **Guard-carrier → `HangarComponent`** (Q2). It already holds `_carrierId`; inject `IEntityLocator`, call `squadron.Guard(_entities.GetEntity(_carrierId), Vector3.zero)` in its private `Launch` right after spawn (once per launch, not hot). `Entity` is the only subscriber today → delete `IHangarLaunchEvents`, `Entity.HandleSquadronLaunched`, the `Entity` ctor parameter and the `EntityInstaller` `WithParameter`; 32 `Entity` ctor calls in 17 test files drop the argument. Stop and report only if a new issue appears (e.g. a launch while the carrier is not in the locator).
  - **Prefab/asset rewiring is in scope** (Q3): `ReinforcementData.ReinforcementButton` → a Ui data asset (editor script assigns + reads back the reference); capture-site hover through the world-tooltip source, then delete `tooltipHover` (user checks the tooltip text at wave end). Minimap-mark lines (3) go with `UnitMiniMapMarks` in W8-o.
  - **Factories** (Q4): move the 5 entity factory implementations (`ShipFactory`, `SquadronFactory`, `SpaceStationFactory`, `MiningFacilityFactory`, `DefendPlatformFactory`) into `Composition`, behind Battle-owned interfaces (`IShipFactory` …); callers depend on the interface. Removes their 25 R2/R6 exception lines. Coordinate with W8-d (return types → `IEntity` later).
  - **`WeaponModel`** (Q4): one constructor (the accuracy dictionary). `EntityFeatureBindings` registers `r => new WeaponModel(r.Resolve<DamageMatrixData>().CopyAccuracy())`; delete the `DamageMatrixData` ctor and its `[Inject]`. Same per-entity copy as today; `BattleSimulation` unchanged.
  - Q1 (`BattleSession` in `Battle/Flow` with `IPendingBattleLoad`) and Q5 (static `PlanetDisplayNames`) — prep defaults kept.
  - Wave-end tests: union of touched categories + `Composition` + dependency test — **no full suite** (user).
- [x] W5-b `IEntity.HealthModel → IEntity.Status` (hot readers keep concrete types).
- [x] W5-c `GameData → BattleSession` (8 handoff rules, Q1); `IsPlayerMatch` flag; `OutcomeRule` removed.
- [x] W5-d Loss identity via `IStructureKindFacade.TypeId`; `IsPlayerBase()` in SpaceStation. (Factory return types moved to W8-d: they cannot change while callers subscribe to `OnRelease` on the concrete types.)
- [x] W5-e Marker layer → `Battle/Entities/Shared/Markers` + Selection-owned read interface; tooltips built by UI; remaining `Battle → Ui` references removed.
- [x] W5-f `Battle → EnemyAi` references removed (telemetry calls, `PlacementThreatSnapshot`, order telemetry owner, `SimulationResetService → IBattleResettable`).
- [x] W5-g Networking interfaces owned by Battle (`IBattleStartGate`, player names, match connection, lobby seating).
- [ ] W5-h Saves: feature-owned snapshot types and capture/restore; `BattleClock`, `StructureKind` out of the save folder; `BattleSaveValidator` split into migrator + validator, keeping today's staged commit (a rejected save keeps its original data and can be retried; `BattleSaveServiceTests:315`); version 5 keeps accepting 4. No shared save/network capture.
  - 2026-12-03 partial: 17 DTOs moved (`2941fdab6`); `BattleLossesSaveSource` adapter + `IBattleRestoreStep` (`b48f1e135`). Open: load handoff, validator split, golden fixtures.
- [x] W5-i Container use: the 24 pure C# files that import VContainer; `ContainerLocal` behind an installer helper; `IObjectResolver` out of hints.
- [x] W5-j `BattleScope` split into per-feature registration classes (tick-order snapshot must not change).
  - Before starting: `BattleScopeTickOrderSnapshotTests` (commit `691b7baf4`) covers a Skirmish duel only. Add Survival and Battle Simulation snapshots first; those modes register different services and are unprotected today.
- [x] W5-k Small approved contract items the first draft missed: Interdict "owner may end it" as a virtual property on the settings class; `ISimulationSetupPause` folded into `ISimulationLauncher`; guard-carrier rule into `HangarComponent` (removes `IHangarLaunchEvents` from base `Entity`); `IUiCancelRouter` / `IUiCancelHandler` → `Platform/Input`; planet display names into planet data. (The `IWeaponReachFacade` merge is NOT here: it changes behaviour → W8-n.)
- Verify (wave end, once): union of touched categories + `Composition` (no full suite); exception list shrinks to the approved exceptions (Combat ↔ Health, `ControlGroupAssignmentFlow`). User (wave end): one online session covering W5-g and W5-h together (save/load, reconnect).
- Order for speed: W5-j's two new tick-order snapshots (Survival, Simulation) are written at wave start with the other steps' test edits, run in the wave-end pass.

### W6 — Class splits (one class per step; structure only)

- Each step: one commit per class — the split plus the reflection-test updates it needs (was two commits per class; ~14 commits saved). Same behaviour.
- Before the first AI split: one `Tools/BattleAudit` baseline run (user); after the last AI split: one comparison run. Not per class.
- [x] `WeaponComponent` (Q7 conditions) · [x] `Squadron` → order runner + pace · [x] `ShipOrderRunner` extractions (no formula merge) · [x] `EnemyFactionController` → production / deployment / rules · [x] `EnemyStrategicContextBuilder` (10 classes) and the 3 other AI files > 1,300 lines · [x] `UnitOrderService` · [x] `CaptureSitesSystem` (build selection split out, stays in Battle; the `*System → *Service` rename and plain-class change are NOT approved — skip until the user decides) · [x] `ThreatNotifier`, `SkirmishScreenText` (static text helper out of `SkirmishUi`); `UnitMiniMapMarks` → W8-o · [x] `OnlineMatchService` (reduced: 3 pieces) · [x] `ReinforcementService` (authority vs drag, both in Battle) · [x] `SettingsRouteUiController`, `PerformanceAnalyticsSampler`, `HangarComponent`; `SimulationResetService` → W5-f.
- User decisions 2026-12-03 (W6 prep questions): `UnitMiniMapMarks` → W8-o (behaviour, not a split); `OnlineMatchService` reduced split (`OnlineTransport`, `ReconnectClient`, `ReconnectHost`; lobby + launcher stay in the facade), after W5-g; AI names with `Enemy` prefix + role words and the 2 extra holders `EnemyGroupForces`, `EnemyWingAssignments` approved; `FindReplacement` stays in `ShipOrderRunner`; `SquadronOrderFacade` forwards through `Squadron`; `SimulationResetService` (W5-f) and `MarkerInputController` out of W6.
  - Exception lines: W5 runs first and removes the `ReinforcementService` (8) / `OnlineMatchService` (3) lines. Any line that survives W5 may be renamed to the new class in the split commit (same edge, new type name, as in W3); a genuinely new edge still stops and asks.
- Verify (wave end, once): union `Combat,Ships,Squadrons,Navigation,Balance,EnemyAi,Economy,GameFlow,BattleInput,Capture,Networking,Audio,Ui,Core,Composition` + dependency test — no full suite (user). User (wave end): one skirmish vs AI + the BattleAudit comparison.
- **Evidence 2026-12-03 (code done; user checks open):**
  - Commits: `455e50904` (steps 1–11 as one, first commit was blocked), `d47c92255` (12), `00ec79d38` (13), `dd66f6f51` (14), `cff68ab8d` `1e79355d7` `ff012a56e` `8ffb9f49f` (15.1–15.4), `d459ad0ac` (15.5–15.11, 16, 17 together, user asked), `f28e71e47` (test fixes).
  - All 17 steps done (`SimulationResetService`, `MarkerInputController`, `UnitMiniMapMarks` out by decision). Line counts: `EnemyStrategicContextBuilder` 4,013 → 1,563; `EnemyProductionStrategy` 1,960 → 791; `EnemyTaskForceExecutor` 1,537 → 423; `EnemySquadronCommander` 1,347 → 409; `WeaponComponent` 1,380 → 973; `OnlineMatchService` 1,018 → 895; `Squadron` 901 → ~400.
  - Tests: 15 categories, 4,808 run; first pass 16 failures, all W5-b fake leftovers (`SquadronTargetSelectorTests` target fakes without `HealthObserverFacade` ×15; `GravityWellOrderNotifierTests` fake reading its throwing `Status`), fixed in `f28e71e47`, reruns `Squadrons` 270/270 + fixture 1/1. `DependencyDirectionTests` 4/4. No exception-list change; no new edges.
  - Deviations kept in the owner (shared mutable state, behaviour risk): surplus buying in `EnemyProductionStrategy`; marker fields + `_lastOrderPoint` in the executor; reconnect-client flow + `ClearRecovery` in `OnlineMatchService`; `FindFocusEnemy` / own `RequestDefense` writers and `UpdateArmadaSituation` in the builder. `EnemyDeploymentService` built inside `EnemyProductionService` (not registered). Step 15 order: FleetSituation before PoolZones.
  - Lifecycle marker renamed: `EnemyFactionController.<Phase>()` → `EnemyProductionService.<Phase>()`.
  - W7 inputs: one-line helper copies marked `// W7:` (`PlanarDistance`, `PlanarDistanceSquared`, `EVEN_FIGHT`, `IsAlive`, `VerifiedSteamId`, `RecordStabilityEvent`, `GetTradeCorrection`, `RateAgainstArmada`, `CentrePosition`, `PriorityConstructionPending`).
  - Open user checks: one skirmish vs AI; BattleAudit comparison (no pre-step-11 commit exists; nearest baseline `937a9a941` also lacks steps 1–10); two-PC session for `OnlineMatchService`.

### W7 — Rules and helpers that exist twice and already agree (move only)

- Brief: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W7 Brief]]. Source lists: [[TODOs/Refactoring/Clean_Architecture_Review/Q8_Todo_Review_Sweep - Lists]] (no W7 prep note).

- [ ] One `AddBaseTarget` for the radar → weapon rule (4 entities); `HangarCapacity.MaxLaunched` (6 places; cap 0 as decided); shared purchase limits for the checks human and AI really share (the intended human/AI differences stay separate); `DefendPlatform` + `MiningFacility` shared pieces; `EstimateLoss` moved unchanged; the 3 live ability constants into settings assets; starting-credits range into `EconomyData`.
- [ ] Enum mappings: one per enum; explicit maps for parallel enums. `UnitRequest.Id` strings and persisted enum values unchanged.
- [ ] Static helpers: move the ~127 non-private ones; merge private static helpers with identical bodies into one shared helper (list from Q8 Lists; compare bodies before merging).
- Verify (wave end, once): `Economy`, `Squadrons`, `Combat`, `Balance` + categories of touched helper callers. Any case where the two copies differ is NOT merged here (compare bodies while editing, not by test runs).
- 2026-12-03 evidence (W7 partly done; stays active):
  - Commits `17c62eec9` … `6c6405a92`, 24 W7 commits; each compiled.
    - Step 1: `IWeaponComponent.AddBaseTarget`. The first edit dropped `[Inject]` on `WeaponComponent.Construct` (station spawn NRE in game); fixed in the same commit, `Composition` 43/43.
    - Step 2: `PurchaseLimits`. Step 3: `HealthLossEstimate`. Step 4: Fighter Coordination / Sensor Jamming values moved to `ShipAbilityCatalog.asset`.
    - Step 6, enum keys: `DefendPlatformAssets` (AI satellites), `MiningFacilityAssets.GetDataKey/GetViewKey`, `ShipAssets`, `SquadronAssets`, `SpaceStationAssets`. Maps: `SkirmishOccupantDifficulty`, `SurvivalFactionOptions`.
    - Step 7: own-class statics → `private`, test-only statics → `internal` (11 feature commits); 3 identical `IsAlive` copies → `OrderEntityStatus`.
  - Step 5 done after the user's answer: `5a437ecb1`, starting credits in `EconomyData` via `IStartingMoneyData`.
    - Reran Economy 150, Ui 454, GameFlow 238, Networking 139, Audio 139, Capture 125, Composition 43: all green. `DependencyDirectionTests` 4/4; exception list unchanged.
  - Step 7 completed after the user's "name and move": commits `0284e8e67` … `ccd0def79`. Cross-class statics now live in named static homes, one commit per feature (list in the brief). 17 identical `PlanarDistance` copies and 5 identical `PlanarDistanceSquared` copies merged into `EnemyZoneGeometry`. A few statics were kept on purpose (reasons in the brief).
    - Tests rerun: 17 categories, 5,237 tests, 5,236 passed.
    - 1 failure belongs to W8-b: `EnemyFactionControllerLifecycleTests.SecondStation_RefundsAnUnsupportedUpgrade_AndKeepsAnUnplaceableStationQueued(False)`, null `StationLevelData` in `EnemyFactionModel.HasSecondStationLevel`. W8 fixed it in `05a35843b`; the fixture passes 44/44 (W8's run).
    - `DependencyDirectionTests` 4/4; exception list unchanged.
  - Commit hygiene: `3765619eb` swept in uncommitted W8-b edits (directory-path commit). W8 fixed it in `3ace7ce47`. Since then W7 commits use explicit file lists.
  - Remaining: the brief's Open questions only.
  - Tests: 17 categories, 5,223 tests (Combat 415, Health 473, Ships 645, Squadrons 270, Abilities 309, Economy 149, EnemyAi 945, Balance 74, Ui 454, BattleInput 503, Audio 139, Capture 125, Composition 43, GameFlow 238, Networking 139, Map 139, Core 163), all green after `6c6405a92`.
    - Abilities had 14 pre-existing W5-b fake failures (`HarmonicBombTests`, `SuperWeaponTests` missing `HealthObserverFacade`); fixed in `6c6405a92`, rerun 309/309.
    - `DependencyDirectionTests` 4/4. The proposed exception list equals the current one: no new violation, nothing regenerated.
  - User checks: see `TODOs/User_Acceptance_Queue.md` → W7.
- 2026-12-04 brief Open answered (user) and applied:
  - Keep apart: `Ship`/`Squadron.HandleEnemyAdded`; human-vs-AI purchase rules; `DefendPlatform`/`MiningFacility` pieces. No Tutorial/Survival credits in `EconomyData`.
  - Hangar cap unified → `cef9d3bb8` `HangarCapacity` (`Launches`, `MaxLaunched`, `LaunchedPerBay`): combat rating, `SquadronPool.CountPrewarm` (**behaviour: prewarm now respects the ship cap**), `HangarModel.PendingLaunchCount`, `ProductionUiController`, `ShipRoleRules`. Not done: `BattleAssetPreload` (cap 0 skip; file open in a parallel session); `HangarModel.IsShipCapReached` kept (runtime state). New fixture `HangarCapacityTests` (`Squadrons`), not run.
  - `fdc41bdf8`: 3 `PlanarDistanceSquared` copies + `EnemyZoneGeometry.DistanceSquared` → `EnemyZoneGeometry.PlanarDistanceSquared` (bit-identical: `sqrMagnitude` with y = 0 adds an exact 0); `AttackMoveEngagement.IsAlive` + `RadarScanService.IsDetectable` → `EntityDetection.IsDetectable`; 6 Editor tools read `ShipAssets.VIEW_SUFFIX`.
  - `1794be4cf` `TacticalMarkTypes` (Ui/Hud/Map/Model): explicit `MarkType` ↔ `TacticalMarkerType` map; 5 offset-arithmetic sites removed.
  - `EnemyForwardSpawnAnchors.Select` NOT deleted: live (`Collect`/`CollectPlannedWave` → `EnemyDeploymentService.TryForwardSpawn`). Brief claim was wrong.
  - Ship class labels: done `33d12b25e` `UnitLabels` (Ui/Base, sentence case; 5 readers). Investigation had found 2 label tables (`UnitTooltipContent`, `ProductionUi`) + 3 raw `ToString()` sites; no hint cache, AI role copy or "proxy tags" found in code. Waiting on the user.
  - Multi-type files + null guards (user: do now, only silent-null and mandatory guards, no logic change): being done in a parallel session (W9 chat); 30 production files, ~22 removable guards listed.
  - Compile clean after each commit; tests not run (user runs later): `Squadrons`, `Combat`, `Economy`, `Ui`, `EnemyAi`, `Vision`, `BattleInput`, `Composition`.

### W8 — Behaviour changes (one per step; each needs user acceptance)

- Brief: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W8 Brief - 1]] + [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W8 Brief - 2]]. Prep: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W8-d Prep]] (W8-d only).

- Speed: implement all steps one after another (one commit each, compile only); write each step's acceptance line into `TODOs/User_Acceptance_Queue.md` as it lands; tests once at wave end. The user accepts in one pass: one skirmish, one survival, and one two-PC session covering W8-c, W8-f and W8-j together. A failed gate → fix commit, re-check only that gate.

- ~~W8-a Host rejects locked-unit purchases~~ — **dropped by the user (2026-12-02): do not change current business logic.** No unlock check is added on the purchase path.
- [x] W8-b Second station needs main level 2 for human and AI, from data.
- [x] W8-c Survival defeat decided by the host only. Two-PC check.
- [x] W8-d Death events and factories, in one buildable step per entity kind: every subscriber of `OnRelease` / `Destroyed` on a unit or structure moves to the health death event, then the factory returns `IEntity`. Ships first, structures second. Station death timing stays as it is.
  - Full subscriber list (grep 2026-12-02, 21 sites; the first draft listed 10 because the main agent's own command cut the output):
    - Ships (4): `EnemyFactionController.cs:942`, `CheatService.cs:124`, `ShipReinforcementPlacement.cs:64`, `ReinforcementSaveSource.cs:76`.
    - Mining facilities and platforms (14; first draft said 13): `EnemyFactionController.cs:962,987`; `SiteFacilityBuilder.cs:82,89,101`; `CheatWorldService.cs:87`; `AbandonedPlayerTakeover.cs:153,158`; `MiningFacilityReinforcementPlacement.cs:51`; `DefendPlatformReinforcementPlacement.cs:51`; `CaptureSitesSaveSource.cs:49,56`; `ReinforcementSaveSource.cs:104,111`.
    - Space stations, event `Destroyed` (3; first draft said 4): `EnemyFactionController.cs:978`; `SecondStationReinforcementPlacement.cs:51`; `ReinforcementSaveSource.cs:94`.
  - **Decision (user, 2026-12-03): Option A** from [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W8-d Prep]]. Do NOT move handlers to `HealthModel.OnDestroy` (it fires later: second-station slot would free after the upgrade refund and loss record; a torn-down capture-site facility hit late could free a rebuilt site). Instead add one death event on the shared entity facade, raised exactly where `OnRelease` / `Destroyed` are raised today (same cases, same order); factories then return `IEntity`.
    - Steps: d0 six Composition tests that lock today's behaviour (list in the prep note) → d1 facade event → d2 ships → d3 mining facilities + defend platforms → d4 space stations. One commit each; tests at wave end per Speed rules.
    - Prep note corrections: 21 sites confirmed; subtotals are mining facilities/platforms 14, stations 3; `Tools/Performance/SetupCrowdedBattle.cs` (`AdoptShip` with concrete `Ship`) changes with the factory return type.
  - These handlers release reinforcement capacity, free structure slots and clear capture-site facilities. **Behaviour check required per site:** the handler must fire in exactly the cases it fires today (death vs ordinary release, save-restore re-subscription, takeover). Re-run the grep with Serena before starting; a missed subscriber leaks capacity silently.
- [x] W8-e Pause menu calls the battle directly (analytics event kept).
- [x] W8-f Battle orchestrator is the only `Time.timeScale` writer. Two-PC check.
- [x] W8-g "Enemy fleet approaching" quiet period on battle time (both copies).
- [x] W8-h Ship sound cooldowns into the SFX service on game time; orbital shots through the world sound service.
- [x] W8-i Diagnostics settings group: logs and telemetry toggles, default on.
- [x] W8-j Message namespaces changed once. Needs **both** a protocol bump (4 → 5) and an app version bump in the same release: Steam lobby discovery filters by `Application.version` (`SteamPlatform.cs:161`), and a renamed hello message fails before the protocol check, so old and new builds must not meet in a lobby.
- [x] W8-k Arc-tracking mode deleted. User 2026-12-04 accepted the pursuit trial and asked for the removal. `d9039f144` (follower fixes found while porting tests: a paused order (speed cap 0) brakes at its own rate and no longer finishes the route; "past the end" stop only within 2 turning radii of the end; long frames sub-stepped at 0.05 s) + `a0ff08eab` (removal: `usePursuitFollower`, `UsesPursuit`, profile tracking, brake-before-replan, `ShipNavigationPlan.SpeedProfile`, `ShipRouteSpeedProfile.Matches`; 3 arc-only tests removed, 3 adapted). Navigation 463/463, Composition 49/49, `DependencyDirectionTests` 4/4, Ships 645/647 (2 `WeaponPowerBeaconPrefabTests` failures, unrelated prefab lamps). The Tector prefab's orphan `usePursuitFollower` line is in another session's uncommitted re-save; Unity drops it on the next save.
- [x] W8-l AI marker timing on `BattleClock` (approved earlier; timers change base). 2026-12-03 stop: intel sightings were stamped with `Time.time`, so marker checks alone would mix clocks. User 2026-12-04: move the intel clock → `688399a02`: all 69 EnemyAi `Time.time` reads (31 files) → `BattleClock.CurrentElapsed` (marker classes use the injected clock); `EnemyAiTelemetry` keeps Unity `Time.time` stamps for BattleAudit. EnemyAi 947/947, Composition 49/49.
- [x] W8-o `UnitMiniMapMarks`: one battle-wide minimap-mark service replaces the per-entity `MiniMapUnitMarkerPresenter` (from W6, user 2026-12-03). Changes marker add timing, slow-tick spread and marker order → user checks the minimap. Removes the 3 `EntityInstaller`/`MiningFacilityInstaller → MarkType, MiniMapUnitMarkerPresenter` exception lines.
- [x] W8-m First menu screen at launch decided only in `MainMenuOrchestrator` (online join / rejoin / host-left cases move there).
- 2026-12-03 evidence (W8; k skipped; l done 2026-12-04 `688399a02`; plan stays active):
  - Commits `3ace7ce47` … `64a3e902b` (19), each compiled: b `3ace7ce47` + `05a35843b`; c `20d1ab749`; d0 `35ac46e0f` (6 lock-in tests, green before d1), d1 `a753a2e16`, d2 `cdbf797f3`, d3 `aac086e85`, d4 `3596956d7`; e `8bcf280b2`; f `33746c2ed`; g `fa3cbd92e`; h `edb2945b1`; i `a4bf68b2b`; j `a3c9cea00`; m `a9820f342`; o `7c0d7536b`; wave-end fixes `64a3e902b`.
  - Decisions taken (brief Open, user 2026-12-03): b — every AI level-2 gate reads `StationLevelData` (`AiFleetPlanLevel`, `AiWingPatrolLevel`, `AiSurplusShipLevel`, `SecondStationLevel`; second station data level 1 → 2); i — option B, two toggles; j — namespaces mirror the folders, protocol 5, `bundleVersion` 0.2.0.
  - Notes: W8-d keeps `SpaceStation.Destroyed` as the facade event (timing unchanged); W8-h orbital shots are heard at the target, gated by the target owner's vision; W8-i dev-only CSVs keep their `#if`.
  - Tests: Economy 153, Capture 126, EnemyAi 947, GameFlow 242, Abilities 309, Ships 645, Navigation 473, BattleInput 503, Ui 455, Audio 139, Networking 139, Core 163, Composition 49 — all green after 7 fixes (minimap facade registration bug, settings tooltip list, SFX test clock). `DependencyDirectionTests` 4/4; exception list −3 (W8-o), proposed == current.
  - W7 ran in the same checkout: its `3765619eb` swept in part of W8-b; fixed by `3ace7ce47`.
  - User checks: `TODOs/User_Acceptance_Queue.md` → W8.
- ~~W8-n Merge `IWeaponReachFacade` into `IUnitCombatObserverFacade`~~ — **dropped by the user (2026-12-02). Both facades stay as they are.** Record of why: Source check 2026-12-02: today only ships and squadrons have `IUnitCombatObserverFacade` (`ShipCombatObserverFacade`); stations and platforms have `IWeaponReachFacade` (`StationaryAttackFacade.cs:10`). 25 call sites use `TryGetFacade<IUnitCombatObserverFacade>` as "is this a mobile combat unit", e.g. `EnemyPatrolSafety.cs:68,84,92`, `EnemyRecoveryAnchor.cs:149,157,169`, `EnemyStrategicContextBuilder.cs:3176,3239,3743,3828,3885`, `EnemyTaskForceExecutor.cs:517,539`, `FieldRepairService.cs:115`, `ShipThreatSense.cs:48`, `SquadronTargetSelector.cs:109`, `Squadron.cs:734`. One site already handles both on purpose (`EnemyStrategicContextBuilder.cs:3283–3284`). Giving stations the wider facade makes them pass those checks → AI, repair and threat behaviour changes. Conflicts with "do not change current business logic". Default: keep both facades; no merge.
- Not scheduled (user triage): online quicksave; ship destruction sound. Later, outside this plan: AI scheduler stall, host trusting client numbers, sender replay risks.

### W9 — Rules and documentation

- Brief: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W9 Brief]].

- Drafts ready: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W9 Prep]] + [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W9 Prep - Project Organization]] (written mid-W4; re-check paths against the final tree before applying).
- User decisions 2026-12-03:
  - Component lookups: allow all 3 (`GetComponentInParent` raycast exception, `TryGetComponent` in `CachedAssetService` and `UiClickListener`); document them as the allowed list in `AGENTS.md`.
  - 37 vault notes with old script paths → fixed in one scripted pass in W9.
  - Hot-path conditions from `Clean_Architecture_Review/Q7_CPU_Hot_Path_Protection` copied into `Rules/BATTLE_PERFORMANCE_GUIDELINES`; `AGENTS.md` links that rule note, not the plan note.
  - `Orchestrator` = a scene's entry point (`MainMenuOrchestrator`, `BattleOrchestrator`) — confirmed. `RenderAuditOrchestrator` (Editor) → rename `RenderAuditCaptureTool` (matches `RenderAudit*Tool`, `RenderAuditCaptureStatus`; update `Tools/EditorHub/README.md`). `TutorialDirector` keeps its name (agent's call: same role as `SimulationDirector`, `SurvivalWaveDirector`).
  - Still open: optional rules C4/C7/C12 + 2 implicit rules (prep note item 5); closing `Type_File_Split_And_Placement` and `Injection_And_Guard_Conventions`, and when the 35 method null guards go (item 6).
- [x] `RenderAuditOrchestrator` → `RenderAuditCaptureTool` (rename only).
- [x] `AGENTS.md`: project rules from the decisions (feature tree, one-way rules, `[Inject]` only on MonoBehaviours, interface rule, facade naming, `Orchestrator` meaning, raycast exception, wave rule, hot-path rule, the code conventions above, test category table).
- [x] [[Architecture/PROJECT_ORGANIZATION]] rewritten; stale notes fixed (`Multiplayer_Reconnect`, `Enemy_AI_Objectives`, `Map_*`, `UNITY_JOBS_AND_THREADING_RULES`, `Faction_Scalability`, hardpoint-health plan).
- [x] Fold or close [[Done/Refactoring/Type_File_Split_And_Placement]], [[Done/Refactoring/Injection_And_Guard_Conventions]], [[TODOs/Refactoring/Project_Organization_Followup]]. Follow-up narrowed (step 1 done, steps 2–7 kept). 2026-12-04 (user: do it now): 34 files split (13 per-feature commits `778ab8112` … `acd0b595d`), 26 method guards removed (`b513c770b`); both plans closed in `Done/Refactoring`; `ShipNavigationService` + `FormationModel` handed to [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]].
- [x] Optional CPU wins from Q7 listed as separate backlog items.
- [x] `Tools/Jenkins/TEST_INVENTORY.md`: all fixtures added since W0 (W0 fixtures, `TelemetryLogTests`, W5 snapshots) and the category counts, in one pass.
- 2026-12-04 evidence (W9):
  - Live check before writing: drafts corrected for W6–W8 (protocol 5, message namespaces `EmpireAtWar.Platform.Networking[.Online].Messages`, `OnlineMatchService` + `OnlineTransport`/`ReconnectHost`/`ReconnectClient`, one `Time.timeScale` writer `BattleOrchestrator`, 75 exception lines with 7 `standing` (`ControlGroupAssignmentFlow`, `FactionDefinition`), `Ui/Hud` 10 folders, `Platform/Networking/{Diagnostics,Messages,Online,States}`, VContainer pinned to a git commit).
  - Step 1: Serena `rename_symbol` (1 change) + Unity `asset move` of the `.cs` (GUID kept) + `Tools/EditorHub/README.md`; `unity recompile` 0 errors.
  - Step 2: `AGENTS.md` +73/−23 lines: `Feature Tree and Module Rules`, `Naming`, `IXComponent`, SOLID `Interfaces`/`High Cohesion`/`Injection`, raycast rule, `Change Safety`, `Hot Paths`, lookup exceptions + one `Time.timeScale` writer, Project Placement, File Organization and Conventions, Test Selection rows (Areas, UnitOverlays, Hud/Map, Hud/Economy, Hud/Flow, Platform/Graphics; `Services/Enemy` removed). `Battle/Flow/Simulation` not added to `Simulation` (its only test is `Composition`).
  - Steps 3–9: `Rules/BATTLE_PERFORMANCE_GUIDELINES` → `Refactor conditions`; `Architecture/PROJECT_ORGANIZATION` rewritten; 7 stale notes fixed; 38 reference notes rewritten by one script (git rename chain → new paths) + 11 hand cases; Follow-up narrowed; 13 Q7 CPU-win backlog items; `TEST_INVENTORY.md` regenerated (442 fixtures, 503 files).
  - Tests: `Core` 163/163; `DependencyDirectionTests` 4/4; proposed exceptions == current.
  - Left out (brief Open, no answer): 4th lookup `HintElementPreviewView`; Q8 implicit rules; optional §1.11 (incl. "test fake counts as an implementation", dropped from the Interfaces line); generic + non-generic file-pair bullet; closing `Type_File_Split_And_Placement` / `Injection_And_Guard_Conventions` + null-guard timing; cheats and `CinematicCamera` Test Selection rows (live rows kept as they were); `Platform/Assets` in `GameFlow` (live row kept).
  - User checks: read the `AGENTS.md` diff; Editor Hub render audit capture still runs.
- 2026-12-04 W9 follow-up (user decisions on Q8 implicit rules and §1.11):
  - Rules: [[Rules/CODE_RULES]] (new, detail) + `AGENTS.md` → `Code Rules` (summary), `Interfaces` (fake rule), `Observer` (no `UnityEvent`), test reflection rule; [[Rules/TEST_GUIDELINES]] updated. Dropped by user: no nested classes, interfaces-share-behaviour; extension-method rule deferred.
  - Code: `ProjectAssetBootstrap` takes the startup loading out of `ProjectScope.Awake` (+ `internal Install` test hook replacing reflection in 2 composition fixtures); `CachedAssetService.BeginPreloadComponent<T>`, `LoadPrefab` out of `IAssetService`; `MusicService.SOURCE_KEY`; `ISelectableMarker(s)` → `Battle/Orders/Selection`; 37 gameplay `Time.time` reads in 12 classes → `BattleClock`; 2 empty `catch` blocks documented.
  - Tests: Core 163, Composition 49, Abilities 309, Squadrons 270, Navigation 473, Vision 82, GameFlow 242, EnemyAi 947, BattleInput 503, Audio 139, Map 139, Networking 139 — all green. Ships 644/645: `AllegianceShipTests.SavedShip_HasNoSquadronsAndTargetableGuns` fails on an uncommitted `AllegianceShipData.asset` ability change (24 → 3) made outside this work.
  - Open sites: backlog item "Apply the new code rules to existing sites" (hint preview Option B, 4 runtime-built composition objects, `BattleAssetPreload` GameObject preloads, ~95 magic strings, `VisionService` test-only `Time.time` overload).

### W10 — H19 module proposals (approved by the user 2026-12-04, "agree on all")

- Same rules as W5+: move/rename commits apart from behaviour commits; compile per step; tests once at wave end; commit through a separate index (parallel sessions share this checkout).
- Verify each item against live source first (S1 list is from 2026-12-02; W3–W9 renamed or split some targets).
- [x] `IBaseState → IShipState`
- [x] `IHardPointModel → IHardPointTarget`, `HardPointAdapter → HardPointTarget`, `ShieldComponent → ShieldVisuals`
- [x] `UnitActionId → UnitOrderAction`, `UnitActionTargetingModel → PendingOrder`
- [x] `EntityLifetimeScope → EntityScope`, `SceneService → SceneLoader`, `BaseFactory → EntityScopeSpawner`
- [x] `PlayerService → StationSpawner`
- [x] `MatchRules` split → `BattleDefinitionRules` (Flow: `Validate(BattleDefinition)`, `IsValidProductionHost`), `LineupRules` (Players: player limits, `FindHuman`, `Validate(slots)`); `GetMaxPlayers(MapSize)` → `MapSizeSettings.MaxPlayers(MapSize)` (static), since Map/Ui must not name Flow. `b9da6520a`
- [x] 4 vision renames: `FogMaskGrid`, `FogFalloff`, `StructureVisionSource`, `IVisionData`. `FogOfWarSystem` kept (H17).
- [x] `MapLayoutView → BattleMapBuilder`; `CaptureRing`, `BattleAtmosphere`, `HazardCloud`, `HazardEntryCueSpawner` (`IHazardEffectsView` name kept).
- [x] `MapDecorationView` (static) → `MapDecorationSpot.Spawn(Transform parent)` (method on the data; user brief 2026-12-04). `3c5afeaff`
- [x] `FormationModel → FormationLayout`, `BattleFormationModel → SurroundFormation`
- [x] MiniMap/HUD: `StationMiniMapMarks`, `CaptureSiteMiniMapMarks`, `ReinforcementZoneMiniMapMarks`, `MiniMapAlerts`, `WorldTooltips` (tick snapshot strings updated).
- [x] `TooltipLifecyclePresenter` folded into `TooltipService`: HUD-hidden `HideAll()` runs at the end of `Tick()` after the provider step (same frame order: the presenter ticked right after the service); main menu resolves `IHudVisibilityObserver` from `UiService`. 3 tick-snapshot lines removed. `dfc978616`
- [ ] Optional `MarkView → MiniMapMarkView` (not in the 2026-12-04 brief).
- [x] `ITooltipClock → IUiClock`; `WeaponHardPoint.WeaponPresenter → HitResolver`; `IonPulseModel → IonPulseWave`
- [x] `FactionAnnouncementService` split → `FactionAnnouncer` (gate, `IFactionAnnouncer`, clips, end state, defeat, station-upgrade gate) / `EconomyAnnouncer` (economy handlers, `AnnounceReplicated`, public `AnnounceStationUpgrade(level)`) / `BattlefieldAnnouncer` (`Tick`, camera memory, entity/visibility, fleet quiet; hosted station upgrade → `EconomyAnnouncer`). `FactionAnnouncementTests`: station-upgrade tests use constructors + public API; private handlers still invoked by reflection. `9a9aa50a2`
- [x] Deleted `FadeService` (`FadeUiController : IFadeService`), `HostedProductionAccess` (`SelfProductionAccess`, stations-only false when hosted). `MiningFacilityModel` → plain `MiningFacilityIncome` carrier (a `float` is already registered for build time, so a bare float cannot be injected); unused `IMiningFacilityModelObserver` deleted.
- [x] Removed 8 interfaces: `IObstacleBoundsSource`, `IMapObstacleContactSource`, `IHardPointOverlayLayout`, `IHardPointsSource`, `IRadarScanService`, `IMiniMapPositionConvector`, `IUnitSheetCatalog`, `ISpawnShipUi`. Kept `IMiniMapOverlaySource` (fog-off plugin seam: 0 or 1 registrations).
- [-] `IReinforcementPool` removal — **cancelled by the user 2026-12-04**: kept as a consumer-owned interface (`ProductionService` owns the need; test fakes stay).
- [x] `StationIncomeSource` (Battle/Economy): `StationIncome.Get(level, station research, second station)`; created and owned by `ProductionService` and `EnemyProductionService` (`StationIncomeSource` property), `Register`/`Release`/`Recalculate`; follows second-station changes itself. Services' `Income` and `IStationIncomeProvider` removed; `EconomyService` classifies by `StationIncomeSource`. `MiningFacility` forwarding `IIncomeProvider` removed; `DefendPlatform` keeps it (`DefendPlatformTests` read `platform.Income`). AI `economy` telemetry names the source `StationIncomeSource`. `85468fc7f`
- [x] `IAbilityCasterFacade : IAbilitySlotsFacade { Slots; EntityId }` (default `EntityId => Entity.Id` kept); 10 consumers switched (`AudioDialogShipComponent`, `Ship`, `Squadron`, `HostShipSpeedStats`, `HostCombatEventSender` baseline, `UnitSaveService`, `ShipUiController`, `LocalUnitHintCondition`, `ShipWithAbilitiesSelectedHintCondition`, `HintStates`); registered via `AsImplementedInterfaces`. `aab04e31b`
- Evidence W10 finish 2026-12-04: 6 commits above, `unity recompile` 0 errors after each; old names grepped out of code, `#else`, tools and `DependencyModules.txt`/`DependencyExceptions.txt` (no exception line added). Tests not run (user runs later): `Core`, `Composition`, `GameFlow`, `Map`, `Audio`, `Abilities`, `Economy`, `EnemyAi`, `Ui`, `Networking`, `Ships`, `Squadrons` + `DependencyDirectionTests`.
- Evidence 2026-12-04: `33d12b25e` (`UnitLabels`), W10 `b563aac05` (renames, 205 files), `eb2aafc5e` (renames, 62 files), `46a64acfb` (deletes), `171590ae5` (8 interfaces). Compile clean after each; tests not run (user runs later): `Core`, `Composition`, `Combat`, `Health`, `Vision`, `Map`, `Capture`, `Navigation`, `BattleInput`, `Ui`, `Economy`, `Abilities`, `Ships`, `Squadrons`, `EnemyAi`, `GameFlow`, `Networking`, `Audio`, `Simulation` + `DependencyDirectionTests`. Profiler marker names follow the new class names.

## Blocked by other plans

- `ShipNavigationService`, spacing, `FormationModel` structure → after [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]] steps 4a-2, 4b, 4c.
- Economy waves C, D (plan 13) → with [[TODOs/Refactoring/Faction_Scalability]] phases 2, 3.

## Decisions

- Settled 2026-12-02 (user): static-method rule (private static allowed; reuse identical helpers); one mapping per enum; braces commit in W0; member order when a file is touched; locked-unit check dropped.
- Applied as defaults, not yet confirmed by the user: pin Mono.Cecil in `manifest.json`; reflection tests converted in a test-only commit before each split; `Squadrons` plural namespace like `Ships`.
- **User approval 2026-12-02 (night): naming, folder refactor and dead code are approved** ("all is great") → W1 (dead code), W3 (renames, incl. facades), W4 (feature folders) as written in this note and in S1. No implementation requested yet.
- **Still needs the user:**
  1. Overlay names: `*UiController` fits only if the class derives `UiController`; the approved overlays do not and have no prefab.
  2. Held items in `Consolidated map` (H2–H6, H11, H17, H19).
- 2026-12-04 (user): H3–H6 approved as proposed. H3 done `TutorialSetupHintsUiController` (rename only). H4 `IMarqueeDragInput`, H5 `OnlineHostGameFlow`, H6 (with `TargetGroup` family) wait: their files are open in a parallel session. H2: user leans `CinematicCameraUiController`; `Entities/CinematicCamera` must move (blocked by the same session). H11 cheats home: agent's call. H17: investigate. H19: list shown to the user.
- 2026-12-04 (user, second pass): H2 → `CinematicCamera` with no `UiController` base: `7a0eb1b28` (own cancel focus, HUD via camera-owned `IHudVisibility`, −2 R4 exception lines), `e39aee44b` (`Platform/Camera/Cinematic`, `ICinematicCamera`; tick snapshot strings updated; profiler names change). H17 → keep `*System`, rule in `AGENTS.md` + [[Rules/CODE_RULES]] (`692db573a`). H19 → all approved → W10. Ship class labels: one source wanted; proposal pending. Tests not run (`BattleInput`, `Core`, `Composition`, `Ui`, `GameFlow`, `Health`, `DependencyDirectionTests`).
- Defaults explained 2026-12-04: Cecil pin is redundant (`com.unity.pipeline` pulls 1.11.6); W6 folded reflection-test edits into the split commits (no test-only commits); plural `Squadrons` namespace consistent with all 6 entity namespaces.
- All 16 facade renames are approved as listed in the S1 Facades note; no facade name is open.

## Consolidated map (2026-12-02, night)

- [[TODOs/Refactoring/Clean_Architecture_Review/S1_Consolidated_Map]] + [[TODOs/Refactoring/Clean_Architecture_Review/S1_Consolidated_Map - Moves]] + [[TODOs/Refactoring/Clean_Architecture_Review/S1_Consolidated_Map - Facades]].
- 133 folders / 2,127 files mapped; 57 type renames (0 collisions, 0 `NOT FOUND`); 94 type-level exceptions; 46 deletes (33 dead code) + 14 kept on purpose; 31 splits (13 decided, 12 only in this draft, 6 only in module notes); 68 overruled proposals listed so they are not applied.
- Counts are text matches, not Serena. No prefab GUID scan, no Burst check.
- 19 unresolved rows (H1–H19), each with a default. Applied as defaults unless the user objects: H7 (one namespace per Battle feature; per folder for Ui, Tutorial, Platform), H8 (plural `SpaceStations`, `DefendPlatforms`, `MiningFacilities`), H9 (ship order telemetry stays in Ships), H10 (network diagnostics stay in `Platform/Networking`), H12–H16, H18.
- **Held until the user decides:** H1 overlay names; H2 `CinematicCameraPresenter → CinematicCameraMode`; H3–H6 four new names; H11 cheat folder; H17 `*System → *Service`; H19 about 30 module proposals with no decision (skipped; to be presented as one batch). Facade renames are no longer held: all are approved (see W3).
- **Where this note and S1 differ, this note wins.** S1 was compiled before the last user answers; its header now carries the corrections (locked-unit check dropped, facade renames approved, facade merge held).

## Not ready until

- [x] `S1_Consolidated_Map` exists; 0 `NOT FOUND`, 0 collisions. Unresolved rows have defaults; held items above are excluded from the waves.
- [x] User approved naming, folder refactor and dead code (2026-12-02). The behaviour changes in W8 were approved one by one earlier; W8-a is dropped.
- [x] The user said start (2026-12-02); W0–W3 done, W4 running.

## Size

- ≈2,100 production files move in W4; 438 of 483 test files get `using` edits.
- Estimated commits: W0 5–8 · W1 6–10 · W2 4–6 · W3 15–20 · W4 ~25 · W5 ~14 · W6 ~14 (×2) · W7 ~10 · W8 10 · W9 3.
