---
category: Bugs
status: in-progress
created: 2026-12-01
---
# Enemy AI Fleet Plan: Wave Counter and Cash-Only Buying

## Goal
- Fleet plan waves stay honest: no job runs waves ahead of the others.
- A small or losing AI reaches cruisers and capitals instead of the cheapest payable ship.
- Follow-up to [[Review/Features/Enemy_AI_Fleet_Jobs_And_Budget_Tiers]] (its first acceptance gate failed in this battle).

## Evidence
- Battle `Loading_20261201_190724` (26 min; human + Republic ally AI vs Separatist Player1 and Player3; source `32ac06ec3` dirty).
- Diamond: 44 bought (18 + 26), 110,000 credits, 44 lost, median life 73 s, 2.1% of Separatist damage, 12 wing kills.
- Screen weight ×2.00 in most Diamond picks (≈210 Republic bomber wings); Diamond is the only Quality Screen entry.
- Player3 `tier=Rich;wave=5`: Screen 8/10 with Anchor 1/5, CapitalCarrier 1/10, LightCarrier 0/10, BomberStrike 1/50.
- Later-wave rows with an earlier wave incomplete: Player1 215/369, Player3 373/429, Player2 425/425.
- `spend` = money in 1,084/1,099 (Player1) and 852/1,096 (Player3) plan rows; cash 400–3,000 at income 325–557/s.
- Player3: DH-Omni picked 86× → bought 4; Bulwark II 35× → 3.
- Ship buys: Lupus 55, Diamond 44, Dispatcher 39, Recusant 22, Munificent 20, Wavecrest 20; DH-Omni 6, Bulwarks 6, Lucrehulk 3, Providence 2. Small-ship median life 48–89 s.
- Damage: Republic 14.2M vs Separatist 5.2M. `canAssault=False` in every Separatist sample; max live ships 14 / 29.
- No AI passed station level 4. Cause not checked.
- Ally Player2: 153,000 banked, capacity waits, 210 bomber wings, plan `wave=7`.

## Cause
- `EnemyFleetPlanModel.Evaluate` and `GetBill` skipped a job when no entry passed `CanOrder`. `CanOrder` is false for a full type queue and for a build waiting to deploy → the job left the wave minimum → other jobs' targets multiplied.
- `TrySelectPlanUnit`: `spendLimit = buyNow ? Money : Budget`. `buyNow` is true below `SAVING_MIN_SHIPS` 10 or advantage < 1 → only units at cash price.

## Implementation
- [x] `IFleetUnitStatus.IsOffered`: unlocked, not hero, below purchase limit, able to land. `CanOrder` = `IsOffered` + queue limit + no waiting build.
- [x] `EnemyFleetPlanModel`: wave count, bill and `HasOpenJobs` use `IsOffered`; picks use `CanOrder`. All orderable jobs full and a busy job short → plan waits.
- [x] `EnemyProductionStrategy.IsOfferedForPlan` + `CanOrderForPlan` split.
- [x] `PLAN_SHORT_SAVE_SECONDS` 30: station pressure → money; `buyNow` → money + income × 30 s; strong fleet → wave budget.
- [x] Test `EnemyFleetPlanModelTests.BusyJob_HoldsTheWave`; `TestFleetUnits.Busy`.
- [x] Screen job (user 2026-12-01: ship lasers and point defense stop few bombers; answer bombers with fighters and interceptors): `EnemyFleetPlanModel.SCREEN_JOB_WEIGHT` 0.5, never raised; `PreferFightersOverScreen` moves the Screen counter raise to `FighterCover`. Test `ScreenCounterWeight_MovesToFighterCover`.
- [x] 2026-12-01 tests: `EnemyFleetPlanModelTests` 20/20, `FleetJobsDataTests` 8/8, `EnemyProductionDecisionModelTests` 33/33. `EnemyAi` category not run.
- [ ] Battle log check: no `wave>1` row with a job below the earlier wave; DH-Omni / Bulwark buys ≥ half of their picks.

## Edge Cases
- Job whose only unit is at its purchase limit (unique) or cannot land → not offered → does not hold the wave (`BlockedAndLockedJobs_DoNotHoldTheWave`).
- Station pressure → no saving; critical station keeps its own path.

