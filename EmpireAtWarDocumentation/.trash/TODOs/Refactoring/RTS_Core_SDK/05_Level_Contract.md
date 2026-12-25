---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - map
  - levels
---
# 05 Level Contract And Hand-Made Levels

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Background → [[Architecture/Map_Generation]], [[Architecture/Map_Archetypes]].

## Goal

- A designer builds a level by hand and it loads through the same path as generated maps.
- A level is an asset, not a `PlanetType` enum value.

## Facts (verified 2026-12-24)

- No hand-authored level exists. `Battle/Map/BattleMapLoader.cs` builds `MapLayoutGenerator`, `SurvivalLayoutGenerator`, `EmptyLayoutGenerator` itself and requires a planet profile.
- Every generator returns `MapLayout`. Its constructor is the contract:

| Item | Type | Required |
|---|---|---|
| Bounds, edge margin | `Vector2Range`, `float` | bounds yes |
| Start position per player | `PlayerId → Vector3` | yes |
| Reinforcement zones | `ZoneSpot` | may be empty |
| Capture sites | `SiteSpot` | may be empty |
| Obstacles | `AsteroidField` | may be empty |
| Hazards | `HazardShape` | may be empty |
| Lanes | `MapLane` | no (generation + telemetry only) |
| Planet position, decoration | – | no |

- Nav data is built at runtime from obstacles, hazards and bounds.

## Decision

- `IMapLayoutSource { MapLayout Create(...) }` in `Battle/Map`. Implementations: the three generators, and `LevelDefinition` (ScriptableObject baked from scene markers).
- Why: Strategy with 4 current implementations; the loader stops knowing generators.
- Avoid: a second load path for authored levels.

## Steps

- [ ] 1. `IMapLayoutSource`; wrap the three generators; `BattleMapLoader` receives one source. No behaviour change (same layouts for the same seed: compare in a test).
- [ ] 2. `LevelDefinition` asset: the table above as serialized data + display name + preview + player count.
- [ ] 3. Authoring: marker components in an editor scene (`LevelStart`, `LevelZone`, `LevelSite`, `LevelObstacleField`, `LevelHazard`) + `Bake Level` → `LevelDefinition`. Markers are editor-only.
- [ ] 4. Level validator: starts inside bounds, spacing, every start reaches every site on the built navmesh, stable site order.
- [ ] 5. Map selection: skirmish setup lists `LevelDefinition`s beside planets. `MapSpec` carries a level id.
- [ ] 6. `PlanetType` → planet/level definitions (57 values; saved) with a save migration.

## Edge Cases

- Saves restore capture sites by index → baked site order is deterministic (sort by marker id) and never reshuffled after release.
- Online: clients rebuild the map from match settings (likely, not verified) → level id in lobby data + protocol bump.
- More players than starts in a level → setup screen blocks it.
- Step 6 is the only frozen-data change; it can ship later than steps 1–5.

## Verification

- `Map` category; `MapGeneration` (explicit, 3 seeds) for step 1 — on user request.
- User: play one baked level in skirmish; save and load it.
