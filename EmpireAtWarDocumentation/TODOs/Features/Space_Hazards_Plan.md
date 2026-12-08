---
category: Features
status: in-progress
created: 2026-10-28
---
# Space Hazards (Nebula / Ion Storm)

## Goal

- Generated map areas that suppress special abilities (Nebula), or abilities and shields (Ion Storm), and block reinforcements.
- Later: map-wide hazard events that apply to every ship for a limited time. Build the source model now; implement events later.

## Decisions

- Placement: `MapType.Full` only; none on `Survival`/`Empty`. Mirrored pairs (point symmetry) plus an optional central hazard.
- Avoid (soft, best effort): stations, mining sites, default zones, capturable relays, asteroid fields. If there is no room, place fewer hazards; never throw.
- An already-fired ability (`SurvivesCasterDeath == true`, e.g. IonShot, fired IonPulse) finishes inside a hazard.
- Shapes: superseded by [[Done/Features/Space_Hazards_Rework_Plan|band rework]] (2026-10-28): generated centerline + tapered widths; one sampled polygon for gameplay, ribbon rendering and minimap.
- Membership check: linear scan with bounds reject. Why: 2–6 zones × N ships every 0.1 s is cheap. Avoid: spatial partitioning.
- Immunity flags: not now. Add one bool per effect to unit data when a unit needs it.
- Minimap: hazards always visible, like obstacles; not fogged.
- Path cost: one cost per hazard type, the same for every ship. Why: `ShipPathGrid` cache is shared. Avoid: per-ship-class costs.
- No new global event bus; observers follow `INotifier<T>` / `IObserver<T>` as `BattleMapLoader` does.

## Reuse Map

| Need | Existing |
|---|---|
| Per-ship status flags | `CombatModifiers` (counters + `Changed`) |
| Tick membership pattern | `FleetCommandService` (`_affected`/`_next` sets, cleanup in `LateDispose`) |
| Ability gating | `ShipAbilitySlot.IsAvailable`, `ShipAbilityService.Advance` (~line 233) |
| Shields | `HealthModel.AbsorbsDamage`/`RegenerateShields`, `HealthComponent.Tick`, `ShieldComponent.UpdateState` |
| Shield fade | `Shield.SetActive` + `_FadeDuration` |
| Reinforcement gate | `ReinforcementSpawnRule.IsOpen` |
| AI routes | `ShipNavigationService`, `ShipPathGrid`, `NavigationRouteJob` (blocked cells only today) |
| Generation | `MapLayoutGenerator` → `MapLayout` → `MapLayoutView.BuildAsync` |
| Minimap | `MiniMapObstacle` (ellipse) |
| Footprint | `ShipHullSpan` / `IShipSpawnClearance` |

## Risks

- **Save compatibility.** Saves regenerate the map from `Map.Seed`. Extra draws on the shared `Random` change old layouts → use `new Random(seed ^ HAZARD_SALT)`, after all other generation.
- **Squadron respawn lock.** `Squadron.CanRespawn` fails while `HasTemporaryEffects` is true → keep hazard counters out of `HasTemporaryEffects`; release memberships on `OnDestroy`.
- **Phased abilities bypass the stop check.** IonPulse, IonShot, CompositeBeam, ProtonBeam, FighterCoordination, FighterReinforcements and TractorBeam check `IsIonDisabled` in their own `IsComplete` → add `CombatModifiers.AbilitiesSuppressed` (ion-disabled OR hazard) and switch those call sites.
- **Shield refill leaks.** `HealthModel.Upgrade`, `Restore` and `RefreshStatModifiers` write `Shields` directly → guard with `IsShieldSuppressed`. Do not reuse `IsLostShieldGenerator`.
- **No placement reason API.** `IReinforcementPlacement.IsPositionValid` returns `bool` (4 placements, cheats, AI) → keep the bool; the UI asks `IHazardService.TryGetHazardAt(pos)` for tooltip text.
- **Naming.** "Ion" already means super-weapon/IonPulse stun (`IsIonDisabled`, `UnitIonStunSync` → `ShipIonStun` hull pass) → use `IsShieldSuppressed`, `HazardType.IonStorm`.
- **Visual confusion.** Decorative `MatchNebula` / `SkirmishVolumetricNebulaClouds` already exists → hazards need clear edges and a minimap marker.
- **Map-wide events + reinforcements.** A global event that blocks reinforcements blocks the whole map → default `BlocksReinforcements = false` for events.

