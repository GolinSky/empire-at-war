---
category: Bugs
status: in-progress
created: 2026-11-30
---
# Enemy AI Battle Review 2026-11-30 (ally passivity, cap spending, rotation, team offense)

## Goal
- Allied AI joins a human's siege of an enemy base instead of holding the centre.
- A rich AI at the cap attacks, even at a loss: damage, sabotage, fleet turnover. No 100k+ banked while idle.
- AIs of one team attack together and flank; defense teamwork already works.
- A rotating fleet does not stall on the first hostile ship on its way.
- AI uses heroes, `Xyston` and flagships.

## Status
- 2026-11-30: plan only. No code changed, no tests run.
- 2026-11-30 (later): user decisions D1–D4 recorded; unit-avoidance causes read in source (G8). Not measured: `Xyston` and hero profile numbers.
- **Online match (23:56–00:43) not analysed:** this PC was the client. AI telemetry is on the host's PC: `%USERPROFILE%/AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry/Loading_20261129_2356*_ai.csv`.
- Player build `0.1.89` (downloaded 2026-11-29 19:24 local; commit `fd7896e36` is 18:24). Build commit not verified.
- 2026-11-30 (impl 1): G1, G2, G4.1–4.3, G7, G8.1–8.2 + 8.4 code done, uncommitted. Tests: `EnemyAi` 874/874, `Balance` 74/74, `ShipRoleValidationTests` 9/9. Not in-game verified.
- **Open:** G9 mark (not built, see G9 note), G3, G6, G5, G8.3. In-game acceptance of G1/G2/G4/G8.

## Battle 2026-11-30 13:30 (Editor, save `MONDAY`, new code) — findings, not fixed
- Log: `Loading_20261130_132957_ai.csv` / `_ai_orders.csv`. `Player0` human Empire + `Player2` AI Empire (UltraHard) vs `Player1`, `Player3` AI Rebellion.
- Human attacks on `Player3` station: #1 ~1000–1170 s (shields 1.0M → 143k, stopped); #2 ~1350–1565 s (station destroyed).
- `Player2` while a siege was detected (~800 s): `RetreatValue` 376 s, `EngageLocal` 174 s, `AssaultBase` 89 s, `Consolidate`/`GuardSite` 48 s.
- L1 G3 regression: 1407 s `mustSpend=True` → `HuntFleet` (0.88) beat joined `AssaultBase` (0.76); the ally left a winning siege (station hull 862k → 5k in 150 s). Fix: a joined assault is the must-spend task.
- L2 `canAssemble=False` with a siege: `EnemyAttackTaskForce.Assemble` needs the AI group alone to beat the station defense at `RequiredAttackRatio` 1.1; allied human ships are not counted → offense off → `Consolidate`/`GuardSite` at the centre (1467, 1488 s; 751–865 s).
- L3 retreat latch: 907–1219 s (312 s) and 1497–1591 s (94 s) "until the gathering point is reached"; during attack #1 the ally retreated the whole time. 1497 s disengage on `localSmoothed=0.273` while `localRaw=1.125` (smoother lag).
- L4 human station not defended: human allies never publish defense requests. At save: `Player1` (end game, 11 ships) attacks the human station; ally holds the centre against a 30–34-ship armada.
- L5 money: `Player2` banked 25k → 118k from 750 s; live 109/120, paid 239/240, `reserveReady` 90–132 population built and waiting. Only 10–12 field ships (capitals) vs enemy team 34.
- L6 flank timer: assault created at 1245 s (own assault, role None) → at 1341 s the 60 s timeout had already passed → `finalLeg=True`, no staging. `StartedAt` must restart when the role becomes Lead/Flank.
- L7 must-spend `HuntFleet` assembling: 9 ships on `Guard` 1420–1450 s waiting for counters; at 1614 s hunt at `fleetAdvantage` 0.70.
- L8 siege by `Orders` from 751 s, 250 s before any damage (attack order given far away).
- **Fixes (2026-11-30, uncommitted, not in-game verified):**
  - L1: must-spend rules skip a joined allied assault (`!JoinsAllyAssault`).
  - L2/L7: `EnemyTaskForceExecutor.AttacksNow` → joined siege or must-spend offense skips `CanAssemble` and the body-ready wait.
  - L3: disengage also needs `LocalRaw <= RetreatAdvantage`; retreat latch ends after `MAX_RETREAT_LATCH_SECONDS` 45 or at once for a joined assault.
  - L4: `AssessHumanAllyStations`: each AI tracks human ally stations (`EnemyStationPressureTracker` per owner) and publishes a team defense request keyed by the human owner.
  - L5: must-spend builds platforms in parallel (ignores `HasPlatformInProgress`). Field cap itself unchanged (design).
  - L6: staging clock restarts when the assault becomes a team assault; a force inside the stand-off counts as staged.
  - L7: must-spend hunts first only at `FleetAdvantage >= 1`, base assault too; fallback hunt 0.845 when nothing else.
  - L8: `Orders` evidence only from a human ship within hull + station reach + its radar range.
  - Tests: `EnemyAi` 903/903 (new: `MustSpend_KeepsAJoinedAlliedAssault`, `Disengage_NeedsTheLiveLocalRatingBelowTheRetreatLine`, `RetreatLatch_EndsAfterItsCapOrForAnAlliedAssault`, `TheStagingClockStartsWhenTheAssaultBecomesATeamAssault`). L2, L4, L5, L8 have no unit test (builder/executor integration); verify in a battle.
