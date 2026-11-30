---
category: Bugs
status: in-progress
created: 2026-11-30
---
# Audio: Quiet SFX and Hyperjump

## Goal

- Battle SFX stay audible in a busy fight (user report: ~40% of SFX quiet or missing).
- Hyperjump arrival is visible and audible.

## Evidence

- 2026-11-30: source and asset read only. No battle run, no tests run, nothing changed.
- Ease behaviour measured in the Editor with `script eval` (edit mode, no Play Mode).
- Loudness numbers below are estimates from asset values, not measurements.

## Findings: channel settings (valid)

- `Assets/Audio/AudioMixer.mixer`: Master `-10 dB` → Music `0`, Voice `0`, Sfx `0` → Ducked `0`.
- No mute, no bypass, no compressor or limiter on any group.
- Exposed: `MasterVolume`, `MusicVolume`, `VoiceVolume`, `SfxVolume`, `SfxDuckVolume`.
- `ShipSfxSources.prefab`: 48 SFX sources → Ducked, priority 128; voice source → Voice. Matches `poolVoices: 48`.
- `AudioSettingsApplier`: one `ProjectScope` singleton → authored dB read once, no stacking across scenes. Defaults `1.0`.
- `AudioManager.asset`: 64 real voices, 512 virtual → enough for 48 SFX + music + voice + UI.
- `MusicSource.prefab` volume `0.5` → music ≈ `-16 dB` after Master.

## Findings: code limits (`ShipSfxService`)

### F1 — Mix normalizer (main cause)

- `ApplyMix`: `mix = 1 / max(1, Σ volume)` over all non-local voices; every voice × `mix`.
- Amplitude sum overstates loudness: unrelated sounds add by power, not amplitude.
- Busy battle: Σ ≈ 5–10 → `mix` 0.1–0.2 → every voice `-14…-20 dB`.
- Estimate: explosion `0.65 × gain 0.42 × mix 0.14` ≈ `-28 dB`, `-38 dB` after Master. Music ≈ `-16 dB`.
- `mix` changes instantly per frame → each loud start ducks all other voices (pumping).

### F2 — Engines eat the budget

- Up to `engineVoices: 12` loops (volume 0.16–0.69, mostly 0.37) count in Σ.
- `engineMinZoomGain: 1` in `ShipSfxData.asset`; tooltip and code default say lower than `minZoomGain` (`0.6`; code default `0.15`).
- Moving fleet alone: Σ ≈ 4.4 → weapons `-13 dB`.

### F3 — Start throttle ignores priority

- `startsPerWindow: 6` per `startWindow: 0.06 s`, first come first served, no retry.
- Applies to every ship-owned sound except `hyperspace` and `localFeedback`.
- Death explosion (`ReleaseShip` → `Request`, priority 65–80) → dropped when lasers fill the window.
- Same for shield cues, ability start/end, acceleration.

### F4 — Voice ducking stacks

- Unit reply or announcement → `SfxDuckVolume` `20·log10(0.4)` ≈ `-8 dB`; music × `0.2`.
- Unit replies fire on select and order → SFX ducked much of a battle.
- Stack in a busy fight: Master `-10` + duck `-8` + normalizer `-14…-20`.

### F5 — Smaller limits

- `_cooldowns` is keyed by `SfxProfile` → global, not per ship.
  - `shieldsDown` / `shieldsUp` cooldown `0.5 s` → second ship within 0.5 s is silent.
  - 68 alarm profiles: cooldown `2 s`, `maxInstances 1`, priority 5 (looks intended).
- `perShipVoices: 4` → priority 5–15 sounds (alarm, acceleration) never play while a ship holds 4 weapon voices.
- Off-screen → gain 0 (`offscreenMargin: 0.15`); screen corner × `edgeGain 0.45`; far zoom × `minZoomGain 0.6`. By design.
- A one-shot whose gain drops below `0.01` (camera pans away) is stopped and never resumes.
- 41 SFX clips import with `loadInBackground: 1` → first play can start late. Not checked per clip.

## Findings: hyperjump

- Visual: `ShipMoveComponent.Initialize` → `ShipMovementTweenPlayer.PlayHyperSpace` → `DOMove` from 1000 units out (`OFFSET_HYPERSPACE_JUMP`).
- `HyperSpaceDuration`: `0.6 s` on all 81 ship data assets.
- `hyperSpaceEase: 32` (`Ease.Flash`) on 77 prefabs. Measured: `0.2 s → 333`, `0.35 s → 583`, complete → `1000` → linear, no slow-down.
  - DOTween truncates the flash amplitude `1.70158` to 1 flash → linear.
- No hyperspace effect wired. `ShipEnginePlumes` are stopped during the jump. Unused candidate: `Assets/ThirdParty/ParticleProFX/.../ppfxHyperspeed.prefab`.
- Sound: `Ship` wires `HyperSpaceCompleted → AudioShipComponent.PlayHyperSpace` → plays on arrival only.
- `HyperspaceExit.wav`: 2.3 s file, loud for ~0.3 s (peak `-1.4 dB`), then decays.
- Profile: volume 1, priority 80, cooldown 0, `maxInstances: 3` → fleet of 10 plays 3.
- Also hit by F1 (3 arrivals → each × 0.33 before other voices) and silent off-screen.
- Restored (loaded) ships skip the jump and sound by design.

## Decisions (user, 2026-11-30)

