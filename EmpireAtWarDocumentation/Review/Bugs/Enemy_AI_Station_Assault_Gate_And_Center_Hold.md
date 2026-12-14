---
category: Bugs
status: review
created: 2026-12-14
system:
  - enemy-ai
related:
  - "[[TODOs/Bugs/Enemy_AI_Station_Push_And_Ally_Assault]]"
  - "[[TODOs/Bugs/Enemy_AI_Support_Job_Cheap_Grade_Saving_And_Assault_Reset]]"
  - "[[TODOs/Bugs/Enemy_AI_Fleet_Quality_Spawn_Facing_And_Platforms]]"
acceptance: pending-user
---
# Enemy AI Station Assault Gate and Center Hold

## Goal
- An AI that outmatches the hostile team attacks its station, and keeps attacking while it still outmatches it.
- The mid-game center hold stops bleeding ships; the fleet leaves the center for the station once it can win.
- The allied AI pushes with the human instead of raiding with 1–3 ships and retreating.

## User report (2026-12-14)
- Enemy AI waits too long to attack the station, retreats all the time, never pushes.
- Ally AI the same ("some miscalculation").
- Worst in mid game: the enemy AI holds the center zone.

## Rules
- Follow [[Rules/ENEMY_AI_CHANGE_RULES]]: one owner per threshold, every switch gets a hold, each change ships a telemetry row + one test + a before/after `battle_gates.py` run, one behaviour change per commit.
- User rules from [[TODOs/Bugs/Enemy_AI_Station_Push_And_Ally_Assault]] still hold: stations die in every mode; center matters at start and mid game; end game sends the whole fleet at the bases.

## Evidence — battle `20261214_190313` (41 min, Editor)
- Files: `LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry/Loading_20261214_190313_ai.csv` (+ `_ai_orders.csv`), `Battle_20261214_190320_map.csv`.
- Setup: `Player0` human Republic + `Player2` AI Republic vs `Player1` + `Player3` AI Separatist.
- `battle_gates.py` baseline: early switches FAIL (strike 44 / 32 / 39), state switches FAIL for Player1 (4.68/AI-min), engage-then-lose FAIL for all three (3/5, 3/6, 1/2 pulled back).
- Losses by cause (top): Player1 `Hold/intercept` 33 of 93; Player3 `Hold/intercept` 43 of 71; Player2 `EngageLocal` 34 of 80, `RaidStructures` 11.

### Main-group state share (samples, group 1)
- Player1 20–40 min: `Hold` 104 of 149; `AssaultBase` 5.
- Player3 25–35 min: `Hold` 84 of 90.
- Player2 (ally): `DefendBase` ≈ 30 %, `RaidStructures` ≈ 25 %, `RetreatValue` ≈ 10 %.

### Assault gate per 5 min (main group samples)
| min | P1 canAssault | P1 assaultRaw | P1 fleetAdv | P1 main ships | P3 canAssault | P3 assaultRaw | P3 fleetAdv |
|---|---|---|---|---|---|---|---|
| 5 | 0/31 | 1.27 | 6.0 | 16 | 0/23 | 1.28 | 5.6 |
| 10 | 1/24 | 1.06 | 4.3 | 14 | 0/18 | 0.99 | 4.4 |
| 15 | 0/33 | 1.02 | 5.9 | 9 | 13/42 | 1.05 | 7.3 |
| 20 | 0/36 | 0.69 | 2.5 | 9 | 0/33 | 0.79 | 2.2 |
| 25 | 0/36 | 0.56 | 2.6 | 5 | 0/46 | 0.35 | 3.2 |
| 30 | 0/35 | 0.48 | 2.9 | 7 | 0/44 | 0.38 | 4.0 |
| 35 | 0/42 | 0.14 | 1.2 | 8 | 0/40 | 0.26 | 1.3 |
- Enemies: `canAssault=True` in 14 of ≈ 1,370 main-group samples. Ally: 0 of 282.

## Causes

