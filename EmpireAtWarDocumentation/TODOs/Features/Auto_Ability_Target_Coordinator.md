---
category: Features
status: in-progress
created: 2026-11-30
tags:
  - features
  - abilities
  - auto-power
  - optimization
---
# Auto Ability Target Coordinator

## Goal

- One battle-wide service decides the target of every automatic targeted ability, for all ships of all owners.
- A target the player chose (ability pick, cast order, attack order) is the ship's priority and is never overridden.
- One enemy ship is never tractored by several ships; a nearly dead ship never takes two lasers.
- Cheaper than today: one snapshot per interval, one target search per activation.

## Status

- 2026-11-30: plan only, from a source review. No code changed, no tests run.
- 2026-11-30: user decided `D1`–`D4` (below). Order: centralized system first, target rules on top of it.
- 2026-11-30: assumptions `A1`–`A5` confirmed. Coordinator, claims, target rules, `D1` and `D4` implemented → see `Progress`.
- 2026-11-30: `B7` online code done (attack target replicated). `B5` done: Laser Beam role `Target` (data). Open: `Abilities` + `ExecutorShipTests` run for `B5`, two-machine online check, user battle check.

## Progress (2026-11-30)

### Done

- `AbilityTargetCoordinator.FindTarget(caster, slot)` → the only automatic target pick; `AutoPowerDecider` (player and AI) calls it.
- `AbilityTargetClaims` → running claims from `ShipAbilityService.StateChanged` (manual, automatic, replicated starts), reservations for picked targets (`2 × decisionInterval`), release on stop and `EntityRemoved`.
- Manual priority: open target pick or `CurrentOrder == UseAbility` → no automatic targeted start (`B1`, `B2`).
- `D1`: attack target in range → used; out of range → `WaitsForOrderedTarget` abilities wait, the others pick at once; invalid → own pick (`B4`). Same rule on the authority in `ShipAbilityService.Execute(automatic)`.
- `D2`: Tractor Beam `Exclusive`. `D3`: Superlaser, Proton/Laser Beam, Composite `UntilLethal`; stations and structures unlimited (`B6`).
- `D4`: `Target`-role abilities neither block nor wait for other abilities (`B3`).

### Changed from the plan

- No request queue: `FindTarget` answers at once and reserves the target. Why: keeps the existing 2-check timing and the per-frame caster budget; fewer types. Cost: ships pick in check order, not by a global sort.
- Pending cast detected by `CurrentOrder == UseAbility`, no new facade members. Cost: every automatic targeted ability of that ship waits during the approach, not only the cast one.
- `WaitsForOrderedTarget` is also `true` for Concentrate Fire and Assault. Why: both act on the ship's own attack target; Assault would redirect the player's attack order to its own pick.
- No new `AutoPowerReason` values.

### Verification

- Unity recompile → 0 errors.
- EditMode, explicit off: `Abilities` 294/294; `EnemyShipAbilityControllerTests` 9/9; `RealEntityCompositionTests` 40/40. Full suite not run.
- New: `AbilityTargetClaimsTests`, `AbilityTargetCoordinatorTests`. Updated: `IonPulseTargetPriorityTests` (4 expectations changed for `D1`/`A2`, 1 test added), `ShipAbilityServiceTests`, `EnemyShipAbilityControllerTests`, `RealEntityCompositionTests` (construction only).
- Not covered by a test: `D4` in `AutoPowerDecider` (needs an auto-power facade and combat profiles). Not checked in game.

### Second pass (2026-11-30)

- [x] `D4` test: `EnemyShipAbilityControllerTests.RunningTargetAbility_DoesNotHoldBackAnotherAbility` (rule path; the role path in `Choose` has no direct test).
- [x] `B8`: `AutoPowerCombatSnapshot.CaptureIfStale()` → one capture per `decisionInterval` for all owners (`Time.time`).
- [x] `A2` guard, verified in source: `OrderCursorService` shows the refused cursor over an enemy that fails `IsValidTarget`; `SubmitTarget` rejects the click → `TargetRejected` → `AbilityTargetingSfx` + `AbilityTargetingNotifier`. Not checked in game.
- [x] Docs: [[Architecture/Ship_Ability_Readiness_Targeting_And_Lifecycle]], [[GameDesign/Abilities_And_Superweapons]].
- Tests after this pass: `Abilities` 294/294, `EnemyShipAbilityControllerTests` 11/11, `RealEntityCompositionTests` 40/40.
- Dropped: reused entity list in `TryRequestActivation`. Why: the list travels inside a player command; one small allocation per automatic start.