- Tests after G3–G9: `EnemyAi` 896/896, `Combat` 378/378, `Ships` 510/510, `Navigation` 431/431, `BattleInput` 493/493, `Balance` 74/74.

## Battle 2026-11-30 14:32 (from `MONDAY`, L1–L8 code) — findings, not fixed
- Log: `Loading_20261130_143237_ai.csv` / `_ai_orders.csv` (times restart at 19 s). AI ship deaths 274: P1 112, P3 76, P2 86.
- N1 G5.3 rear flank kills the helper: P3 (24 ships, `threat=1`, local 0.73–0.86) answered P1's station at 313 s with `path=defenseRear`; the rear point is recomputed whenever the nearest attacker changes (752 → 813 → 764 …), destinations jump (−1700 500) → (1000 2400) → (1000 −450). 320–415 s: ~21 of 24 ships died while moving; 2nd episode 760–860 s. 23 deaths on `defenseRear`.
- N2 G6 transit never fights back: it stops only for enemies in reach ahead; ships fired on from the side or rear fly on (P3 310 s: 22 of 24 moving with contacts, 5 with a target in reach). Also `path=marker` (14 P3 deaths) and `path=hold` (11).
- N3 no goal change: an answered ally request (marker) overrides the group's decision while it fights a different armada on the way; it should fight that armada (or pull back) and resume.
- N4 retreats die: P1 at 150 s lost 9 ships on `Retreat` (navigate, no return fire); 16 retreat deaths total.
- **Fixes (2026-11-30, uncommitted, not in-game verified):**
  - N2: `AttackMoveState.IsRouteBlocked`: an in-reach enemy that `IsAttackingSelf` calls `AttackMoveEngagement.EndTransit()` → whole group fights as a normal attack-move.
  - N1: `EnemyTaskForceExecutor.NeedsRearApproach`: rear point fixed per marker id; no flank when the group has a local threat (start or on the way).
  - N3: `EnemyShipTaskGroup.IsFightingElsewhere`: a non-retreat request is deferred while the local threat stands farther than `REQUEST_RADIUS` + `FleetCohesion.RADIUS` from the request point (`requestDeferred=localFight` in telemetry).
  - N4: `FindWithdrawPoint` returns none when half the group stands in a known hostile's weapon reach → fight in place, no disengage under fire.
  - Tests: `EnemyAi` 903/903, `Combat` 382/382 (new `Transit_EndsForTheWholeGroupWhenAMemberIsShot`), `Ships` 636/636, `Navigation` 436/436. N1, N3, N4 have no unit test.