### C1 — Assault rated on a 3–9 ship main group, not the fleet (main cause, min 20+)
- `EnemyStrategicContextBuilder.RateAssaultGate` → `EnemyGroupForces.RateAssaultAt(_group.OwnForce, …)` → `CollectReach(own, area, unlimited: false)`.
- Counts the group plus team units within `LOCAL_ENGAGEMENT_RADIUS` (1000) of the hostile station in `REACH_WINDOW_SECONDS`, against the station, platforms and repairers.
- ~20 fielded ships split into main + 3 capture groups + 1 zone group. Roster at 28 min, Player1: main 5, capture 1 / 6 / 2. Player3: main 3, capture 2 / 1 / 1.
- Result: `fleetAdvantage` 2.5–4 (team picture) while `assaultRaw` 0.1–0.6 → `IsAssaultPlanned` needs ≥ 1 → gate shut.

### C2 — Money and finished ships do not count at the cap
- Capitals take 15–18 of 120 field slots (`landingHeldForStronger`: `neededCapacity=18`).
- Player1 at 28 min: field 108–114/120, purchase cap 478/480, `heldShips` 38 finished ships off-map, `heldCapitals` 12–14, bank 100–153k.
- Player1 20–30 min: purchase → landing median 8.3 min; 118 bought units never landed (Lupus 31, Diamond 15, Captor 14, Recusant 12, …).
- `OwnCredits` = credits within the reach window **limited by free capacity** → 0 at the cap. Held ships are not in `OwnForce`. Only the capital-count term adds `HeldAssaultCapitals` (end game).

### C3 — Early window lost to the capital and plan terms (min 5–20)
- `assaultRaw` 1.0–1.3 with `securedCenter=True`, `zoneMajority=True`, no station pressure.
- Blocked: `capitals=0` (< `MINIMUM_ASSAULT_CAPITALS` 3) and `reinforcementPlan=False`; push needs `PUSH_ADVANTAGE` 2.5.
- Blocking rows (assaultRaw ≥ 1, gate shut, 5–20 min): Player1 31 with 0 capitals; Player3 22 with 0 capitals.

### C4 — No hysteresis on the assault gate
- Enter: `IsAssaultPlanned` at `assaultRaw ≥ 1`. Keep: `keepsAssault` only at `ASSAULT_KEEP_ADVANTAGE` 2.0 — above the entry line, so it never helps a marginal assault.
- Player1 756.6 s: enter at 1.05 (14 ships) → 765.4 s exit to `HuntFleet` at 1.00. The one real assault of the battle lasted 9 s.

### C5 — Must-spend assault flaps on the bank
- Rule `EnemyAssaultBaseState.MustSpendEndGame` (0.88) fires when `MustSpend` = reserve full **and** money ≥ `FleetReplacementCost` (120 × avg price per slot).
- Reserve-full has a 20 s hold (`RESERVE_FULL_HOLD_SECONDS`); the money term has none. Each purchase drops the bank under the line → `MustSpend` off → back to `Hold` (0.55).
- Player1 24.5–27.7 min: `mustSpend` flipped 17 times; 7 `AssaultBase` entries lasting 0.5–20 s, all with `canAssault=False`, body 1–2 ships.

### C6 — Center hold bleeds the main group
- With the gate shut the main group scores `Hold` "Intercept: the team's ships beat the armada that threatens its HeldZone" and stays at the center.
- Top loss cause for both enemies (33 + 43). Not yet checked: local rating at each `Hold/intercept` loss and whether the team ships the intercept counts were present.

### C7 — Retreat from near-even fights (owned elsewhere)
- `IsLosingFight(raw, startRaw)` = raw < even fight and raw × `LOSING_FIGHT_DROP` (2) ≤ startRaw → a fight started at 2.0 retreats at 0.99.
- This battle: Player1 551 s at 0.99; Player3 1,738 s at 0.93; late-game retreats at 0.5–0.9 for all three AIs.
- Same cause as "retreat line 1.0 from a stale fight-start rating" in [[TODOs/Bugs/Enemy_AI_Support_Job_Cheap_Grade_Saving_And_Assault_Reset]] (user battle `20261210_113402`). Fix there; add this battle as evidence.

### C8 — Ally AI
- Income 400–500/s vs 740/s per enemy (enemy holds the center and more zones).
- Main group in `RaidStructures` with a 1–3 ship body ("Target-specific force: 1 strike ships" 28 samples) → `disengage` retreats at localRaw 0.03–0.4 (8 raid → retreat switches).
- `DefendBase` "Station losing durability" / "Visible hostile can reach the station footprint" 72 samples.
- "Push: joining the human ally's fight" 26 samples — the join works when it fires.
- Ships split into 4–6 groups (Player2 roster at 28 min: main 9, capture 2 / 1 / 7 / 1, zone 4).

