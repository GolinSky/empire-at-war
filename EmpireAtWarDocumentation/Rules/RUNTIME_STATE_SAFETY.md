---
tags:
  - rules
  - tests
  - combat
updated: 2026-11-28
---
# RUNTIME_STATE_SAFETY

## Goal

- One wrong field must not stop a whole battle system for the rest of the match.
- Tests must cover every way a target or reference is cleared, not only the way the feature sets it.

## Incident (2026-11-27, build 0.1.86)

- `WeaponComponent.get_IsStrikecraftOrdered` threw `NullReferenceException` 1,129 times in one `Player.log`.
- Cause: commit `1997736c4` (2026-11-23) added `_mainIsOrdered` next to `_mainAttackData`. It reset the flag at 4 of 5 clear sites; `RebuildCandidates` (destroyed main target) kept the flag.
- Trigger: direct attack order (`AttackTargetState`, `StationaryAttackFacade`) → target dies → candidate rebuild before the order ends. The AI issues the same orders.
- Amplifier: `TargetSelectionBatch.Process` cleared its request list only after the loop → the bad request replayed every frame.
- Impact: every weapon stopped retargeting, and the rest of `CombatAttackCoordinator.LateTick` (queued shots, impacts) was skipped. One local match: frozen from 6,251 s to the log end; AI fleets died while dealing almost no damage.
- Fix: `WeaponComponent.SetMainTarget(target, isOrdered)` is the only writer of both fields; `Process` clears requests in `finally`.

## Rules

- **Paired state has one writer.** A flag or index that describes a reference (`_mainIsOrdered` → `_mainAttackData`) is written only by one method that sets both. Never assign either field directly elsewhere.
- Prefer deriving the flag from the reference (store the `AttackType` with the target) over a separate bool.
- Adding a field next to an existing reference → grep every `_ref = null` / `_ref = x` site and update each one in the same change.
- **Per-frame batches must not replay a failed entry.** Clear a request list in `finally` when its producers re-queue every frame (`TargetSelectionBatch`). The exception still propagates (fail-fast); only the replay stops.
- Don't clear in `finally` when the entries are one-shot events (entity added/removed): dropping them loses state silently. Fix the cause instead and note the risk.
- No `try/catch` that swallows; no null guard at the reader to hide broken state.

## Tests

- For every new field paired with a target, test each clear path: reset, remove-by-entity, release, **target destroyed + candidate rebuild**, replica reset.
- Destroyed-target tests must cover every `AttackType` the code distinguishes (`Base`, `MainTarget`, `OrderedTarget`), not only `Base`.
- Batch processors: one test where a request throws → assert the queue is empty after `Process` (`WeaponCandidateTests.TargetSelectionBatch_ThrowingRequest_IsNotReplayed`).
- Corrupt state on purpose through reflection to prove the batch guard; don't rely on the original bug still existing.

## Why 5,000+ tests missed it

- Unit tests drive one component; no EditMode test runs `AttackTargetState` + `WeaponComponent` + a target death together.
- `Simulation` fixtures test battle math, not real weapon components.
- Real battles run only in Play Mode, which CI and agents don't run.
- Jenkins builds players without running tests, and nobody checks `Player.log` after playtests.

## Playtest Log Check

- After every playtest or online match, grep both machines' `Player.log` for exceptions before the next launch overwrites it:

```sh
grep -A1 -E "^[A-Za-z.]*Exception:" Player.log | grep -E "Exception|^  at " | sort | uniq -c | sort -rn | head
```

- Paths: `%USERPROFILE%\AppData\LocalLow\GolinSkyCompany\EmpireAtWar\Player.log` (previous run: `Player-prev.log`).
- In online matches, the host runs combat and AI → the host's log and `BattleTelemetry/*_ai.csv` decide.

## Fixed In The 2026-11-28 Sweep

- `HarmonicBombService.ApplyBlast`: a throwing damage callback left `_hits` filled → the next bomb dealt the old hits again. Now clears `_hits` first. Test: `HarmonicBombTests.ThrowingDamageCallback_NextBombDoesNotReplayTheOldHits`.
- `OnlineMatchService.ClearRecovery`: nulled `_recovery` but kept `_recovering` (`SendHello` reads `_recovery.MatchId` while it is set). Now clears both. Test: `OnlineMatchRecoveryTests.ClearingRecovery_DuringARejoin_EndsTheRejoin`.
- Scan method: flag-guarded reads (`_flag && _ref.` / `_flag ? _ref.`) whose `_ref = null` method never writes the flag; loops in `Tick`/`LateTick` classes that clear a member list only after the loop.

## Known Risks (not fixed)

- `RadarScanService.ApplyPendingTargets`: a throwing add/remove replays every frame. Clearing in `finally` would drop the remaining changes, so it is left as is.
- `FleetCommandService.Tick`: a throwing `SetFleetCommand` listener leaves `_affected` stale → the buff toggles again every 1 s.
- `ShipAmbienceService.ApplyChanges`: an entity without a transform facade replays every frame; ship ambience audio only.
- `HarmonicBombService.Advance`: a throwing blast skips `_effects.Detonate` → the bomb marker stays visible.
- `HostShipRouteSender.Flush`, `HostVisionRevealSender.Flush`, `HostFocusFireSender.Tick`: same replay pattern, low risk (Mirror `Send` rarely throws).
- Safe reference: `EnemyFactionController.DeployDefenseWave` clears its scratch maps in `finally`.

## Files

- `Assets/Scripts/Components/Weapon/WeaponComponent.cs` — `SetMainTarget`.
- `Assets/Scripts/Components/Weapon/TargetSelectionBatch.cs` — `Process` / `ProcessRequests`.
- `Assets/Scripts/Tests/Editor/Combat/WeaponCandidateTests.cs` — `DestroyedOrderedMainTarget_ClearsTheOrder`, `TargetSelectionBatch_ThrowingRequest_IsNotReplayed`.
- Related: [[Rules/TEST_GUIDELINES]].