- Proposed: (1) an in-reach enemy that attacks a member ends transit for the whole group; (2) no rear flank while the group has a local threat, rear point fixed per request; (3) a request yields to a local fight with a force away from the request point; (4) retreat as a firing withdrawal or only with a clear route.

## Progress (2026-11-30)
- [x] G1: count gate removed in `EnemyShipTaskGroup.Evaluate`; offense still needs `FleetAdvantage` (damage matrix) in the rules. Telemetry key `outnumbered` dropped.
- [x] G2: `EnemyAllySiegeLatch` (pure) + `AllySiegeEvidence` flags. `EnemyStrategicContextBuilder.FindAllyAssaultStation` reads allied human ships: `Attack` order on station/platform/defender → `Orders`; weapons on station or `DefendPlatform` → `Damage`; fighting a defender closer to the station than itself → `Fight` (latches after `SUSTAINED_FIGHT_SECONDS` 20). Leave after `LEAVE_SECONDS` 30 without evidence or when the station is gone. Reach = station hull radius + max(station reach, defender `WeaponRange`); new `IWeaponReachFacade` on `StationaryAttackFacade` (stations, platforms).
  - Gap: `AttackMove` orders carry no observable destination → covered only through `Fight`/`Damage`.
  - Telemetry: `siege=orders|damage|fight;humanShips=n;siegeStation=id` (or `siege=none`) in the assault-gate part of `sample` rows.
- [x] G4.1/4.2: `EnemyFieldCapacityRule`: field `FIELD_SHARE` 0.75 of the cap; full cap when `IEnemyAiStateProvider.IsFightingUnequal` (team station pressure, fleet emergency, `FleetAdvantage` < 1, local fight < 1) or a station defense; a flagship (`FLAGSHIP_CAPACITY` ≥ 20) may land above the share. Used in `EnemyFactionController.CanDeployByCapacity`.
- [x] G4.3: counter pick prices slots against `MaxUnitCapacity`, not the free remainder.
- [x] G7: `reserveReady=<population>` (finished, not landed) in `sample` rows (`EnemyBuildQueue.CountReadyCombatCapacity` → `EnemyFactionModel.ReserveReadyCapacity`).
- [x] G8.1: `EnemyProductionStrategy.TryBuyHeroWing`: buys each available, affordable hero wing once the minimum fleet stands; rebuys after loss; outside the wing cap; not while station critical or a priority build waits. Event `heroPurchase`.
- [x] G8.4 profile dump (Editor eval): heroes = strikecraft specialists (confirmed skip cause). **`Xyston` is not** (`scSpecialist=False`) → G8 `Xyston` item 3 refuted; its block is capacity only (fixed by G4.2/4.3).
- [x] G8.2 partial: `XystonSuperlaser` added to `ShipRoleRules.AntiCapitalAbilities`; `Xyston` roles 552 → 4648 (`+AntiCapital`). `Artillery` **not** set: the flag requires `usesArtilleryStandoff = true`, which changes the ship's combat behaviour → needs a user decision. Ability DPS in the profile not added.
- [ ] G9: not built. G4 uses the existing `FleetAdvantage` / `LocalAdvantage` as the strength number; a separate mark would duplicate it with no consumer yet. Note: spec "mark × hull share × shield share × hardpoint share" zeroes a ship with stripped shields → proposal `mark × sqrt(durabilityShare × hardpointShare)`.
- [ ] G3, G6, G5, G8.3: not started.
  - 2026-12-22: G6 item 3 (waypoints around known hostile forces) partly done in [[TODOs/Bugs/Enemy_AI_Crosses_Hostile_Fleet_And_Overrates_Itself]] S3 (`13a1bc7e6`, `c5af74573`): `RouteVia` also rejects legs past a fleet the group cannot beat; hold and strike approach legs use it. Open from G6: transit fights back (N2), other marker types, defense points.

