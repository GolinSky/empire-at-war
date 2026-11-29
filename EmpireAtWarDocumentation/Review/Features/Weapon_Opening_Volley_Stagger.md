---
category: Features
status: review
created: 2026-11-29
updated: 2026-11-29
acceptance: pending-user
---
# Weapon Opening Volley Stagger

## Goal

- Mounts of one ship stop opening fire on the same frame (reported on Executor, 2026-11-29).
- Sustained DPS, reloads and weapon data stay unchanged.

## Finding (source, 2026-11-29)

- Not a logic bug: the code does what it was written to do. No stagger exists for the first shot.
- Chain: target change → `WeaponComponent.CancelWaits()` → `Array.Clear(_retryAt)` → next `Tick()` queues every ready mount → all salvos start in one frame.
- `CancelWaits()` callers: `RefreshShipsNear`, `SwitchMainCandidates` (attack order), `InvalidateCandidates`, `AddGroupCandidates` (new contact).
- `Initialize()` also creates `_retryAt` as all zeros.
- Lockstep then persists: `TryStartScheduledSequence` starts `_profile.Reload × multiplier` with no randomness → same-type mounts fire together every cycle.
- Existing randomness covers only failed picks: `DelayRetry` / `AttackOrDelay` → 0.25–0.5 s (`MIN_RETRY_INTERVAL`, `MAX_RETRY_INTERVAL`).
- Turreted mounts (`TurnRate > 0`) already desync by their turn time; fixed mounts do not.
- Worst on Executor: most mounts, few weapon types, 1-shot salvos since [[Done/Optimization/Bolt_Noise_Reduction]].

## History

- [[Done/Optimization/Weapon_Cadence_Spread_Plan]] (reverted by user 2026-11-24) added ±10% reload spread per salvo and explicitly kept "first volley still simultaneous".
- The revert covered the whole session (reloads, speeds, DPS ×4/×2). No recorded objection to the spread itself.
- This plan is narrower: opening offset only, no reload or data change.

## Decision

- Chosen: one random start delay per idle mount when the ship's targets change.
- Why: equal reloads keep the offsets → fire stays rolling for the whole engagement with one roll; DPS-neutral.
- Avoid: per-salvo reload spread (changes cadence/visual stock sizing, part of the reverted pass); delaying mounts that are reloading (costs DPS when contacts change often); weapon data edits.

## Implementation

1. `WeaponComponent`: add `private const float OPENING_SPREAD = 0.75f;` (seconds, tune in game).
2. `CancelWaits()`: per hardpoint, `_retryAt[i] = hardPoints[i].IsBusy ? 0f : Time.time + UnityEngine.Random.Range(0f, OPENING_SPREAD);`
   - Busy (reloading/emitting/turning) mounts → `0` as today → fire the moment reload ends.
   - Idle mounts → spread over 0–0.75 s.
3. No change to `WeaponHardPoint`, `AttackSequenceState`, `CombatAttackCoordinator`, `WeaponsData.asset`.

## Important Values

- `OPENING_SPREAD` 0.75 s → mean opening delay 0.375 s per idle mount, once per engagement.
- Open (user, in game): flat 0.75 s leaves a visible 0.75 s pulse each cycle on long-reload mounts. Alternative if it still reads as a volley: `Random.Range(0, Reload × 0.5)` per mount → continuous ripple, slower opening.

## Edge Cases

- Player attack order on a target in range → idle mounts answer 0–0.75 s later.
- Frequent new contacts → only idle mounts are re-rolled; firing mounts keep their rhythm.
- Target dies, all mounts idle → next target → new roll (re-spread, no re-sync).
- Cloak ends: `CommitTargetSelection` returns early while cloaked without a retry delay → all mounts fire together on decloak. Out of scope; add a roll in `OnModifiersChanged` only if the user sees it.
- Ion disable ends: refused starts already go through the 0.25–0.5 s retry → already spread.
- Single-mount units (fighters) → one mount, nothing to desync; delay ≤ 0.75 s once per target change while idle. Check strafing runs in game; exempt strikecraft (`_attackerClass.IsStrikecraft()`) if attack runs feel late.
- Uses `UnityEngine.Random`, same as retry delays and hit rolls.

## Tests

- Category `Combat`. Review `WeaponCandidateTests`, `WeaponCadenceTests`, `WeaponTurnRateTests`, `WeaponRangeTests`: any test expecting a shot on the first tick after a target is added must advance time past `OPENING_SPREAD` or read the constant.
- New: after a new contact, idle mounts start within `OPENING_SPREAD`; a reloading mount fires at reload end with no added delay.
- Do not assert exact start times (random); assert the bound and eventual start.

## Files

- `Assets/Scripts/Components/Weapon/WeaponComponent.cs` (`CancelWaits`, line ~1015)
- `Assets/Scripts/Components/ViewComponents/Health/WeaponHardPoint.cs` (read only: `IsBusy`, `TryStartScheduledSequence`)
- `Assets/Scripts/Tests/Editor/Combat/`

## Outcome (2026-11-29)

- Implemented as planned: `WeaponComponent.OPENING_SPREAD = 0.75f` (internal const); `CancelWaits()` rolls idle mounts, busy mounts → `0`.
- Extra trigger found: the first `Tick()` after a ship comes near runs `RefreshShipsNear()` → `CancelWaits()` → re-roll of idle mounts. Same spread, no extra delay beyond 0.75 s.
- Tests: `WeaponCandidateTests` — added `NewContact_IdleMountsOpenWithinSpread_ReloadingMountIsNotDelayed`; `ApplyTargetSelection_RebuiltCandidates_…` and `TargetSelectionBatch_ThrowingRequest_IsNotReplayed` now call `SkipOpeningSpread()` (clears `_retryAt`, parks `_groupSortAt`) before `Tick()`.
- Ran: `-TestName WeaponCandidateTests` 28/28; `-Category Combat` 367/367. Other categories not run.
- Guidance: no reusable rule; the test helper pattern is local to `WeaponCandidateTests`.

## TODO

- [x] Implement steps 1–2.
- [x] Update/add `Combat` tests; run `-Category Combat`.
- [ ] User in-game check: Executor opening volley; decide flat 0.75 s vs reload-scaled → [[TODOs/User_Acceptance_Queue#Gameplay and Balance]].