### Remaining

- [x] `B5`, 2026-11-30: user chose Option 1. `ShipAbilityCatalog.asset`: `LaserBeam = 10` and `ExecutorLaserBeam = 33` `autoPower` `Weapons` (2) → `Target` (3). Only the Executor carries a Laser Beam (`33`); id `10` is unused. Both use `ProtonBeamSettings` → `UntilLethal`, `WaitsForOrderedTarget` already apply.
  - Effect: an ordered station → waits for range, then fires; no order → own pick (warships first, strikecraft only when nothing else is in range).
  - Rejected Option 2 (station siege counts as engaged): would also fire Boost Weapon Power / Power to Main Batteries on ~44 ship types during sieges → a balance change.
  - Verified: Unity reads both entries as `Target` after refresh + reserialize. Tests not run: runner busy with another session (`Abilities`, `ExecutorShipTests` pending).
- [x] Online (`B7`) code, 2026-11-30: `UnitOrderStateMessage.TargetId` carries the host's attack-order target; `HostUnitOrderSender` resends on target change; `ClientUnitOrderReceiver` → `IUnitOrderReplicaFacade.ApplyReplicaOrder(order, attackTarget, isNewOrder)`; `ShipOrderRunner.AttackTarget` returns the replica target on clients. Client coordinator now applies the same `D1` rule as the host → no refused re-requests.
  - Changed from Phase 4: client keeps its own pick (host re-validates) instead of a host-assigned target; no "open request" guard. Why: with the same rule on both sides refusals are rare, and the 2-check confirmation already spaces requests ≥ 1 s.
  - Squadrons ignore the field: they already replay the host's attacks (`ClientCombatEventReceiver.OnAttack`).
  - Side effect: client `FocusFireCounterUiController` now sees own ships' attack targets.
  - Tests: `ReconnectOrderBaselineTests` 3/3 (baseline carries `TargetId`), `AbilityTargetCoordinatorTests` 11/11, `RealEntityCompositionTests` 40/40. Not checked on two machines.
- [ ] Online check on two machines: client Xyston attacking an out-of-range ship → Superlaser waits, no repeated requests in the client log.
- [ ] User battle check (see `User Acceptance`).

The `Flow` and `Implementation` sections below are the original plan; `Progress` is the current state.
- Related: [[TODOs/Bugs/Tractor_Beam_Not_Interactable]] (finding `B1` is a repro candidate), [[Done/Refactoring/Auto_Power_Refactor]], [[Architecture/Ship_Ability_Readiness_Targeting_And_Lifecycle]].

## How It Works Today

- `PlayerAutoPowerService` (local player) and one `EnemyShipAbilityController` per AI each own an `AutoPowerDecider`.
- Every `decisionInterval` (`0.5 s`) each owner calls `AutoPowerCombatSnapshot.Capture()`, then checks `castersPerFrame` (`4`) casters per frame.
- Per caster: `AutoPowerDecider.Check` → wanted role → `AutoPowerCombatSnapshot.FindTarget(caster, definition)`.
- `FindTarget`: live attack-order target → only candidate (in range and valid → it, else `null`). No attack order → `IShipAbilityTargetPriority` rank, else nearest non-strikecraft.
- Each caster picks alone. Nothing records who already targets what.
- Automatic targeted abilities (`requiresEnemyTarget: 1`):

| Ability | Role | Range | Active / recovery |
|---|---|---|---|
| Superlaser (`XystonSuperlaser = 58`) | `Target` | 1000 | 6 s / 60 s, start delay 10 s |
| Tractor Beam (`22`) | `Target` | 500 | 20 s / 25 s |
| Ion Pulse, Proton Beam, Composite Beam, Assault, Concentrate Fire ×2, Ion Shot | `Target` | 100–1000 | — |
| Laser Beam ×2 | `Weapons` | 500 / 1500 | 8 s / 50 s |