## Mining Site Size (current, verified 2026-10-28)

- Commits `ed1fd4e45`, `52418a551`, `6b09368e1`:
  - `CaptureSite.prefab` rocks scaled `1` → `0.5`, local Y `-30` → `-15`. Capture range unchanged: `radius: 60`.
  - `PointOfInterestPlacer.MINING_SITE_SPACING_SHARE` `1` → `0.5` → `1/6` → `0.25`.
  - Home mining: 3 sites in a tight triangle behind the station (was an arc).
- Cluster spread = `(2 × 60 + 15) × 0.25 / √3` ≈ `19.5`. Cluster footprint = spread + capture radius ≈ `79.5` (was ≈ `138`).
- Mining point outer radius = `GetOuterRadius(_miningSiteSpread + _radii.MiningSite, hasPocket: true, size)` = ≈ `79.5` + `ZoneClearance` (`30`) + `PocketThickness`.
- **Rule:** hazards avoid the mining point node (`MapNode` circle via `PointOfInterestPlacer.GetOuterRadius`), not single sites and not rock meshes. Why: capture range (60) is the gameplay area; rocks are now half size and inside it.
- **Avoid:** recomputing cluster size in `HazardPlacer`; it must call the placer's radius so future spacing changes carry over.
- Effect: mining points take ~40% less radius → more free room for hazards → re-tune hazard counts per size.
- Interacts with [[Done/Features/More_Mining_Sites|More Mining Sites]] (8/10/14 sites): run the hazard fit test on 3–4 player maps too.

## Hazard Sources (zones now, events later)

```csharp
// One thing that can apply hazard effects to ships.
public interface IHazardSource
{
    SpaceHazardData Data { get; }
    bool Contains(Vector3 position, float footprintRadius, bool wasInside); // hysteresis via wasInside
}
// Zone: HazardZone (ellipse on the battle plane).
// Event (later): MapHazardEvent → Contains() always true; has Duration/RemainingTime.
```

- `HazardService` keeps `Dictionary<CombatModifiers, List<IHazardSource>>`; effects come from counters across sources, so overlaps never restore early and events stack with zones.
- Events need extra work later: a scheduler (start/end, warning lead time), a save record (`id`, `remainingTime`); zones regenerate from the seed. Global visual is a light tint/particles; no full-screen post effect. Plus an announcer line and HUD banner.

## Visual Spec

Detailed art direction: [[TODOs/Features/Space_Hazards_Plan - Visuals|Space Hazards Plan - Visuals]].

### Style Split (never confusable, even at far zoom)

| | Nebula | Ion Storm |
|---|---|---|
| Read as | sensor-disruption gas field | charged EM storm, shield killer |
| Colors | `#8658B8`, `#B04F95`, dusty pink, blue tint in shadow | `#466AC5`, `#48CBE9`, `#8F62F6`, white highlights |
| Opacity | 0.15–0.28 | 0.18–0.32 |
| Brightness / contrast | medium-low / soft | medium + sharp flash peaks / strong |
| Motion | slow drift, light swirl, lazy dust | faster noise, turbulent, chaotic sparks |
| Electrical | none | Faint filaments, branched arcs, density-masked local flashes |

### Shared Base (one shader, preset overrides)

