---
category: Refactoring
status: in-progress
created: 2026-10-05
tags:
  - factions
  - data
  - scalability
---
# Faction Scalability

## Goal
- Adding a faction = 1 `FactionDefinition` asset + `FactionCatalog` entry. No enum edits.
- Adding a unit = 1 `ShipDefinition`/`SquadronDefinition` asset + faction list entry.
- Prepares 2 new factions.

## Problems (verified 2026-10-05)
- `FactionsData.asset` (1120 lines) mixes per-faction ships/squadrons/research with global mining, defend platforms, super weapons, station levels.
- `ShipType` (81 values) / `SquadronType` (41 values, blocks 0/100/200/300 per faction) list all units of all factions (2026-12-04). Both in `Battle/Entities/Shared`; `FactionType` (4) in `Battle/Players`. One ship → ~7 edits: enum, `FactionsData`, `ShipsData`, `ShipUiData`, `ReinforcementData`, `<Name>ShipView` address, `ShipIconGenerator`.
- Drift (2026-10-05) out of date: `StealthCorvette` now has `StealthCorvetteShipData` + wreck data; no `StarDestroyer1/2` members exist. Re-check buyability before Phase 2.
- `FactionType` keys `MusicAudioData`, `ShipSfxData.voices`, `SpaceStationData.wrecks/hangarBays`, `MapGenerationSettings.stationRadii`, `<Faction>SpaceStationView` address.
- `FleetCommandService` (the Resolute fleet-command aura) was unregistered 2026-11-15 and deleted in W1 (commit `f611ca0a8`). No aura exists in game; `CombatModifiers.SetFleetCommand` + 6 `FLEET_COMMAND_*` constants remain, test-only (kept by user). Per-player limit = `FactionData.MaxCount`.

## Decision
- Unit identity = `UnitDefinition` SO (`ShipDefinition`, `SquadronDefinition`). Why: one asset per unit, no enum. Avoid: string ids + registry (runtime typos).
- Faction identity = `FactionDefinition` SO listed in `FactionCatalog`.
- Mining / defend platform / super weapon = shared catalogs; faction lists buildable entries.
- Station levels = shared `StationLevelData`.
- Resolute → definition flags `uniquePerPlayer`, `fleetCommander`. Note 2026-12-04: `fleetCommander` has no consumer since the aura was deleted (W1); drop it unless the aura returns (user decision pending).

## Steps
- [x] Phase 1 — decompose `FactionsData` into `FactionDefinition` + shared catalogs + `StationLevelData` (enums kept). Code + data done 2026-10-05; skirmish playtest pending.
- [ ] Phase 2 — unit definitions replace `ShipType`/`SquadronType`; delete `ShipsData`, `ShipUiData` icon maps, `ReinforcementData` unit maps.
- [ ] Phase 3 — `FactionDefinition` replaces `FactionType` (slots, dropdown, station, map radius, music, voices, names).
- [ ] Phase 4 — editor tooling (`ShipIconGenerator`, `SquadronViewPrefabBuilder`) + `Tools/Validate Faction Content`.
- [ ] Phase 5 — tests updated to compile (run only on request).
- Phases 2–3 are the first step of [[TODOs/Refactoring/RTS_Core_SDK]] (games add content to a shared package); extra scope kept there (stable ids, addresses, faction-keyed tables) → [[Review/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data]].
- Economy refactor waves C, D (plan 13) run with Phase 2, Phase 3. Refactor note: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves]] → `Blocked by other plans`.

## Files
- `Assets/Settings/Data/Factions/<Faction>/` — faction + unit definitions.
- `Assets/Settings/Data/Factions/Shared/` — catalogs, `StationLevelData`.

