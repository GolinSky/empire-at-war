---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - acceptance
---
# 10 Proof Project

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs plans 07 and 09.

## Goal

- Prove the end result on a throwaway project: install → setup → add content → play. 0 package edits.
- The project is an acceptance test, not a template; it is not shipped.

## Script

1. Empty Unity project (same Unity version). Add the package tag + listed third-party.
2. `RTS Core → Setup Project`.
3. Content with placeholder meshes (primitives):
   - 2 factions (the second may mirror the first with other names and colors).
   - Per faction: 1 station, 2 ships (one small class, one capital class), 1 squadron.
   - 1 new weapon type, 2 weapons of it, 1 weapon of a second type.
   - 1 new damage type with its matrix row for all 12 size classes.
   - 2 planets on two different archetypes.
4. Modules: platforms, mining, superweapons, capture sites, research, tutorial off.
5. `RTS Core → Validate Content` → 0 errors.
6. Skirmish vs AI on both planets.
7. Overrides from plan 08: one re-skinned screen, one copied module.

## Done when

- [ ] Steps 1–6 pass with 0 edits under the package folder.
- [ ] Every obstacle is logged below as a defect with its fix location (always Empire at War source, then a new tag).
- [ ] Time per content kind recorded (faction, ship, weapon type, weapon, planet).
- [ ] Step 7 passes.

## Defect log

- (empty)

## Edge Cases

- Missing vendor art in shared prefabs → acceptable for the proof if listed by setup; note which screens need it.
- AI with stations only and no capture sites must still attack and produce (plan 04 step 7).
- No Star Wars asset may be needed to reach Play; if one is, that is a defect.

## Verification

- User plays one skirmish to a win and one to a loss in the proof project.
- Empire at War on the same package source: one skirmish, unchanged.