- One footprint mesh on the battle plane, 2–3 stacked transparent layers at slightly different heights.
- World-space noise (not UV wallpaper), 2–3 layers, independent panning; uneven density.
- Feathered noisy edge inside the gameplay ellipse → drawn edge = gameplay edge.
- Optional: depth fade near geometry, soft fresnel/emission only in dense pockets.
- Ion preset adds: emissive vein channel, pulse mask, `_FlashMultiplier`, faster scroll.
- Arcs: GPU-friendly sprite/mesh strips from a small pool; not one particle system per arc.

### Ship Feedback

- Nebula enter: soft purple pulse around the ship + faint jam ripple; ability icons dim. Shield bubble unchanged.
- Ion enter: shield flicker → fade out (0.2 s, `Shield._FadeDuration`) + blue-white arc across the hull; small periodic hull flicker while inside; UI "Shields Offline".
- Cues fire once per entry (respect hysteresis), never per tick.

### Readability Rules

- Hazard shape visible at max zoom; inner FX readable at medium zoom.
- Ships, selection circles, health bars, team colors, target lines stay readable (ion storm may partially obscure hulls only).
- No full-screen post effects, no volumetrics.

### MVP vs Full

- MVP Nebula: one irregular mesh, 2 noise layers, purple gradient, light dust, entry pulse.
- MVP Ion Storm: nebula base recolored, simple arc prefab, shield collapse on entry, random flash pulse.
- Full: 3 layers, shimmer/distortion, veins, arcs between cloud points and around entering ships, sparks, hull flicker.

### Height (decided 2026-10-28)

- The cloud fills the whole height band where ships exist: from the lowest hull bottom to the highest hull top over all ships.
- Known extremes: Mandator `Deep` -520 (tier asset `deep: -570`), `Highest` tier 80; band ≈ -600 → +150 including `HullBottom`/`HullTop`.
- `SpaceHazardData` gets no height fields; the band comes from one shared setting (`HazardFloor`/`HazardCeiling` in `MapGenerationSettings`, beside `FieldFloor`/`FieldCeiling`).
- Test like `AsteroidFieldHeightTests`: every `ShipData` tier height + `HullBottom`/`HullTop` lies inside the band. A new deeper ship fails the test instead of poking out.
- Gameplay stays planar (XZ); height is visual only.
- Layers: 4–6 transparent sheets spread through the band, each with the same XZ footprint and feathered edge.
- Risk: the tilted camera sees sheets ~750 units apart at different screen positions (parallax) → the top sheet looks shifted from the gameplay edge. Mitigate: densest sheet at ship mid-band (≈ y -60), outer sheets fainter; check at min/max zoom.

### Fog of War (decided 2026-10-28)

- Hazards are never hidden and have no fog-specific look.
- The fog overlay covers them exactly like the planet and asteroid fields; no fog logic in hazard code.
- Render queue `Transparent-50` (as `MapSpaceDust.shader`) so the `URP_FogOfWar` plane (`Transparent`) always draws over them.
- Minimap: same, area visible from match start; the minimap fog mask covers it like obstacles.

### Minimap (decided 2026-10-28)

- Area: tinted ellipse fill + soft outline per hazard (nebula purple `#8658B8`, ion cyan `#48CBE9`), drawn under unit markers. Add to `MiniMapData` beside `Obstacles`, register in `MiniMapUiController.UpdateState(BattleMap)` from `layout.Hazards`.
- Icon at hazard center: generate 2 icons matching the existing minimap icon style, size and import settings.
  - Nebula: cloud glyph.
  - Ion Storm: cloud + lightning bolt.
- Icons go in the UI textures folder per `PROJECT_ORGANIZATION`; sprite refs via `[SerializeField]` on the minimap view.

### Decorative Nebula (decided: keep separate, confirmed by user 2026-10-28)

- Existing `SkirmishVolumetricNebulaClouds` is a far background backdrop (position y -69000, scale 85000), made by the legacy `VolumetricNebulaGenerator`; `MatchNebula` picks a color variant per match.
- Hazards use their own shader and colors. Why: players must tell gameplay hazards from background scenery at a glance.
- Avoid: background nebula variants in hazard purple/blue next to a hazard → consider excluding those variants if they clash in review.

