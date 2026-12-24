---
category: Features
status: review
created: 2026-12-09
acceptance: pending-user
---
# Enemy AI: Heroes Lead the Fleet, Ships Without a Job

Rules for every step: [[Rules/ENEMY_AI_CHANGE_RULES]]. Related: [[TODOs/Bugs/Enemy_AI_Support_Job_Cheap_Grade_Saving_And_Assault_Reset]].

## Goal (user 2026-12-09)
- Heroes are bought whenever possible and used by their role.
- Hero ships play a big role: they lead the fleet.
- Hero squadrons are fast: they scout and intercept the enemy fleet to help the attacking ships.
- Every buyable ship has a use, or leaves the faction list.

## User Decisions
- `Devastator`, `Chimaera`: capitals stronger than ISD II with squadrons → carriers.
- `Home One`: a real anchor.
- `StealthCorvette` (IPV-2C): scout where many enemies are; it has invisibility.
- `MC50`: keep as a cheap ship if it fills a gap; else disable for now; rebalance allowed.

## Units Without a Job (source 2026-12-09)
| Unit | Faction | Kind |
|---|---|---|
| `StealthCorvette` | Republic | ship |
| `MC50`, `MC80Freedom` | Rebellion | ship |
| `Resolute` | Republic | hero ship |
| `Devastator`, `Chimaera` | Empire | hero ship |
| `HomeOne` | Rebellion | hero ship |
| `InvisibleHand` | Separatist | hero ship |
| Plo Koon, Obi-Wan, Mace Windu, Anakin | Republic | hero wing |
| Boba's Slave I, Darth Vader | Empire | hero wing |
| Millennium Falcon, Luke Skywalker | Rebellion | hero wing |
| Jango's Slave I, Ventress, Sev'rance Tann | Separatist | hero wing |

## Facts

### What the AI does with heroes today
- `EnemyHeroPurchase`: hero wing first, then hero ship; each once the money pays, after the minimum fleet, not while the station is critical or a priority build waits; rebought after loss.
- A hero ship must fit the free capacity. Since `b02da5824` a hero also waits while the plan saves for a ship: battle `223547` held hero buys 27 times (100,300 credits).
- Heroes are excluded from the plan and the fallback (`!IsHero` in `EnemyFleetPlanPicker`, `EnemyShipPicker`), have no job and count in no job.
- No hero code in `Wings`, `Group` or `Fleet`: after the purchase a hero ship is an ordinary ship and a hero wing an ordinary wing.
- Scout: `EnemyScoutPurchase` buys one fighter when mining has no visible place.

### Hero ships against their faction's best carrier
| Ship | Class | Hull | Shields | Bays | Reference |
|---|---|---|---|---|---|
| `Devastator` | Capital | 60,000 | 30,000 | 3 | `ISDII` 50,000 / 14,000, 3 bays |
| `Chimaera` | Capital | 60,000 | 30,000 | 3 | same |
| `HomeOne` | BattleCruiser | 150,000 | 100,000 | 4 | `MC80Independence` 100,000 / 55,000; price 20,000, capacity 30 |
| `Resolute` | Capital | 30,000 | 12,000 | 3 | |
| `InvisibleHand` | Capital | 35,000 | 21,000 | 3 | price 10,500, level 4 |

### MC50 among Rebel ships (level 2–3)
| Ship | Level | Price | Capacity | Class | Hull + shields | Per credit | Bays | Job |
|---|---|---|---|---|---|---|---|---|
| `NebulonB` | 2 | 2,200 | 3 | Cruiser | 11,700 | 5.3 | 3 | LightCarrier Cheap |
| `CD273` | 2 | 2,200 | 4 | Frigate | 4,200 | 1.9 | 0 | Screen Quality |
| **`MC50`** | 2 | 3,000 | 5 | Cruiser | 16,820 | 5.6 | 0 | none |
| `MC30c` | 2 | 3,500 | 3 | HeavyCruiser | 14,550 | 4.2 | 0 | Artillery Standard |
| `BothanAssaultCruiser` | 2 | 4,000 | 5 | HeavyCruiser | 16,000 | 4.0 | 3 | LightCarrier Standard, Line LastResort |
| `MC80Freedom` | 3 | 4,300 | 8 | HeavyCruiser | 18,000 | 4.2 | 1 | none |
| `AssaultFrigateMkII` | 3 | 4,500 | 4 | HeavyCruiser | 20,200 | 4.5 | 0 | Line Standard |
| `Dauntless` | 3 | 5,000 | 5 | Capital | 50,500 | 10.1 | 3 | Line Standard, Anchor LastResort, Support |

- Rebel `Line` has no own entry at level 2: only `BothanAssaultCruiser` as LastResort. `MC50` is the only gun ship without a hangar at that level and the toughest per credit there.
- `MC50` costs 5 capacity; the stronger `AssaultFrigateMkII` costs 4.
- `MC80Freedom`: capacity 8 for 18,000 durability; weaker than `AssaultFrigateMkII` at half the capacity.
- Damage per second was not compared (needs the balance tool in the Editor).

