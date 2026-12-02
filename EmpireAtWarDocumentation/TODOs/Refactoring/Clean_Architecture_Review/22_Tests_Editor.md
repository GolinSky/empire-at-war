---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 22 Tests and Editor tooling — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only, 2026-12-02, working tree at `9f1c7b852`. No source, test, asset or config edits; no tests, no Unity commands. Companions: [[TODOs/Refactoring/Clean_Architecture_Review/22_Tests_Editor - Impact Matrix|Impact Matrix]], [[TODOs/Refactoring/Clean_Architecture_Review/22_Tests_Editor - Dependency Test Spec|Dependency Test Spec]].

## Scope

- `Assets/Scripts/Tests`: 483 `.cs` files, 103.8 k lines (incl. `Benchmarks` 19 files / 0.8 k, 2 asmdefs). 435 `*Tests.cs` fixture files; 4,895 test attributes (`[Test]`, `[TestCase]`, …).
- `Assets/Scripts/Editor`: 197 files, 21.3 k lines.
- Method: Python scans in the session scratchpad (`inv.py`, `refl.py`, `cls2.py`, `ren.py`, `ns*.py`, `keys.py`, `ui.py`), plus reads of every fixture named with a line number below. Counts are **confirmed (scripted)** unless marked "review" (copied from module notes) or "estimate".
- Rename decisions applied: parent note sections up to `Decisions after the follow-up pass (2026-12-02, evening)`, Q1–Q6, Q7 guard rails.

## Inventory

### Tests per folder (files / lines)

| Folder | Files | Lines | Folder | Files | Lines |
|---|---:|---:|---|---:|---:|
| EnemyAi | 51 | 19,294 | Capture | 11 | 2,698 |
| Navigation | 42 | 11,120 | Abilities | 20 | 6,135 |
| BattleInput | 34 | 8,448 | Audio | 15 | 2,931 |
| Ui | 46 | 7,891 | Economy | 13 | 2,931 |
| Combat | 33 | 6,845 | Networking | 14 | 2,812 |
| Core | 29 | 5,655 | Balance | 13 | 1,788 |
| Ships | 43 | 5,642 | Vision | 7 | 1,644 |
| GameFlow | 19 | 4,384 | BattleSimulator | 4 | 502 |
| Map | 21 | 4,005 | Simulation | 2 | 376 |
| Squadrons | 22 | 3,985 | Support | 9 | 325 |
| Health | 15 | 3,449 | AloImport | 1 | 98 |
| Benchmarks | 19 | 797 | | | |

### Categories (files carrying the category)

- `EnemyAi` 47, `Ui` 45, `Ships` 44, `BattleInput` 38, `Combat` 31, `Navigation` 31, `Core` 29, `Squadrons` 24, `Abilities` 21, `Map` 19, `GameFlow` 19, `Networking` 18, `Audio` 15, `Health` 15, `Balance` 13, `Capture` 13, `Economy` 13, `Vision` 7, `Simulation` 6, `EditorPlayMode` 6, `MapGeneration` 4, `MusicReplacement` 2, `MapExhaustive` 2, `Composition` 1, `MapSpaceDust` 1, `NavigationExhaustive` 1.
- Folder = category for every fixture except: `AloImport/AloEditorOperationTests` → `Core`; `BattleSimulator/*` → `Simulation`; `RealEntityCompositionTests` → 7 categories.
- **Misfiled:** `Capture/TargetSelectionCaptureTests` tests Combat's `TargetSelectionCapture` but carries only `Capture` → a Combat wave skips it.
- Explicit / exhaustive: `MapArchetypeGenerationTests`, `MapLayoutGeneratorTests`, `MapPlanetRosterTests`, `MapArchetypeRuleTests` (MapGeneration/MapExhaustive), `ShipArchetypeRouteSweepTests` (Navigation/NavigationExhaustive), `ShipTangentCapturedGeometryTests`, `CombatAttackCoordinatorDueTests`, `BattleVictoryServiceTests` (explicit cases), 6 `EditorPlayMode` fixtures (`AudioSettingsApplierTests`, `MusicServiceTests`, `BattleMapLoaderHazardTests`, `LoadingUiIsolationTests`, `SkirmishUiPrefabTests`, `SteamInviteUiPrefabTests`).
- Benchmarks: `BranchVariantBenchmarks`, `PlayerBranchVariantBenchmarks`, `EditorBranchVariantBenchmarks` + 2 parity fixtures; own asmdefs, no `Assembly-CSharp` reference → **immune to the refactor**, and they measure no production code (Q7).
- `Tools/Jenkins/TEST_INVENTORY.md` is stale (2026-11-14: 313 fixture files, 345 files; today 435 and 483).

