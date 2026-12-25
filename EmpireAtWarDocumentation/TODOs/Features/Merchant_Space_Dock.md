---
category: Features
status: in-progress
created: 2026-12-22
tags:
  - capture-sites
  - map-generation
  - economy
  - enemy-ai
  - ships
  - import
---
# Merchant Space Dock

## Goal
- Neutral **Merchant Space Docks** on every Skirmish map (user, 2026-12-24): Small → 1 shared dock; Medium and Large two-sided battles → one dock near each side's station; free-for-all → 1 shared dock. Capture one → buy ships that no station sells.
- The dock can change owner any number of times. It can never be destroyed.
- Map generation puts it at a random place, far from every station.
- Import two pirate ships for it: Interceptor Frigate, IPV-1.
- Vanilla stats: [[TODOs/Features/Underworld_And_Black_Sun_Import - Research]] → `Neutral stations`, `Black Sun pirates`.

## Stock (user, 2026-12-22)
Price / build time / population / station level / limit, as in the faction assets today.

| Faction | Ship | Class | Values |
|---|---|---|---|
| All | Interceptor Frigate (new) | Frigate | 1,800 / 25 s / 3 / **L1** / limit not set |
| All | IPV-1 (new) | Corvette | 1,000 / 18 s / 3 / **L1** / limit not set |
| All | Mandalorian Keldabe (2026-12-24, [[AssetPipeline/Imports/AotR Capitals Import]]) | Capital | 11,000 / 58 s / 12 / **L4** / 3 |
| Empire | Allegiance | BattleCruiser | 15,000 / 85 s / 20 / L5 / 3 |
| Empire | Titan | BattleCruiser | 25,000 / 90 s / 30 / L5 / 1 |
| Republic | Rothana | Capital | 7,000 / 55 s / 10 / L5 / 3 |
| Rebellion | Bothan Assault Cruiser | HeavyCruiser | 4,000 / 35 s / 5 / L2 / 3 |
| Rebellion | MC50 | Cruiser | 3,000 / 30 s / 4 / L2 / 3 |
| Rebellion | Endurance | Capital | 7,000 / 65 s / 10 / L4 / 3 |
| Rebellion | CD-273 | Frigate | 2,200 / 25 s / 4 / L2 / 3 |
| Separatist | Lupus | Frigate | 3,000 / 25 s / 2 / L2 / 10 |
| Separatist | Diamond | Frigate | 2,500 / 28 s / 3 / L2 / 30 |
| Separatist | Patrol Frigate | Corvette | 1,500 / 15 s / 4 / L1 / 20 |
| Separatist | Bulwark Mk I (`Bulwark`) | Capital | 6,000 / 45 s / 8 / L3 / 10 |

- All 11 ships **leave the station shop in every mode**: Skirmish, Survival, Tutorial (user, 2026-12-22). The station sells the same ships everywhere. No dock in the battle → nobody can buy them.
- Only the station panel sells ships today (`SelectionType.Base` in `ProductionUi`). Defend platforms sell none → nothing to remove there.

### Bolt colors (user 2026-12-24)
- Fixed per ship, same for every buyer: IPV-1 and Interceptor Frigate green, Mandalorian Keldabe red with blue mass drivers.
- Torpedoes red: Interceptor Frigate, Bothan Assault Cruiser.
- Other dock ships keep the faction color.
- How it works: [[TODOs/Features/Underworld_And_Black_Sun_Import]] → `Bolt colors per unit`. Not checked in game.

## Skirmish Classic
- Classic bans BattleCruiser and Dreadnought → **Allegiance and Titan are both hidden** at the dock. In Classic the Empire dock sells only the two pirate ships.
- Rothana and all Rebellion and Separatist dock ships stay.
- No dock-specific code: `FactionRoster.Ships` is already filtered by `BattleRules`; the dock reads the same roster. Filter by `ShipData.ShipClass`, never by name.
- Ruleset plan: [[TODOs/Features/Skirmish_Classic_Ruleset]].

## Decision
- **Dock = a third capture-site kind** (`CaptureSiteKind.Dock = 3`; `1` is retired) that builds nothing.
  - Why: capture, fog, minimap, saves and online sync already work per site. A site with no facility has no health → not destroyable, always capturable.
  - Avoid: a station or `DefendPlatform` entity made immortal (needs health, targeting and AI exceptions).
- **Dock stock = a mark, not a second ship list.** Ships and prices stay in `FactionDefinition.Ships`; new `FactionDefinition.DockShips` (`ShipType[]`) lists those sold only at the dock.
  - Why: ~20 readers need every ship of a faction (prices, preload, shot pool, saves, tooltips, AI capacity count). They stay unchanged.
  - Avoid: a separate dock dictionary → every reader needs a merge; a missed one throws `KeyNotFoundException`.
- **Pirate ships go into all four faction assets** and their `DockShips`. The Tector already sits in two rosters; `FactionCatalog.GetShipFaction` resolves by owner.
  - Cost: the price is stored four times → one test asserts the four entries match.
- **Purchase = the existing production queue.** A finished ship goes to the reserve and deploys as today.
- **Only the dock's owner buys**, not allies.
- Diagram: `Logs/Diagrams/merchant_space_dock/merchant_space_dock.png` (source `.puml` beside it).

