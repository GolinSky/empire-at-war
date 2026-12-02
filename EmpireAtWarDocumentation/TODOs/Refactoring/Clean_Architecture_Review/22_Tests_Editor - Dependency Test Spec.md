---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 22 Tests and Editor — Dependency test spec (C9, phase 5a)

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/22_Tests_Editor]]. Design only; nothing written to the repo. Must exist before wave 1.

## Goal

- One EditMode test fails on a forbidden module reference found in **compiled code**, including method bodies.
- It starts with today's violations as a checked-in exception list. The list shrinks per wave and cannot rot.

## Decision: read IL, not `using` lines

- Chosen: **Mono.Cecil over `Assembly-CSharp.dll`.**
  - Available without new downloads: `com.unity.nuget.mono-cecil` 1.11.6 sits in `Library/PackageCache` as a dependency of `com.unity.collections` 6.4.0 (`packages-lock.json:103–113`).
  - `Mono.Cecil.dll.meta`: `isExplicitlyReferenced: 0`, Editor enabled → auto-referenced by `Assembly-CSharp-Editor`, where tests compile.
  - Input: `typeof(Ship).Assembly.Location` → `Library/ScriptAssemblies/Assembly-CSharp.dll`.
  - Risk: transitive, "internal Unity use" package → see open question 1 (pin it in `manifest.json`).
- Fallback without Cecil: `MethodBody.GetILAsByteArray()` + `Module.ResolveType/ResolveMethod/ResolveField(token, typeArgs, methodArgs)`. Needs an opcode-size table (~60 lines). Works on Mono. More code, same coverage.
- **Avoid:** signature-only reflection. It misses `new X()`, static calls, locals, casts and `typeof` inside bodies — the main source of feature edges (e.g. `new ClientAttackDataFactory`).
- **Avoid:** `using`-line scan (misses fully qualified names; rejected in the parent note).

### Edges collected per type

- Base type, interfaces, generic arguments and constraints.
- Field, property, event types; method return and parameter types.
- Custom attributes on type, members, parameters, including `Type` constructor arguments.
- Method bodies: operands of every instruction (`TypeReference`, `MethodReference` declaring type + signature, `FieldReference`), `newobj`, `call`, `ldtoken`, `castclass`, `isinst`, `box`, `initobj`; local variable types; catch types.
- Fold compiler-generated nested types (`<>c`, `<Method>d__N`, display classes) and all nested types into the outermost declaring type.
- Expand generic instances: `List<Ship>` → edge to `Ship`.
- Ignore: references outside `Assembly-CSharp` except the third-party rule (Mirror, VContainer).

### Known blind spots (document in the test file)

- `const` fields and enum literals are inlined by the compiler → `X.SOME_CONST` leaves no token. Enum **types** still appear through fields, parameters, properties and locals.
- `nameof(X)` and string keys compile to strings → not a dependency (correct; rename-safety tests cover string keys).
- Reflection by string (`Type.GetType`) → 0 production uses today.

## Module map

- A compiled assembly has no folder information. Namespace alone mis-assigns:
  - 4 namespaces span folders (44 files): `EmpireAtWar.Services.Battle` (12 `Services/Selection` → Orders, 10 `Services/BattleService` → Flow), `EmpireAtWar.Utils` (10 files in 8 folders incl. `Services/Cheats`, `Components/Movement`), root `EmpireAtWar` (8 files in 6 folders), `EmpireAtWar.Components.Ship.Selection` (2 + 2).
  - Mixed folders: `Entities/Faction` (`FactionUi*` → Ui), `Components/ViewComponents` (5 targets), `Services/VContainer` (`Lifecycle` → Core, rest → Composition), `Services/Timing`, `Services/TacticalMarkers` (3 files → EnemyAi), Q5's 21 "Move to Ui" types.