### Production touched per category (name-based, from module notes)

- Heaviest cross-module fixtures (number of review notes 01–21/Q1–Q7 whose test sections name them; scripted): `RealEntityCompositionTests` 22, `SuperWeaponTests` 13, `EnemyUnitCommanderTests` 12, `BattleSaveServiceTests` 11, `SerializedReferenceTests` 11, `ShipAbilityServiceTests` 10, `FactionAnnouncementTests` 9, `ShipPursuitTests` 9, `EnemyDecisionSchedulingTests` 9.
- Test usings by root: `Entities` 977, `Services` 594, `Components` 442, `Models` 422 (see matrix).

### Editor tools (files / lines → main production dependencies)

| Folder | Files | Lines | Depends on | Tests |
|---|---:|---:|---|---|
| `Balance` | 55 | 4,506 | `WeaponProfile`, `WeaponEngagementRange`, `DamageMatrixData`, data assets, `AssetMappingData` | `Balance` (13) |
| `BattleSimulator` | 28 | 1,378 | `HealthModel`, `SquadronHealthModel`, `HardPointModel`, `HitAccumulator`, `CombatModifiers`, Balance | `Simulation` (4) |
| `Ship` | 25 | 3,161 | hardpoints, `ShipData`, prefabs | `Ships` (`HardPointPlacementToolTests`) |
| `AloImport` | 23 | 2,152 | `AssetMappingData`, hangar catalog | `Core` (1) |
| `Rendering` | 13 | 1,823 | wreck/explosion views | — |
| `Diagrams` | 7 | 504 | none (PlantUML) | — |
| `CaptureSites` 3, `Squadron` 2, `AI` 1, others | 49 | 6.4 k | prefabs, data | partial |

- No production file names an `EmpireAtWar.Editor` type (0). 8 production files use `UnityEditor`, all inside `#if UNITY_EDITOR` (69 files have that guard).

## Reflection use

- 133 test files use `BindingFlags.NonPublic`; 195 files have any reflection or `SerializedObject.FindProperty`; **1,684 access sites**.
- Classification by script, rules: `FindProperty` → b1; `GetMethod("Construct" | "SetModel")` → b3; Unity message names → d2; field names found as `[SerializeField]`/public serialized fields or `k__BackingField` → b2; `_field` set → e; `_field` read → c. (a) was checked by hand.

| Class | Sites | Files | Keep / convert |
|---|---:|---:|---|
| (a) state-corruption / race safety | 15 | 4 | keep (C7). `WeaponCandidateTests.TargetSelectionBatch_ThrowingRequest_IsNotReplayed:521`, `OnlineMatchRecoveryTests` (3 tests incl. `ClearingRecovery_DuringARejoin_EndsTheRejoin:243`), `SteamPlatformLifecycleTests` (`SupersededJoinFailure…:80`, `StaleSuccess…:121`), `EnemyUnitCommanderTests.StrategicTarget_InvalidCachedEntityIsNotRetained:1280` |
| (b1) `SerializedObject` on serialized fields (prefab/asset wiring checks) | 551 | 100 | keep |
| (b2) `[SerializeField]` / serialized backing field via reflection (Inspector wiring, no public setter) | 282 | 71 | keep |
| (b3) private `[Inject] Construct` / `SetModel` invoked | 33 | 20 | keep (AGENTS shape); a test DI helper would remove it |
| (c) read private state to assert | 245 | 54 | convert when the class is refactored |
| (d1) invoke private methods (`Handle*` event handlers, `EnsureCandidates`, `UpdateOrder`, `RebuildCandidates`…) | 214 | 48 | convert: raise the event / call the public entry |
| (d2) invoke Unity messages (`Awake`, `Update`, `OnDestroy`, `OnPopulateMesh`) | 24 | 17 | keep (EditMode has no player loop) |
| (e1) overwrite private dependency fields (`_visionService`, `_localPlayer`, `_manager`…) | 75 | 22 | convert: constructor/`Construct` injection |
| (e2) seed private state (`_nextSearchTime`, `_timeLeft`, `_currentUnitCapacity`…) | 245 | 48 | convert: drive through public API or injected clock |