## Implementation

1. [x] **Data.** `SpaceHazardData` SO: `Id`, `HazardType`, radii, `BlocksSpecialAbilities`, `DisablesShields`, `BlocksReinforcements`, `ShieldRecoveryDelay` (2 s), `ExitHysteresis` (m), `PathCost`, visual material. Presets in `Assets/Settings/Data/Models/Map/Hazards/`. `HazardSpot` + `MapLayout.Hazards`.
   - Verify: fixed seed → identical non-hazard layout with/without hazards.
2. [x] **Generation.** `HazardPlacer`, own RNG, mirrored pairs, avoidance list above; hazard count per size in `MapSizeSettings`.
   - Verify: symmetry, clearance, 20 seeds × 2/3/4 players never throw.
3. [x] **Flags.** `CombatModifiers`: `Add/RemoveAbilitySuppression`, `Add/RemoveShieldSuppression`, `AbilitiesSuppressed`. Wire `ShipAbilitySlot.IsAvailable`, `ShipAbilityService.Advance`, the 7 phased `IsComplete` (respect `SurvivesCasterDeath`).
   - Verify: blocked, cooldowns progress, active abilities stop, fired IonShot finishes.
4. [x] **Shields.** `HealthModel.SetShieldSuppressed(bool)`: `Shields = 0`, `AbsorbsDamage` false; guard `Upgrade`/`Restore`/`RefreshStatModifiers`; `HealthComponent` recovery delay then normal regen from 0; tooltip `ShieldRegeneration` = 0 while suppressed.
   - Verify: hull takes damage, no regen while suppressed, delayed regen, max shields + generator hardpoints unchanged.
5. [x] **`HazardService`** (`ITickable`, `ILateDisposable`, in `SkirmishServiceRegistrations`, observes `BattleMap`). 0.1 s tick; footprint from hull radius; enter at radius, exit at radius + hysteresis; per-source counting; release on death/removal.
   - Verify: overlaps, boundary jitter, death inside a zone, squadron respawn after dying inside.
6. [x] **Reinforcements.** `ReinforcementSpawnRule.IsOpen` += `!_hazards.BlocksReinforcement(pos)`; preview tooltip text from `TryGetHazardAt`.
   - Verify: extend `ReinforcementSpawnRuleTests`.
7. [x] **Visuals MVP.** URP HLSL shader (shared base + ion preset) + `NebulaVisualPresenter`; arc prefab + flash; entry cues (nebula pulse, ion shield collapse + hull arc). See Visual Spec → MVP.
   - Verify: Editor captures at min/max zoom (no Play Mode); both types distinguishable side by side.
8. [ ] **Visuals Full.** Third layer, shimmer, veins, ship-targeted arcs, sparks, hull flicker. Optional; after in-game review of MVP.
9. [x] **UI.** Selected-ship status line ("Abilities Jammed" / "Shields Offline"); ability button override tooltip ("Special abilities disabled by nebula" / "Shields and special abilities disabled"); shield bar zero + recovery state; minimap area fill + generated icons (see Visual Spec → Minimap). Read `UI_UX_GUIDELINES` and `UI_CODE_BUILD_GUIDE` first.
10. [x] **AI.** Per-cell extra cost in `NavigationRouteJob` (never blocked); ion-storm avoidance in `EnemyUnitCommander` target picking, weighted for shield-dependent capitals.
   - Verify: existing navigation tests + route bends around a costly cell.
11. **Final** → tests on request and user review moved to [[TODOs/User_Acceptance_Queue]] (2026-10-29).

## Merged Open Work (2026-10-29)