- **Chosen: folder path, resolved at test time.**
  1. Enumerate `Assets/Scripts/**/*.cs` minus `Tests`, `Editor`, `Plugins`, `ThirdParty`.
  2. AGENTS rule: one top-level type per file, file name = type name. Read the file's `namespace` line → full name → `assembly.GetType(fullName)` (try `` `1``–`` `3`` arity suffixes).
  3. Module = longest matching prefix in `DependencyModules.txt` (`Components/Weapon = Battle/Combat`).
  4. Overrides, in order: explicit type lines in the same file (`EmpireAtWar.Controllers.Factions.FactionUiController = Ui/Hud`); then base type `BaseUi` / `UiController` → `Ui`.
  5. Any production type with no module → test failure "unmapped type" (keeps the map complete; also catches files that break the one-type-per-file rule).
- Why not a checked-in generated type→module map: 2,273 lines that go stale on every add; regenerating hides mistakes.
- After the folder moves, folder = module → the prefix table collapses to ~15 lines and overrides reach 0.

### Folder → target module (seed for `DependencyModules.txt`)

| Target module | Current folders (files) |
|---|---|
| `Core` | `BaseSystem` root (13), `BaseSystem/DependencyInjection` (1), `BaseSystem/Patterns` (2), `Utils/*` (12), `Services/VContainer/Lifecycle` (13), `Services/IdGeneration` (1), `Services/Coroutine` (1), `Services/Layer` (2), `Services/Timing` clock types |
| `Composition` | `Services/VContainer` rest (32), `Services/Factory` (3), `Services/SceneContext` (1), `Services/SceneService` (4) |
| `Battle/Entities` | `Entities/BaseEntity` (83; facades follow the audit later), `Entities/Units` (12), `Entities/Ship` (34), `Components/Ship` (33; `Health/HardPointOverlay` → Ui/Hud), `Services/Ship` (2), `Services/ShipSpawning` (11), `Entities/Squadron` (24), `Components/Squadron` (29; `Icon` → Ui/Hud), `Components/Hangar` (8), `Services/Squadron` (13), `Entities/SpaceStation` (22), `Entities/DefendPlatform` (10), `Entities/MiningFacility` (12), `Services/Station` (6), `Components/Construction` (1), `Components/CombatModifiers` (4, Shared per Q3), `Components/TeamColor` (9, verify) |
| `Battle/Players` | `Entities/Players` (20), `Services/Player` (12) |
| `Battle/Combat` | `Components/AttackComponent` (25), `Components/Weapon` (32), `Components/ViewComponents/Weapon`, `Services/Pooling` (1) |
| `Battle/Health` | `Components/Health` (38), `Components/Repair` (1), `Services/Repair` (5), `Services/UnitExplosion` (15), `Services/UnitWreck` (4), `Components/ViewComponents/{Health,Wreck}` |
| `Battle/Navigation` | `Services/ShipNavigation` (39), `Components/Movement` (4), `Entities/SpawnArea` (3, verify) |
| `Battle/Map` | `Entities/Map` (70), `Entities/Planet` (7), `Entities/Capture` (3), `Entities/CaptureSites` (19), `Services/CaptureSites` (13), `Entities/ReinforcementZones` (5), `Services/ReinforcementZones` (5), `Services/Hazards` (4), `Components/Environment` (12), `Components/Obstacles` (3), `Services/SpawnBlocking` (6), `Services/StationFacing` (2) |
| `Battle/Vision` | `Components/FogOfWar` (4), `Components/Radar` (6), `Entities/FogOfWar` (8), `Services/FogOfWar` (1), `Services/Radar` (8), `Services/Vision` (6), `Services/TeamContacts` (2), `Services/OwnedAreas` (2) |
| `Battle/Abilities` | `Services/ShipAbilities` (91), `Entities/SuperWeapon` (13), `Services/SuperWeapons` (9), `Entities/Cheats` (4, verify), `Services/Cheats` (6, verify) |
| `Battle/Orders` | `Services/UnitOrders` (23), `Services/PlayerCommands` (20), `Services/Selection` (14), `Components/Selection` (7), `Entities/ControlGroups` (5), `Services/ControlGroups` (3), `Entities/TacticalMarkers` (6), `Services/TacticalMarkers` (17; 3 → EnemyAi) |
| `Battle/Economy` | `Entities/Economy` (6), `Services/Economy` (5), `Entities/Faction` (53; UI types → Ui/Hud), `Services/Faction` (1), `Entities/Reinforcement` (10), `Services/Reinforcement` (18) |
| `Battle/EnemyAi` | `Entities/EnemyFaction` (74), `Services/Enemy` (72) |
| `Battle/Flow` | `Entities/Game` (48), `Entities/CoreGame` (9; UI types → Ui), `Services/BattleService` (10) |
| `Ui/Base` | `BaseSystem/Ui` (13), `Components/Ui` (11), `Entities/Tooltip` (25), `Services/Tooltip` (17), `Entities/Popups` (9), `Services/Popups` (8), `Services/UiRouting` (1), `Entities/Fade` (2), `Services/Fade` (2) |
| `Ui/Hud` | `Entities/CoreGameUi` (5), `Entities/ShipUi` (20), `Entities/MiniMap` (28), `Entities/EndGameUi` (5), `Entities/BattleNotifications` (4), `Services/BattleNotifications` (14), `Entities/StructureStatusIcons` (7), `Entities/PerformanceOverlay` (3), `Entities/UnitActions` (7), `Entities/FocusFireCounter` (2), `Entities/UnitOrderFeedback` (2), `Entities/Heroes` (4, verify) |
| `Ui/Menu` | `Entities/MainMenu` (94), `Entities/Menu` (6), `Entities/Loading` (3), `Entities/Saves` (8, verify) |
| `Tutorial` | `Services/Tutorial` (87), `Entities/TutorialUi` (13; anchors → Ui/Base) |
| `Platform/*` | `Services/Networking` (149), `Services/Saves` (55; `BattleClock`, `StructureKind` → Battle), `Services/Settings` (20), `Services/Audio` (42), `Services/Graphics` (9), `Services/Input` (26), `Services/Camera` (11), `Entities/CinematicCamera` (12, camera owner open), `Services/Repository` (7) → `Assets`, `Services/Analytics` (16), `Services/Diagnostics` (5), `Services/Versioning` (1), `Services/Timing` capture files → `Diagnostics` |
| deleted | `Services/FleetCommand` (1) |

