---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - data
  - map
  - planets
---
# 03 Planets As Data

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Background → [[Architecture/Map_Generation]], [[Architecture/Map_Archetypes]].

## Goal

- Level design for a new game = add planets. New planet = 1 `PlanetDefinition` asset + 1 planet prefab. `PlanetType` no longer exists in package code.
- Existing 57 maps generate exactly as today.

## Facts (verified 2026-12-24)

- A map = planet + size + seed: `Battle/Flow/MapSpec.cs` (`MapType`, `PlanetType`, `MapSize`, seed).
- `PlanetType` 57 values, 34 prod files (Flow 11, Map 5, Skirmish menu 4, popups 3), 12 literal uses in 7 files (defaults such as Coruscant, Kamino).
- `Battle/Map/PlanetMapProfileEntry.cs`: `Planet`, `Archetype` (`MapArchetype` asset), `Biome`, `Preview`, `Decorations`, `OverrideSeed`, `PlanetSeed`, `AdditionalRelayPairs`, `AdditionalHazardPairs`.
- Seed: `GetSeed()` = `PlanetSeed` when overridden, else `MapPlanetSeed.FromPlanet(Planet)` (from the enum number). All 57 profiles: override off.
- Adding a planet today: enum value, prefab in `MapGenerationSettings.planetPrefabs`, entry in `PlanetMapProfiles.asset`, `planetPreviews` in `SkirmishUi`, a `PlanetSelectionCardView`.
- Generation: 7 archetype assets in `Map/Archetypes/` tune it; a new archetype kind (`MapArchetypeKind`) = code in up to 8 generation files (fixed set, parent D3).
- `PlanetType` is saved and sent in lobby data.

## Steps

- [ ] 1. `PlanetDefinition` asset: stable id, display name, planet prefab, archetype, biome, preview, decorations, seed, extra relay/hazard pairs. `PlanetCatalog` lists them.
- [ ] 2. Migrate 57 entries by script. Seed is stored explicitly = today's derived value. Stable id = old enum int.
- [ ] 3. `MapSpec`, `BattleDefinition`, generators, `PlanetSpawner`/`PlanetFactory` take a `PlanetDefinition`. `MapPlanetSeed.FromPlanet` and `PlanetDisplayNames` go away.
- [ ] 4. UI from the catalog: skirmish planet list, previews, selection popup cards, online lobby, tutorial menu.
- [ ] 5. Saves, lobby data, analytics and diagnostics write the stable id.
- [ ] 6. Defaults (first planet of a new skirmish, tutorial planet) → data on a defaults asset (plan 05).

## Edge Cases

- Seed drift changes every map → compare generated layouts for all 57 planets × 3 sizes before and after (one-off script; values identical).
- Old saves hold the enum int → equals the stable id, no migration. Lobby payload type changes → `LOBBY_PROTOCOL_VERSION` bump.
- A planet with no archetype or prefab → validator error (plan 07), not a runtime fallback.
- `MapGenerationSettings.stationRadii` is faction-keyed → plan 01.
- Hand-made levels are out of scope (user: level design = new planets). All generators return `MapLayout`, so a hand-made source stays possible later.

## Verification

- `unity recompile --json`; `Map` category; `MapGeneration` (explicit, 3 seeds) — on user request.
- Layout comparison script: 171 layouts identical.
- Add two throwaway planets by assets only → listed in skirmish setup, generate, play; then delete.
- User: start skirmish on three planets; load an old save.