## Checked 2026-12-01
- Station level: AIs did reach level 5 (purchase row `Level 4` = upgrade 4 → 5; Separatists 491–498 s, ally 677 s). Earlier "stops at level 4" was a misread.
- Never assaults: `EnemyStrategicContextBuilder` gate needs held centre + `MINIMUM_ASSAULT_CAPITALS` 3 + reinforcement plan + zone majority. Samples 300–1300 s: centre held 3%; capitals 0 in 65% (Player1) / 46% (Player3); zone majority 7%. Gate not changed: result of cheap-ship buying.
- Ally banks: `capacity=240/240`, live 90–120/120, plan `wave=7` → BomberStrike target 70 wings; 210 bomber wings bought, ≤ 13 ships alive. Expected to shrink with the wave fix; not verified in a battle.

- Ally reserve (user question 2026-12-01): cap first hit at 1279 s; 42–75k already banked before it. Reserve held paid builds, not finished ships: at 1300 s in production ≈ Secutor 4 (60 pop), Venator 4 (32), Acclamator 5 (20), YWing 16 + NTB630 17 (33); live 90/120 with nothing built to land. Builds of one type run one at a time (Secutor 90 s each).
- Mid-game picks: one unit per ~5 s cycle, mostly a 550-credit bomber. `MAX_ACTIVE_PIPELINES` 7 were taken, so only types already in production passed `CanOrder`; Line 0/20, Artillery 0/15, Screen 0/10 dropped out of the wave → `wave=5` bombers. Reserve limit (`RESERVE_FLEETS` 1) not changed: a larger reserve only lengthens the build backlog.

## Battle Check 2026-12-01 20:00
- `Loading_20261201_200039` (35 min, unfinished; human + ally Separatist vs Republic Player1/Player3; source `446940179` dirty = fixes included).
- Wave: 0 later-wave rows with an offered job below the earlier wave (190 flagged rows of the ally = `CapitalCarrier` locked at level 3, correct).
- Screen weight 0.50 in every row; FighterCover up to 2.00. Carrack 9 + 39 buys, Diamond 11 (was 44).
- Big ships bought: Republic AIs VenatorII 23, Venator 18, Tector 14, Resolute 16, Victory 54, Secutor 4, Imperator 4; ally Invincible 7, Providence 6, Lucrehulk 5, BulwarkII 5.
- Damage: AI side 13.8M vs human side 18.3M (ratio 0.75; 19:07 battle 0.37).
- Still banked: Player1 26–60k (min 6–21); Player3 28–48k (min 6–16); ally 77k at min 16, 211k at min 33 (cap first hit at 2136 s).
- Cause A: `HasSquadronRoom` compares all wings (bought + hangar) with `WingTarget`. Ally: FighterCover 10/4 from hangars + BomberStrike 5/10 ≥ 14 → no wing room → BomberStrike never filled → wave 1 never completes → `wait` with 170k+.
- Cause B: open ship jobs with 52k and `wait` (Player1 861 s: Line 2/4, Artillery 0/3, Screen 0/2). `CanOrder` false: `MAX_ACTIVE_PIPELINES` 7 and at most 2 unfinished builds per ship type. The honest wave now waits where the old one bought ahead.
- `canAssault` still rare for the Republic AIs: 16/246 and 0/203 samples.

## Fixes 2026-12-01 (after the 20:00 battle)
- [x] A: `HasSquadronRoom` with an open plan → room while `BomberStrike` or `FighterCover` has a deficit (or below the capture wing target).
- [x] B: `EnemyFleetPlanModel.TrySelectNextWave`; `TrySelectPlanUnit` uses it when the wave pick fails, no station pressure, and money ≥ `PLAN_AHEAD_BILL_SHARE` 0.5 × wave bill. Spend limit = money. `fleetPlan` pick rows carry `ahead=True|False`.
- Why 0.5 and not a whole wave: Republic AIs held 26–60k against a Rich bill of about 70k → a whole-wave rule would not have fired.
- [x] Test `NextWave_BuysAheadOfABusyJob_WithoutMovingTheWave`.
- [x] Tests after A and B (2026-12-01): `EnemyFleetPlanModelTests` 22/22, `EnemyProductionDecisionModelTests` 33/33. `EnemyAi` category not run. Strategy wiring has no unit fixture.