- "verify" = no plan fixed the target; synthesis decides. The map is data: changing a row does not change the rules.

## Rules

| ID | Rule | Source |
|---|---|---|
| R1 | `Core` names no other project module. | tree, plan 01 |
| R2 | No module except `Composition` names a `Composition` type. | tree, plan 02 |
| R3 | `Battle/*` names no `Ui/*`, `Platform/Networking`, `Platform/Saves`, `Battle/EnemyAi`*, `Tutorial` type. A Battle-owned interface implemented outside Battle is fine (the edge points into Battle). *`Battle/EnemyAi` itself may name any Battle module. | tree, decisions |
| R4 | `Platform/*` names no `Ui/*` type. | tree |
| R5 | Mirror (`Mirror.*`) only in `Platform/Networking`. | plan 17 |
| R6 | A non-`MonoBehaviour` type outside `Composition` names no `VContainer` type (C2). Installers exempt. | C2, plan 02 |
| R7 | Types deriving `Model` name no `UnityEngine` type (existing rule). | AGENTS, plan 01 |

- Allowed directions (no rule): `Ui → Battle`, `Ui → Platform`, `Tutorial → Ui/Battle`, `Platform → Battle`, `Battle → Platform` except Networking/Saves, any → `Core`.
- Intra-Battle feature edges are not checked in the first version (119-folder cycle; C9 asked for layer rules only). Add per-feature rules later from the exception list.

### Standing exceptions (approved, never shrink)

- Combat ↔ Health: Health may name `DamageType`, `DamageMatrixData`, `DamageTypeProfile`, `WeaponProfile`, `WeaponType` (Q3). Only matters once intra-Battle rules exist; record it now.
- `ControlGroupAssignmentFlow` (Orders) → Ui popup types (Q5).
- `FactionDefinition` → `FleetJobsData` (Battle → EnemyAi; Q4: `fleetJobs` stays).
- `[Key(EntityBindType.ViewTransform)]` on MonoBehaviours (C2 exception, R6).
- `HostedFactionLevel` stays in `Composition`: every non-Composition reader is an R2 exception (count not verified).

## Exception list

- File: `Assets/Scripts/Tests/Editor/Core/DependencyExceptions.txt`, beside `DependencyModules.txt`. Plain text, sorted, one edge per line:

