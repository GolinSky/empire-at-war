---
category: Features
status: review
created: 2026-12-01
acceptance: pending-user
---
# Enemy AI Fleet Jobs and Budget Tiers

> 2026-12-01 battle 19:07: gate 1 failed (Diamond 44 buys, waves ran ahead, cash-only buying). Fix in [[TODOs/Bugs/Enemy_AI_Fleet_Plan_Wave_And_Saving]]; replay the gates after it.

## Goal
- AI buys a fleet by **jobs** (anchor, carriers, line, artillery, screen, bombers, fighters), not by round-robin over every unlocked type.
- Money, research level and time pick the **grade** of ship per job: Quality → Standard → Cheap → LastResort.
- One fleet wave can kill at least one enemy wave; money is not banked while the template has open jobs.

## Status
- 2026-12-01: Phases 1–4 implemented; tests green. Waiting for the user battle check (Phase 5 log targets).
- Tests run 2026-12-01: `EnemyFleetPlanModelTests` 19/19, `FleetJobsDataTests` 8/8, `EnemyAi` 932/932, `Ships` 645/645, `Economy` 149/149, `Balance` 74/74, `Composition` 40/40.

## Implementation Result (2026-12-01)
- Types: `Entities/EnemyFaction/Models/FleetPlan/` → `FleetJob`, `FleetJobGrade`, `FleetBudgetTier`, `FleetJobEntry`, `FleetPlanPick`, `IFleetJobs`, `IFleetTemplates`, `IFleetUnitStatus`, `EnemyFleetPlanModel`.
- Data: `Services/Enemy/FleetJobsData.cs`, `FleetTemplatesData.cs`; assets `Assets/Settings/Data/AI/FleetTemplatesData.asset`, `Assets/Settings/Data/AI/FleetJobs/<Faction>FleetJobs.asset`. `FactionDefinition.fleetJobs` → per-faction list; each list references the one shared templates asset (no Addressables change).
- DI: `EconomyModule.ConfigureAi` registers `EnemyFleetPlanModel` from `FactionRoster.Definition.FleetJobs`. Income: new `IIncomeRate` on `EconomyService` (`TotalIncome / IncomeDelay`).
- Model: stateless per evaluation. Budget = money + income × `waveSeconds` (120). Tier = richest template with bill > 0 and ≤ budget. Wave = 1 + complete template copies over open jobs (orderable, count > 0). Pick = largest deficit share × job weight; grade step-down; pass 2 ignores free capacity (pick marked `FitsCapacity=false` → existing cap rules).
- `SuperHeavy`: target = count × (wave − 1) → joins from wave 2; needs fit after one loss; excluded from bill and wave. Rich count 1 (not in the D1 table; added).
- Strategy: plan from level 2, not critical, no missing capture wings, no fleet emergency, `HasOpenJobs`. Open jobs + nothing payable → waits (no round-robin). No open job → old counter/balance path. Plan picks skip tier span, level-1 corvette rules, level-4 capital override, W46 fitting swap; surplus loop follows the plan.
- Counter → job weights: `EnemyCounterProductionModel.ScoreAll`; weight = 1 + best unit score ÷ best overall (own grades only).
- `HasSquadronRoom`: plan `WingTarget` replaces ships ÷ 2 (fallback without open jobs). Hangar wings by profile class count toward `BomberStrike`/`FighterCover` (D4). Mine-based bomber rule and `BOMBERS_PER_HOSTILE_MINE` removed.
- D7: `TryBuyHeroShip` after `TryBuyHeroWing`; hero ships excluded from balance and counter picks.
- D8: `EnemyRebuildRolePolicy` + tests deleted; `_rebuilding` gone.
- Flagship shortcut and the `maxCount` parameter removed from `CalculateShipPriority`.
- `UnitRole.Ordnance = 1 << 13`; `ShipRoleRules.HasOrdnance`. Only the Ordnance bit baked into 31 ship assets (full proposal not re-run: it would overwrite reviewed roles). Tooltip shows "Ordnance" via the default label.
- Telemetry `fleetPlan`: tier, wave, budget, spend, job, unit, grade, fits, deficits (`Job:filled/target xweight`), reason.