- Files: 112 use only (a)/(b)/(d2); **83 have convertible sites** (82 of them among the 133 `NonPublic` files).
- Worst files (convertible sites): `EnemyUnitCommanderTests` 117, `FactionAnnouncementTests` 87, `WeaponCandidateTests` 63, `SquadronTargetSelectorTests` 48, `ShipSfxBudgetTests` 42, `OnlineMatchRecoveryTests` 33, `ShipPursuitTests` 28, `RealEntityCompositionTests` 20, `ShipAbilityServiceTests` 18, `ReinforcementZonesSystemTests` 17.
- Heuristic limits: (b2) vs (e) uses names, not attributes on the actual declaring type; 76 convertible sites name members found on several types ("ambiguous").

### Top production types whose privates tests touch (convertible sites / all sites / test files)

| Type | Conv. | All | Files | Planned change |
|---|---:|---:|---:|---|
| `WeaponComponent` | 60 | 70 | 5 | split (plan 07) |
| `EnemyStrategicContextBuilder` | 55 | 57 | 2 | split (plan 16) |
| `OnlineMatchService` | 53 | 61 | 7 | plan 17 |
| `FactionAnnouncementService` | 46 | 46 | 1 | split + quiet-period wave |
| `EnemySquadronCommander` | 43 | 43 | 2 | plan 16 |
| `Squadron` | 42 | 45 | 1 | split (plan 09) |
| `UnitCombatProfileCatalog` | 34 | 34 | 7 | — |
| `AttackMoveState` | 22 | 22 | 2 | — |
| `CaptureSiteAnnouncer` | 21 | 21 | 1 | plan 21 split |
| `ShipSfxService` | 17 | 17 | 1 | audio cooldown move |
| `ShipMoveComponent` | 13 | 14 | 4 | arc-mode deletion |
| `SustainedBeamAbility` | 11 | 11 | 1 | — |
| `WeaponHardPoint` | 11 | 18 | 8 | `HitResolver` rename |
| `SteamPlatform` | 10 | 13 | 2 | — |
| `MusicService` | 9 | 9 | 1 | — |
| `TractorBeamAbility` | 8 | 8 | 2 | — |
| `ReinforcementService` | 8 | 8 | 1 | — |
| `KcpTransport` (third-party) | 8 | 8 | 7 | — |
| `ShipAbilityButtonUi` | 7 | 13 | 2 | `View` rename (plan 19) |
| `CaptureRingView` | 7 | 8 | 1 | rename (plan 14) |
| `BeamShot` | 7 | 11 | 2 | — |
| `CombatAttackCoordinator` | 7 | 8 | 4 | — |
| `FactionUi` | 7 | 7 | 1 | `ProductionUi` |
| `ShipAbilitySlot` | 6 | 6 | 3 | — |
| `EnemyUnitCommander` | 6 | 6 | 2 | rename (plan 16) |
| `EnemyShipTaskGroupPlanner` | 6 | 6 | 2 | — |
| `MissileInterceptorHardPoint` | 6 | 12 | 1 | — |
| `ShipEntity` | 6 | 8 | 2 | — |
| `ReinforcementModel` | 5 | 5 | 2 | — |
| `CaptureSitesSystem` | 5 | 5 | 1 | `CaptureSiteService` |