## Map Placement
### Measured 2026-12-22
Free-space scan on current layouts: 7 archetypes; Small 2/3/4, Medium 6, Large 8 players; seeds 7 and 19 (Large partly one seed). 100-unit grid (Large partly 200). No code changed.
- Small with 4 players is the tight case. No spot is 1,800 from every station on any archetype.
- Dock radius 150, distance 1,100, Small 4 players: at least 9 valid grid spots per layout (Open Field 9–10, Orbital Ring 28–45, others 68+).
- Dock radius 220, same maps: Open Field 0–2 spots, Orbital Ring 5–11 → too big.
- Medium at 1,400: 190+ spots. Large at 1,800: 400+ (200-unit grid; hazards counted only for Open Field and Islands).
- Asteroid fields ignored in the scan: they are generated later and clear around the dock.
- Equal distance for both teams is impossible on some layouts → a preference, not a rule.

### Rules
| Setting | Small | Medium | Large |
|---|---:|---:|---:|
| `DockStationDistance` (new, `MapSizeSettings`) | 1,100 | 1,400 | 1,800 |

- Solid radius 150 → model scale ≈ 0.7 (native 411 × 432 × 473).
- One dock per map until 2026-12-24; now → `Side Docks` below.
- Beside a lane, never on it: distance to the nearest lane = 510–910. That keeps the 720 minimum corridor open.
- Outside every relay circle; 150 clear of every site; `radius + 360` clear of the planet obstacle; outside hazards and reserved walls.
- Collect **all** valid spots on a 100-unit grid, then pick one at random. Avoid: random attempts → 9 spots on a Small map are easy to miss.
- First choice: spots where each team's nearest station is within 20 % of the other's. None → any valid spot.
- No valid spot → the layout attempt fails (`dock=` in the failure message), like free pads.

### Generator changes
- `MapNodeKind.DockSite`; `MapNode.HasPocket` excludes it.
- New `DockPlacer`, called after hazards and **before** `FreeSatellitePlacer` and asteroid fields.
  - Why: `HazardPlacer` avoids relays only; a dock placed earlier could end inside a hazard. Fields, pads and decorations then clear around the dock.
- Own random stream: `hazardSeed ^ SALT` (as `FreeSatellitePlacer`) → stations, relays, lanes and hazards stay the same for a seed. Free pads, fields and decorations can move.
- `FieldDensity`: clear the ground between dock and lane, or ships cannot reach the capture circle.
- `CreateSites`: append the dock **last** → old site indices keep their meaning.
- `MapFeatureRadii`: add the dock radius from its prefab.

## Side Docks (user, 2026-12-24, replaces `Several Docks`)
- User: "I don't like location of the dock - on middle and bigger maps let's spawn one near player or ally station and one near enemy station".
- User's choices: Medium and Large → 2 docks, one per side, just outside the base; free-for-all keeps 1 shared dock; Small unchanged (1 shared dock).

| Setting (`MapSizeSettings`) | Small | Medium | Large |
|---|---:|---:|---:|
| `DockCount` (`Range(1, 2)`) | 1 | 2 | 2 |
| `DockSideBand` | 600 (unused) | 600 | 600 |