## Progress
### Phase 1 (2026-10-05)
- New: `FactionDefinition` (temp `factionType` field until Phase 3), `FactionCatalog`, `StationLevelData`, `MiningFacilityCatalog`, `DefendPlatformCatalog`, `SuperWeaponCatalog`, `FactionRoster` (per-player, pure C#).
- Assets: `Assets/Settings/Data/Factions/{Republic,Separatist}/<Faction>Faction.asset`, `Assets/Settings/Data/Factions/Shared/*.asset`. Addressable (Model group), address = type name.
- `FactionRoster` registered per player in `HumanPlayerScope` / `AiPlayerScope` (`Composition/Scopes/Players/`) via `FactionCatalog.Get(slot.Faction)`.
- Cross-faction lookups (`HeroUiController` in `Ui/Hud/Economy`, `ShipUiController` in `Ui/Hud/ShipSelection`, tooltips, cheats) → `FactionCatalog` (removed in Phase 2).
- Every faction currently lists all mining/platform/super weapon types → behaviour unchanged.
- Deleted `FactionsData.cs`/`.asset`, its Addressable entry, `AssetMappingData` key.
- Migration copied values by reflection (lossless); spot check: Venator 5800, level-2 cost 2000, Republic 10 ships/6 squadrons/5 research, Separatist 9/3/5.
- Unity recompile: 0 errors. Tests updated, not run.
- Not changed: `SuperWeaponUiController` (renamed W3) / `CheatView` still loop all `SuperWeaponType` (render-only; prefab has one button per weapon).
- Pending: skirmish playtest (build menu, levels, research, AI super weapons).

### New factions (2026-10-05)
- `FactionType`: `Rebellion = 2`, `Empire = 3`. Skirmish dropdown picks them up from the enum.
- `Factions/Rebellion/RebellionFaction.asset`: ships none, squadrons `AWing` (Republic A-Wing purchase data copied).
- `Factions/Empire/EmpireFaction.asset`: no ships, no squadrons.
- Both: research = copy of Republic; all mining/platform/super weapon types; listed in `FactionCatalog`.
- Placeholders borrowed from Republic (replace when content exists):
  - `MapGenerationSettings.stationRadii`, `MusicAudioData.battleMusicData`, `ShipSfxData.voices`, `SpaceStationData.wrecks`.
  - `SpaceStationData.hangarBays`: Rebellion → `AWing`, Empire → `Delta7`.
  - `AssetMappingData`: `RebellionSpaceStationView`, `EmpireSpaceStationView` → Republic station prefab.
- Fleet-command aura removed (dead code, W1).

### Underworld (2026-12-22)
- `FactionType.Underworld = 4`; plan → [[TODOs/Features/Underworld_And_Black_Sun_Import]].
- New assets: `Factions/Underworld/UnderworldFaction.asset` (created without units; research and shared lists = Empire), `AI/FleetJobs/UnderworldFleetJobs.asset` (neutral doctrine; entries come with the units), `Ship/Underworld/UnderworldShipShieldRegenTiersData.asset` (Empire values), Addressables group `UnderworldUnitViews`.
- `WeaponsData.factionColors`: yellow-green `(0.45, 1, 0.1)`; Empire stays `(0.2, 1, 0.25)`.
- `TooltipMatchupRow` has 4 icon slots: a viewer sees the icons of up to 4 other factions.
- Tutorial: Underworld player → Empire opponent; no `TutorialScript` rows needed (rows are keyed by the opponent).
- Placeholders, replace when content exists:
  - From Empire: none left. Station view, wrecks, icon, second-station preview, radius and hangar squadron replaced → [[AssetPipeline/Imports/Underworld Space Station Import]].
  - From Rebellion: `ShipSfxData.voices`, `InterfaceSfxData.factionAnnouncers`, menu selection sound (`MenuFactionSfxService` default). Music list is the one every faction shares.
- Open: review of `UnderworldFleetJobs` grades and missing units, `MatchupRules` icons, `shipMarks`.

Faction-keyed data added since October: `StationLevelData.stationIcons`, `ReinforcementData.secondStationWrapper`, `InterfaceSfxData.factionAnnouncers`, `WeaponsData.factionColors`, `FactionDefinition.fleetJobs` (null → AI player throws), `MatchupRules.groups.icons`.

## Adding a unit to a faction (until Phase 2)
1. Unit must already exist: `ShipType`/`SquadronType` member, `<Name>ShipView` / `<Name>SquadronView` + data addresses, `ShipsData` (ships), `ShipUiData` icon, `ReinforcementData` spawn preview.
2. Add `ShipType → FactionData` to `ships` (or `SquadronType → FactionData` to `squadrons`) in `Assets/Settings/Data/Factions/<Faction>/<Faction>Faction.asset`.
3. A ship may belong to one faction only (`CheatPresenter` throws on duplicates); squadrons may be shared (e.g. A-Wing in Republic + Rebellion).
4. Station hangar squadron: `SpaceStationData.hangarBays[<faction>].squadronType`.

## Out of scope (noted)
- `WeaponType` enum growth; `SiteFacilityBuilder` switch; `PlanetType` switch; IonCannon AI rule; Cloak special case; ability-specific `HardPointType` values.

## Verification
- 0 compile errors per phase; migrated values spot-checked; skirmish playtest (build menu, spawn, hangar, AI, Resolute limit/aura, levels).