- Single owner of space-hazard work. [[Done/Features/Space_Hazards_Rework_Plan]] (bands, decor ring, dust) and [[Done/Features/Space_Hazards_Shape_Rework_Plan]] (lobed SDF clouds, current geometry) are closed history; current geometry = Shape Rework.
- 2026-12-04: Ion Storm art pass implemented. Dark teal cloud banks, density-driven flash, two bolt branches. C# compiled; isolated preview captured idle, preflash, discharge and afterglow with zero shader messages. Map fixture blocked by an active Unity test run. Check battle readability and 5-vs-3-sheet GPU cost in a matched Player capture.
- 2026-12-04 depth pass: Ion Storm alpha 0.38 → 0.72, sheet spacing 25 → 42 m, darker lower sheets. Isolated idle and discharge renders checked. `SpaceHazardPresentationTests` 4/4 passed. Battle readability and GPU check remain open.
- 2026-12-06 round EaW nebula rework (`142130e3d`), supersedes the lobed SDF cloud shape and sheet visuals:
  - Source: vanilla `models.meg::W_NEBULA00.ALO` (SpaceProps `Nebula Medium`, GeoSphere, `Nebula.fx`) + `textures.meg::W_NEBULA_WRAP(_BLUE).DDS` (512² DXT1, additive). Converter + values: `Tools/Blender/NebulaHazard/`.
  - Shape: one round lobe per zone, roughness 0 → gameplay edge = circle. `MapSizeSettings.HazardRadiusShare` 0.06–0.09 of map side (archetypes 0.045–0.065); Orbital Ring storm 0.07.
  - Placement: same fair pair search; 30% of non–Orbital Ring maps add one centre zone when the centre is free → `MapLayoutGenerator` accepts `HazardCount` or `+1`.
  - View: `HazardCloud` = one `Sphere` (`NebulaHazardSphere.shader`, Transparent-50, additive, Cull Off) scaled radius ×1.08, height radius×0.34 at y -60; ion arcs + flash kept.
  - Verified: compile 0 errors; isolated preview render `Logs/NebulaHazard/preview.png`. Tests updated (`HazardZoneTests`, `MapLayoutGeneratorTests`, `MapPlanetRosterTests`), **not run**.
  - Cleanup (`Hazards: delete unused…` commit): `SpaceHazard.shader`, `HazardNoiseBake.shader`, `HazardNoise.png`/`HazardWarp.png`, `HazardNoiseBuilder` deleted; stale material properties removed; arc shader mask removed. Still unused: `HazardFrame.IsFolded`/`NoiseOffset` and the `HazardShape` noise path (roughness always 0).
  - Builders split: **Build Space Hazard Visuals** no longer runs `SpaceHazardUiBuilder`/`DecorAsteroidVisualBuilder` (they reset ShipUi hazard-label fonts and SceneContext decor to `RockyPack_Surface`). Both have their own menu items; both are stale vs current prefabs.
- 2026-12-06 Small-map generation fix (`035e0a32b`), after `Small OpenField 4-player seed 1644445481 layout failed` (hazards=7, rest uncounted `MainLineBlocker` failures):
  - Cause: Small `LaneWidth` 1000 m. Old thin islands crossed relay lines and replaced the shortcut wall; round zones cannot. Small 3–4p outer relay line (~1560 m) has ~510 m free (main outer 660, relay outer 390) → no wall and no round zone fits.
  - Order now: `MainLineBlocker.TryReserve` (no hazards) → `HazardPlacer.Place(reserved)` avoids walls. Small maps only: unplaceable line left open (`leaveUnplaceableOpen`, user decision 2026-12-06). Blocker failures now count as `obstacle`.
  - Zones shrink to 0.5× min radius over the last third of attempts. Orbital Ring storm 0.13 side → shrinks to planet radius; old 0.07 (322 m) sat inside the 368 m planet.
  - Verified by Editor sweeps (no tests run): plain sizes Small/Medium/Large × 2–4p × 30 seeds = 270/270; planet profiles Small/Medium × 2–4p × 3 seeds = 1026/1026; Orbital Ring incl. Large 216/216. Pre-change code: plain Small/Medium 180/180 (thin islands).
  - Centre zone: 0 of all runs. Full maps keep the main relay on the centre, Orbital Ring keeps its storm there → the 30% centre zone never fires. Needs a decision (allow it over the main relay, or drop it).
  - New test `SmallFourPlayer_CrowdedOuterRelayLineStillGeneratesRoundHazards` (not run).