- The 6 planned class splits (`WeaponComponent`, `EnemyStrategicContextBuilder`, `Squadron`, `EnemySquadronCommander`, `EnemyFactionController`, `FactionAnnouncementService`) hold ~250 of the ~780 convertible sites.
- `InternalsVisibleTo("Assembly-CSharp-Editor")` sits in `Components/Weapon/WeaponTargetSelectionJob.cs:8` and opens all 498 production `internal` lines to tests and Editor tools. Assembly-level, so moving the file is safe; a future `Core` asmdef needs its own attribute.

## Refactor impact matrix

Full tables: [[TODOs/Refactoring/Clean_Architecture_Review/22_Tests_Editor - Impact Matrix|Impact Matrix]].

### Top 5 by test files broken (scripted)

1. Namespace moves (feature-first tree): **438 test files + 84 Editor files**, `using` lines only → mechanical, spread over all waves.
2. `IEntity.HealthModel → IEntity.Status` + `IHealthModelObserver` changes: 48 `IEntity` fakes (44 files) + 55 `IHealthModelObserver` fakes (54 files), 66 files name the observer → mechanical but touches ~14 categories.
3. `IHardPointModel → IHardPointTarget`: 58 files (plan 08 proposal; not in the decision list).
4. `CombatModifiers` → Shared: 56 test files + 1 Editor file, `using` only.
5. Facade renames (audit list, awaiting the user's approval of every old → new name): 36 test files, 18 fakes.

- Next: `Production*` 14 (+1 Addressables key), `ObstacleContact` 11, `TargetGroup` 9, UI controller renames 8, `BattleClock` move 8, `ISquadronFacade` 7, `ImpactEffects` 7, `Vfx` 6 (+3 Editor), `BattleScope` 5 (+4 Editor).
- Rewrites (not mechanical): the 6 class splits above, arc-mode removal (~33 call sites), `GameData → BattleSession` (6 files), factories returning `IEntity` (4 fixtures), `Plan` parameter removal (3 sites with real contacts).

### Behaviour waves → fixtures that assert today's behaviour

- Survival defeat: `SurvivalGameplayTests:67–78`, `SurvivalCoopTests:116–126`.
- Second station level 2 from data: `FactionUnitAvailabilityTests` (+ AI fixtures, lines not verified).
- Host rejects locked units: no fixture today → new tests.
- `Ship.OnRelease` → death event: `CheatServiceTests`, `EnemyFactionControllerLifecycleTests`, `ReinforcementInteractionTests`, `BattleSaveServiceTests`.
- Quiet period on battle time: `FactionAnnouncementTests:433`.
- Time-scale single writer: 5 files name `timeScale` (one is explicit `EditorPlayMode`).

## Serialized-name hazards

Compile + tests do not catch these. Mechanism → location → planned renames affected → proposed EditMode safety test.

| # | Mechanism | Where | Affected by | Safety test (category) |
|---|---|---|---|---|
| H1 | UI prefab address = C# class name | `BaseSystem/Ui/UiService.cs:24` `LoadComponent<TUi>(typeof(TUi).Name)`; 38 `BaseUi` screens; 74 Addressables addresses equal a class name | `FactionUi → ProductionUi` (+ `BattleAssetPreload.cs:40`); `ShipBuildUi → BuildQueueUi` (plan 13, not decided) | every `CreateUi<T>` / `BaseUi` subclass has an address == `T.Name` whose prefab has a `T` (`Ui`) |
| H2 | Data asset address = C# class name | `Services/VContainer/Registrations/AssetRegistrations.cs:11` `assets.Load<T>(typeof(T).Name)`; 24 `RegisterShared<T>` types | any rename of a registered data class; `GameData` deletion leaves an address | IL scan of `RegisterShared<T>` instances → address/mapping key exists (`Core`) |
| H3 | Mapping keys built from names | `AssetMappingData` 304 keys (37 = class names, fallback returns the key); `ShotPoolPrewarmer.cs:211` `bay.SquadronType + "SquadronData"`; `DefendPlatformAssets.cs:7–26`; `SkirmishScope.cs:260–261` `"DefendPlatformView"`, `"MiningFacilityView"`; Editor `BalanceStructureAdapter.cs:27` `nameof(MiningFacilityData)` | enum member renames (`SquadronType`), data class renames | every `SquadronType` / `DefendPlatformType` value resolves its data + view key (`Squadrons`, `Ships`) |
| H4 | Mirror message id = hash of `FullName` | `Plugins/Mirror/Core/NetworkMessages.cs:27`; 33 `struct *Message : NetworkMessage` found (reviews: 36) | any move/rename of a message (deferred to one protocol 4 → 5 commit) | checked-in `NetworkMessageIds.txt` (`FullName id`); fails on change unless the protocol constant changed in the same commit; no 16-bit collision (`Networking`) |
| H5 | `[SerializeReference]` stores class + namespace + assembly | `ShipAbilityDefinition.cs:27`; `ShipAbilityCatalog.asset` 28 refs, 24 classes in `EmpireAtWar.Services.ShipAbilities.Abilities`, `asm: Assembly-CSharp`; 0 `[MovedFrom]` in production | Abilities namespace move (24 `[MovedFrom]`); any future asmdef holding them | exists in part: `ShipAbilityCatalogTests:32` (Settings non-null per id) → extend to every serialized definition, not only `Get(id)` (`Abilities`) |
| H6 | Test relies on a type-name convention | `ShipAbilityFactoryTests:50` `GetType(settingsType.FullName.Replace("Settings","Ability"))` | settings and ability in different namespaces | fails loudly (good); keep both in one namespace or map explicitly |
| H7 | Type names written to telemetry / profiler | `ShipOrderRunner.cs:171,190,686,697` (state `GetType().Name` into AI CSV); `BattleProfilerMarkers.cs:77`; `OrderedLifecycleCoordinator.cs:162` (`FullName.method` attribution ids); `SelectionService.cs:469`; `EconomyService.cs:116` | state class renames, any namespace move (markers) | none in Unity; Q7 guard rail 4: record old → new marker names per wave |
| H8 | Tools read code names or CSV positions | `Tools/BattleAudit/group_splits.py:17` columns 2,3,4,10,11,26,29; `BattleAudit/README.md:125` (`Ship._orders._stateMachine`); `Blender/YWingBomber/verify_saved.py:26–38` (`Assembly-CSharp::EmpireAtWar.ViewComponents…`); `Blender/*/GenerateBuilders.py` (`EmpireAtWar.Components.Ship.Health.HardPointType`); `Blender/Procursator/VerifyFactory.py:9–13`; `Jenkins/Assert-TestResults.ps1:9` (test names must start `EmpireAtWar.Tests.`) | any move of those types; test namespace rename | read CSV by header name; keep test namespace `EmpireAtWar.Tests.*` |
| H9 | Code compiled only in the player | 12 `#else` branches in 11 files (`ShipMoveComponent`, `SelectionModel`, `EnemyAiTelemetry`, `ProjectScope`, `BuildInfo`, …) | any rename touching them | Editor compile misses them; the Jenkins player build catches them → build once per rename wave |
| H10 | Serialized field names by string | 551 `SerializedObject` sites in tests, 216 `FindProperty("…")` literals in Editor tools; 12 production files use `[FormerlySerializedAs]` | serialized field renames (none planned) | tests fail at run time (not compile); keep `FormerlySerializedAs` |

- Rename-safe (checked): `nameof` (189 production files) follows renames; `Dictionary<Type,…>` keys (`UiPlacement`, `NetworkTrafficCounter`, `BattleProfilerMarkers`, `OrderedLifecycleCoordinator`) are runtime only; `Type.GetType`, `AssemblyQualifiedName`, JSON `TypeNameHandling`: 0 uses; `Id => GetType().Name` on 6 entity classes is the dead `Id` slated for deletion (consumers not traced).

## Editor tooling

- **Reuse (A4 holds):** `BattleSimulator/SimUnit.cs:15–48` builds the real `HealthModel`, `SquadronHealthModel`, `HardPointModel`, `HitAccumulator`, `CombatModifiers`; `Balance/BalanceDpsEstimator.cs:48–51` uses `WeaponEngagementRange.EffectiveDamagePerSecond` and `WeaponProfile`.
- **Copies of runtime rules (drift risk):**
  - `BattleSimulator/BattleDamageResolver.cs:12–17` — runtime `CanStillHit` (dead strikecraft member drops the impact).
  - `BattleSimulator/BattleSimulation.cs:158–160` — hull damage routed through an installed, destroyed hardpoint when all are lost.
  - `BattleSimulator/SimUnit.cs:13–14` — `UNIT_LEVEL = 1` (ships never upgrade).
  - `BattleSimulator/SimUnit.cs:76–93` — shield regen timer rules ("runtime timers start complete").
  - `Balance/BalanceCompareSummary.cs:235–240` — shield regen rate = amount / delay.
  - `Editor/Ship/ShipRoleRules.cs` — own role medians (design tool, not a runtime copy).
- **Private access:** Editor tools use `BindingFlags.NonPublic` only on Unity internals (6 files: profiler, frame debugger, memory snapshot, toolbar). Production privates are reached through serialized paths (216 `FindProperty` literals, ~50 files) and through `InternalsVisibleTo`.
- **Production → Editor:** none. Moves cannot break this direction.
- **String-coupled tool inputs (break silently on asset or serialized renames, not on class renames):**
  - Suffix conventions `ShipView` / `ShipData` / `SquadronData`: `AI/WeaponLoadoutBaker.cs:24–27`, `Rendering/ShipWreckBuilder.cs:26`, `Ship/ShipPickHullBaker.cs:23`, `Ship/ShipReinforcementPreviewSync.cs:17`, `Ship/WeaponPowerBeaconSetup.cs:38`, `Ship/ShipUnitViewEditor.cs:17`, `ShipIconGenerator.cs:116`.
  - Asset paths: `AssetMappingContextMenu.cs:13`, `AI/WeaponLoadoutBaker.cs:72`, `Balance/BalanceRegistration.cs:93` (`"Assets/Settings"`).
  - Addressables address `"MarkerRadialUi"`: `TacticalMarkerAssetBuilder.cs:110,118,295`.
  - Serialized paths and keys: `Balance/BalanceDpsEstimator.cs:72,76–79,123` (`"damageTypes"`, `"shipShieldMultiplier"`, `"matrix/{type}/{kind}/{class}"`), `BalanceShieldRegenTiersView.cs:39`, `BalanceStructureAdapter.cs:67`.
  - `FindAssets("t:" + typeof(T).Name)` (`BalanceRegistration.cs:93`, `WeaponLoadoutBaker.cs:66`) follows class renames.
- Editor files hit by planned renames: `SkirmishScope` 4, `Vfx` 3, `StructureKind` 2, `StartMoneyAmount` 1 (`BalanceGlobalAdapter.cs:19`), `CombatModifiers` 1; namespace moves 84.

## Coverage gaps

"Needed before" = a characterization test must land before the wave that moves or splits the area. A pure move/rename relies on compile + related categories + `Composition` + rename-safety tests.

| Area | Today | Needed before | Cheapest test (EditMode) |
|---|---|---|---|
| Hint engine `Services/Tutorial` (92 types) + `Entities/TutorialUi` (13) | 1 and 2 types named by tests; no category row | move: no (compile + composition). Split/rewrite: yes | resolve the tutorial/hint registrations in a composition test; run one `HintTrack` asset through the condition evaluator with fakes; add `Tutorial` category row |
| `Services/Station` (6 files) | 0 types named by tests; no category row | yes for the structures wave | station income/levels unit test from hand-built data; map row → `Economy` |
| `Components/Construction` (1) | named by 1 test; no category row | no | map row → `Economy` |
| `Entities/StructureStatusIcons` (7) | 7 of 7 named; no category row | no | map row → `Ui` |
| `Services/Diagnostics` (5) | 0 | no (Platform move) | — |
| Point defense 360° | no test (plan 07) | no (no wave changes it) | every point-defense mount reports `MinYaw −180 / MaxYaw 180` for any authored arc, over all units (`Combat`) |
| Every weapon targetable | `ShipAssetIntegrityTests:72–75` covers 3 Empire ships | yes before `IHardPointModel` / health waves | loop `BalanceInventory.BuildCombat()`: every `WeaponHardPoint` in `HealthComponent.ShipUnits` (`Ships`) |
| `hangarBays` never empty | only `Endurance` and per-ship cases (`ShipAssetIntegrityTests:125–145`) | yes before squadron/hangar waves | every ship whose prefab has a hangar hardpoint has non-empty `HangarBays`, and vice versa (`Ships`) |
| `OwnedCircleSet`, `NativeArrayBuffer`, `NavMeshReachabilityJob` (Q7 I17, I21, I32) | no fixture | yes before `OwnedCircle*` → Vision | snapshot build + query with hand-made circles; buffer grow/dispose (`Vision`, `Core`) |
| `FogOfWarSystem`, `MiniMapFogMask`, `SquadronPool` prewarm | composition only | no for moves (Burst/job code untouched) | — |
| Battle-scope tick order (Q7 P6, P11) | no test pins it | yes before the `BattleScope` split | dump ordered tickables after scope build, compare to a checked-in list (`Composition`) |
| `ShipAmbienceService.ApplyChanges` replay | untested (known risk) | no | — (behaviour, not refactor) |

## Dependency test spec

Full spec: [[TODOs/Refactoring/Clean_Architecture_Review/22_Tests_Editor - Dependency Test Spec|Dependency Test Spec]].

- **Body-level is feasible:** Mono.Cecil 1.11.6 is already in the project (transitive via `com.unity.collections` 6.4.0) and auto-referenced by the Editor assembly. Fallback: `MethodBody.GetILAsByteArray` + `Module.Resolve*`. Blind spot either way: inlined `const` / enum literals.
- **Module map:** folder path resolved at test time from source files (one type per file), longest-prefix table + `BaseUi`/`UiController` rule + type overrides; unmapped type fails. Namespace alone mis-assigns 44 files in 4 namespaces plus the mixed folders.
- **Rules R1–R7:** Core up, → Composition, Battle → Ui/Networking/Saves/EnemyAi/Tutorial, Platform → Ui, Mirror outside Networking, VContainer in pure C#, `Model` purity.
- **Exception list:** `DependencyExceptions.txt`, `From.Type -> To.Type  # rule; reason; plan/wave`; fails on new violations and on stale lines.
- **Estimate:** ~170–200 initial lines (from reviews: Battle→Ui 26 files, Battle→AI ~39, Battle→Saves 68, VContainer 24, …).
- `Core` category, `Tests/Editor/Core/DependencyDirectionTests.cs`, ~1–3 s runtime (estimate).

## Test work order

### Before wave 1

1. Dependency test + `DependencyModules.txt` + `DependencyExceptions.txt` (phase 5a). Needs open question 1.
2. Rename-safety tests H1 (UI address), H2 (`RegisterShared<T>` address), H4 (message id snapshot), H5 (extend `ShipAbilityCatalogTests` to all definitions).
3. Characterization tests: all-ship targetable weapons, all-ship hangar bays, battle-scope tick-order dump.
4. Category fixes: add `Combat` to `TargetSelectionCaptureTests`; `Shield*` fixtures → `Health` (plan 07); AGENTS rows for `Services/Tutorial` (new `Tutorial`), `Services/Station` + `Components/Construction` → `Economy`, `Entities/StructureStatusIcons` → `Ui`; refresh `TEST_INVENTORY.md`.
5. Pinned tuned values (see below): fix `ShipAbilityCatalogTests:45`.

### During each wave

- Before a class split: one test-only commit that converts that class's (c)/(d1)/(e) reflection to public API with the same assertions; run its categories; then the split wave changes only construction. Order: `WeaponComponent` (convert `WeaponCandidateTests` except the (a) test), `Squadron` (`SquadronTargetSelectorTests`), `EnemyStrategicContextBuilder` / `EnemySquadronCommander` (`EnemyUnitCommanderTests`, `EnemyStrengthRatingTests`), `FactionAnnouncementService` (`FactionAnnouncementTests`, also needed by the quiet-period wave).
- Every wave: update exception lines, run the wave's categories (matrix table) + `Core` + `Composition`.
- Rename waves touching H1–H5 mechanisms: the matching safety test is in the run list.
- One Jenkins player build per rename wave (H9).
- `IEntity.Status` / `IHealthModelObserver` wave touches ~14 categories → ask the user for one full EditMode run.

### After

- Exception list → only `# standing` lines; `Core` asmdef (phase 8); module map collapses to the namespace convention; AGENTS category table rewritten per feature folder.

## Tests that pin tuned values (quick scan, not exhaustive)

- `Squadrons/FighterCoordinationModifierTests.cs:41–42,71–72,89–92,107–108` — `1.2f` / `1.15f` (code constants today; read the catalog once they move to `FighterCoordinationSettings`, Q3).
- `Abilities/ShipAbilityCatalogTests.cs:45` — `IonPulseSettings.WaveSpeed == 350f` read from the shipped catalog (speed is a banned value).
- Checked and fine: `StationAreaClearanceTests:51–63` (hand-built collider), `QuasarFireHangarTests:42–78` (`new CarrierData()`), `ExecutorShipTests:77` (enum id, stable save/network value), `HardPointPlacementToolTests:109–110` (mirrored arc from tool input).

## Open questions

### 1. Rely on Mono.Cecil for the dependency test?

- **Today:** `com.unity.nuget.mono-cecil` 1.11.6 arrives only as a dependency of `com.unity.collections`; its description says "intended for internal Unity use". It is auto-referenced by the Editor assembly.
- **Why it matters:** the dependency test must read method bodies. If Collections drops the dependency, the test stops compiling.
- **Options:**
  - A = keep as is: no dependency test until synthesis picks a tool. Blocks phase 5a.
  - B = use the transitive Cecil; no manifest change. Cheapest; breaks only if Unity removes it.
  - C = add `com.unity.nuget.mono-cecil` 1.11.6 explicitly to `Packages/manifest.json` (same version already resolved). One manifest line; pins the dependency.
  - D = no Cecil: reflection IL walk (`GetILAsByteArray` + token resolution). No package; ~60 more lines and an opcode table to maintain.
- **Recommendation:** C — same code as B, no hidden dependency.
- **Decision needed:** A, B, C or D?

### 2. When to convert the reflection-heavy fixtures?

- **Today:** C7 says "convert when the class is refactored". 83 files have ~780 convertible sites; the 6 split classes hold ~250.
- **Why it matters:** a split wave that also rewrites its tests cannot show that behaviour stayed the same.
- **Options:**
  - A = keep as is: convert inside each split wave.
  - B = one test-only commit right before each split (same assertions, public API), then the split.
  - C = convert all 83 files before wave 1.
- **Recommendation:** B — keeps each split provable; C spends effort on classes that never change.
- **Decision needed:** A, B or C?

### 3. Namespace word for the Ship and Squadron features

- **Today:** plans 05/09 propose `EmpireAtWar.Battle.Entities.Ship` / `.Squadron`; they contain classes `Ship` / `Squadron`. Same clash exists today (`EmpireAtWar.Ship` + `Ship`; 26 test files use aliases).
- **Why it matters:** a namespace and a type with the same name force aliases in every sibling namespace and in tests.
- **Options:**
  - A = keep plans 05/09 names (`.Ship`, `.Squadron`) and keep aliases.
  - B = plural namespaces `.Ships`, `.Squadrons` (matches the approved folder word `Ships`).
- **Recommendation:** B — removes the clash; same move cost.
- **Decision needed:** A or B?

## Not verified

- No test, compile or Unity command run; runtimes are estimates.
- Reflection classification is heuristic by member name; only (a) was read by hand. Type attribution for 76 convertible sites is ambiguous.
- Rename counts are whole-word file matches (comments and nested types count).
- Dependency violation counts are review estimates; first test run gives the real list.
- Not traced: consumers of `Entity.Id => GetType().Name`; exact AI-side lines asserting the second-station level; whether any composition test builds the tutorial scope; whether every production file holds one type named after it (the module map depends on it).
- Diagram step skipped (needs the Unity Editor).
- No `todo:review` markers in `Tests` or `Editor`.