### Rules (`DockPlacer.TryPlace`)
- Side docks when `min(DockLimit, DockCount) > 1` **and** the battle has exactly 2 teams.
- Side spot = valid dock spot with `own ≤ DockStationDistance + DockSideBand` (Medium 1,400–2,000, Large 1,800–2,400 from the side's nearest station) and `enemy ≥ own × SIDE_DISTANCE_RATIO` (1.5).
- Pair: a first-side spot counts only with a partner on the other side whose `own` and `enemy` distances are both within ×1.2 (`FAIR_DISTANCE_RATIO`); best match wins. One pair is drawn at random.
- No pair, 3+ teams, `DockCount` 1 or `DockLimit` 1 → one shared dock by the old rule (equal-distance spots preferred, else any; none → the attempt fails). `DockLimit` 1 draws nothing before the old single draw → one-dock saves rebuild their dock.
- Removed: `DockSpacing` and the extra middle docks of the morning (commit `adee040d0`).
- Dock order in `MapLayout.Sites`: first team's dock (team of the first station), then the other; both last.
- Gameplay: each side has a dock at its door → the dock stock is no longer a contested middle objective in two-sided battles. AI unchanged (wants every dock it does not own).
- `LOBBY_PROTOCOL_VERSION` 11 → 12. Saves made between `adee040d0` and this change on Medium or Large (a few hours, dev machine only) rebuild with other docks → not supported.

### Measured 2026-12-24 (`Tools/MapLayout/DockLayoutSweep.cs`, 7 archetypes, seeds 0/7/19)
| Size | Layouts | Failed | Two-sided: 2 side docks | Free-for-all: 1 shared dock |
|---|---:|---:|---:|---:|
| Small (2–4 players) | 105 | 0 | – (105 × 1 dock) | – |
| Medium (2–6) | 189 | 0 | 105 of 105 | 84 of 84 |
| Large (2–8) | 273 | 0 | 147 of 147 | 126 of 126 |

- 0 placement problems; 0 layouts whose stations differ from the one-dock map (no extra layout attempts).
- Side docks: own station 1,401–2,000 (Medium), 1,801–2,400 (Large); nearest enemy station ≥ 3,091 (Medium), ≥ 4,913 (Large); the two docks ≥ 1,487 (Medium), ≥ 2,707 (Large) apart. Closest pairs are team maps with neighbouring enemy bases.
- Status: compile 0 errors. `DockPlacerTests` (4 tests rewritten) and `MapArchetypeGenerationTests` changed: **not run**. Not played.

## Several Docks (user, 2026-12-24, morning; superseded the same day)
- Request: 2 docks in the middle, 3–4 on Large; the extra docks optional, not required.
- User's choices: Small 1, Medium 2, Large 4; fewer when no room. No setup-screen setting.

| Setting (`MapSizeSettings`) | Small | Medium | Large |
|---|---:|---:|---:|
| `DockCount` (target) | 1 | 2 | 4 |
| `DockSpacing` (center to center) | 1,000 (unused) | 1,400 | 1,400 |

### Rules
- Dock 1: as before → any valid spot, equal-distance spots preferred; none → the layout attempt fails.
- Dock 2+: only a spot where every team's nearest station is within ×1.2 (`FAIR_DISTANCE_RATIO`) **and** ≥ `DockSpacing` from every dock. None left → the map keeps fewer docks. Never fails the layout.
- One spot scan and one random stream (`hazardSeed ^ SALT`) for all docks; the first draw is the old single draw.
- Each dock: own `PointId`, own line to its lane for the field builder. All docks come last in `MapLayout.Sites`.
- Owning any one dock unlocks the whole stock (`IDockAccess.OwnsDock`, unchanged) → with 2 docks both sides can hold one.
- AI unchanged: every capturable dock gets the dock bonus; `IsDockNeeded` ends with the first own dock, the others keep the base bonus (denial).

### Saves and online
- `MapSpec.HasDock` → `MapSpec.DockLimit` (`int`): 0 = no dock, 1 = one dock, `MapSpec.NO_DOCK_LIMIT` = the map size decides (every new battle).
- `SkirmishSetupSave.dockLimit` (new); `hasDock` stays as a read-only field of older saves. `Rebuild`: `dockLimit > 0 ? dockLimit : hasDock ? 1 : 0` → saves from before the dock rebuild without one, saves from 2026-12-22/23 with exactly one.
- `BattleSaveValidator.ValidateMapCounts`: site count may be `base + 1` … `base + min(DockLimit, DockCount)`, because only dock 1 is guaranteed.
- `LOBBY_PROTOCOL_VERSION` 10 → 11 (new setup field, new layout from the same seed).

### Measured 2026-12-24 (`Tools/MapLayout/DockLayoutSweep.cs`, 7 archetypes, seeds 0/7/19, teams and free-for-all)
| Size | Layouts | Failed | 1 dock | 2 | 3 | 4 |
|---|---:|---:|---:|---:|---:|---:|
| Small (2–4 players) | 105 | 0 | 105 | – | – | – |
| Medium (2–6) | 189 | 0 | 109 | 80 | – | – |
| Large (2–8) | 273 | 0 | 140 | 33 | 29 | 71 |

- 0 placement problems; 0 layouts whose stations differ from the one-dock map → no extra dock sent the generator to another attempt (free pads still fit).
- **Free-for-all always ends with 1 dock:** with 3+ sides only the map center is equally far from all, and the main relay sits there. Almost every 1-dock Medium and Large map is a free-for-all one.
- Team maps with 1 dock: Twin Pass Medium duels (0 of 3 got a second), some Dense Field, Islands and Nebula 4- and 6-player maps.
- Gap trials: Medium 1,000 vs 1,400 → 82 vs 80 maps with 2 docks. Large (2–4 players, 105 layouts) 1,800 vs 1,400 → 21 vs 30 maps with 4 docks.
- Sweep tool: `Sweep(size, fromPlayers, toPlayers)`, `Trial(size, count, spacing, from, to)` on a settings copy; reports in `Logs/DockLayoutSweep/`. Large for all rosters exceeds the 590 s command limit → 2 player counts per run.

### Status
- Done 2026-12-24. Compile 0 errors. Tests changed or added in `DockPlacerTests`, `MapArchetypeGenerationTests`, `BattleSaveServiceTests`, `BattleSetupSaveTests`: **not run**. Not played.
- Not measured: a one-dock save rebuilding the same dock (`DockLimit` 1) is checked by code reading and one new test only, not against the old build.
- Settled (user, 2026-12-24): free-for-all maps keep 1 dock. No other fairness rule.

## Capture
- Proposed: radius 600, 10 s (Satellite: 500, 6 s). 600 lets ships capture from the lane edge.
- `CaptureSiteData`: Dock settings + an empty facility list.
- `CaptureSitesSystem.cs:108` takes `GetAllowedFacilities(kind)[0]` → throws for the dock. Add `SiteFacilityType.None = 8` (append; ints are saved).
- `CaptureSiteModel.CanStartConstruction` → false without facilities.
- `BattleMapBuilder`: `dockSitePrefab` + kind switch (`:97-104`).
- Navigation obstacle through `RockObstacles` on the site prefab.
- New `IDockAccess` (`Battle/Economy` owns it, `CaptureSitesSystem` implements it): `OwnsDock(PlayerId)`. Battles without capture sites register one that always answers false.

## Buying
- `ProductionService.TryPurchaseUnit` rejects a dock ship unless `OwnsDock(owner)`. The host checks it online.
- Station levels (user, 2026-12-22): the 11 moved ships **keep their level** (Titan and Allegiance still need level 5). Both pirate ships unlock at **level 1** → a dock captured early sells something at once, for every faction and in Classic.
- Dock lost while a ship is building → the paid ship still finishes. Queued ones too.
- All own bases destroyed → no new purchases, as today (`CanProduce`).
- **Battles without a dock** (Survival, Tutorial) → same rule, no exception: dock ships and pirate ships are not for sale.
  - Battle Simulator: its fleet picker is not a shop → it keeps every ship.
  - Survival attack waves are spawned, not bought → they keep the moved ships.

## UI
Read `UI_UX_GUIDELINES` and `UI_CODE_BUILD_GUIDE` first.
- New `DockShopUi` + `DockShopUiController` (`Ui/Hud/Economy`): click your own dock → ship cards. Reuse the station's card prefab, tooltips and queue bar.
- `CaptureSiteBuildSelection.IsSelectable` needs `CanPlayerBuild` → also allow an owned dock. `CaptureSiteBuildUiController` ignores the dock kind.
- `ProductionUi`: always skip dock ships.
- `EconomyNotifier.AddUnlocks`, `EconomyAnnouncer`: do not announce dock ships on a station level-up unless the player owns the dock.
- Minimap mark, status icon and tooltip: today `Kind == Satellite ? … : mining` → add the dock case (`CaptureSiteMiniMapMarks.cs:60`, `CaptureSiteTooltipSource.cs:44`, `MapPreviewRaster.cs:47`).

## Enemy AI
Read [[Rules/ENEMY_AI_CHANGE_RULES]] first.
- **Decision (user, 2026-12-22): the AI adapts to missing ships itself.** No per-faction regrade, no Separatist special case. `FleetJobs` assets keep their entries.

### Adapting to missing ships
- One change carries it: a dock ship counts as **locked** while the AI does not own the dock.
  - `EnemyPurchaseRules.IsAvailable(FactionData)` → `IsAvailable(unit, data)`; the compiler then finds every caller, `IFleetUnitStatus.IsUnlocked` included. Direct level checks to change: `EnemyProductionService.cs:349/402`, `EnemyShipPicker.cs:604-708`.
- `EnemyFleetPlanModel` already does the rest (read 2026-12-22, not run):
  - A job with no unlocked regular ship opens its last-resort ships (`IsLastResortOpen`).
  - A job with nothing to buy leaves the wave (`Evaluate`) → the money goes to the other jobs; the plan never waits for it.
- Dock captured → its ships unlock, last resort closes. Dock lost → back. A kept savings pick for a dock ship is released, because it can no longer be ordered.

| Separatist job without the dock | Level 2 | Level 3 | Level 4–5 |
|---|---|---|---|
| Artillery | none → skipped | none → skipped | Providence, Invincible (last resort; Classic: Providence) |
| Anchor | none → skipped | Recusant (last resort) | Bulwark II, then Invincible, Recusant Dreadnought |
| Screen | C-9979 | C-9979 | C-9979 |

- Other factions keep at least one regular ship per job: Empire Anchor → Tector; Rebellion Capital Carrier → MC80 Justice, Light Carrier → Nebulon-B, Screen → Corellian Corvette; Republic Anchor → Tector, Imperator, Secutor.
- Separatist level 1 has only C-9979 (still a corvette, so the opening rule works) → check the opening of both the AI and the player.

### Pirate ships at level 1
- `EnemyPurchaseRules.IsShipClassAllowed` lets a level 1 AI buy corvettes only → it could buy the IPV-1 but never the Interceptor Frigate. Allow ships of an owned dock too.
- The opening limit of 2 level 1 corvettes (`EnemyShipPicker.MAX_LEVEL1_CORVETTES`) counts the IPV-1 as well → keep.
- Both need entries in all four `FleetJobs` assets, or the fleet plan never picks them from level 2 on. Proposed: Interceptor Frigate → Line, Cheap; IPV-1 → Screen, Cheap (only if its role targets strikecraft; `FleetJobsDataTests` checks that).

### Going for the dock
- `EnemySiteObjectives` already offers any non-satellite site to the fleet. Add a dock priority bonus.
- Adaptive part: a bigger bonus while a fleet job has no regular ship and the dock sells one for it (Separatist artillery → Lupus). The economy reports the fact through `IEnemyEconomyObserver`; the objective code reads it.
- Hold the bonus with a timer, so targets do not flip each cycle (rule 8).
- Telemetry: dock captured, dock lost, dock ship bought, job without a regular ship.

## Saves and Online
- `CaptureSitesReplicatedState` and `CaptureSitesSaveSource` work by index → no new message.
- `LOBBY_PROTOCOL_VERSION` 8 → 9 (new layout from the same seed, new purchase rule). Players on the old and new version cannot play together; that stays.

### Old Skirmish saves (optional, recommended)
- Problem: the map is rebuilt from its seed. A dock adds one site and moves free pads and asteroid fields → the site count check rejects the save.
- Fix: **an old save rebuilds its map without a dock.**
  1. New bool `SkirmishSetupSave.hasDock`. Missing in old JSON → `false` (same trick as `ruleset`).
  2. `MapSpec.HasDock`; `SkirmishPreset.Create` takes it as a required parameter. New battles pass `true`.
  3. `MapLayoutGenerator` skips `DockPlacer` when `false`. The dock has its own random stream → the old layout comes back identical.
  4. `BattleSaveValidator.ValidateMapCounts` expects +1 site only when `HasDock`.
- Result: the old battle continues on its old map. No dock there → the 11 moved ships cannot be bought in it. Ships already owned, in reserve or in the queue stay.
- No save version bump, no migration code.
- **Must ship in the same build as Phase 1.** Added later, it cannot tell a dock save from an old one.
- Skipped → old Skirmish saves are rejected with a site-count error (accepted once before, 2026-11-21).
- Test: old JSON without the field rebuilds `HasDock = false`; a layout without a dock keeps today's fingerprint; both kinds of save pass the validator.
- Survival saves have no dock and are not affected.

## Pirate Ships (proposed values)
- **Interceptor Frigate** `NV_PIRATE_FRIGATE.ALO` (2,939 triangles): hull 3,200, shields 700, speed 45. 2× `DualHeavyTurboLaser`, 1× `MediumProtonTorpedo` → 142 damage/s. Peers: Carrack 173 (1,600), CD-273 227 (2,200).
- **IPV-1** `NV_IPV1.ALO` (610 triangles): hull 1,000, shields 500, speed 50. 7× `Laser` → 63 damage/s, same as CR70 (1,250).
- Both: ability `BoostWeaponPower`. No hangars → no `HangarComponent`. Every hardpoint, engines included, is a health unit.
- Damage excludes accuracy, armor and `WeaponDamageMultiplier`.

## Steps
One behaviour change per commit. Tests run only when the user asks.
- [x] **Phase 0** — user answered the open questions (2026-12-22).
- [x] **Phase 1 — Dock on the map.** Prefab from `ConstructionPod`, site kind, `DockPlacer`, capture, minimap, tooltip, save count, protocol 9. No shop.
  - Done 2026-12-22, commit `309b826ef` (+ `d52a9fe2a`). Old saves load (`hasDock`) built in the same commit. Compile 0 errors; tests written, **not run**.
  - Sweep by Editor script `Tools/MapLayout/DockLayoutSweep.cs` (not the test runner): 567 layouts, seeds 0/7/19, 0 failures; extra Small 4-player × 25 seeds: 350 layouts, 0 failures. `HasDock = false`: 105 layouts hash-equal to before.
  - Deviations: model scale 0.635 (0.7 gave hull radius 165); extra rule: no reserved or structural wall between dock and lane; dock-to-lane passed to the field builder as an extra lane (`FieldDensity` unchanged); `MarkType.MerchantDock = 19`; `EnemyPatrolPointKind.Dock`.
  - Tightest: Open Field, Small, 4 players → down to 1 valid spot. Twin Pass, Small, 4 players → never an equal-distance spot (0 of 56).
  - Found, not fixed: `OpenField_MatchesGeometryBaseline` mismatches on 6 of 9 seeds already at `HEAD` before the dock; online client posts "… destroyed" when a mine or satellite site is neutralized (`ReplayHostChange`).
  - TODO: `Architecture/Map_Generation` needs the dock (placement order, +1 site, `dock=` failure text).
  - Verify: layout sweep of 7 archetypes × every size and player count × seeds 0, 7, 19 with 0 failures. `Map`, `Capture`, `GameFlow`, `Networking`, `Navigation`; `MapGeneration` (explicit). Fingerprints: unchanged without a dock (if `hasDock` is built), new ones with it.
- [x] **Phase 2 — Shop.** `DockShips`, `IDockAccess`, `DockShopUi`. The station still sells everything until Phase 4.
  - Done 2026-12-23, commit `86875aabf`. Compile 0 errors; tests written, **not run**; shop not used in a battle yet.
  - Built: `FactionDefinition.DockShips` + `FactionRoster.IsDockShip`; `IDockAccess` (`CaptureSitesSystem`, `NoDockAccess` for battles without capture sites); `DockShopUi` + `DockShopUiController` + `IDockShopPresenter` (contextual slot, station card prefab, shared queue bar); prefab builder `Tools/DockShop/DockShopUiBuilder.cs`; preview `Logs/DockShop/dock-shop.png`.
  - Purchase path: card → `DockShopUiController.TryPurchaseShip` → `ProductionUiController.TryPurchaseUnit` → `PurchaseUnitCommand` → `ProductionService.TryPurchaseUnit`. Host checks base, queue, limits, money; **not** dock ownership (Phase 4) and not station level (level is a UI rule only, as before).
  - Choices: locked ships show dimmed (station hides them); cards at their limit stay, disabled; own dock clickable without vision; empty text for a faction with no dock ships (Classic Empire until Phase 5).
  - Fixed on the way: `dockShips` null on a faction asset without the field (Underworld) crashed `DockShopUiController.Initialize` in a battle → field defaults to an empty array.
  - Risk: one card row widens with the card count; previewed up to 4, Phase 5 gives 6. A press outside the panel closes the shop, the queue bar included.
  - Verify: `Economy`, `Ui`, `Composition`, `-TestName DependencyDirectionTests`.
- [ ] **Phase 3 — AI.** Dock ships locked without the dock; dock bonus, bigger for a missing role. Two commits.
  - [x] Part A done 2026-12-23, commit `b536e8c3d`: `EnemyUnitUnlocks.IsUnlocked(unit, data)` = level reached and (not a dock ship or `OwnsDock`); `EnemyPurchaseRules.IsAvailable(unit, data)` delegates; structures and research use `IsLevelReached`. Kept savings pick released at the start of `EnemyFleetPlanPicker.Evaluate`. Telemetry `jobWithoutRegularShip` (`job;regular;standIn;level`). Compile 0 errors; tests written, **not run**; no battle run.
  - `EnemyFleetPlanModel` confirmed by reading: last resort opens for a job with no unlocked regular ship; a job with nothing to buy leaves the wave. Agent's throwaway Editor run on shipped data (every faction, L2–5, Standard/Classic, with/without dock, 40 buys each): always a ship, never a locked unit.
  - **Plan claim false:** without the dock the Rebellion has **no Line ship at level 2** (every L2 Line ship is a dock ship); it still buys Nebulon-B, MC30c, Corellian Corvette; from L3 Assault Frigate, Dauntless, MC80 Freedom. Separatist table confirmed (Anchor L2: none; with the dock only Diamond as last resort).
  - Left on a plain level check on purpose: `EnemyFactionModel.IsAssaultCapital`, `EnemyShipLandingPicker` (they classify owned ships too).
  - [x] Part B done 2026-12-23, commit `7b195c4a8`: `EnemyDockPriority` + `EnemyDockSettings` (`Assets/Settings/Data/AI/EnemyDockSettings.asset`: `priorityBonus` 300 = a free mine, `neededPriorityBonus` 900, `neededHoldSeconds` 60); `IEnemyEconomyObserver.IsDockNeeded` set in `EnemyFleetPlanPicker.Evaluate`; no bonus for an own or allied dock. Telemetry kind `dock`: `captured`, `lost`, `bought`, `priority`; `jobWithoutRegularShip` gains `dockSells`. Compile 0 errors; tests written, **not run**.
  - Bigger bonus applies (shipped data, no dock owned): Separatist Artillery L2/4/5, Separatist Anchor + Artillery L3, Rebellion Line L2; Empire, Republic, Underworld never.
  - Own dock under attack → existing site defense (threat 6 s after last contact), no bonus.
  - Open: `battle_gates.py` before/after (AI rule 9) **not run**; whether 300/900 draws fleets needs a battle log (`dock`, `captureSwitch`, `zoneEval`). Base bonus is unconditional (AI wants the dock even with nothing to buy). Wings get no dock bonus.
  - Verify: `EnemyAi`; `battle_gates.py` before and after. New test: every faction × level 2–5 × Standard and Classic × with and without the dock → the fleet plan returns a ship it can buy.
- [x] **Phase 4 — Move the 11 ships** out of the station shop, all modes: purchase rule in `ProductionService`, `ProductionUi` skips them, unlock messages. After Phase 3, or the AI keeps planning with ships it cannot buy.
  - Done 2026-12-23, commit `02f0f66d4`. Compile 0 errors; tests written, **not run**; not played.
  - Rule: `ProductionService.IsForSale(ShipType)` = not a dock ship or `OwnsDock(owner)`; checked in `TryPurchaseUnit` before money is taken, on the host. Rejection is silent, like queue-full and no-money. `BuildUnit` untouched → paid ships finish.
  - Not through the rule, on purpose: save restore (`ProductionModel.RestoreQueue`, AI `RestorePendingBuild`), client's replicated queue, cheats that grant or spawn. **AI purchases** (`EnemyProductionService.Purchase`, separate queue) are gated only by `EnemyUnitUnlocks` in the pickers.
  - `ProductionUi.Initialize` skips dock ships; `EconomyNotifier` and `EconomyAnnouncer` name a dock ship on a level-up only for the dock owner. Capturing the dock announces no unlocks.
  - Tutorial: no step needs a dock ship; its enemy groups still spawn Patrol Frigates (granted, not bought). Survival waves and the Simulator picker read `FactionDefinition.Ships` → keep the moved ships. No existing test had to change its ship.
  - Verify: `Economy`, `EnemyAi`, `Audio`, `GameFlow` (Survival); Classic roster hides Allegiance and Titan at the dock. Tests that buy a moved ship from the station change their ship.
- [ ] **Phase 5 — Pirate ships.** Import, data (level 1), four faction assets, AI jobs and the level 1 AI rule, Survival wave filter, icons, wrecks, sounds.
  - Import done 2026-12-22, commit `97a713974` (new files only): `ShipType.InterceptorFrigate = 500`, `IPV1 = 501` (400–404 belong to the Underworld import). Registry lines (`ShipType.cs`, `ShipsData`, `AssetMappingData`, `ReinforcementData`, `ShipUiData`, `TooltipIconData`, `ShipSfxData`, Addressables `View`/`Data`/`SharedIcons`) are in the working tree, **uncommitted**, mixed with Underworld entries.
  - Interceptor Frigate: 5 hardpoints (torpedo, 2 turbolasers, engines, shield generator), length 58, donor CD-273, sounds Nebulon-B. IPV-1: 9 hardpoints (7 lasers, engines, shield generator), length 13.9, donor CR70, sounds Corellian Corvette. Tooling: `Tools/Blender/InterceptorFrigate/`, `Tools/Blender/IPV1/`.
  - Open for the user: IPV-1 hull has no team color (grey albedo, no mask); both ships use Rebel voice rows; frigate hull is dark (no AO map, 1 light); frigate girders use URP Lit cutout.
  - Registry lines committed by the Underworld session (`1e14f4e26`, `a4c05496e`) and by `68dd3fff1` (Addressables `View`, `CorvetteLoadoutTests`).
  - **Integration done 2026-12-23, commit `07ff4bbfe`.** Compile 0 errors; tests written, **not run**; not played. Phase 5 stays open until the tests run.
  - Rosters (four factions, identical; script `Tools/DockShop/PirateShipRosters.cs`): Interceptor Frigate 1,800 / 25 s / pop 3 / L1 / **limit 10**; IPV-1 1,000 / 18 s / pop 3 / L1 / **limit 10** (proposal: Raider, CR90, CR70, Carrack, Wavecrest and Lupus use 10; `MaxCount` has no "no limit" value). Both in every `DockShips`. Underworld roster not touched → its dock shop is empty.
  - Caliber: frigate turbolasers → 2× `MediumQuadTurbolaser` (user's choice on the Interceptor IV; no test exception). Radar 1,012.5 → 900. **Damage/s 142.2 → 110.2** (plan target 142; Carrack 173 at 1,600; Interceptor IV 133 at 2,400). Rebuild entry `InterceptorFrigateBuilder.ApplyArmament`.
  - **User values 2026-12-23, commit `8e9ab33d1`:** frigate hull 6,000, shields 3,000, `WeaponDamageMultiplier` 2 → 220 damage/s effective (base 110), 9,000 hull + shields at 1,800 (Nebulon-B 363 / 11,700 at 2,200; Acclamator 210 / 12,000 at 2,500). Role `Fragile` → `Brawler`; Carrack flags restored (`Fragile, Fast, AntiStrikecraft`). Rebuild entry `InterceptorFrigateBuilder.ApplyStats`. `ShipRoleRules.TotalDamage` ignores the multiplier (all ships). IPV-1 shown to the user, unchanged.
  - **Underworld dock stock (user 2026-12-23), commit `33f8b5cd0`:** both pirate ships in `UnderworldFaction.asset` (`Ships` + `dockShips`, same values) and `UnderworldFleetJobs` (Line/Cheap, Screen/Cheap). Cause of "no access" was data only; no code blocker found by reading. No role flag changed; Underworld AI never gets `IsDockNeeded`. Roster test reads every catalog faction. Lobby protocol not bumped (10 already covers the fifth faction; rosters differ from an older protocol 10 build).
  - **AO maps (user 2026-12-23), commit `0597c4d40`:** `InterceptorFrigate_Hull_AO.png`, `IPV1_Hull_AO.png` on live and wreck hull materials, `_OcclusionUV` 1, strength 0.65, 2 entries appended to `ShipAoUv2Layout.json`; tool `Tools/ShipAo/BakeShipAo.cs`. Effect faint (ambient only), as on Interceptor IV. Trap recorded in [[AssetPipeline/Guides/SHIP_AO_BAKE]]: reimport every listed model after a layout change.
  - Roles (before the user values): frigate `Fragile, Ordnance`; IPV-1 `Balanced, AntiStrikecraft`. Class medians moved → applied for `ShipRoleValidationTests`: Raider loses `Dps`, Carrack `Fragile` → `Balanced`. Not applied (proposals only): Raider/Tartan/Carrack/Wavecrest `Dps`/`AntiCapital`, Diamond and Wavecrest `Brawler`, Interceptor IV `Balanced`.
  - AI: `FleetJobs` ×4: frigate → `Line`, `Cheap`; IPV-1 → `Screen`, `Cheap`. `IsShipClassAllowed` also accepts `EnemyUnitUnlocks.IsSoldAtOwnDock` at level 1. **Change to Phase 3 table:** Empire has no regular `Line` ship at L2 and the dock now sells one → `IsDockNeeded` and the 900 bonus apply to the Empire at L2.
  - Survival: `SurvivalWaveComposer` drops a ship that sits in `DockShips` of more than one faction (wave ships and the largest-roster count); the 11 moved ships stay.
  - Multi-roster: `GetShipFaction` resolves per owner; `UnitCombatProfileCatalog`, `UnitSheetCatalog` and `GetShipFactionData` users take the first catalog faction (Republic) → harmless while the four entries match (test added).
  - Dock shop with 6 cards fits one row (x 374–1043 of 1920); preview `Logs/DockShop/dock-shop.png`.
  - Verify: `Ships`, `Balance`, `Economy`, `EnemyAi`, `GameFlow`, `Composition`.
- [ ] **Phase 6 — In-game check by the user:** each map size, Standard and Classic, online.

## Open After Implementation (2026-12-23)
- **Tests not run** for any phase, the several-docks change of 2026-12-24 included. Suggested: `Map`, `Capture`, `GameFlow`, `Networking`, `Navigation`, `Economy`, `Ui`, `Composition`, `EnemyAi`, `Audio`, `BattleInput`, `Ships`, `Balance`, `Combat`, `Core`; `-TestName DependencyDirectionTests`; `MapGeneration` (explicit). AI rule 9: `battle_gates.py` before/after not run.
- User decisions:
  - ~~Interceptor Frigate at 110 damage/s for 1,800~~ → settled 2026-12-23: hull 6,000, shields 3,000, damage ×2, price unchanged.
  - User 2026-12-23 (Underworld session): Interceptor Frigate population 3 → 4 in all five rosters (`UnitCapacity` of the `ships` row is the only store; constant in `PirateShipRosters.cs` updated) and +2 `PointDefense` at `ShipUnits` 5 / 6, local (∓5, 3.5, -16) → 7 hardpoints, 142 × 2 = 284 damage/s (64 of it point defense). Added through `InterceptorFrigateBuilder.ApplyArmament` (keeps GUIDs).
  - Purchase limit 10 for both pirate ships?
  - ~~Underworld dock shop empty~~ → settled 2026-12-23: Underworld sells both pirate ships.
  - IPV-1 hull has no team color (grey albedo, no mask) → painted side circle as on the Viscount?
  - Both pirate ships speak with Rebel voice rows (Nebulon-B, Corellian Corvette).
  - Role-flag proposals on class mates (see Phase 5), or leave neutral ships out of class medians (would undo the Raider and Carrack changes).
  - Empire AI at L2 now takes the 900 dock bonus.
- Known gaps: capturing the dock announces no unlocks; AI purchases are gated by `EnemyUnitUnlocks` only, not by `ProductionService.IsForSale`; Twin Pass Small 4 players never has an equal-distance dock spot; frigate hull dark (no AO map), girders on URP Lit cutout.
- Unrelated findings: `OpenField_MatchesGeometryBaseline` mismatches at `HEAD` before the dock (agent report, not re-checked); `BattleBindingTests` expects 4 factions, the catalog has 5; online client posts "… destroyed" on a neutralized mine or satellite site; `TEST_INVENTORY.md` lacks `FactionRosterTests` and `ResearchLineTrimTests`.
- No reusable guidance extracted yet beyond this note; `Architecture/Map_Generation` updated with the dock.

## Settled Questions (user, 2026-12-22)
- Classic: the Empire gets no extra ship at the dock; it sells only the two pirate ships there.
- Dock lost → ships already paid for, queued ones included, still finish.
- The dock does not sell the Pirate Assault Fighter or the Z-95.
- Pirate ships stay out of Survival attack waves.
- No open questions. Purchase limits of the two pirate ships are set in Phase 5 with the balance pass.

## Edge Cases
- Survival: the player loses the 11 ships with no replacement (Separatists: Patrol Frigate at level 1, Lupus and Diamond at level 2, Bulwark Mk I at level 3) → watch the difficulty.
- Queued dock ship in a loaded save → finishes. `FactionRoster.Ships` still lists it, so the request rebuilds.
- Dock owner leaves an online match → AI takeover keeps ownership (same save path as other sites).
- Two enemy fleets inside the circle → capture stalls, as on other sites.
- The dock blocks weapons, ships or neither → decide with the collider; obstacle for movement only by default.
- `EnemySiteConstructionController`, `EnemyDefenseSnapshotBuilder`, `EnemyPatrolService`, `HintTargets` compare with `Mining` or `Satellite` → check that "not Mining" does not mean Satellite.
- `SurvivalWaveComposer` builds waves from every faction ship by station level → level 1 pirate ships would join every Survival attack from wave 1. Filter them out in Phase 5 (decided).
- Dock girders are transparent and double-sided → check draw cost and sorting.
- A site shows nothing until first seen (fog) → the player must scout the dock.

## Files
- Model: `Assets/Prefabs/Models/SpaceStations/ConstructionPod.prefab` (4,508 triangles, in the project since 2026-11-13, unused). Notes: `Tools/Blender/ConstructionPod/README.md`.
- Map: `Assets/Scripts/Battle/Map/Generation/` (`MapLayoutGenerator`, `FreeSatellitePlacer`, `FieldDensity`, `MapSizeSettings`); [[Architecture/Map_Generation]].
- Sites: `Assets/Scripts/Battle/Map/CaptureSites/`; `Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset`.
- Economy: `Battle/Economy/Factions/FactionDefinition.cs`, `FactionRoster.cs`; `Battle/Economy/Production/ProductionService.cs`.
- Guides: [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]], [[AssetPipeline/Guides/ADDRESSABLES_BUNDLE_GUIDE]].