- Xyston: `BattleCruiser`, abilities `[58, 22]` → Superlaser slot first, Tractor Beam second.

## Findings

Confirmed = read in source. Not reproduced in game.

| # | Finding | Evidence |
|---|---|---|
| B1 | **Confirmed.** Auto power fires an ability while the player is still picking its target. Press → `HoldManual` for `manualActionDelay` (`2 s`) only. Pick takes > 2 s → auto fires at its own target → slot `Recovering` → the player's click → `TargetRejected`. Fits "Tractor Beam sometimes not available". | `PlayerAutoPowerService.HandleManualAction`, `AutoPowerMonitor.HoldManual`, `ShipAbilityService.SubmitTarget` |
| B2 | **Confirmed.** Player picks an out-of-range target → ship flies to it (`CurrentOrder == UseAbility`). `FindTarget` sees no Attack order → picks its own target and fires. On arrival `TryActivate` fails silently. Superlaser → lost for 60 s. | `ShipOrderRunner.CastAbility` / `CompleteOrder`, `AutoPowerCombatSnapshot.FindTarget` |
| B3 | **Confirmed.** One ability at a time: while Tractor Beam runs (20 s) the Superlaser cannot auto-fire, even at the attack-order target (`otherActive` → only `Shields` allowed). Tractor is active 20 of every 45 s. | `AutoPowerDecider.Check` |
| B4 | **Confirmed.** Attack-order target not usable by the ability (out of range, or wrong class) → `FindTarget` returns `null` → the ability waits for the whole order. | `AutoPowerCombatSnapshot.FindTarget` |
| B5 | **Confirmed.** Laser Beam (role `Weapons`) on an ordered station with no warship near never auto-fires: `Assess` rates grid units only, stations are outside the grid → `meaningful` false. | `AutoPowerCombatSnapshot.Assess`, `ChooseRole` |
| B6 | **Confirmed.** No coordination: every ISD in a group tractors the nearest lower-class ship; every laser ship picks the same top-ranked target. Tractor slows multiply (`0.25 × 0.25`). | `FindTarget`, `CombatModifiers.SpeedMultiplier` |
| B7 | **Confirmed.** Online client: `AttackTarget` is `null` on replicas → client picks its own target; host `Execute(automatic)` swaps in the order target and silently skips when out of range. Client logs `Activated` and re-requests every check. | `ShipOrderRunner.AttackTarget`, `ShipAbilityService.Execute` / `TryRequestActivation` |
| B8 | **Confirmed (perf).** Shared `AutoPowerCombatSnapshot` (singleton) is rebuilt once per owner per interval (player + every AI). `FindTarget` runs up to 3× per activation (2 confirmation checks + recheck). `TryRequestActivation` allocates `new[] { caster.Entity }`. | `PlayerAutoPowerService.PostTick`, `EnemyShipAbilityController.StartDecision`, `AutoPowerDecider.Choose` |
| B9 | **Likely.** Auto power owns Tractor Beam during a fight: fires at the first valid ship, owner cannot cancel (`CanPlayerCancel` false), beam ends early when the target leaves 500 → full 25 s recovery. | [[TODOs/Bugs/Tractor_Beam_Not_Interactable]] cause 1 |

## Decisions (user, 2026-11-30)

- `D1` Player-chosen target = the ship's priority.
  - Laser beams wait for the attack-order target until it is in range.
  - Every other ability never waits: attack target usable now → it; otherwise its own pick at once.
  - Ability target pick: an invalid target cannot be selected. Guard exists (`ShipAbilityService.IsValidTarget` → `TargetRejected`); keep it, verify the hover feedback.
- `D2` Tractor Beam: one beam per enemy ship across all my ships, enforced by the central system.
- `D3` Lasers: a station may take every laser. A ship never takes more lasers than its remaining shields + hull need (ship at 10% → one laser).
- `D4` Tractor Beam and Superlaser run together on one ship: different systems.
- Order of work: central system first, target rules second.

### Assumptions (confirmed by user 2026-11-30)

- `A2` addition: the ability target pick must make a wrong target impossible to select (Phase 2 step 7 verifies the guard and its UI feedback).

