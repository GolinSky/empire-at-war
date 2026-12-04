---
category: Refactoring
status: done
created: 2026-09-30
tags:
  - code-audit
  - conventions
completed: 2026-12-04
---
# Injection and Guard Conventions

> Prerequisite: [[Review/Bugs/Fail_Fast_Null_Returns]] lands first — Wave 2 touches Wave 1 files (`Squadron.cs`, ship states, `ReinforcementUi.cs`, `ReinforcementZonesSystem.cs`). From closed tracker [[Done/Refactoring/Audit_Remediation_Coordination]].

[[Done/Refactoring/Audit_Remediation_Coordination|← Coordination]] · **Wave 2** (after Type File Split lane 2c/2d for the same files) · Unity lane: no

## Goal
- Explicit dependencies on entity classes and data; no routine method-argument null guards (AGENTS "Code Simplicity").

## Decision gate (ask the user before starting)
- MonoBehaviour `[Inject]` properties are standard Zenject. Options:
  - A: convert to one `[Inject] void Construct(...)` method per class (explicit, still Zenject).
  - B: leave the MonoBehaviours alone and fix only the non-MonoBehaviour cases.
- Default: **B** unless the user chooses A.

## Findings
- **CO5:** `[Inject]` properties/fields:
  - `Ship` (4: `ShipService`, `Data`, `ShipType`, `RootModel`), `Squadron` (`Data`), `SpaceStation`, `MiningFacility`, `DefendPlatform` (`RootModel`), `SelectionComponent` (`Owner`, `LocalPlayer`), `MiniMapUi` (`PlayerColors`), `WeaponComponent._impactPresenter`
  - `ShipData.ShipType` / `SquadronData.SquadronType`: `[Inject] public … { get; private set; }` on `Mvc.Data` classes
- **CO8:** 39 method-level `throw new ArgumentNullException` (non-test, non-Editor). Largest groups: `ShipNavigationService` (6), `FormationModel` (5), `ShipAvoidancePlanner` (4), `EnemyUnitCommander` (3), `CheatService` (2), `LayerService` (2), `PipelineView` (2), `PlayerFactionModel` (2), `MarqueeSelectionUtility` (3).

## Files (owned)
- CO5: the classes listed above.
- CO8: files containing the guards (`grep -rn "throw new ArgumentNullException" Assets/Scripts --include=*.cs | grep -v Tests | grep -v Editor`).
- Coordinate with Type File Split: run after its lanes touching `Ship.cs`, `SelectionComponent.cs`, `ShipNavigationService.cs`, `FormationModel.cs`.

## Steps
1. [x] Confirm the decision gate. CO5 option A (VContainer migration); CO8 → remove now (user, 2026-12-04).
2. [x] CO5 (option A only): one `Construct` method per class — done by the Zenject → VContainer migration; 0 `[Inject]` properties/fields left; no pure C# class carries `[Inject]` (W5-i).
3. [x] CO5 `ShipData`/`SquadronData`: `[Inject]` gone; type set by data, not injection.
4. [x] CO8 (2026-12-04): 26 method-level `ArgumentNullException` guards removed in 16 files: `CombatAttackCoordinator` 1, `ProductionModel` 2, `EnemyAiScheduler` 4, `EnemyUnitCommander` 3, `AttackTargetState` 1, `MapObstacleContactProvider` 1, `ShipAvoidancePlanner` 2, `ShipDestinationRegistry` 1, `LayerService` 2, `CheatView` 1, `CheatService` 2, `BaseUi` 1, `CoreGameUiController` 1, `BuildPipelineView` 1, `PipelineView` 2, `ShipBuildUi` 1. A null argument now fails with `NullReferenceException` where it is used.
5. [x] Tests that assert `ArgumentNullException`: none existed (grep 2026-12-04).

## Outcome (2026-12-04)
- Rule lives in root `AGENTS.md` (`No Constructor Null Guards`, `Code Simplicity`) and [[Rules/CODE_RULES]] → `Errors`.
- Left, by decision: 9 guards in `ShipNavigationService` (4) and `FormationModel` (5) → handed to [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]] (blocked structure).

## Verification
- Compile clean; the grep count of guards drops to the agreed set; no behavior change in skirmish smoke.