## Battle Check 2026-12-01 21:00 (Rebellion AIs)
- `Loading_20261201_205943` (19 min; human + ally Empire vs Rebellion Player1/Player3; source `b76e7178b` dirty). Rebels lost; damage 3.6M vs 10.0M (0.36).
- Income: Rebels 360–430/s at min 5–9 → 256 at min 17 → 144 (zones 14 → 6 → 0); Empire ally 480–690/s.
- Tier: `Medium` or `Poor` in every plan row, never `Rich` (budget 38–54k; Rebel Rich bill ≈ 80–90k: Mediator 12k, Endurance 7k ×2, Line ×4 at 5–8k).
- Medium/Poor templates have `anchor: 0` → Anchor entries never bought: Dauntless (L3, 5,000, 10.1 hull+shield per credit), MonCal 6.9, Remonda 8.7, Mediator 8.75.
- Bought instead (hull+shield per credit): MC50 29 (5.6), MC30c 19 (4.2), Liberator 14 (7.1), AssaultFrigateMkII 10 (4.5), MC75 7 (4.2), Bothan 4 (4.0), CD273 18 (1.9), CorellianCorvette 18 (1.4).
- Screens: CD273 + corvettes = 62k credits (11% of ship spend), median life 34–43 s.
- Max 10 ships alive per Rebel AI vs 30–41 hostile ships; `canAssault` 0/150 and 0/152. Ship life 32–94 s.
- Level 5: Player1 at 526 s, Player3 at 937 s.
- Faction durability per credit, all non-hero ships: Rebellion 6.3, Empire 6.2, Republic 5.1, Separatist 5.0 (medians). Damage per credit not compared.
- Ally Empire: `ahead=True` 40 rows; banked 19k (min 15) → 83k (min 21) with capacity waits.

## Data Fix 2026-12-01 (user: do all three)
- [x] `RebellionFleetJobs.asset`: Dauntless → `Line` Standard (own job); its `Anchor` entry Cheap → LastResort (`FleetJobsDataTests`: one own job per unit).
- [x] `FleetTemplatesData.asset` Medium: `anchor` 0 → 1, `screen` 1 → 0 (all four factions).
- Effect: Rebel Medium fleet buys Dauntless as a line ship from level 3 and MC80 Liberty / Mediator as anchor from level 4; level 3 anchor = last resort (Dauntless, MC50).

## Battle Check 2026-12-01 21:46 and 22:00 (user: "you broke something")
- 21:46 `Loading_20261201_214631`: human + ally Empire vs Rebellion AIs, **difficulty Medium** (Editor.log). 13 min; 150–194 plan evaluations per AI (≈1,000 at UltraHard); ≈200k ship spend each; max 8–10 ships; damage 2.2M vs 9.1M.
- 22:00 `Loading_20261201_220042`: human + ally Rebellion vs Empire AIs, UltraHard. 24 min; damage Empire 7.7M vs Rebellion 15.6M.
- Regression 1 (Medium anchor + bill at best grade): level 5 Empire bills Poor 51k / Medium 67k / Rich 137k (Titan 25k, Xyston 20k ×count). Player1 tiers before level 5: Rich 100, Medium 265, Poor 0; after: Poor 721 of 842. Poor has no Anchor and no CapitalCarrier → after level 5 Player1 bought ISD II 0, ISD I 1, Tector 3 vs Acclamator 24, Quasar 19, Arquitens 12.
- Regression 2 (wing room from plan gaps shared with non-plan wing paths): Player1 75 wings vs 7 ships in the first 5 min; 61 of them without a plan or counter row (TIE Fighter 30, Brute 19, Interceptor 12). Whole battle: 135 wings (63.9k) + 106 ships.
- Ally Rebellion: ViscountPrototype picked 271× with `fits=False` at 240/240 → 117k banked in the last 6 min.
- Rebel bombers: template counts are the same for every faction (Medium 5 per wave); no faction weighting.

## Fix 2026-12-01 (regressions)
- [x] `EnemyFleetPlanModel.GetBill`: each job priced at its cheapest offered entry (tier = how many units; grade follows money at the pick). Test `Bill_PricesEachJobAtItsCheapestOfferedEntry`.
- [x] `HasSquadronRoom` back to the total wing limit; plan wing gaps open wings only inside `TrySelectPlanUnit`.
- [x] Tests: `EnemyFleetPlanModelTests` 23/23, `EnemyProductionDecisionModelTests` 33/33, `FleetJobsDataTests` 8/8. Uncommitted.