- `A1` "Laser beams" = Superlaser, Laser Beam ×2, Proton Beam, Composite Beam.
- `A2` Laser with an attack target it can never hit (Superlaser vs corvette or fighters) → own pick, no waiting. Waiting there would last the whole order.
- `A3` A manual tractor pick on an already tractored ship stays allowed; only automatic beams are limited.
- `A4` Structures (`ShipClass.Structure`) count as stations for the laser rule.
- `A5` Two ships both ordered to attack one nearly dead ship → both lasers fire at it. The one-laser limit applies only when the ship picks by itself.

## Design

![[Auto_Ability_Target_Coordinator.png]]

- Diagram source: `Logs/Diagrams/auto_ability_target_coordinator/` (gitignored; re-render with `unity command diagram_render`).
- Shape: battle service behind an interface (`IAbilityTargetCoordinator`), registered in `SkirmishScope`. One instance for all owners.
- Rule: no code outside the coordinator chooses an automatic ability target.

### Types

| Type | Role |
|---|---|
| `IAbilityTargetCoordinator` / `AbilityTargetCoordinator` | Collects requests, resolves them in one global order, answers assignments. Owns the snapshot capture cadence. |
| `AbilityTargetClaims` | Ledger: target → running and reserved abilities (caster, sharing, expected damage). Pure C#. |
| `AbilityTargetSharing` | `Shared` (default), `Exclusive` (Tractor Beam), `UntilLethal` (laser beams). Virtual `ShipAbilitySettings.TargetSharing`. |
| `ShipAbilitySettings.WaitsForOrderedTarget` | Virtual, `false`; `true` on laser beam settings (`D1`). |
| `IShipAbilityDamageEstimate` | Laser settings → `EstimateDamage(caster, target)` (`damage × class scale`). Only for `UntilLethal`. |
| `IUnitOrderObserverFacade` | + `PendingAbilityId`, `PendingAbilityTarget` (ship and squadron). |
| `AutoPowerCombatSnapshot` | Keeps grid + `Assess`. `FindTarget` / `FindPriorityTarget` move to the coordinator. |
| `AutoPowerDecider` | Asks the coordinator; no target logic. |

### Flow

1. Once per `decisionInterval` the coordinator captures the snapshot (one capture for all owners).
2. `AutoPowerDecider.Check`, role wanted, targeted slot ready → `Request(caster, slot)` → no target yet → reason `AwaitingTarget`.
3. Coordinator sorts open requests, resolves `targetRequestsPerFrame` per frame, records a reservation.
4. Next check (0.5 s later, replaces the 2nd confirmation check) → `TryGetAssignment` → validate that one target (`CanTarget`, range) → activate.
5. `ShipAbilityService.Activated` → reservation becomes a claim. Slot leaves `Active` (`StateChanged`) or entity removed → claim released.

- No added delay: today's 2 confirmation checks already take 2 intervals.
- Manual and AI-direct activations also raise `Activated` → the ledger sees every running targeted ability.

### Resolve Order

1. Manual intent (never searched, never overridden):
   - Ability in targeting mode for this caster (`IsWaitingForTarget`, `PendingCasters`, `PendingAbilityId`) → no assignment (`B1`).
   - Pending cast (`PendingAbilityId` == slot) → no assignment; `ShipOrderRunner` fires on arrival. Target reserved in the ledger (`B2`).
2. Attack-order target `T`:
   - `T` valid and in range → `T`, for every ability.
   - `T` valid, out of range → laser beams wait (reservation kept); other abilities → free pick.
   - `T` not valid for the ability → free pick (`A2`).
3. Free picks, sorted: `UntilLethal` before `Exclusive` before `Shared`, then caster hull tier descending, then entity id.

### Target Rules (on top of the coordinator)

| Ability group | Sharing | Rule |
|---|---|---|
| Tractor Beam | `Exclusive` | Target with an automatic or manual tractor claim → skipped by automatic casters. |
| Laser beams, target = station or structure | `UntilLethal` | No limit. |
| Laser beams, target = ship | `UntilLethal` | Skipped when claimed expected damage ≥ remaining shields + hull. |
| Everything else | `Shared` | No limit (Concentrate Fire wants one target). |

