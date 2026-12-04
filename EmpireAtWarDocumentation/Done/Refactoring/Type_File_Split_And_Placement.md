---
category: Refactoring
status: done
created: 2026-09-30
tags:
  - code-audit
  - structure
completed: 2026-12-04
---
# Type File Split and Placement

> Prerequisite: [[Review/Bugs/Fail_Fast_Null_Returns]] lands first — Wave 2 touches Wave 1 files (`Squadron.cs`, ship states, `ReinforcementUi.cs`, `ReinforcementZonesSystem.cs`). From closed tracker [[Done/Refactoring/Audit_Remediation_Coordination]].

[[Done/Refactoring/Audit_Remediation_Coordination|← Coordination]] · **Wave 2** (after all Wave 1 merges) · Unity lane: yes

## Goal
- One top-level type per file, named after the type (AGENTS "C# File Organization").
- No empty tracked folders; no loose scripts in `Scripts/Entities` or `Scripts/Components` roots.

## Decision gate (ask the user before starting)
- Should interface + implementation pairs (35 files, e.g. `IShipService`+`ShipService`) be split? The AGENTS rule says yes. Default: split.
- Generic/non-generic pairs (6: `Controller`, `View`, `BaseUi`, `ViewComponent`, `ModelDependency`, `UnitRequest`): default keep, and name the file after the non-generic type. A split would need `Controller`1.cs`-style names.

## Findings
- **CO6:** 77 multi-type files at HEAD `7a0f25d0`. Recount before starting.
  - 4 types: `Services/ShipNavigation/ShipNavigationService.cs`, `Entities/EnemyFaction/Models/EnemyStrategicDecisionModel.cs`
  - 3 types: `MapObstacleContactProvider.cs`, `ISkirmishUiRoute.cs`, `EnemyUnitCommander.cs`, `ShipAiDecisionModel.cs`, `EnemyProductionDecisionModel.cs`, `FactionUi.cs`, `ShipBuildUi.cs`, `ReinforcementUi.cs`, `SelectionComponent.cs`, `MarqueeSelectionModel.cs`, `BaseSystem/Views.cs`
  - Observer interface inside a `*Data.cs`: `GameData`, `LoadingData`, `MiniMapData`, `PlanetData`, `SpaceStationData`, `MiningFacilityData`, `DefendPlatformData`, `SceneData`
  - File ≠ type: `Views.cs` (IView/BaseView/ViewComponent), `Controllers.cs` (Controller), `EntityMediator.cs` (IEntityLocator/EntityLocator)
- **CO7:** empty tracked folders `Components/Commands/Ship`, `Components/Utils/Scenes` (L3 leftover). Loose files `Entities/FogVisibilityModel.cs`, `Entities/FogVisibilityGridModel.cs`, `Components/BaseComponent.cs`. `Components/Commands/` holds only `IGameCommand` + `GameTimeMode` (the name is stale after `6f55a2a2`).

## Parallel lanes (Wave 2, file-disjoint)
- **2a Entities data observers:** the 8 `*Data.cs` files.
- **2b Services:** `ShipNavigation/*`, `Enemy/*`, `UiRouting/*`, `Economy/IIncomeProvider.cs`, + service interface/impl pairs.
- **2c Components:** `Scripts/BaseSystem/*`, `Selection/*`, `Movement/Formation/*`, `Ship/Movement/*`, `ViewComponents/Health/HardPoint.cs` + component pairs.
- **2d Entities rest:** `EnemyFaction/Models/*`, `Ship/*`, `Faction/*`, `Reinforcement/*`, `Menu/*`, `MiniMap/Ui/*`, `Economy/*`.
- **2e Placement (Unity lane only):** CO7 folder deletes/moves.
- Lanes 2a–2d create new `.cs` files (Unity generates their `.meta` on refresh) → code-only until one shared refresh.

## Rules
- Splitting a `MonoBehaviour`/`ScriptableObject` class out of a file: the **class that keeps the original file must be the serialized one**, otherwise script GUID references break. Moving a serialized class to a new file → create the new file via Unity and move the old `.meta` GUID with it (`AssetDatabase.MoveAsset` on the original file, then rename).
- Keep namespaces unchanged. No behavior edits.
- Read [[Architecture/PROJECT_ORGANIZATION]] before 2e.

## Steps
1. [x] Recount; confirm the decision gate with the user. 2026-12-04: 39 production files had >1 top-level type; user: split now, interface + implementation pairs included.
2. [x] Lanes 2a–2d → done as one pass (Clean Architecture W9 follow-up, 2026-12-04): 34 files split into 43 new files; the type a file is named after stayed (serialized GUIDs unchanged); moved text byte-for-byte, same namespaces.
3. [x] 2e (2026-10-09): empty folders `Components/Commands/Ship`, `Utils/Scenes` deleted; fog models → `Entities/FogOfWar/`; `BaseComponent.cs` deleted (unused); `IGameCommand` → `BaseSystem/` (`Components/Commands` removed). Also: `Components/BaseSystem` → `Scripts/BaseSystem`; `Services/Extensions` → `BaseSystem/DependencyInjection` (ns `EmpireAtWar.Extentions` → `EmpireAtWar.Extensions`); `Components/{Patterns,Ui/Base}` → `BaseSystem/{Patterns,Ui}`; `ObservableProperty`, `View` → `BaseSystem/`; `Components/Utils` → `Scripts/Utils`; `FpsCounter` → `Entities/Fps/`; `IShipService` ns → `EmpireAtWar.Services.Ships`. All via `AssetDatabase.MoveAsset`; compile clean.
4. [x] Single Unity refresh, compile, check the Console; verify moved GUIDs are unchanged. 2026-12-04: compile clean; new files got Unity `.meta`; originals keep their GUID.

## Outcome (2026-12-04)
- Rule lives in root `AGENTS.md` (`Code Rules`) and [[Rules/CODE_RULES]] → `Conventions`.
- Left, by decision: `Battle/Navigation/ShipNavigationService.cs` (4 types) and `Battle/Navigation/Formation/FormationModel.cs` (`FormationPoint`) → handed to [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]] (blocked structure). Generic pairs `Core/Controllers.cs`, `Battle/Economy/Production/Requests/UnitRequest.cs` stay together — decided by the user 2026-12-04: a generic + non-generic pair with the same name shares the file named after the non-generic type (`AGENTS.md` Code Rules, [[Rules/CODE_RULES]] → Conventions).
- Reusable guidance: no new rule beyond `CODE_RULES`; split recipe = keep the file-named type, move the others to sibling files.

## Verification
- Compile clean; the recount shows 0 non-exempt multi-type files; `git diff -M` shows renames keep their GUID `.meta`.