- 2026-12-06 user decisions: zones over relays, no avoidance, Small = 1 per type:
  - Placement: `HazardPlacer.Fits` keeps only map bounds + home stations (`ZoneClearance`). Zones may cover the main relay, outer relays, mining points, shortcut walls and the Orbital Ring planet. `PointOfInterestPlacer` dependency removed.
  - Outer relays: relay-seeking candidates centre on an outer relay with `OUTER_RELAY_CHANCE` 0.5 (else on its main line at 35–65 %). Radius ≥ relay capture radius × `RELAY_COVER_SCALE` 1.5 (relay 270 m → ≥ 405 m, ≥ 135 m gas around it); before this, Small zones on relays were 242–358 m and barely covered the relay. Including the asteroid pocket (×1.6 of radius + pocket → 864 m) never fit on Small. Sweeps after: 270/270 sizes, 1539/1539 planets; on-relay zones 1.5–3.0× relay radius.
  - Centre zone: 30 % chance, over the main relay, Medium/Large only (`allowCenterZone = mapSize != Small`). Orbital Ring storm fixed at 0.13 side.
  - Small: one mirrored pair = 1 nebula + 1 ion storm (all profiles have `AdditionalHazardPairs` 0). Orbital Ring Small = storm + pair.
  - Ships: `PathCost` 0 on `Nebula.asset` (was 3) and `IonStorm.asset` (was 8) → no navigation detour (`NavigationHazardRaster`) and no enemy ion-storm avoidance (`EnemyRouteSafety.GetIonCost`). Effects (ability/shield suppression, reinforcement block) unchanged.
  - Sweeps (no tests run): sizes 270/270 — Small 2 zones, 0 centre, ~60 % of zones on outer relays; Medium centre 14–15/30, Large 8–11/30. Planets Small/Medium/Large 1539/1539, 241 centre zones.
  - Tests updated: `Hazards_AlwaysFitAndAvoidHomeStationsAcrossRosters` (was `…AvoidGameplayFeatures…`), `Hazards_SitOnAdditionalRelaysOrTheirMainLinesWhenThereIsRoom`.
- 2026-12-07 roles and counts (user decision; supersedes pairs, mirroring, centre zone and the player-count rule above):
  - Counts (`HazardCount`): Small 2, Medium 2, Large 4. Half rounded up are nebulas, the rest ion storms. Orbital Ring's central storm counts as one of its ion storms (no `+1`). Fairness/mirroring dropped on user request.
  - Nebula: centred on a capturable relay (outer or main, shuffled), radius `NebulaRadiusShare` 0.13–0.17 of side → diameter 26–34 % of side (Small 1040–1360 m vs relay 270 m); shrinks to ≥ 2× relay radius only if it would hit a home station or another zone. May reach past the map edge.
  - Ion storm: obstacle on a route, centred at 30–70 % along a random `MapLane`; radius `HazardRadiusShare` 0.07–0.10 (was 0.06–0.09; archetypes 0.052–0.075). Ships still path through (`PathCost` 0).
  - `HazardPlacer.Fits`: centre on map, home stations clear (`ZoneClearance`), no zone overlap. Centre zone, `GetSplitAxis`, pair selection removed.
  - Visuals: `_Intensity` nebula 1.5 → 2.4, ion 1.0 → 1.7; `_EdgeSoftness` 1.2 → 0.7.
  - Sweep: sizes 270/270, exact counts; ~70 % of nebulas on outer relays (Large 52/60), rest on the main relay; storms Small 285–400 m, Medium 430–600 m, Large 630–900 m.