- P2 → priority threshold `≥ 60`. Data check: 18 weapon profiles at `60`, 2 at `90` → rule applies to non-weapon cues only; weapon shots stay throttled at any priority.
- P3 → keep ducking for unit replies and announcements; `voiceDuckGain 0.6`.
- P5 → ease + `maxInstances` now; arrival effect stays open until an asset is picked. Jump-in cue dropped: `HyperspaceExit.wav` on arrival is the intended hyperjump sound.

## Implementation (2026-11-30)

- `ShipSfxService.ApplyMix`: power sum `1 / max(1, sqrt(Σ v²))`; engines normalized separately (`_engineMix`); both smoothed with `MIX_SMOOTH_TIME = 0.05 s` (exponential, unscaled time; first apply snaps).
- `ShipSfxService.Request`: `throttleStart = ship != null && !LocalFeedback && (isWeapon || Priority < UNTHROTTLED_PRIORITY)`; `UNTHROTTLED_PRIORITY = 60`. `TryPlayWeaponShot` passes `isWeapon: true`. Explicit `Hyperspace` check removed (priority 80 covers it).
- `ShipSfxData.asset`: `engineMinZoomGain 1 → 0.15`, `voiceDuckGain 0.4 → 0.6`, `shieldsDown`/`shieldsUp` cooldown `0.5 → 0`, `hyperspace.maxInstances 3 → 6`.
- 77 ship view prefabs: `hyperSpaceEase 32 (Flash) → 15 (OutQuint)`.
- Tests (`ShipSfxBudgetTests`): LocalFeedback mix expectation `0.5 → 1/√2`; hyperspace test's regular cue now priority 30; added `ImportantCuesPassAFullStartWindowButWeaponsDoNot`, `MixSumsByPowerAndEnginesKeepTheirOwnBudget`.
- Verification: `-Category Audio` 135/135 passed. `Navigation` not run (no movement code changed; no test pins the ease). No battle run.
- Reusable guidance: none extracted yet; extract mix/throttle rules to audio guidance after acceptance.

## Proposed Fix

### P1 — Normalizer (F1, F2)

- [x] Sum by power: `mix = 1 / max(1, sqrt(Σ volume²))`.
- [x] Give engines their own budget: normalize engine voices separately from the rest.
- [x] Smooth `mix` over ~50 ms instead of a per-frame jump.
- [x] Set `engineMinZoomGain` to `0.15` in `ShipSfxData.asset`.
- Why: 10 equal voices → `-10 dB` instead of `-20 dB`; a moving fleet no longer lowers weapons.
- Avoid: removing the cap. 48 voices at full volume clip the Sfx bus (no limiter on the mixer).

### P2 — Start throttle (F3)

- [x] Priority-aware window: a non-weapon start with priority ≥ 60 always passes (decided over the exempt list).

### P3 — Ducking (F4)

- [x] Raise `voiceDuckGain` `0.4 → 0.6` (≈ `-4.4 dB`); listen and tune. Unit replies still duck.

### P4 — Per-ship cooldown (F5)

- [x] Set `shieldsDown` / `shieldsUp` cooldown to `0` (per-ship `shieldCueCooldown: 4 s` in `AudioShipComponent` limits each ship).

### P5 — Hyperjump

- [x] `hyperSpaceEase` → `OutQuint` (15) on the 77 ship prefabs → fast entry, visible slow-down.
- [x] ~~Play a jump-in cue when the jump starts.~~ Dropped (user, 2026-11-30): `HyperspaceExit.wav` is the intended arrival cue; it already plays on `HyperSpaceCompleted`. No jump-in cue.
- [ ] Add an arrival effect (flash or streak) at the landing point. Blocked: asset choice (new, or `ppfxHyperspeed`).
- [x] Raise hyperspace `maxInstances` `3 → 6`.

## Files

- `Assets/Scripts/Services/Audio/ShipSfxService.cs` — P1, P2.
- `Assets/Settings/Data/Models/Audio/ShipSfxData.asset` — P1, P3, P4, P5.
- `Assets/Scripts/Components/Ship/Audio/AudioShipComponent.cs` — P4, P5 cue.
- `Assets/Scripts/Components/Ship/Movement/ShipMoveComponent.cs`, `ShipMovementTweenPlayer.cs` — P5.
- Ship prefabs with `hyperSpaceEase` (77) — P5.
- `Assets/Scripts/Tests/Editor/Audio/ShipSfxBudgetTests.cs` — category `Audio`.

## Tests

- Update `LocalFeedbackBypassesWeaponBurstBudgetAndCameraAttenuation`: it asserts the amplitude-sum result (`0.5` for two voices at 1.0).
- Add: power-sum result, engines do not lower weapon voices, explosion passes a full start window.
- `HyperspaceBypassesBurstBudgetAndKeepsCameraAttenuation` stays valid.
- Run: `-Category Audio`; `Navigation` if the jump tween code changes.

## User Acceptance (after implementation)

- Busy battle: explosions, shield cues and abilities audible over music.
- Moving fleet zoomed out: weapons not quieter.
- Reinforcement arrival: jump visible, cue audible.

## TODO

- [x] User: answer the three decisions (P2, P3, P5).
- [x] Implement P1–P4 and P5 ease/instances.
- [ ] User: pick arrival effect asset (new, or `ppfxHyperspeed`); then implement it.
- [ ] User acceptance in a battle (see above); tune `voiceDuckGain` and `MIX_SMOOTH_TIME` by ear.
