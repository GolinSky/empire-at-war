---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - data
  - factions
---
# 03 Content Identity As Data

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Owner plan → [[TODOs/Refactoring/Faction_Scalability]] (Phases 2–5 open). This note only adds what the SDK needs on top.

## Goal

- New ship, squadron, faction, weapon, level = assets only. No enum edit.

## Scope

| Enum | Values | Action | Where |
|---|---|---|---|
| `ShipType`, `SquadronType` | 96, 46 | → `ShipDefinition` / `SquadronDefinition` behind `UnitTypeId` | Faction Scalability Phase 2 |
| `FactionType` | 5 | → `FactionDefinition` | Faction Scalability Phase 3 |
| `WeaponType` | ~156 | → `WeaponDefinition` asset per weapon (today: enum + row in `WeaponsData`) | new, here |
| `PlanetType` | 57 | → level/planet definition | plan 05 |
| `ShipClass` | 12 | keep as a template enum | – |
| `WeaponFamily`, `DamageType`, `HardPointType` | 15, 18, 12 | keep as template enums | – |
| `ShipAbilityId` | 29 | keep; abilities are code | – |

- Why keep the last four: they drive switches and Burst flags; a new game edits its own copy of the template. Copy-and-change is the agreed rule.

## Steps

- [ ] 1. Finish Faction Scalability Phases 2–3 (unit and faction definitions).
- [ ] 2. `WeaponDefinition`: one asset per weapon; `WeaponHardPoint` references it; `WeaponsData` keeps shared rules only (family × caliber × mount, faction bolt colors).
- [ ] 3. Addresses: `<ShipType>ShipView`, `<SquadronType>SquadronData|View`, `<Faction>SpaceStationView` → asset references on the definition.
- [ ] 4. Faction-keyed dictionaries (music, voices, announcers, station radii, wrecks, hangar bays) → fields on `FactionDefinition` or assets it references.
- [ ] 5. `FactionDefinition.fleetJobs` → AI data references the faction instead (removes a standing dependency exception).

## Edge Cases

- Saves store enum ints; `UnitRequest.Id` is the enum name; lobby sends faction ints → each needs a stable id on the definition + a save migration + `LOBBY_PROTOCOL_VERSION` bump. One migration, planned once, in the owner plan.
- `HangarStockMigration`, `BattleSaveValidator` hold per-`ShipType` tables → game-only code; keep working against the id map.
- Balance tests must not pin values; assert definition ↔ prefab wiring.

## Verification

- Owner plan's checks. Extra: add one throwaway ship, squadron and weapon with assets only → spawns, fires, is buildable; then delete them.