## Proposed direction (user 2026-12-01: jobs and tiers are a direction, not a mandatory rule)
- Poor fleet may buy any job it can pay for (no zero-count ban on Anchor / CapitalCarrier).
- Prefer one strong hull over two weak ones when money or 30 s of income pays it.
- Full jobs stay eligible at a low weight (mixed fleet, no `wait` with payable units).
- Faction doctrine weight per job in the job list (Rebellion bombers up, Empire capitals up).
- A pick that does not fit never blocks: take the next that fits.
- Implemented 2026-12-01 (below).

## Soft Plan 2026-12-01 (template = direction)
- [x] `EnemyFleetPlanModel.TrySelect`: score = need × counter weight × faction doctrine × hull factor; best score wins.
- Need: open share of the target; a full ship job or one with no count in the tier keeps `FULL_JOB_NEED` 0.25 × target ÷ filled. Wings, Screen and SuperHeavy only into a real gap.
- Hull factor: ship = √(price ÷ dearest ship payable now); wing = `WING_HULL_FACTOR` 0.7.
- SuperHeavy must fit the free capacity like any unit; it is saved for only when nothing else fits.
- [x] `IFleetJobs.GetDoctrine`, `FleetJobsData.doctrine` (per job, 1 = neutral). Empire: anchor 1.25, capitalCarrier 1.5, line 1.25, bomberStrike 0.75. Rebellion: bomberStrike 1.5, fighterCover 1.25. Republic, Separatist: all 1.
- [x] Tests: `StrongerHull_WinsAnEqualNeed`, `Doctrine_RaisesAJobsNeed`, `JobWithoutACountInTheTier_IsBoughtOnceTheOthersAreNearlyFull`, `EveryDoctrineWeight_IsPositive`; `BusyJob_HoldsTheWave` now expects the full Line job to stay buyable.
- [x] Runs: `EnemyFleetPlanModelTests` 26/26, `FleetJobsDataTests` 9/9, `EnemyProductionDecisionModelTests` 33/33. `EnemyAi` category and `Composition` not run. Uncommitted.
- Battle check: Empire AI buys ISD I/II after level 5; first-5-minute wings ≈ 30, not 75; Rebel bomber share up; no `wait` rows while a ship is payable.

## Battle Check 2026-12-01 23:37 (online 2 vs 2, build 0.1.94 = `5c3bf4614`, soft plan included)
- `Loading_20261201_233708_ai.csv` (compact telemetry: no `fleetPlan` rows, no damage log). Humans Player0/Player1 Republic vs AI Player2/Player3 Separatist, UltraHard, 44 min. AIs lost.
- Min 0–17: AIs ahead. Ships 25–37 and 16–21, advantage 2–70×, centre held, income 732/s. Hostile ships 0 at 1002 s.
- No assault until 1049 s (Player3) / 1093 s (Player2): `capitals` 0–1 in every sample before; `canAssault` 38/160 and 18/162 overall.
- Min 5–15 buys: Munificent 30+34, Recusant, Lupus, Captor ≈ 10 per type per 5 min; first Bulwark/Providence/RecusantDreadnought at min 15+ although level 5 came at 507 s / 438 s.
- Saving is not kept: 524 s `saving=DHOmni` (money 5,495 of 8,000) → Captor bought 6 s later, Recusant 10 s after. Money stayed 2–12k until income outran the mid-ship lines.
- Assault 1093–1245 s: Player2 37 → 17 → 4 ships in ≈ 150 s against 22 hostile ships; Player3 18 → 3 by 1459 s.
- Purchase cap: 240/240 with live 86–89/120 from 961 s; money 57k → 93k (Player2), 51k → 110k (Player3) by 1266 s. At most 2 unfinished builds per ship type × 12+ types ≈ 150 population reserved in build lines.
- After min 30: income 557 → 305/s; Player3 bought 51 Hyena wings in the last 15 min.
- Player3: 4 `Xq6Repair` bought in 4 s (1274–1277 s), 212 `placementDeferred noSafeCandidate`; 30 `deploymentBlocked` (Lucrehulk, InvisibleHand) and 1 `capitalRefunded` after its station fell (≈ min 38).
- First 5 min wings: 34 and 25 (22:00 battle: 75) → wing limit fix holds. Diamond 11 and 8.

