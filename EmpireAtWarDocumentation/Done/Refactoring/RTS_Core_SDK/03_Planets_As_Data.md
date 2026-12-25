---
category: Refactoring
status: done
created: 2026-12-24
tags:
  - sdk
  - data
  - map
  - planets
acceptance: passed
updated: 2026-12-25
completed: 2026-12-25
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

## Shared with the loading plan (2026-12-24)

- [[TODOs/Optimization/Loading_Speed_And_Prewarm_Plan]] levers P1 and P2 create a `PlanetCatalog`: planet prefabs leave `MapGenerationSettings` (P1), then become `AssetReferenceGameObject` entries in a `Planets` group and one planet is preloaded per battle (P2).
- Same asset this plan needs. Build it once: catalog rows = `PlanetDefinition` (stable id, key, display name, lazy prefab reference, archetype, biome, preview, seed). P1/P2 first gives the loading gain; this plan then adds the id, key and profile fields and removes `PlanetType` members.
- A test file `Tests/Editor/Map/PlanetCatalogTests.cs` already exists; no `PlanetCatalog` class yet → check what it covers before naming the new type.
- Never a direct prefab reference on the definition: the catalog loads early and would pull all 57 planets (their finding: 280 MB of planet art loaded twice today).

## Result (2026-12-24, commit `125ed0260`)

- `PlanetType` = typed number with no named members (same shape as units and factions). Code that names one planet: `KnownPlanets.CORUSCANT`. Tests: `TestPlanets`.
- `PlanetCatalog.asset` lists 57 `PlanetDefinition` assets (`Assets/Settings/Data/Models/Map/Planets`). `MapGenerationSettings` references it; the `PlanetCatalog` Addressables entry is removed.
- Menu pictures → `PlanetGallery.asset`, referenced only by `SkirmishUi` and `PlanetSelectionPopupUi`. Map settings dependencies no longer hold the 57 map pictures.
- Popup creates its cards from `PlanetSelectionCard.prefab` (57 baked cards removed).
- New planet = `<Key>PlanetDefinition` asset + `<Key>Planet` prefab with an entry in the `Planets` Addressables group + catalog row + gallery row. No code.
- Ids = old enum numbers → no save migration, no lobby protocol bump.
- Checks: 57 planet rows and 171 layouts (57 × 3 sizes, seed 7) identical before and after; compile 0 errors; popup rendered from the prefab. Unity tests updated, not run.
- Player build `20261225-001014` at `8fee10ef8` (measured by the loading session): 0 duplicated assets; Ui bundle 33.4 → 32.2 MB; menu graphics memory 707 → 693 MB; start to battle visible 885 → 882 ms Small, 1,780 → 1,760 ms Worst.
- Full EditMode run 2026-12-25: 2 failures from this plan, both fixed in `c07272478`.
- **Done 2026-12-25.** The user played the current project and confirmed: "i checked - it worked". Acceptance passed; queue line removed.
- Reusable guidance: none new. The rule "new planet = definition asset + prefab + catalog row + gallery row" is in this Result section and is checked by `RTS Core/Validate Content` (`planet.*` rules).
- Throwaway-planet check → [[TODOs/Refactoring/RTS_Core_SDK/10_Proof_Project]] (not done here). `MapGeneration` (explicit, 3 seeds) not run: needs a user request; layouts were compared by script instead.
- Dead one-off tools left as they are: `Tools/BattleBuilder/BuildPlanetSelection.cs`, `Tools/PlanetTextures/RenderPlanetDropdown.cs`.

## Steps

- [x] 1. `PlanetDefinition` asset: stable id, display name, planet prefab, archetype, biome, preview, decorations, seed, extra relay/hazard pairs. `PlanetCatalog` lists them.
- [x] 2. Migrate 57 entries by script. Seed is stored explicitly = today's derived value. Stable id = old enum int.
- [x] 3. (done with the typed number kept, see Result) `MapSpec`, `BattleDefinition`, generators, `PlanetSpawner`/`PlanetFactory` take a `PlanetDefinition`. `MapPlanetSeed.FromPlanet` and `PlanetDisplayNames` go away.
- [x] 4. UI from the catalog: skirmish planet list, previews, selection popup cards, online lobby, tutorial menu.
- [x] 5. Saves, lobby data, analytics and diagnostics write the stable id.
- Moved to [[TODOs/Refactoring/RTS_Core_SDK/05_Game_Only_Code_Out]] (step 2, game defaults): 6. Defaults (first planet of a new skirmish, tutorial planet) → data on a defaults asset.

## Edge Cases

- Seed drift changes every map → compare generated layouts for all 57 planets × 3 sizes before and after (one-off script; values identical).
- Old saves hold the enum int → equals the stable id, no migration. Lobby payload type changes → `LOBBY_PROTOCOL_VERSION` bump.
- A planet with no archetype or prefab → validator error (plan 07), not a runtime fallback.
- `MapGenerationSettings.stationRadii` is faction-keyed → plan 01.
- Hand-made levels are out of scope (user: level design = new planets). All generators return `MapLayout`, so a hand-made source stays possible later.

## Verification

- `unity recompile --json`; `Map` category; `MapGeneration` (explicit, 3 seeds) — on user request.
- Layout comparison script: 171 layouts identical.
- Add two throwaway planets by assets only → listed in skirmish setup, generate, play; then delete. Not done here → plan 10.
- User: start skirmish on three planets; load an old save.