## Evidence
- A: 2026-11-29 21:25, 3459 s, Player build, UltraHard. `Player0` human Rebellion + `Player2` AI Rebellion vs `Player1`, `Player3` AI Empire. `Loading_20261129_212554_ai.csv`, `Player-prev.log`.
- B: 2026-11-29 20:17, 3344 s, Player build. `Player0` human Empire + `Player2` AI Empire vs `Player1`, `Player3` AI Rebellion. `Loading_20261129_201717_ai.csv`.
- C: 2026-11-29 18:25, ~600 s, Editor. Unit counts only.
- Player builds write `_ai.csv` only → no ship positions, no orders.

## Findings and fixes

### G1 Allied AI holds the centre while the human sieges a base
- A: human pressured the `Player3` station 1515–3391 s (shields 1.1M → 0–50k). `Player2`: `Consolidate` / `EngageLocal` at the centre the whole time.
- `Player2`: 13 ships = 119/120 population (11 capitals), `fleetAdvantage` 2.1–3.5, `canAssault=True`, `idleShips=13`. `AssaultBase` only at 2246 s and 2960 s, 10–15 s each.
- Cause: `EnemyShipTaskGroup.Evaluate` (~line 86): `outnumbered = EnemyShipCount >= 3 && EnemyShipCount >= 2 * Ships.Count` → ship count → `canAssemble=False` → all offense off.
- B: `outnumbered=True` in 93 of 207 `Player2` samples.
- Fix: remove the count gate; use the strength mark (G9) with low weight. `JoinsAllyAssault` is never blocked by it.