- 2026-12-08 center nebula made rare (user: "too much in the center"):
  - Cause: main relay was one of 3 shuffled nebula targets on Small/Medium → ~1 in 3 maps had a center nebula.
  - Rule: nebulas go to outer relays. `PlanetMapProfileEntry.NebulaOnMainRelay` opts a planet in; there the first nebula covers the main relay on a `MAIN_RELAY_NEBULA_CHANCE` 0.25 roll (`HazardPlacer`). Plain-size maps (no planet) never.
  - Flagged (17 of 57, random among the 49 non-Orbital Ring planets; Orbital Ring has its storm on the center): Coruscant, Kamino, AbregadoRae, AlzocIII, Corellia, Fresia, Ilum, Kashyyyk, Kessel, Kuat, Mustafar, NalHutta, Ryloth, Taris, Wayland, Ralltiir, Lwhekk.
  - Sweep (planet profiles, 2–4 players, 3 seeds varied per planet/size/roster): 1539/1539 generate; flagged 110/459 (24 %) center nebula, others 0/1080. Edge: a sweep reusing the same 3 hazard seeds for every planet showed 0/459 — the roll is per seed, not per planet.
  - Tests: `Map` 144/144 passed (runner). `MapGeneration` (explicit, direct CLI `--include-explicit true`) 226/227: `OpenField_MatchesGeometryBaseline` hashes re-recorded (stale since `142130e3d`; Coruscant is flagged); `MainRelay_ToEveryAdditionalZone_HasBlockedStraightLine` drops Small (open-line decision 2026-12-06); new `Hazards_FlaggedPlanetCoversTheMainRelaySometimesNotAlways`.
- 2026-12-08 controlled random for the center nebula (user: independent 25 % rolls converge only over many games):
  - Decision: shuffle bag `CenterNebulaBag` (`BAG_SIZE` 4, `CENTER_CARDS` 1): draw without replacement, refill when empty → exactly 1 center per 4 battles on flagged planets, at most 6 battles apart. Avoid: per-generation `System.Random` roll (removed).
  - Flow: `SkirmishRouteUiController.StartGame` / `OnlineSkirmishLobbyUiController` (host) → `CenterNebulaPicker.Draw(planet)` → `SkirmishModel.CreateBattle(centerNebula)` → `MapSpec.CenterNebula` → `BattleMapLoader` → `MapLayoutGenerator.Generate(..., centerNebula)` → `HazardPlacer`. Unflagged planets never draw.
  - Persistence: `JsonCenterNebulaBagRepository` → `persistentDataPath/center_nebula_bag.json` (`ICenterNebulaBagStore` in Battle/Map; repo in Platform/Saves). Save failure → warning, battle continues.
  - Transport: `SkirmishSetupSave.centerNebula` (saves + online `BattleSetupSave` JSON); old saves load false. `OnlineMatchService.LOBBY_PROTOCOL_VERSION` 5 → 6.
  - Tests: new `CenterNebulaBagTests` (`Map`); `BattleSetupSaveTests.Skirmish_JsonRoundTrip_KeepsCenterNebula`; `Hazards_CenterNebulaFlagPutsTheNebulaOnTheMainRelay`; geometry hashes re-recorded (Coruscant lost the roll draw). Runs: `Map` 1107/1107, `Networking` 139/139, `Audio` 139/139, `DependencyDirectionTests` 4/4; `GameFlow` 267/268 and `Ui` 464/469 — failures unrelated (`BattleSaveServiceTests.Validator_AddsReadyAbilitiesToLegacySecutor`; `StationLevelComponentTests` Rebellion `HP03_IC_Lights` collider).
  - Known failure, not hazards: `MapArchetypeGenerationTests.TwinPass_SeparatesBoundarySlotsWhenContiguousTeamsCannotFitRelays` (Mandalore Small 4p) — grouped order now succeeds without the boundary swap; identical station x with Small `HazardCount` 0. Owner: station/relay placement.
- [ ] Move remaining `HazardType.IonStorm` branches (`HazardCloud`, `HazardEntryCue`, editor builders) onto data/material (from Shape Rework).
- [ ] Measure SDF bake time per map; target `< 20 ms` total on Large (from Shape Rework step 8).
- Decor ring frame time and 5-sheet overdraw → [[TODOs/Optimization/Battle_FPS_Recovery_Plan]].
- Tests on request (`Map`, `MapExhaustive`, clean full-suite comparison) and user review → [[TODOs/User_Acceptance_Queue]].