- The limits apply to free picks only. A laser ordered onto a ship that is already covered still fires at it (`A5`): the player's target is the priority.
- Free-pick filter, cheap first: class rule (`IShipAbilityTargetRule`) → range → claims → hostile/visible (`IsVisibleHostile`).
- Free-pick rank: `IShipAbilityTargetPriority` → the caster's current weapon target → nearest.
- Greedy by sorted order; no optimal matching (request counts are small).

### Abilities On One Ship (`D4`)

- `Target`-role abilities ignore each other: Tractor Beam active → Superlaser may start, and the reverse.
- Power roles (`Shields`, `Weapons`) keep today's rule.

### Optimization

| Today | After |
|---|---|
| Snapshot rebuilt per owner per 0.5 s | Once per 0.5 s |
| Up to 3 spatial searches per activation | 1 |
| Search for casters under an attack order | None (direct check of one target) |
| Vision check before class and range | Class → range → claims → vision |
| `new[] { caster.Entity }` per auto request | Reused single-entity list |

- New tuning: `AutoPowerTuning.targetRequestsPerFrame` (start `8`), reservation lifetime `2 × decisionInterval`.

## Implementation

### Phase 1 — central system (behaviour unchanged except manual priority; fixes B1, B2, B8)

1. [ ] `IUnitOrderObserverFacade`: add `PendingAbilityId`, `PendingAbilityTarget`; implement in `ShipOrderFacade`, `SquadronOrderFacade`.
2. [ ] `AbilityTargetClaims`: add / release by caster / release by target; query by target and sharing.
3. [ ] `AbilityTargetCoordinator`: request queue, global resolve order, reservations; subscribes `Activated`, `StateChanged`, `IEntityLocator.EntityRemoved`.
4. [ ] Move `FindTarget` / `FindPriorityTarget` out of `AutoPowerCombatSnapshot`; expose `CollectNearby` + station list.
5. [ ] Manual intent in the coordinator: targeting mode and pending cast block the automatic start.
6. [ ] `AutoPowerDecider`: `Request` / `TryGetAssignment` only; new `AutoPowerReason` values `AwaitingTarget`, `ManualTargetPending`, `TargetTaken`.
7. [ ] Coordinator owns `Capture()`; remove the calls in `PlayerAutoPowerService.PostTick` and `EnemyShipAbilityController.StartDecision`.
8. [ ] Register in `SkirmishScope`; inject into `PlayerAutoPowerService` and `EnemyShipAbilityController` (`AiPlayerScope`).

### Phase 2 — target rules (fixes B3, B4, B5, B6)

1. [ ] `AbilityTargetSharing` + `ShipAbilitySettings.TargetSharing`: Tractor Beam → `Exclusive`; laser beams → `UntilLethal`.
2. [ ] `IShipAbilityDamageEstimate` on `SuperlaserSettings`, `ProtonBeamSettings`, `CompositeBeamSettings`; station and structure exempt.
3. [ ] `ShipAbilitySettings.WaitsForOrderedTarget`: `true` on laser beams; coordinator applies the `D1` table.
4. [ ] `ShipAbilityService.Execute(automatic)`: stop swapping in the attack target; the coordinator's target is final (host re-validates it).
5. [ ] `D4`: `Target`-role slots ignore `otherActive` from other `Target`-role abilities.
6. [ ] `B5`: Laser Beam fires at an ordered station with no warship near → move Laser Beam to role `Target` (data) or count a hostile station as engaged; pick during implementation.
7. [ ] Verify the ability-pick guard in the UI: invalid target shows the refused cursor/hover and cannot be clicked through.

### Phase 3 — optimization

1. [ ] Per-frame request budget (`targetRequestsPerFrame`).
2. [ ] Reused single-entity list in `TryRequestActivation` / `TryRequestCancel`.
3. [ ] Measure: profiler marker on `AbilityTargetCoordinator.PostTick`; compare with today's `AutoPowerDecider.Check` in a large battle.

### Phase 4 — online (fixes B7)

1. [ ] Automatic targeted requests carry no client-picked target; the host coordinator assigns.
2. [ ] Client stops re-requesting while a request is open.

### Phase 5 — docs