### G2 Siege detection (user 2026-11-30: no hardcoded distance; check orders; long fight in front of a base = siege)
- Now: `FindAllyAssaultStation` (`EnemyStrategicContextBuilder` ~2913) → ≥ 3 human ships inside `BASE_EXCLUSION_MARGIN` (900). A: true only 1292–1353, 1521–1581, 1642–1657, 3036–3051, 3143 s. B: 24 of 207 samples.
- New rule, any of:
  1. Orders: allied human ships hold `Attack` / `AttackMove` orders on the station, its platforms, or ships defending it.
  2. Damage: allied human ships dealt damage to the station or its platforms in the last N s (hostile station's `EnemyStationPressureTracker`).
  3. Sustained fight: allied human ships fight hostile ships between themselves and the station, inside the defenders' own engagement reach of the station, for ≥ T s.
- Distance comes from weapon ranges and the station's defense reach, not a constant.
- Leave: none of 1–3 for 30 s (proposal).
- Telemetry: `siege=orders|damage|fight;humanShips=n;station=id` on `sample` rows.

### G3 Rich AI at the cap must act (user 2026-11-30)
- End money: A `Player2` 998k, `Player1` 158k at 2700 s; B `Player2` 692k. A `Player2` after 1800 s: 3 ships + 4 platforms in 1650 s.
- Cause: field cap and paid reserve both full → nothing fits → AI idles and saves.
- Rule `mustSpend` = reserve full AND money ≥ one fleet replacement:
  1. Always hold an offensive task: attack one place, then the next. Targets in order: enemy fleet (preferred), retake a lost zone, raid mines/platforms, enemy base.
  2. Whole fleet goes; losses are accepted; `Consolidate`, `Hold` and `RetreatValue` are off unless the own station is pressured.
  3. Goal: apply damage and turn the fleet over so the reserve and money convert into ships.
- Scuttle: AI may destroy its own ship when all hold: engines destroyed or crippled/slow, alone, far from any fight or own asset, and the population is needed (station pressured or reserve waiting).
  - Check for an existing self-destruct path before adding one; never scuttle a hero or unique ship.
- Related open item: [[TODOs/Bugs/Enemy_AI_Battle_Review_2026-11-29]] F8.

### G4 Partial fleet by default, full cap only when needed (D4)
- D4 (confirmed): the AI fields part of the cap in normal play and keeps the rest as paid reserve; it lands up to 120 only for an unequal fight (attack or defense it would otherwise lose).
- Free population stays open for `Executor` / `Viscount` / `MC80Independence` (20–50) → fixes `production-wait reason=capacity` (A+B+C: `Allegiance` 129, `Executor` 91, `MC80Independence` 89, `ViscountDreadnought` 82).
- Fix:
  1. Field target = share of the cap (value → tune), raised to 100 % while a fight's strength mark is below even.
  2. Landing order: flagship first when it is paid and fits.
  3. `EnemyCounterProductionModel.TrySelect`: `resourceCost = max(price/money, capacity/availableCapacity)` → at 1 free slot a 25-population ship costs 25× a 1-slot unit. Rate capacity against the field target, not the free remainder.

### G5 Team offense and flanking (user 2026-11-30)
- Defense teamwork works (A): `Player1` spent 1852 of 2260 s answering `Player3`'s station; the station survived.
- Missing: joint attack and flanking (0 matches for "flank" in `Services/Enemy`, `Entities/EnemyFaction`).
- Fix:
  1. Team attack plan in `TeamAiCooperation`: one target per team; lead AI attacks the front, second AI approaches from the opposite side of the target (flank point = target − lead bearing × stand-off), both start the final leg together.
  2. Human siege (G2) counts as the lead: allied AIs take the flank.
  3. Defense: one AI defends at the station, a free AI flanks the attackers' rear instead of stacking.
  4. D3: no money transfer. A rich AI builds platforms at the allied AI station under siege: behind the station (away from the threat bearing), repair platform first, then armed.
- Check `EnemyStructurePlacementService` for building on allied ground before design.

### G6 Rotation stalls on the first contact (user hunch confirmed in source)
- `AttackMoveState` summary: the ship "stops as soon as an enemy (not strikecraft) is in its own weapon reach; it fights from there and never chases". It flies on only when nothing stays in reach.
- Every AI transfer uses `IssueAttackMove` in a straight line (`EnemyTaskForceExecutor` 514, 621, 793, 835, 1147) → one hostile ship on the way halts each ship that passes it; the fleet strings out and dies in parts.
- `ExecuteDefense` sends ships nearest-first → no convoy.
- `IsRouteSafe` (`EnemyStrategicContextBuilder` ~2606): one straight segment, yes/no; no detour; ignores hostile relays where humans spawn. `SelectAllyDefenseRequest` skips `IsMarkerApproachSafe`.
- Fix:
  1. Transit order: move past contacts and keep firing in passing; stop only for a force that blocks the route or at the destination. New transit flag on attack-move, or `Move` + weapons free.
  2. Convoy: gather, travel at the slowest speed, enter together.
  3. Route waypoints around known hostile forces, hostile relays and static defense.
  4. Transit fight longer than N s → re-decide with the whole group.
- Not measured in a log: Player builds have no orders CSV. Verify with an Editor battle (`_ai_orders.csv`).

### G7 Respawn after losses: yes, paced by build time
- A `Player3` 683–820 s: 3 → 12 ships, 2–3 landings every 25–35 s, purchase ETA 85–135 s.
- Below 90/120 with ≥ 20 paid population off the field: A `Player3` 505 s; B `Player3` 403 s, `Player2` 322 s. Build time vs landing hold not separated.
- Fix: add `reserveReady` (built, not landed) to `sample` rows.

### G8 Why the AI avoids heroes, `Xyston` and flagships
- Counter picks (A+B+C): `Xyston` 0, every hero squadron 0, any squadron except `YWingBomber` 27 and `TIEPunisher` 3 → 0.
- Heroes (Darth Vader, Slave I, Millennium Falcon, Luke Skywalker):
  1. `EnemyProductionStrategy.TrySelectSquadron`: `wingClass == ShipClass.HeroStrikecraft → continue` ("Hero wings are never picked here").
  2. Only path left = counter pick. `EnemyCounterProductionModel.TrySelect` skips `IsStrikecraftSpecialist()` candidates while `StrikecraftCovered`; A: `strikecraftCovered=True` in every row.
  3. Counter pick also needs `HasSquadronRoom` (wings < ships / 2; station and carrier hangar wings count).
  4. `GetCombatValue()` rates hull damage against warships only → a hero wing scores low.
- `Xyston` (`XystonShipData`): `ShipClass` BattleCruiser, 25 population, price 20000, level 5.
  1. `roles: 552` = `AntiStrikecraft | Slow | Fragile`. No `Artillery`, no `AntiCapital` → role data contradicts the design (laser artillery, `VictoryI` replacement).
  2. Profile = `WeaponLoadout` only; `XystonSuperlaser` is an ability → not rated.
  3. Likely `IsStrikecraftSpecialist()` = true (laser-heavy loadout) → skipped like heroes. Not measured.
  4. 25 population never fits at 119/120 (G4.3).
- `Titan` 18 picks, `Executor` 1348 picks, `ViscountDreadnought` 1214, `MC80Independence` 1281 → wanted, blocked by capacity only (G4).
- Fix:
  1. Heroes: own purchase rule: buy each available hero once money allows; rebuy on death. Exempt from the wing cap and from the strikecraft-specialist skip.
  2. `Xyston`: set roles to `Artillery | AntiCapital` (+ `Slow` if true); add ability damage to the profile (superlaser as DPS = damage / cooldown per target class).
  3. Same ability gap applies to other ability-driven ships → list them when implementing.
  4. Dump profiles for `Xyston` and the four heroes (Editor eval) to confirm 2–3 before changing data.

### G9 Strength mark (D1)
- User spec: one cached value per ship type per scenario (offense, defense) from shield regen, DPS, front-arc DPS, speed, hull, shields. Runtime: mark × current hull share × current shield share × remaining-hardpoint share. Simple equation, no per-decision recompute.
- **Low weight in decisions:** the mark advises, it does not veto. It replaces the count gate (G1) and feeds G4's "unequal fight".
- Existing: `UnitCombatProfile` + `ForceComposition` + `CombatMatchup` (damage-matrix rating, `GetCombatValue()`). Keep for counter picks; the mark is the cheap fleet-vs-fleet number.
- Proposal: `offense = sqrt((hull + shields + regen × T) × (dps + frontDps) / 2) × speedFactor`; `defense` = same without `speedFactor`, `T` = typical fight length. Values → tune in tests with built inputs.
- Cache: build once per `UnitTypeId` beside `UnitCombatProfileCatalog`.

## Decisions (user 2026-11-30)
- D1: strength mark as in G9; low weight on decisions.
- D2: very bold: whole fleet, one place then another; fleet focus preferred (G3).
- D3: no money transfer; platforms behind the allied station during a siege (G5.4).
- D4: yes; partial fleet by default, full cap for unequal fights (G4). Reading confirmed by user 2026-11-30.

## Order
1. G1 + G2 (ally joins the siege).
2. G8 data + hero rule (small, isolated).
3. G9 mark → G4 → G3.
4. G6 rotation.
5. G5 team offense, flanking, platforms.
6. G7 telemetry.

## Tests
- Category `EnemyAi`; `Navigation` for the transit order (G6); `Balance` if `Xyston` roles change. Read `Rules/TEST_GUIDELINES` first. No tuned values pinned.
- Related: [[TODOs/Bugs/Enemy_AI_Battle_Review_2026-11-29]], [[TODOs/Bugs/Enemy_AI_Station_Push_And_Ally_Assault]], [[TODOs/Bugs/Enemy_AI_Audit_Fixes]].

## Files
- `Assets/Scripts/Services/Enemy/EnemyShipTaskGroup.cs`, `EnemyStrategicContextBuilder.cs`, `EnemyTaskForceExecutor.cs`
- `Assets/Scripts/Services/Enemy/EnemyProductionStrategy.cs`, `UnitCombatProfileCatalog.cs`, `TeamAiCooperation.cs`, `EnemyStructurePlacementService.cs`
- `Assets/Scripts/Entities/EnemyFaction/Models/Combat/EnemyCounterProductionModel.cs`, `UnitCombatProfile.cs`
- `Assets/Scripts/Entities/EnemyFaction/Models/EnemyStrategicDecisionModel.cs`
- `Assets/Scripts/Entities/Ship/StateMachine/AttackMoveState.cs`
- `Assets/Settings/Data/Ship/Empire/XystonShipData.asset`