## Fix 2026-12-02 (saving is kept)
- [x] `FleetPlanSaving`: the plan pick the money does not pay yet stays the pick; `TIMEOUT_SECONDS` 90.
- [x] `EnemyProductionStrategy.TrySelectPlanUnit`: returns the kept pick before any new selection while there is no station pressure, the unit can be ordered and fits the free capacity; cleared when payable (it is bought in that cycle), on pressure, or when it cannot be ordered. The surplus-buy loop goes through the same method, so it no longer spends the saved money.
- [x] `fleetPlan` pick rows carry `kept=True|False`.
- [x] Tests `FleetPlanSavingTests` (3). Strategy wiring has no unit fixture.
- Not changed: saving in the old non-plan ship path (used at level 1, critical station, fleet emergency).

## Battle Check 2026-12-04 10:20 (after the refactor waves, `64a3e902b` dirty)
- `Loading_20261204_102031`: human + ally Empire vs Rebellion Player1/Player3, UltraHard, 40 min. Damage Rebellion 23.5M vs Empire 13.5M (12-01 21:00, same setup: 3.6M vs 10.0M).
- Fairness: same station income formula for human and AI (`StationIncome.Get`); start money 12,023; spent + left 1.27M / 1.30M ≤ start + logged income 1.51M; live population max 120/120; paid population max 240 (AI reserve rule, `RESERVE_FLEETS` 1). Difficulty profile holds no income or damage bonus.
- Weapons: raw damage per hit for the same attacker + weapon + target type vs 12-01 21:00 → median ×1.00 both factions; 0 of 176 rows above ×1.5. Rebel rises ≤ ×1.39. Empire bomber torpedoes vs `Structure` ×0.14–0.19 = target mix (satellites, no station siege); Rebel Y-wing torpedoes vs `Structure` 1,778 → 1,691.
- No ship, weapon, squadron or price data changed `fea0d9827..64a3e902b`.
- Why stronger: Rebel income 620–746/s (12-01: 144–430); buys Liberator 48, Dauntless 25, MC30c 56, Nebula 8, Remonda 7, MonCal 6, HomeOne 4; fleets 16–29 ships at advantage 3–5×; `canAssault` 81/259 and 127/282 (12-01: 0).
- Still banked: 207k and 364k at the end, `capacity` waits (ViscountPrototype 281 and 443 rows at 240/240).
- Ally (Player2) did not defend the human station: siege min 20–27 with 29–31 Rebel ships within 700; ally ships within 700 of the human station 0–2, within 700 of its own station 4–15. 44 `allyDefense` rows `requester=Player0` (request accepted). `EnemyTeamRequestPlanner.SelectAllyDefenseRequest` drops the request while the ally's own `_stationPressure.HasPressure`; ally fleet 9–19 ships at advantage 0.2–0.6, income 242–520/s.

## Fix 2026-12-04 (ally answers a sieged allied station)
- Cause found in the log, siege 1320–1620 s: 66 of 89 ally decisions `requestDeferred=localFight` (`EnemyShipTaskGroup` N3 rule), 7 answered. Own-station pressure also makes the main force unavailable (`PublishStrike(..., !HasPressure)`); an unwinnable request was never assigned.
- User decisions: both stations threatened → by threat size; a losing fight → still come, fight beside the station's guns.
- [x] `TeamAiCooperation.TryGetLastResortDefense`: fresh request from another ally for a responder with a fresh main force; winnable or not, available or not.
- [x] `TeamAiCooperation.IsDefenseThreatAtLeast(requester, other)`: request attackers vs the responder's local threat; unknown attackers count as larger.
- [x] `EnemyTeamRequestPlanner.SelectAllyDefenseRequest`: blocked only by `IsStationCritical` (was `HasPressure`); winnable assignment first, else last resort; pressed at home → goes only when the allied threat is at least the local one; last resort → `attacker = null` → transit to the station and hold (no rear flank).
- [x] `EnemyShipTaskGroup.Evaluate`: an ally-defense request is not deferred for a local fight when the allied threat is at least the local one.
- [x] `allyDefense` rows carry `lastResort=True|False`.
- [x] Tests `Defense_LastResortAnswersALostCauseAndAPressedResponder`, `Defense_ThreatAtTheAlliedStationIsComparedWithTheRespondersOwnFight`. `unity recompile` clean.
- [x] `EnemyAi` category 2026-12-04: 950/950, both new tests included. No older test needed a change. Uncommitted.
- Not a proportional split: the main force goes as one body to the larger threat; zone forces holding a zone under attack stay (existing `allyDefense` recall rule). A split needs a new relief group in `EnemyShipTaskGroupPlanner`.
- Applies to every allied station, AI-owned too (hostile AI pairs help each other the same way).
- Unchanged: `LastStand` and `Turtle` still drop the request.