```text
# From.Type -> To.Type  # rule; reason; owner plan / wave
EmpireAtWar.Services.Economy.EconomyService -> EmpireAtWar.Entities.EnemyFaction.EnemyFactionController  # R3; AI income hook; plan 13 F1, Economy wave A
EmpireAtWar.Controllers.Game.GameController -> VContainer.IObjectResolver  # R6; plan 02 Finding 4
```

- Granularity: outermost type → outermost type. Not file-level (one file = one type anyway), not member-level (too noisy).
- Standing exceptions carry `# standing` and are excluded from the shrink count.
- The test fails when:
  1. a violation is not listed (**new violation**);
  2. a listed line matches no violation (**stale exception**) — message suggests a matching new violation when the names differ only by rename (`stale A -> B` + `new A' -> B`);
  3. a line is malformed, duplicated or names a type that does not exist.
- Each wave removes its lines in the same commit that fixes the code. A rename wave rewrites the affected lines (mechanical).
- The test prints a summary per rule: `R3 Battle->Ui: 31 listed`. Synthesis can track the count per wave.

## Today's violations (estimates from the module reviews, not scanned)

| Rule | Estimate | Source | Removed by |
|---|---|---|---|
| R3 Battle → Ui | 26 files | plan 19 | Q5 moves (21 types) + feature HUD ports |
| R3 Battle → EnemyAi | ~39 non-AI files (some are Ui/Platform) | plan 16 | `HostedFactionLevel`, force rating → `Battle/Combat/Rating`, `EconomyService` hooks, telemetry owners |
| R3 Battle → Networking | 2 files (+1 Mirror leak in `ShipDestroyFlow`, R5) | plan 17 | 3 Battle-owned interfaces |
| R3 Battle → Saves | 68 files, 38 only `BattleClock` / `StructureKind` | plan 18 | move those 2 types → ~30 left; feature-owned snapshots |
| R2 → Composition | 3 places + `HostedFactionLevel` readers | plan 02 | plan 02 Findings 4–6 |
| R6 VContainer in pure C# | 24 files | plan 02 (75 unused imports excluded) | Composition wave |
| R1 Core → above | `IGameCommand` → `BattleSave`, `BattleDefinition`; `Controllers.cs` | plan 01 | `IGameFlow` → `Battle/Flow` |
| CombatModifiers (was ~35 files as exceptions) | 0 after the Q3 move to Shared | Q3 | Combat wave |

- First list: ~170–200 lines (estimate). The real number comes from the first run; record it in the parent plan.

## Implementation sketch (for the execution plan)

```csharp
[Category("Core")]
public sealed class DependencyDirectionTests
{
    [Test]
    public void ProductionTypes_RespectModuleDirection()
    {
        ModuleMap map = ModuleMap.Load("Assets/Scripts/Tests/Editor/Core/DependencyModules.txt", typeof(Ship).Assembly);
        IReadOnlyList<Edge> edges = IlEdgeReader.Read(typeof(Ship).Assembly.Location); // Cecil, bodies included
        Violations found = DependencyRules.Check(edges, map);
        ExceptionList listed = ExceptionList.Load("Assets/Scripts/Tests/Editor/Core/DependencyExceptions.txt");
        Assert.That(found.NotIn(listed), Is.Empty, "New violations");
        Assert.That(listed.NotIn(found), Is.Empty, "Stale exceptions");
    }

    [Test] public void EveryProductionType_HasAModule() { /* unmapped types */ }
}
```

- Helpers live in `Tests/Editor/Core/Dependencies/` (one type per file).
- Same IL reader feeds the rename-safety tests (`CreateUi<T>`, `RegisterShared<T>` call sites).

## Cost and placement

- Category `Core`; EditMode; no scene, no Play Mode, no asset loads → safe for the runner script.
- Expected runtime: Cecil load + body walk of ~2,300 types ≈ 1–3 s; source index of 2,126 files ≈ 0.3 s (estimate, not measured). Plus the ~15 s fixed pass cost.
- Run after every wave together with the wave's categories.
- Later (phase 8): `.asmdef` for `Core` once R1 has 0 exceptions; then R1 is enforced by the compiler and this rule can go.