1. [ ] Update [[Architecture/Ship_Ability_Readiness_Targeting_And_Lifecycle]] and [[GameDesign/Abilities_And_Superweapons]] (automatic targeting rules).
2. [ ] Close or update [[TODOs/Bugs/Tractor_Beam_Not_Interactable]] after the user confirms `B1` was the cause.

## Tests

- Categories: `Abilities`, `EnemyAi`, `Composition`.
- New `AbilityTargetClaimsTests`: exclusive claim blocks a second caster; release on stop, caster death, target death; `UntilLethal` frees the target while claimed damage < remaining health.
- New `AbilityTargetCoordinatorTests`:
  - targeting mode open past the manual hold → no automatic start (`B1`);
  - pending cast → no automatic start; cast fires on arrival (`B2`);
  - laser, attack target valid and out of range → waits; tractor in the same case → own pick (`D1`);
  - attack target in range → every ability uses it;
  - five tractor casters, one target → one beam; five casters, two targets → two beams (`D2`);
  - two lasers, one ship at 10% → one laser; two lasers, one station → both (`D3`);
  - Tractor active → Superlaser still starts (`D4`);
  - request budget: limits, order, eventual completion (no wall-clock assert).
- Update: `AutoPowerRulesTests`, `EnemyShipAbilityControllerTests`, `IonPulseTargetPriorityTests`, `ShipAbilityServiceTests`, `RealEntityCompositionTests` (constructors, `FindTarget` callers, 2-check timing).
- Damage and timing values read from `ShipAbilityCatalog`, never literal ([[Rules/TEST_GUIDELINES]]).

## Edge Cases

- Reserved target dies or cloaks before activation → reservation dropped → new request.
- Caster destroyed while its beam runs → claim released via `EntityRemoved`.
- Tractor ends early (target leaves range) → claim released at once → another caster may take the target.
- Player manually tractors a claimed target → allowed (`A3`); the ledger records it; automatic casters skip it.
- Laser waiting for an attack target that dies → attack order ends or retargets → next request resolves normally.
- Host AI takeover rebuild (`StopForRebuild`) → claims of rebuilt ids released.
- Save load → ledger empty (active abilities are saved as `Recovering`).
- Allied players and AI share one ledger → an ally's tractor also blocks a second automatic tractor.

## Files

- `Assets/Scripts/Services/ShipAbilities/AutoPowerDecider.cs`, `AutoPowerCombatSnapshot.cs`, `PlayerAutoPowerService.cs`, `ShipAbilityService.cs`, `ShipAbilitySettings.cs`, `AutoPowerTuning.cs`, `AutoPowerReason.cs`
- `Assets/Scripts/Services/Enemy/EnemyShipAbilityController.cs`
- `Assets/Scripts/Entities/BaseEntity/EntityFacades/IUnitOrderObserverFacade.cs`, `Assets/Scripts/Entities/Ship/EntityFacades/ShipOrderFacade.cs`, `Assets/Scripts/Entities/Ship/Orders/ShipOrderRunner.cs`, `Assets/Scripts/Entities/Squadron/EntityFacades/SquadronOrderFacade.cs`
- `Assets/Scripts/Services/ShipAbilities/Abilities/TractorBeam/`, `Superlaser/`, `ProtonBeam/`, `CompositeBeam/`
- `Assets/Scripts/Services/VContainer/Scopes/SkirmishScope.cs`, `Scopes/Players/AiPlayerScope.cs`
- `Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset`
- New: `Assets/Scripts/Services/ShipAbilities/IAbilityTargetCoordinator.cs`, `AbilityTargetCoordinator.cs`, `AbilityTargetClaims.cs`, `AbilityTargetSharing.cs`, `IShipAbilityDamageEstimate.cs`

## User Acceptance (after implementation)

- Xyston: press Superlaser, wait 5 s, click a target → fires at it.
- Xyston: pick an out-of-range Superlaser target → ship approaches and fires at that target.
- Xyston attacking a station → Superlaser waits for range, then hits the station, even while Tractor Beam runs.
- Five ISDs near one frigate → one tractor beam on it.
- Two Xystons, one nearly dead capital → one Superlaser on it; both fire at a station.