## Proposed fixes

### F1 — Rate the assault on the force that would join it (C1)
- Assault rating at the hostile station counts the main group plus capture/zone groups the assault would recall (not those defending a contested zone).
- On entering `AssaultBase`, the allocator recalls those groups into the assault (check `EnemyAllocationPool` `reserveBusy` and `EnemyShipTaskGroupPlanner` first).
- Owner: `EnemyGroupForces.RateAssaultAt` / `RateAssaultGate`. Telemetry: append `assaultJoinShips=`, `assaultRawGroup=` to the assault-gate text.
- Test: main group 5 ships rated < 1, + recallable capture groups → ≥ 1, gate opens.

### F2 — Assault keep line below the entry line (C4)
- Keep an assault under way while `assaultRaw ≥ ASSAULT_KEEP_ADVANTAGE`, with the keep line **below** 1.0 (proposal 0.75) plus a minimum assault time.
- Owner: `EnemyStrategicContextBuilder.ASSAULT_KEEP_ADVANTAGE` (one constant). Retreat on a losing fight still applies.
- Test: assault entered at 1.05, rating 1.00 → stays `AssaultBase`; rating 0.6 → leaves.

### F3 — Hold on must-spend money (C5)
- `MustSpend` turns on at money ≥ replacement cost and off only below a lower line (proposal 0.5 × cost) or after a hold, like `RESERVE_FULL_HOLD_SECONDS`.
- Owner: `EnemyMustSpendRule`. Telemetry: `mustSpendLine=` on the economy row.
- Test: a purchase dropping the bank to 0.9 × cost keeps `MustSpend`.

### F4 — Count held ships as arriving reinforcements (C2)
- At the cap, finished held ships land as slots free during the fight: count them (or their value) in the assault rating, discounted by the reach window.
- Owner: `EnemyGroupForces.UpdateReinforcementCredits` / `EnemyReinforcementBudget`.
- Test: same group, 0 free slots, 10 held capitals → `assaultRaw` higher than with none.

### F5 — Mid-game push with center + zone majority (C3) — needs D1
- With `securedCenter && zoneMajority` and no station pressure, open the assault at a lower push line (proposal 1.5) without 3 capitals and without a reinforcement plan.
- Owner: `PUSH_ADVANTAGE` / `IsAssaultPlanned` / `HasAssaultCapitals`.

### F6 — Center intercept check (C6) — investigate first
- Read every `Hold/intercept` `shipLost` row: local rating, armada size, team ships present.
- If the intercept rates team ships that are not there: count only ships within reach; otherwise fall back under the platforms ("Gather").
- No code before the evidence.

### F7 — Ally raids and splits (C8)
- Raid only with a body that beats the raid target's defenders (no 1-ship raids); else join the human or the center.
- Check after F1: whether the ally's split into 4–6 groups is the same allocator cause.

## Decisions (user)
- **D1** — F5: allow a mid-game station push at `assaultRaw` ≥ 1.5 with center + zone majority, no capitals required? (Conflicts with "center important in mid game" only if the push abandons the center; proposal keeps the capture groups there.)
- **D2** — C2: reduce the off-map reserve (`EnemyPurchaseMath.RESERVE_FLEETS`; purchase cap 480 = 4 × 120)? 118 units never landed. Overlaps [[TODOs/Bugs/Enemy_AI_Fleet_Quality_Spawn_Facing_And_Platforms]] landing order.
- **D3** — F2 keep line value (0.75 proposed) and minimum assault time.

## Decisions taken (user 2026-12-14: "do all the steps")
- D1 → proposal: `CENTER_PUSH_ADVANTAGE` 1.5 with center + zone majority; capture groups not recalled from zones held under attack.
- D2 → no change to `RESERVE_FLEETS`; F4 counts the held ships instead. Revisit after the check battle.
- D3 → `ASSAULT_KEEP_ADVANTAGE` 0.75, `MIN_ASSAULT_SECONDS` 45.