## Files (expected)

- New: `Assets/Scripts/Entities/Map/Hazards/` (`SpaceHazardData`, `HazardType`, `HazardSpot`, `IHazardSource`, `HazardZone`), `Assets/Scripts/Entities/Map/Generation/HazardPlacer.cs`, `Assets/Scripts/Services/Hazards/HazardService.cs`, `Assets/Art/Shaders/Vfx/SpaceHazard.shader`, tests in `Assets/Scripts/Tests/Editor/`.
- Touched: `CombatModifiers`, `HealthModel`, `HealthComponent`, `ShipAbilitySlot`, `ShipAbilityService`, 7 phased abilities, `ReinforcementSpawnRule`, `MapLayout`, `MapLayoutGenerator`, `MapLayoutView`, `MapSizeSettings`, `NavigationRouteJob`, `SkirmishServiceRegistrations`, minimap presenter, `ShipAbilityButtonUi`.

## TODO

- [ ] Later: map-wide hazard events (scheduler, save, HUD warning, announcer).

## Verification

- Fixed 2026-10-28 after user reported invisible map hazards: `BattleMapLoader` reconstructed the generated layout while filtering sites and discarded `Hazards`; reconstruction now preserves them. Prior generator and isolated preview tests missed this handoff; previous MVP completion claim was premature.
- Loader regression: 26/26 hazard EditMode tests passed, including real `LoadAsync` publication and spawned visual count after site filtering. Evidence: `Logs/SpaceHazards/loader-fix-tests.json`.
- Actual Play Mode battle: Medium, Republic/CIS, seed `73517`; four active areas at `(±2021.58, 0, ±433.09)` and `(±690.63, 0, ±2345.47)`. Both cloud types render in captures of the loaded scene; no new Console errors. Evidence: `Logs/SpaceHazards/loaded-map-hazard-*-{max,medium}-zoom.png`. Returned Editor to MainMenuScene after verification. User visual/gameplay acceptance remains open.

- 2026-10-28: implementation and saved Unity assets integrated; compilation succeeds. Presets: `Assets/Settings/Data/Models/Map/Hazards/`; map counts 2/4/6, independent RNG selects first type then alternates pairs.
- Full EditMode rerun: 2,386 total, 2,366 passed, 20 failed. `Logs/SpaceHazards/full-editmode-final.json`. Test bridge retained 1,325 individual results; nine listed failures concern balance values/class, Rothana height, squadron icon path, authored waves and radar range. Eleven failure details were not retained; do not claim a green full suite.
- Fixed full-suite integration findings: dependency cycle moved to `HazardEffectsPresenter`; both ship-card prefabs have status bindings; ability icon fixture and navigation-cache reflection fixture updated. Those listed failures pass in the rerun.
- Final hazard-focused rerun: **25/25 passed**. `Logs/SpaceHazards/hazard-tests-final.json`. Covers seeded generation/type variety, geometry, hull-height coverage, source overlaps/death/removal, reinforcement gating, ability cancellation/cooldowns/persistent fired effects, navigation detours and saved UI/visual bindings.
- Editor-only min/max/medium captures reviewed: `Logs/SpaceHazards/`; types distinguishable and ships/team colors readable. Outer-sheet opacity reduced to 0.015 to limit parallax.
- 2026-10-28 user review: hazards too small (240×160 on ±2000–4500 maps), same type on Small, ion visual edge ≈ 70–80% of gameplay ellipse + hull-radius padding. Shape decision superseded → [[Done/Features/Space_Hazards_Rework_Plan|Space Hazards Rework Plan]].
- Remaining: user in-game acceptance (effects, regen delay, fog/UI readability) and full-suite failures above. Step 8 optional full visuals and map-wide events deferred.