## Deviations From The Draft
- Level 1 keeps the opening rules (Poor `Screen` 0 would never buy corvettes).
- Separatist `Line`: Dispatcher → Standard, Munificent → Cheap (grade price order).
- Separatist `Artillery` LastResort: Bulwark, Providence, Invincible (D6). Republic: Arquitens, Acclamator, Centax (D2).
- `Tools/Jenkins/TEST_INVENTORY.md` not updated (file has another session's edits); new fixtures `EnemyFleetPlanModelTests`, `FleetJobsDataTests`.
- Reusable guidance: none extracted yet; rules live in this note until the battle check confirms them.

## Evidence
- Battle 2026-11-27 10:37 (`Loading_20261127_103730`, 2,420 s, rev `64c24bd33`):
  - Ally Republic, first 10 min: Pelta 17, Centax 14, Carrack 14, Acclamator 12 → ≈ 7 / 7 / 9 / 6 per 5 min. All Centax and Carrack `counterPick=0`.
  - Pelta, Centax, Carrack each < 1% of Republic damage.
  - Ally banked 296k; `Praetor` counter-selected 289×, 0 bought (30 slots, capacity 236–240/240).
- Battle 2026-11-27 13:56 (`Loading_20261127_135651`, 1,250 s, level 5 save):
  - Ally bought only capitals: Victory 14, Venator II 14, Venator 12, Imperator 6, Tector 6, Secutor 4, Rothana 4. 0 bombers, 0 screens.
  - 14 Victory = 1.8% of Republic damage. Ally ended with 449k; `Praetor` selected 201×, 0 bought.
  - Enemy P1 saved for `Malevolence` (125×, 0 bought) with > 100k until minute 9, then lost its fleet.
  - Bomber wings on `Guard` 52–73% of samples; raids skipped 15× `noBombers`.
- Human reference fleet (user 2026-11-27, Republic): 1 Secutor, 2 Venator, 4 Arquitens, 2–3 Acclamator, 3 Victory, 10 bombers.

## Current Code (verified 2026-12-01, `4bd8db63f`)
- `EnemyProductionStrategy.EvaluateProduction` (1,739-line file) order: patrol wing → hero wing → ally siege platform → critical defender → capture wings → counter pick → balance pick → level 4+ capital override.
- Balance pick: `EnemyProductionDecisionModel.CalculateShipPriority` = `(reservedCount + 1) × weight ÷ combatValuePerCredit` → equal counts of every allowed type.
- Counter pick: `EnemyCounterProductionModel.TrySelect` = log-advantage gain ÷ resource cost × class preference ÷ √(1 + owned). Slots priced against `MaxUnitCapacity` (G4.3).
- Wings: `TrySelectSquadron` → cheapest fighter; bombers only with a known hostile mine, `BOMBERS_PER_HOSTILE_MINE` 3. `HasSquadronRoom`: wings < max(capture target, ships ÷ `SHIPS_PER_SQUADRON` 2); hangar wings count.
- Filters: `SHIP_TIER_SPAN` 1 hides ships more than one level below the station; `MAX_LEVEL1_CORVETTES` 2 and none from level 2.
- Cap: `FitsRemainingCapacity`, W46 `fittingShip`, `FitsAfterOneLoss` (reserve only), `SAVING_MIN_SHIPS` 10, `MustSpend`, `EnemyFieldCapacityRule` (G4).
- `UnitRole` readers: `EnemyRebuildRolePolicy`, `EnemyStrikeGroupRules`, `ShipOrderFacade.IsBackRow`, `ShipEngagement.PicksStrikecraft`. No reader for buying.
- No job, grade or fleet-template type exists.

## External Report 2026-12-01 (other session; checked against source, not a source of truth)
- **Confirmed in source:** ship picks have no hero filter. `TrySelectShip` and `AddCounterOption` never read `isHero`; only `MaxCount` 1 limits them. Hero ships: Resolute, Devastator, Chimaera, HomeOne, InvisibleHand.
- **Confirmed in data:** flagship shortcut (`MaxCount` ≤ `FLAGSHIP_MAX_COUNT` 3 and `UnitCapacity` ≥ `FLAGSHIP_MIN_CAPACITY` 5 → priority 0) matches Republic 6, Empire 13, Rebellion 15 of 21, Separatist 2. Rebel matches include MC50, Bothan, Liberator, Dauntless.
- **Confirmed in source:** `EnemyRebuildRolePolicy.REBUILD_ROLES` = AntiCapital, Artillery, Carrier, Dps → no Ion. Republic pool = Acclamator, Arquitens, Victory (3). HeavyDreadnought and MC80Freedom are out.
- **Confirmed in data:** role text vs flags differ on 11 ships: HeavyDreadnought ("Shield breaker", no Ion), MC75Profundity ("Shield disabler", no Ion), VictoryII ("Ion Support", no Ion), MC30c ("Anti-capital", no AntiCapital), Allegiance, Resurgent, ViscountPrototype ("Anti-capital", no AntiCapital), ArquitensImperialCruiser ("Artillery", no Artillery), Malevolence ("carrier", no Carrier), Lupus ("Missile", no Missile).
- **Confirmed in source:** `EnemyMustSpendRule.MustSpend` needs money ≥ a whole-fleet replacement cost; `MINIMUM_ASSAULT_CAPITALS` 3 with `IsAssaultCapital` = Capital+ unlocked at level ≥ 4.
- **Reported, not re-measured here** (logs in the other session's scratchpad): `canAssault` true in 0% of samples for most enemy AIs; Rebellion AIs bought Nebulon-B 23–25 each and no capital (16:01); banked 68–167k at 236–238/240; 31% of counter picks had 1 candidate.
- **Effect on this plan:**
  - Flagship shortcut → removed from normal buying; `SuperHeavy` job replaces it (Phase 4).
  - Hero ships → own rule beside `TryBuyHeroWing`, outside the templates (D7).
  - Rebuild pool → job grades replace the role mask (D8).
  - A losing AI that buys 23 Nebulon-B → `Poor` template gives it a mixed fleet; the assault gate itself stays out of scope.
  - Role text mismatches → out of scope; the job list does not read role text.

## Decision
- **Chosen:** hand-made job list per faction + shared fleet templates + one pure model that picks the next unit.
- **Why:** role tags compare a ship with its class mates; they do not say what a ship is for (Centax = Fragile + AntiStrikecraft, user = cheap artillery).
- **Avoid:** deriving jobs from `UnitRole`; adding the logic to `EnemyProductionStrategy`; a second strength number.

### Jobs
| Job | Meaning |
|---|---|
| `Anchor` | Takes the fire. Fat ship. |
| `CapitalCarrier` | Capital with guns + hangar. |
| `LightCarrier` | Small carrier + cruiser. |
| `Line` | Small DPS cruiser. |
| `Artillery` | Torpedo/missile ship that stands off. |
| `Screen` | Kills bombers that attack the fleet. Only corvettes/frigates qualify (`PicksStrikecraft`). |
| `BomberStrike` | Bomber wings. |
| `FighterCover` | Fighters/interceptors vs enemy wings. |
| `SuperHeavy` | Dreadnought. Bought only when it fits. |

### Grade rules
- Each unit has one primary job and one grade in it.
- Rich and Medium fleets: one ship fills one job; only `Quality`/`Standard`/`Cheap` entries.
- Poor fleet or locked level: `LastResort` entries allowed; such a ship counts for its primary job **and** the job it covers.
- Step down: best grade that is unlocked, affordable in the wave budget and fits capacity.

### Budget tiers
- Budget = money + income × `WaveSeconds`.
- Tier = the richest template whose bill at the best unlocked grades ≤ budget.
- Template complete → start the next wave of the same tier, or move up a tier when the budget allows.
- Counter pick stays: it weights job deficits against the known hostile force. It no longer picks the unit.

### Ordnance proxy tag
- `UnitRole.Artillery` (true): stands off, `usesArtilleryStandoff`. Victory, Victory I, MC30c, Lupus, Xyston.
- New `UnitRole.Ordnance` (proxy): any torpedo/missile mount and not `Artillery`. Computed in `ShipRoleRules`. Arquitens, Acclamator, Venator, Secutor, Praetor, Bothan, MC75 …
- Tooltip shows it. AI uses it only to validate `LastResort` artillery entries.

## Proposed Types
![[Enemy_AI_Fleet_Jobs_And_Budget_Tiers.png]]
- Source: `Logs/Diagrams/ai_fleet_jobs/ai_fleet_jobs.puml`.
- `FleetJobsData` (ScriptableObject, one per faction) → `Assets/Settings/Data/AI/FleetJobs/`.
- `FleetTemplatesData` (ScriptableObject, shared) → `Assets/Settings/Data/AI/`.
- `EnemyFleetPlanModel : Model`, pure C# → `Assets/Scripts/Entities/EnemyFaction/Models/`.
- `FleetJob`, `FleetJobGrade`, `FleetBudgetTier`, `FleetJobEntry`, `FleetPlanPick`: one file each.

## Draft Templates (D1, user confirms)
| Job | Rich | Medium | Poor |
|---|---|---|---|
| `Anchor` | 1 | 0 | 0 |
| `CapitalCarrier` | 2 | 1 | 0 |
| `LightCarrier` | 2 | 0 | 2 |
| `Line` | 4 | 2 | 1 |
| `Artillery` | 3 | 1 | 2 |
| `Screen` | 2 | 1 | 0 |
| `BomberStrike` (wings) | 10 | 5 | 3 |
| `FighterCover` (wings) | 4 | 2 | 0 |
- Republic bills at today's prices: Rich ≈ 66k / 84 slots (user fleet: 3 Acclamator, 10 Y-wing, without Screen and FighterCover); Medium ≈ 20k / 26 slots (user fleet); Poor ≈ 10.5k / 17 slots (2 Acclamator, 2 Centax, 3 NTB-630).
- Starting money 12,023 → Poor fits the opening at level 2.

## Draft Job Lists (data read 2026-12-01; price, level)

### Republic
| Job | Quality | Standard | Cheap | LastResort |
|---|---|---|---|---|
| Anchor | Secutor 15,000 L5 | Tector 9,000 L4 (user 2026-12-25, was 7,000); Rothana, Imperator 7,000 L5 | HeavyDreadnought 4,000 L3 | Pelta 1,800 L2 |
| CapitalCarrier | VenatorII 6,500 L5 | Venator 5,800 L4 | — | Acclamator |
| LightCarrier | — | Acclamator 2,500 L2 | — | — |
| Line | Arquitens 3,500 L3 | — | Pelta 1,800 L2 | — |
| Artillery | Victory 4,200 L4 | — | Centax 2,000 L2 (D2) | Arquitens, Acclamator |
| Screen | Carrack 1,600 L2 | — | CR70 1,250 L1 | — |
| BomberStrike | YWing 550 L2 | — | NTB630 500 L1 | — |
| FighterCover | VWing 625 L5 | ARC170 450 L5; NabooN1 425 L2 | CloneZ95 375 L1; V19Torrent 350 L1 | A6 300 L1 |
| SuperHeavy | Mandator 40,000; Praetor 35,000 | — | — | — |
- No job: StealthCorvette (scout), Resolute (hero).

### Empire
| Job | Quality | Standard | Cheap | LastResort |
|---|---|---|---|---|
| Anchor | Titan 25,000 L5; Allegiance 15,000 L5 | Tector 9,000 L4 (user 2026-12-25, was 7,000) | Procursator 5,000 L3 | VictoryII |
| CapitalCarrier | ISDII 9,000 L5 (user 2026-12-25, was 8,000); Resurgent 18,000 L5 | ISDI 7,000 L4; ImperialVenator 6,500 L3 | Gladiator 4,500 L4 | — |
| LightCarrier | — | AcclamatorAssault 2,500 L2 | QuasarFire 2,000 L2 | — |
| Line | VictoryII 4,500 L3 | ArquitensImperialCruiser 3,500 L3 | — | — |
| Artillery | Xyston 20,000 L5 | VictoryI 4,000 L2 | — | Arquitens, AcclamatorAssault |
| Screen | RaiderCorvette 1,800 L1 | — | Tartan 1,200 L1 | — |
| BomberStrike | TIEPunisher 550 L1 | — | TIEBomber 450 L2 | — |
| FighterCover | TIEDefender 1,000 L4 | TIEAvenger 750 L3; TIEInterceptor 550 L1 | TIEBrute 400 L1 | TIEFighter 350 L1 |
| SuperHeavy | Executor 70,000 | — | — | — |
- No job: InterdictorStarDestroyer (support), Chimaera, Devastator (heroes).

### Rebellion
| Job | Quality | Standard | Cheap | LastResort |
|---|---|---|---|---|
| Anchor | MC80Independence 18,000 L5; Mediator 12,000 L4 | MC80bRemonda 7,000 L5; MonCalCruiser 6,500 L4 | Dauntless 5,000 L3 | MC50 |
| CapitalCarrier | Endurance 7,000 L4 | MC80Justice 5,000 L4 | Liberator 4,200 L3 | — |
| LightCarrier | — | BothanAssaultCruiser 4,000 L2 | NebulonB 2,200 L2 | — |
| Line | Nebula 8,000 L5 | MC75Profundity 5,000 L4; AssaultFrigateMkII 4,500 L3 | MC50 3,000 L2 | — |
| Artillery | — | MC30c 3,500 L2 | — | Bothan, MC75 |
| Screen | CD273 2,200 L2 | — | CorellianCorvette 1,250 L1 | — |
| BomberStrike | BWing 750 L3 | — | YWingBomber 600 L1 | — |
| FighterCover | AWing 750 L1; EWing 700 L3 | UWing 550 L2; XWing 500 L1 | TWing 400 L1 | — |
| SuperHeavy | ViscountDreadnought 80,500; ViscountPrototype 18,000 | — | — | — |
- No job: MC80Freedom (ion), HomeOne (hero).

### Separatist
| Job | Quality | Standard | Cheap | LastResort |
|---|---|---|---|---|
| Anchor | Invincible 14,000 L5; RecusantDreadnought 12,000 L5 | BulwarkII 8,000 L4 (user 2026-12-25, was 6,500); Bulwark 6,000 L4 | — | Recusant, Diamond |
| CapitalCarrier | Lucrehulk 10,000 L5; DHOmni 8,000 L4 | Providence 7,000 L4 | — | — |
| LightCarrier | — | Captor 3,500 L2 | Wavecrest 3,000 L2 | — |
| Line | Recusant 5,000 L3 | Munificent 3,200 L2 | Dispatcher 3,500 L3 | — |
| Artillery | — | — | Lupus 3,000 L2 | Bulwark |
| Screen | Diamond 2,500 L2 | PatrolFrigate 1,500 L1 | C9979 1,200 L1 | — |
| BomberStrike | HyenaBomber 475 L3 | DroidBomber 400 L1 | CoyoteBomber 375 L1 | — |
| FighterCover | TriFighter 500 L2; Belbullab22 500 L1 | Mankvim 325 L1 | Vulture 300 L1 | — |
| SuperHeavy | Malevolence 35,000 | — | — | — |
- No job: hero wings, InvisibleHand (hero).

## Implementation

Phases 0–4 done 2026-12-01 (see Implementation Result). Phase 5 EditMode done; battle log check open.

### Phase 0 — decisions
- [x] D1–D8 answered; drafts accepted (D1).

### Phase 1 — data
1. Add `FleetJob`, `FleetJobGrade`, `FleetBudgetTier`, `FleetJobEntry`, `FleetJobsData`, `FleetTemplatesData`.
2. Create 4 `FleetJobsData` assets and 1 `FleetTemplatesData` asset from the tables above.
3. `FleetJobsDataTests` (`EnemyAi`): every entry is in that faction's roster; one primary job per unit; `Screen` entries pass `PicksStrikecraft`; `BomberStrike` entries are `ShipClass.Bomber`; within a job, grades follow price order; every faction fills `Line`, `Screen`, `BomberStrike`, `FighterCover`. No price or count pinned.

### Phase 2 — ordnance tag
1. `UnitRole.Ordnance = 1 << 13`; `ShipRoleRules.HasOrdnance` + `Propose`.
2. Re-bake with `Tools/Empire At War/Units/Ships/Propose Ship Roles`.
3. `ShipRoleValidationTests`: `Ordnance` ⇒ torpedo/missile mount and no `Artillery`.
4. Tooltip label in `UnitTooltipContent`.
5. `FleetJobsDataTests`: a `LastResort` artillery entry has `Ordnance`.

### Phase 3 — model
1. `EnemyFleetPlanModel.SelectTier(money, income, level)`.
2. `TrySelect(ownedByUnit, money, freeCapacity, largestOwnCapacity, jobWeights, out FleetPlanPick)`:
   - deficit per job = template count − owned in job; largest weighted deficit first;
   - grade step-down; `LastResort` only in `Poor` or when no other grade is unlocked;
   - `SuperHeavy` only when `FitsAfterOneLoss`.
3. `EnemyFleetPlanModelTests` (`EnemyAi`, hand-built data): template fill order, step-down by level and money, dual-job counting, no `LastResort` in Rich, wave restart, tier upgrade, super-heavy skipped at the cap.

### Phase 4 — wiring
1. `EnemyProductionStrategy`: normal buying (not critical, not capture wings) asks `EnemyFleetPlanModel`; `TrySelectShip` balance loop stays for `requireAffordable` critical paths and the flagship rule.
2. Counter model → job weights (gain of the best entry per job).
3. Job picks bypass `SHIP_TIER_SPAN` (a level 5 station still buys Carrack) and the level-4 capital override.
4. `HasSquadronRoom`: template wing counts replace `ships ÷ 2`; hangar wings count toward `BomberStrike`/`FighterCover` (D4).
5. `TrySelectSquadron`: bombers come from the `BomberStrike` job, not from known mines.
6. Remove the flagship shortcut from `CalculateShipPriority` for normal buying; `SuperHeavy` job covers dreadnoughts.
7. Hero ships per D7; rebuild pool per D8.
8. Telemetry `fleetPlan`: `tier`, `wave`, `job`, `unit`, `grade`, `deficits`, `reason`.

### Phase 5 — verification
- EditMode: `EnemyAi`, `Ships`, `Balance`, `Economy`.
- Battle log targets (same save as 13:56):
  - level 5 AI buys ≥ 1 `Screen` ship and ≥ 5 bomber wings per wave;
  - no unit type > 35% of ship purchases unless the template says so;
  - `Artillery` ≤ template count;
  - banked money < 1 Rich wave while a template job is open.

## Decisions (user 2026-12-01)
- D1: draft template counts accepted as a first try; tune after a battle.
- D2: Centax stays a line ship with torpedoes. No range or stand-off change. Republic `Line` Cheap = Centax, Pelta; Centax fills `Artillery` only through `Ordnance`.
- D3: Venator II = `CapitalCarrier` Quality.
- D4: hangar wings count toward `BomberStrike` and `FighterCover`.
- D5: tier borders = budget only.
- D6: thin artillery stays. A job with no unlocked true entry is filled by an `Ordnance` ship **at any tier** (Providence, Bulwark, Invincible for Separatist; Bothan, MC75 for Rebellion). The one-ship-one-job rule applies only while a true entry exists.
- D7: hero ships are mandatory: each bought once when affordable, outside the templates; rebought after loss.
- D8: replace the rebuild pool. A wiped AI buys the `Poor` template (old ships included, `SHIP_TIER_SPAN` bypassed) and moves up by budget. Delete `EnemyRebuildRolePolicy.REBUILD_ROLES`, `IsRebuildShip` and the `_rebuilding` tier bypass; station-critical buying unchanged.

## Decisions Needed (original list)
- D1: template counts per tier (table above). Are `Screen` and `FighterCover` in the Rich fleet?
- D2: Centax as cheap `Artillery`: range 540 and `usesArtilleryStandoff` off today → raise range + set the flag, or keep it a line ship with torpedoes.
- D3: Venator II is `CapitalCarrier` Quality after the 2026-11-27 buff (30,000 / 20,000, 2 wings per bay) → confirm.
- D4: do hangar wings count toward the bomber and fighter jobs? (Venator carries 3 Y-wing wings today.)
- D5: tier borders: budget only, or also research level and battle time?
- D7: hero ships: buy each once when affordable, outside the templates (like hero wings), or keep them as ordinary job entries?
- D8: rebuild after a wipe: use `Cheap`/`LastResort` grades of the jobs, and delete `EnemyRebuildRolePolicy.REBUILD_ROLES`?
- D6: Separatist has no Quality artillery; Rebellion and Separatist have one true artillery ship → leave the job thin, or grade a second ship.

## Edge Cases
- Level 1: only corvettes and level-1 wings → `Poor` template with `Screen` + wings; existing `MAX_LEVEL1_CORVETTES` stays.
- Station critical → existing defender paths, no template.
- `_rebuilding` → rebuild pool stays; pool ships map to their job when the fleet recovers.
- Job with no unlocked entry → skipped; its budget goes to the next deficit.
- `MaxCount` reached (Secutor 3, Tector 3) → next grade.
- Unit cap reached with open jobs → `MustSpend` / G4 rules decide; this plan does not change them.

## Out Of Scope
- Bomber strike behaviour (wings on `Guard` 52–73%) → separate plan; see `f868cde59`.
- Cap deadlock at 240/240 → [[TODOs/Bugs/Enemy_AI_Battle_Review_2026-11-30]] G4, [[Review/Bugs/Enemy_AI_Rebuild_And_Reserve]]. Re-measure with a fresh log before Phase 4.
- Focus-fire and attack-move → [[TODOs/Features/AttackMove_Spread_Fire_And_Formation]].
- Unit balance changes other than D2.

## Files
- `Assets/Scripts/Services/Enemy/EnemyProductionStrategy.cs`
- `Assets/Scripts/Entities/EnemyFaction/Models/EnemyProductionDecisionModel.cs`
- `Assets/Scripts/Entities/EnemyFaction/Models/Combat/EnemyCounterProductionModel.cs`
- `Assets/Scripts/Entities/Units/UnitRole.cs`, `Assets/Scripts/Editor/Ship/ShipRoleRules.cs`
- `Assets/Scripts/Tests/Editor/Ships/ShipRoleValidationTests.cs`
- `Assets/Settings/Data/Factions/<Faction>/<Faction>Faction.asset` (prices, levels, slots)
- Telemetry: `%USERPROFILE%/AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry/`

## Related
- [[TODOs/Bugs/Enemy_AI_Battle_Review_2026-11-30]]
- [[TODOs/Bugs/Enemy_AI_Economy_Strategy]]
- [[TODOs/Refactoring/Derived_Carrier_Role]]
- [[Review/Features/Enemy_AI_Hit_And_Run]]
