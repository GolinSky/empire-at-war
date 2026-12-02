---
category: Refactoring
status: todo
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 22 Tests and Editor tooling — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only; follow its `Module review procedure`. Read [[Rules/TEST_GUIDELINES]] and `Tools/Jenkins/TEST_INVENTORY.md` first. Do not run tests for this review.

## Scope

- `Assets/Scripts/Tests` (482 files, 92 k lines: `Editor/<Category>`, `Benchmarks`), `Assets/Scripts/Editor` (197 files: Balance 55, BattleSimulator 28, Ship 25, AloImport 23, Rendering 13…).
- Run this plan last: it needs the rename and move proposals from plans 01–21.

## First-pass leads

- Tests are the outermost ring (B10): they depend on everything; nothing depends on them. Only `Tests/Benchmarks` has asmdefs; the rest compiles into the default Editor assembly.
- 133 of 482 test files use `BindingFlags.NonPublic` → coupled to private structure (X6). Classify each: state-corruption safety test (keep, per [[Rules/RUNTIME_STATE_SAFETY]]) vs convenience access (replace with a public API when the class is refactored).
- Test folders already follow features (`Combat`, `Navigation`, `EnemyAi`…) → reuse as the feature list for the target structure.
- Refactor cost: every rename/move breaks fixtures that reference types by name, serialized field names, asset paths. Estimate per module from plans 01–21: fixtures touched, constructor changes.
- Contract tests to add after the refactor: a dependency-direction test (like `LifecycleContractTests`) that fails on a forbidden namespace reference.
- `RealEntityCompositionTests` (`Composition`, ~60 s) is the safety net for installer and scope changes (plan 02).
- Editor tooling reaches into production internals: `Editor/Balance`, `Editor/BattleSimulator` reuse combat math. Check they use the same domain code as the game, not copies (A4), and that no production code references `Editor`.
- `Editor/Diagrams` generates class diagrams: reuse for module plans.

## Contracts to check

- Which production types tests construct directly (constructor fan-in) → these are the de-facto stable API.
- `InternalsVisibleTo` usage, if any.
- Category map in `AGENTS.md` vs the proposed feature folders: one table after the refactor.

## Output

- `Inventory`, `Contracts`, `Findings`, `Proposal`, `Risks`, `Open questions`. Include: reflection-test classification counts, fixtures touched per module.