## Battle Check 2026-12-05 13:24 (home mine, centre)
- `Loading_20261205_132426`: human + ally Empire (Player2) vs Rebellion Player1/Player3, 33 min, map seed 978817805.
- Home mine capture: human 36 s; Player3 137 s, Player1 140 s, ally 168 s. Ally `wingAssignment`: target `(977 2742):got0:mine` in every row to 168 s; 6–13 wings on centre mine `(191 191)`, 1 wing per outer zone. Wing groups exist only for the centre and capturable zones; no group covers the home zone. A ship (group 9) got the site at 125 s.
- Parallel session (same day, uncommitted): `EnemyZoneRules.IsFreeOwnSideMine` + `EnemyZoneAllocator.FREE_MINE_TIER` send the first ship to the home mine. Ships exist from ≈ 50 s; wings from ≈ 14 s.
- Centre: zone:0 held by the ally 64–1800 s. Hostile count at the centre seen by the enemy AIs: 44–89 units + 10–20 satellites/platforms.
- Enemy attacks on the centre, never together: Player3 337–388 s (15 ships vs 71), Player1 403–578 s (21 vs 89), Player3 771–879 s (16 vs 69), Player1 1111–1167 s (21 vs 52), Player3 1299–1343 s (11 vs 23), Player1 1699–1706 s. Verdicts between: `Assemble` "force too small", plan `Skip` 122 and 375 rows. `AllyCombined` was planned for zone:1 and zone:2 only (`EnemyZoneRules.SelectPlan`: needs 2 failures + `important`).

## Fix 2026-12-05 (wing to the home mine)
- [x] `EnemySquadronCaptureAssignments.TryGetFreeMineNear(home, reach, out mine)`: nearest uncontested mine target in reach.
- [x] `EnemyWingGroupPlanner.AssignHomeMine`: before the groups are assigned, one fighter/interceptor wing (group A's first, else an outer group's) lands on the free mine within `HOME_MINE_REACH` 1200 of the own station. Scout picked from that wing → next free wing takes the mine.
- [x] Test `HomeMine_IsTheNearestFreeMineInReach_AndOneWingLandsOnIt`; `EnemyAi` 964/964 (includes the parallel session's uncommitted changes). Uncommitted.
- Not changed: centre joint strike. `EnemyZoneRules.cs` is under edit by the parallel session.

## Open
- Centre: plan `AllyCombined` for the centre when one AI alone reads "force too small" and both together gain.
- Battle check: `allyDefense` rows followed by ally ships within 700 of the human station.
- Population reserved by unfinished builds vs the 240 purchase cap.
- Repair platform repeat buys with no placement.
- Battle check with Rebel AIs: Dauntless and anchor buys; screens only in Rich fleets.
- Battle check: banked money < half a wave bill while jobs are open; `ahead=True` rows only while build lines are busy; ally bombers reach 10/10.
- `canAssault` rare for the Republic AIs (16/246, 0/203).
- Battle check of all three fixes.
- If the ally still banks at the cap with an honest wave: stop wave growth once one wave fills the field cap.

## Files
- `Assets/Scripts/Entities/EnemyFaction/Models/FleetPlan/EnemyFleetPlanModel.cs`
- `Assets/Scripts/Entities/EnemyFaction/Models/FleetPlan/IFleetUnitStatus.cs`
- `Assets/Scripts/Services/Enemy/EnemyProductionStrategy.cs`
- `Assets/Scripts/Tests/Editor/EnemyAi/EnemyFleetPlanModelTests.cs`, `TestFleetUnits.cs`