## Decisions
- User 2026-12-09: P1, P2, P4, P5, P6 accepted as proposed (hero jobs, hero first, flagship, hero wings, Stealth Corvette scout). P7 accepted (`MC50` Line Cheap, capacity 5 → 4). P8 accepted: `MC80Freedom` Line Cheap, capacity 8 → 5 (read from "agree"; the other option was removal).
- P3 (hero wings exempt from the saved-money floor) was not in the user's list → applied as proposed unless the user objects.

## Proposed Decisions (as shown to the user)
- P1 Hero ships get jobs in the job data, grade Quality: `Devastator`, `Chimaera`, `Resolute`, `InvisibleHand` → `CapitalCarrier`; `HomeOne` → `Anchor`.
- P2 Hero first: a job whose hero is unlocked and not owned picks the hero before any other entry; the plan saves for it like any kept pick. One owner: hero ships leave `EnemyHeroPurchase`.
- P3 Hero wings stay in `EnemyHeroPurchase` and are exempt from the saved-money floor (one each, low price).
- P4 Flagship: a hero ship always belongs to the main force, never to zone or capture groups. The main force gathers on it and moves with it.
- P5 Hero wings never capture. No known enemy fleet → they scout. Enemy fleet known → they fly to the main force's fight and strike its target.
- P6 Republic scout = `StealthCorvette`, cloaked, limit 1, sent to look at zones held by many enemies.
- P7 `MC50` → `Line` Cheap; capacity 5 → 4. With the grade rule it is bought only when no Standard line ship is in reach.
- P8 `MC80Freedom`: capacity 8 → 5 and `Line` Cheap, or removed from the Rebel list. User call.

## Steps
- User 2026-12-09: no tests per run; one `EnemyAi` run after the last step.
- [x] 1 Data: job rows for the five hero ships (`dbe7cf8df`), `MC50` and `MC80Freedom` Line Cheap with capacity 4 and 5 (`534c0b92e`) (P1, P7, P8).
- [x] 2 Plan: hero-first pick; hero ships removed from `EnemyHeroPurchase`; `!IsHero` filters reviewed (P2). Commit `4ccd027d3`; compiled, tests written and not run.
  - One definition: `EnemyFleetPlanModel.IsMissingHero` (ship entry, `IFleetUnitStatus.IsHero`, offered, owned 0). The job's need is at least a gap of one while its hero is missing, also at target, at the fill limit and at tier count 0.
  - Two heroes in one job are taken in entry order (`Devastator`, then `Chimaera`).
  - Out of reach or busy → the job buys its normal entries; row `heroWaiting` (`reason=price|order`). Lacking only room → waited for, kept (not under station pressure).
  - Minimum fleet first: `EnemyFleetPlanPicker.IsOfferedForPlan`. The order-upgrade purchase never buys a hero.
  - `fleetPlan` row gains `hero=`; hero ship purchases read `path=plan`; the `heroShipPurchase` event is gone.
  - Hero ship no longer bought on plan-off ticks (`level1`, `captureWings`, `noJobs`, `emergency`), while another pick is kept, or when its job loses the job comparison → the last two are fixed in Run J.
- [x] 3 Hero wings exempt from the floor (P3). Commit `e0470fad4`.
- [x] 2b Run J, commit `eb20c8332`: a reachable missing hero wins the plan's job comparison (two heroes → entry order); `HasOpenJobs` stays true while an offered hero is not owned. A hero that only lacks room holds the whole fitting pass (not under station pressure).
- [x] 4 Flagship (P4), Run J; compiled, tests written and not run.
  - `842e2ea6f` membership: owner `Fleet/EnemyFlagship.cs`, fed by `IEnemyHeroShips` (`EnemyFactionModel`, `FactionData.IsHero`). `EnemyAllocationPool.Collect` skips flagships; one found in a zone force rejoins the main force on `Reconcile`. Scuttle and patrol were already safe.
  - `3ca4bb748` gathering and wait: while the main force regroups the flagship is the rally anchor. `EnemyFlagshipWait` holds the start of `AssaultBase`, `HuntFleet`, `RaidStructures` until at least half of the other ships are within `FleetCohesion.RADIUS` of it; `FLAGSHIP_WAIT_SECONDS` 60 per absence. No wait under station pressure, critical station or fleet emergency; a flagship still in the reserve holds nothing. `EngageLocal` never waits.
  - `dbd4dd04b` moving together: existing body cohesion; the flagship is the anchor of every main-force split (`EnemyTaskForceExecutor.SetLeader`). A ready targeted strike still re-anchors on its damage ship. No new movement system.
  - Rows: `groupRoster` gains `flagship=`; new `flagshipWait` (start/end; arrived, timeout, released).
  - Open: hit-and-run strike cycle can pick the flagship → Run K. If every landed ship is a flagship the allocation pool is empty (gather point stops updating); rare, unverified.