## Implementation (2026-12-14)
- `65182c42a` F3: `EnemyMustSpendRule.MustSpend(..., wasMustSpend)`; release at `RELEASE_COST_SHARE` 0.5 × replacement cost.
- `3e1a29bdb` F1 + F2 + F4 + F5 (one gate method):
  - `EnemyGroupForces.RateAssaultAt(own, value, area, withOwnFleet, heldShipCredits)` → adds own units beyond the reach window (`AddOwnFleetBeyondReach`, `AssaultJoinShips`) and held-ship credits.
  - `HELD_SHIP_ASSAULT_SHARE` 0.5 × `IEnemyEconomyObserver.HeldShipValue` (`EnemyBuildQueue.SumHeldShipValue`).
  - `KeepsAssault(underWay, raw, heldSeconds)`: keep waives capitals, center and plan terms; station pressure and losing-fight retreat still end it. `EnemyGroupCycleInput.AssaultHeldSeconds`.
  - `IsCenterPush` waives capitals + plan. Old end-game capped 2 : 1 term → `CAPPED_END_GAME_ADVANTAGE` 2.
  - Planner: main force in `AssaultBase` → `recall=assault`, `RecallUnlessHeldUnderAttack`.
  - Gate text adds `centerPush`, `assaultJoinShips`, `heldShipCredits`, `assaultHeld`.
- `bb16df456` F7: `EnemyRaidStructuresState.MIN_RAID_SHIPS` 3 (no raid below it; must-spend excepted; raid commits ≥ 3).
- F6 closed without code: 76 `Hold/intercept` losses; 53 in fights rated ≥ 1 (`inFight=True`), 20 below 1. The intercept rating is not inflated; the losses are attrition of a fight held at the center. F1/F2 move that fight to the station.
- Known gap: the F1 rating also counts ships at zones held under attack, which the recall leaves in place.
- Tests: `EnemyAi` 1,314/1,314 (new: `MustSpend_HoldsUntilTheBankFallsUnderTheReleaseLine`, `AssaultRating_CountsTheRecalledFleetAndTheHeldShips`, `KeepsAssault_HoldsBelowTheEntryLineAndForItsMinimumTime`, `CenterPush_NeedsCenterZoneMajorityAndThePushLine`, `ExposedMine_IsNotRaidedBelowTheMinimumRaidBody`). After-run of `battle_gates.py` needs the check battle.
- Reusable guidance: none extracted yet; decide after the check battle whether the keep line / center push belong in [[Rules/ENEMY_AI_CHANGE_RULES]].

## Steps
- [x] 1. F2 + F3 (holds, rule 8). Test each; `battle_gates.py 20261214_190313` baseline kept above.
- [x] 2. F1 assault rating + recall. Test; telemetry fields.
- [x] 3. F4 held ships in the rating.
- [x] 4. F5 (D1 proposal).
- [x] 5. F6 evidence read → closed, no code.
- [x] 6. F7 raid minimum body.
- [x] 7. Added this battle's C7 numbers to the Support Job plan's retreat item.
- [ ] 8. User check battle (2v2, same factions): `canAssault` open ≥ 20 % of mid/late samples when `fleetAdvantage` ≥ 2; no `AssaultBase` stint < 30 s without a losing-fight retreat row; `Hold/intercept` no longer the top loss cause; station damaged before minute 25.

## Files
- `Assets/Scripts/Battle/EnemyAi/Group/EnemyStrategicContextBuilder.cs` — `RateAssaultGate`, `HasAssaultCapitals`, `IsAssaultPlanned`, `PUSH_ADVANTAGE` 2.5, `ASSAULT_KEEP_ADVANTAGE` 2.0.
- `Assets/Scripts/Battle/EnemyAi/Sensing/EnemyGroupForces.cs` — `RateAssaultAt`, `CollectReach`, `UpdateReinforcementCredits`.
- `Assets/Scripts/Battle/EnemyAi/Economy/EnemyMustSpendRule.cs`, `EnemyProductionService.cs` (must-spend input), `EnemyBuildQueue.CountHeldShips`.
- `Assets/Scripts/Battle/EnemyAi/Group/States/EnemyAssaultBaseState.cs` — `MustSpendEndGame` 0.88, `EndGame` 0.885.
- `Assets/Scripts/Battle/EnemyAi/Group/EnemyStrategicDecisionModel.cs` — `IsLosingFight`, `LOSING_FIGHT_DROP` 2.
- `Assets/Scripts/Battle/EnemyAi/Economy/EnemyFactionModel.cs` — `MINIMUM_ASSAULT_CAPITALS` 3.
- Tests: `Assets/Scripts/Tests/Editor/EnemyAi` (category `EnemyAi`). Tools: `Tools/BattleAudit/battle_gates.py`, `fleet_report.py`.
