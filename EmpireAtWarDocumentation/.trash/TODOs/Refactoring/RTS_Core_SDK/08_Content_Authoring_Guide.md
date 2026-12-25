---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - content
  - tooling
---
# 08 Content Authoring Guide And Validator

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs plans 03 and 07. Overlaps [[TODOs/Refactoring/Faction_Scalability]] Phase 4 (`Tools/Validate Faction Content`): build one validator, not two.

## Goal

- One checklist per content kind, and a validator that names every missing piece before Play.

## Checklists to write (after plan 03, so they describe assets, not enums)

- Faction · ship · ship class · squadron · station · weapon · weapon family · damage type · projectile behaviour · ability · level.
- Each: assets to create, prefab contract, where it is listed, which tool to run, how to check it in a dev battle.
- Starting point: Research → `Adding content today`.

## Validator rules

- Unit definition ↔ data ↔ view prefab ↔ icon ↔ reinforcement preview all present.
- Every `HardPoint` on a unit prefab is in `HealthComponent.ShipUnits` and `EntityBindings.Injectables` (existing guard `EveryUnitPrefab_EveryHardPointIsAHealthUnit`).
- Hangar bays > 0 → `HangarComponent` + Hangar hardpoint; bays = 0 → no `HangarComponent`.
- Weapon on a mount: family × caliber × mount has a rule row; damage type has a matrix row.
- Faction: roster not empty, station view, AI data present when the faction can be AI, bolt color, audio sets.
- Level: plan 05 validator.
- Addressables: every referenced asset is addressable; no duplicate address.

## Steps

- [ ] 1. Validator as an editor menu command + `[CliCommand]` (`unity command content_validate`), returns a list of `{asset, rule, message}`; exit code non-zero on errors.
- [ ] 2. The same rules as one EditMode fixture per content kind (wiring only, no tuned values).
- [ ] 3. Checklists as vault notes for Empire at War (`AssetPipeline/Guides/`) and as `Docs~/` in the starter.
- [ ] 4. Editor tool paths: literal `"Assets/…"` strings in `Editor/Ship`, `Editor/Squadron`, `Editor/Balance` → one settings asset.

## Edge Cases

- Rules report, never auto-fix: a wrong auto-registration hides a design decision.
- Placeholders borrowed from another faction (Underworld today) → warning, not error.

## Verification

- Validator on Empire at War → 0 errors, or each error becomes a listed defect.
- Remove one registry entry on purpose → the validator names it.