- [x] 5 Hero wings (P5), Run J; compiled, tests written and not run.
  - `1a8899903` never capture: `EnemyWingAssignments.IsHeroWing`; hero wings join no wing group; `EnemyWingPicker.CountCaptureWings` excludes them from the capture-wing need and the wing cap.
  - `b40865660` duty: `Wings/EnemyHeroWingDuty.cs`, once per squadron pass. Strike when an own ship attacks a visible hostile ship (that ship), or a hostile ship sighting is still confident (strongest known ship within 1,000 of the nearest). Else scout the scout-fighter target (`EnemyWingPatrol.TryGetScoutTarget`). `DUTY_HOLD_SECONDS` 10. Row `heroWingDuty`.
  - Gap: the wings layer does not know the main force; "the main force's target" is "the ship an own ship is attacking". Closing it needs the target passed through `IEnemyAiStateProvider`.
  - `EnemyScoutPurchase` already buys nothing while any wing is reserved.
- [x] 4c (user 2026-12-24) Only a hero of `Cruiser` hull tier or larger is a flagship: `EnemyFlagship.SMALLEST_FLAGSHIP`. Reason: hero corvette [[AssetPipeline/Imports/Sundered Heart Import]]. It stays a hero for purchases (plan buys it first) and otherwise acts as an ordinary corvette: zones, patrol, strikes. All other hero ships are `Capital` or `BattleCruiser` → unchanged. Row: existing `groupRoster flagship=`. Test `Flagship_IsAHeroOfCruiserSizeOrLarger` written, not run; no before/after battle log.
- [x] 4b Run K, commit `ee693260c`: the flagship is never a hit-and-run striker (`EnemyStrikeCycleAssessor.Update` takes the flagship). Side effect: a flagship that would be left behind alone and could not outlast the strike keeps the cycle idle (`leftBehind`), so a small main force strikes less.
- [x] 6 `StealthCorvette` scout (P6), Run K.
  - `e0c9826e8` data: `FleetJobsData.stealthScout` (`IFleetJobs.TryGetStealthScout`); `RepublicFleetJobs.asset` = 11. Other factions: none, no change.
  - `4e5d6215a` buying: `EnemyStealthScoutPurchase`, after the hero wings. One alive or queued; minimum fleet, unlocked, not critical, saved-money floor; `REBUY_HOLD_SECONDS` 120.
  - `e551c7f80` duty: `Fleet/Patrol/EnemyStealthScout`, outside every group. Target (`EnemyPatrolService.TryGetStealthScoutTarget`): hostile-held capturable zone with the most hostile ship sightings older than `IntelConfidence.FRESH_AGE`; ties → seen longest ago; held until seen. Move orders only. Hit while uncloaked → flees to a safe point for `FLEE_HOLD_SECONDS` 20.
  - `8c53b184d` cloak: the Cloak auto-power fired only when cornered. New `StaysHidden` input (`AutoPowerSituation`, `AutoPowerDecider`): cloak when (cornered or stays hidden) and a hostile is near. Player auto-power passes false → unchanged.
  - Row `stealthScout` (bought, assigned, target, arrived, released, fled, lost).
  - Limits: hostile-held zones only; with none the scout stays where it is.
- [x] 7 Telemetry per step: `fleetPlan hero=`, `heroWaiting`, `groupRoster flagship=`, `flagshipWait`, `heroWingDuty`, `stealthScout`. `fleet_report.py` hero column not added.
- [x] Tests, one run at the end (2026-12-10): `EnemyAi` 1,247/1,247, `DependencyDirectionTests` 4/4, `AutoPowerRulesTests` 31/31. First run had 3 failures, all test faults (2 wrong expectations, 1 setup bug); no production bug, no conflict between rules. `Abilities` category beyond `AutoPowerRulesTests` not run.
- [ ] 8 User battle check → [[TODOs/User_Acceptance_Queue]].

## Outcome (2026-12-10)
- Heroes are bought first by the plan, lead the main force as its flagship, hero wings scout or strike, the Republic keeps one cloaked scout. `MC50` and `MC80Freedom` are cheap line ships.
- Open options (not blocking): feed the main force's own target to hero wings; `fleet_report.py` hero column.
- Reusable guidance: tuning facts go to [[Rules/ENEMY_AI_CHANGE_RULES]] at closure.

## Edge Cases
- Hero lost → rebought by the plan when the job opens again (today's rebuy rule).
- Hero ship does not fit the field cap (`HomeOne` capacity 30) → same landing problem as dreadnoughts; depends on the flagship landing decision in the bug plan.
- Two heroes in one job (`Devastator`, `Chimaera`) → both wanted; the job target must not hide the second.
- Poor tier: hero still wanted (hero first ignores the tier count 0?) → decide in step 2.

## TODO
- [ ] User: P1–P8.
