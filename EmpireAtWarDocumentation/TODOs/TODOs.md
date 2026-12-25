# Project TODOs & Backlog

- Canonical execution index. Plans own progress, blockers and verification; [[GameDesign/00_GameDesign]] owns current gameplay references.
- Detailed pre-reorganization entries: [[Artifacts/History/Backlog_Before_2026-10-20]]. No task status was changed by index compression.

## Active Tasks

- User-only acceptance gates of closed plans → [[TODOs/User_Acceptance_Queue]].

### Features

- [ ] **Skirmish Classic: a second skirmish ruleset (fleet capacity 90, no battlecruisers, no dreadnoughts, no Fortification III) picked on the setup screen; ruleset id on `BattleDefinition`, values in `BattleRulesCatalog`, ship ban in `FactionRoster`** → [[TODOs/Features/Skirmish_Classic_Ruleset|Skirmish Classic Ruleset]]
  - 2026-12-22: plan written, reviewed by Opus 5.6. Phases 1–5 implemented and committed the same day (`a4dbef4e3` … `22c1c63e6`); compiles; `Economy`, `GameFlow`, `Networking`, `Audio`, `Abilities`, `EnemyAi`, `Ui`, `Core`, `Composition` all passed (3,130 tests). Left: user in-game check, Phase 6 tuning after a playtest. Open owner questions: Home One, Separatist level 5, AI field share, dropdown vs menu entry.
  - 2026-12-24: first playtest: stations never fell below 99 % hull at cap 60 → user decided cap 90 and no Fortification III in Classic, AI reserve unchanged. Compiled; new tests not run. Next: second playtest.
- [ ] **Volumetric map dust: replace the flat dust cloud cards with a sun-lit 3D dust volume (half-res raymarch); specks, pebbles and junk stay** → [[TODOs/Features/Volumetric_Map_Dust]]
  - 2026-12-14: plan written; user decided Q1–Q4 (cheaper volume on low tiers, ship shadows High+, retire light-shaft smear, prototype both looks). Phases 1–3 done 2026-12-14 (streamers, half/quarter-res feature, over the decor nebula, ship shadows on High+, light-shaft smear retired; `Map` 157/157). Phase 5 GPU: High Fidelity ≈ 0.48 ms at 1080p (÷3, 20 steps, + blur) after optimizing (was 1.45). Ocean screenshot fix: blur, fine-octave fade, opacity 0.4. Next: user in-game check.
- [ ] **Ship height separation trial: the smaller of two meeting hulls shifts its height, holds, returns; cheat toggle; speed planning stays until the gate** → [[TODOs/Features/Ship_Height_Separation]]
  - 2026-12-15: plan written from the exact contact data (spectator 36.7 per 1,000; height shift clears 81 % with zero warning at 31.75 units/s) and a code survey of what reads ship height. Steps HS0–HS6.
  - 2026-12-15: user accepted the four defaults (31.75 units/s, level slide, standing ships keep an offset, no cap). HS0 done: height columns in the contact log, tool fixes, scenario runner with fixed line-ups (`Tools/BattleAudit/Scenarios/`), baseline (scripted 33.8 / 49.7 pair-seconds; spectator 45.5 per 1,000). HS1 done: ships have a live height (base + offset, offset fixed at 0), routes and stored destinations at base height; compiled, Unity tests not run. HS1 battle check: 33.2 pair-seconds, inside the baseline range, all offsets 0. HS2 done: parking, route and speed-planning checks read the right height span (live, base, swept), plus a climb check against map obstacles and the floor; compiled, Unity tests not run. HS3 done: the smaller flying ship shifts height when hulls meet, holds, returns; cheat toggle, off by default; height log + audit tool block; compiled, Unity tests not run, no battle run. First look, spectator same seed: 39.0 per 1,000 off → 7.6 and 2.8 on; unresolved 8–9 %; plan cost p95 3.9–4.6 ms (gate 2 ms, open). Next: user looks at it in game; plan cost; HS4 standing ships.
- [ ] **Ship speed planning around moving ships (SIPP-IP port: keep routes, plan when to be where against per-layer hull reservations; capitals first)** → [[TODOs/Features/Ship_Speed_Planning_SIPP]]
  - 2026-12-15: contact telemetry built; spectator and scripted matches run; same-order catch-up fixed (slots by least squared distance, `8e5be4ffb`). Height trial split off → [[TODOs/Features/Ship_Height_Separation]].
  - 2026-12-14: battle 12:17 still overlaps on attack-moves (unchanged vs before). Fixes F0–F4 + F5a built (compiled, tests not run).
  - 2026-12-14: battle 19:03 on those fixes: overlap 75.4 → 64.5 per 1,000 ship-seconds (target < 25), plan cost p95 2.78 ms (target ≤ 2). Fixes G1–G4 proposed, not built. Next: user decides on G1–G4.
  - 2026-12-14: user rejected G1–G4 and asked for a change of approach. Review: speed planning cannot work here (waiting banned, routes live 5 s median, every ship plans alone). [[TODOs/Features/Ship_Speed_Planning_SIPP#Approach Review 2026-12-14 (user: G1–G4 rejected, "suggest changing approach")|Approach review]] proposes separating ships in height. Not built. Next: user decides.
  - 2026-12-14 · [[TODOs/Features/Ship_Speed_Planning_SIPP#Point of view 2026-12-14 — Can ships reach a clear height in time?|Point of view on height timing]] proposes PB0 then a height trial. Only 325/466 episodes pass a preliminary warning and slot check. Awaiting approach decision.
  - 2026-12-11: replaces the N:ORCA steering below (user: left-right wiggle, in-place turns, wrong circles). P0–P6 in the plan.
  - 2026-12-11: P0–P3 committed (`4c16233ac`); ships block on parked ships of their own group. R1 group routes → R2 slow start arcs → R3 between groups now come before P4–P6.
  - 2026-12-11: R1–R3 built (`5ddda7084`); battle 20:33 rejected by the user (useless detours, 90° corners, pivots with the target ahead, 368 ms planning spikes). Next: trajectory rework T0–T7 and cost steps O1–O4 in the plan.
- [ ] ~~Ship avoidance in battle with the N:ORCA library~~ → superseded 2026-12-11 by Ship_Speed_Planning_SIPP (not completed; evidence kept) → [[TODOs/Features/Ship_Avoidance_NOrca]]
  - 2026-12-11: plan written (L0 failed layer off → L1 library into `Assets/ThirdParty` + IL2CPP build → L2 adapter, solver files deleted → L3 follower → L4 scenario tests with the real follower, go / no-go 1 → L5 battle rules → L6 battle, go / no-go 2). Decisions 2026-12-11: treat as MIT, `Assets/ThirdParty/NOrca`, every flying ship. L0–L3 code done, compiles; tests not run; IL2CPP build not verified. Next: L2/L3 tests + build, then L4.
  - Supersedes [[TODOs/Features/Ship_Height_Avoidance]] (home-made trajectory sampling + height shift: stopped by the user, not completed; kept as evidence). History below.
  - 2026-12-11 library trial (user: ready-made, free only): N:ORCA copied to `Assets/Sandbox/ShipAvoidance/` (Editor-only), scene `ShipAvoidanceSandbox.unity` with 6 scenarios and real ship values. Headless: overlap → 0 in 5 scenarios, ISD II vs Chimaera head-on passes clean when capitals steer (+9 s); 3 cruisers never pass a line of standing ships (no routing); crossing groups weave. Waiting: user watches the scene → go / no-go.
  - 2026-12-11 **STOPPED by the user**: the trajectory-sampling steering failed in two in-game tests (bend side flips every 0.2 s, capitals crawl and spin in place, head-on pair still collides). Code committed and active by default (`6e500d2a3`, `a02971ad9`); revert or keep off is open. Needs a different approach.
  - 2026-12-11 revision after two external plan reviews: direction approved by the user, coding stopped by the user, no code (5 scaffold files deleted). Added: K0 Burst-safe kinematics core before A1; candidates ranked by time in contact (already-overlapping pairs); own avoidance coordinator (spacing results wait for the plan queue); horizon with turn spin-up; full-rate bends only; height shift per hull edge, whole climb validated, height band before shift. Measured: 24.5 % of overlapping flying pair-seconds have stacked destinations → not curable by avoidance (S5 / lanes). Third review worked in: search horizon from own + largest radius, neighbours nearest first, contact counted only against ships the ship yields to, "free" = zero contact time, like-for-like baseline 12.3–21.6 % flying overlap (destinations ≥ 0.9 apart), `ShipNavigationService` owns the avoidance coordinator (no VContainer registration). Next: user confirms steps and who implements.
  - 2026-12-11 (earlier): 9 logs: flying ships overlap 17.0–26.3 % of the time on their own layer; 27 % of needed dodges are against a ship of another tier. User rules: standard avoidance first, height only up close; tiers stay unchanged; real hull spans, no tier limit; no tuning constants in code (values derive from ship data; climb rate is a data field, ≤ 31.75 units/s network limit). Proposed (changed from ORCA after two external reviews): trajectory sampling (DWA) in one Burst job on the spacing snapshot, candidates rolled with the follower's own kinematics, one ship of a pair yields (A0–A3); then the height layer in the same job (H1–H4). Next: user answers 4 open decisions (sampling, climb rate per ship or shared, standing at a shifted height, pitch).
- [ ] **Random sun lens flare per battle (flare list in `PlanetAtmosphereSettings`, picked by map seed, written by `BattleAtmosphere`)** → [[TODOs/Features/Random_Sun_Lens_Flare|Random Sun Lens Flare]] — 2026-12-09: implemented, commit `f87e86cdf` (2 flares: `Sun.asset` + package `Default Lens Flare (SRP)`); compile 0 errors. Left: run `Map`/`Core`/`Composition` tests (not run), user in-game look.
- [ ] **Unit lights blink out when stunned, back on when the stun ends (same trigger and GPU fade model as engine glow)** → [[TODOs/Features/Unit_Lights_Stun_Blackout|Unit Lights Stun Blackout]] — 2026-12-05: P1-P3 implemented (`ShipLightUserValue`, `lightRenderers` on 77 views / 369 lights, overlay blink + `Ship Lit` stun sputter). Commits `c92ce70d5`, `723ac4f43`, `93ee98a16`, `88a0710a3`; related fixtures + `Ships`/`Ui`/`Health` categories pass on the working tree. Left: P4 legacy material conversion sits uncommitted in the emissive-maps session (committed `main` fails `TeamColorViewPrefabTests` until it lands), user in-game checks + blink timing.
  - 2026-12-05: plan reviewed against source and fixed (light bit layout no longer overlaps damage bits 11-20; 21-bit ticks + back-dating replace the settled write; renderer move lands before the shader). User accepted decision B's scope (all hull emission sputters on a stunned unit). Open: blink timings after the first build.
- [ ] **Scorch marks darken the emissive lights under them (overlay light meshes evaluate the hull's soot marks)** → [[TODOs/Features/Scorch_Marks_Mask_Lights|Scorch Marks Mask Lights]] — 2026-12-05: P1-P3 implemented (`UnitUserValue.hlsl`, `SampleHullDamageSoot`, overlay soot, `UnitLightsHullPairing`: 103 lights baked into hull space, mark scales on 196 light materials, 2 Arquitens splits). Same commits; `UnitLightsHullPairingPrefabTests` passes. Left: GPU cost capture + in-game check (user); rerun `Pair Unit Lights With Hull` after more light conversions.
  - 2026-12-05: plan reviewed against source and fixed (overlay materials must carry the hull's per-material `_HullDamageMarkScale` + `_HullDamageOpacityScale`, else marks do not line up; 197 legacy slots still unmeasured; GPU capture is a user step).
- [ ] **Squadron roster expansion: 10 new squadrons (Rebels B/E/U/T-Wing; Republic Z-95, N-1, A-6; CIS Tri-Fighter, Mankvim, Coyote)** → [[TODOs/Features/Squadron_Roster_Expansion|Squadron Roster Expansion]]; [[TODOs/Features/Squadron_Roster_Expansion - Research|Research]] — 2026-12-01: main plan + dependency graph for parallel work; source ALOs verified present.
  - 2026-12-01: P0, A1–A10, R, B and C done. All 10 registered (rosters, Addressables, mappings, icons, placement, SFX), weapons tuned to target DPS, DuelSim retunes, roles set. Squadrons 258/258, Balance 74/74, Combat 389/389, Economy 149/149, Composition 40/40. Remaining: 4 fixtures blocked by someone else's Play Mode (EndGameLossCatalog, two EnemyAi, ShipSfxDataCoverage rerun) → then Review; user battle checks queued.
  - Imports: [[TODOs/Features/Squadron_Import_A6|A-6]], [[TODOs/Features/Squadron_Import_Z95|Z-95]], [[TODOs/Features/Squadron_Import_N1|N-1]], [[TODOs/Features/Squadron_Import_Mankvim|Mankvim]], [[TODOs/Features/Squadron_Import_TriFighter|Tri-Fighter]], [[TODOs/Features/Squadron_Import_Coyote|Coyote]], [[TODOs/Features/Squadron_Import_TWing|T-Wing]], [[TODOs/Features/Squadron_Import_EWing|E-Wing]], [[TODOs/Features/Squadron_Import_BWing|B-Wing]], [[TODOs/Features/Squadron_Import_UWing|U-Wing]].
- [ ] **Auto ability target coordinator (manual target beats auto power; one service assigns tractor/laser targets for all ships; cheaper decisions)** → [[TODOs/Features/Auto_Ability_Target_Coordinator|Auto Ability Target Coordinator]] — 2026-11-30: plan only, from a source review. Findings B1–B9; 2026-11-30 implemented: coordinator + claims, manual target priority, one tractor per target, lasers limited by remaining health, tractor and laser run together. Abilities 294/294, EnemyShipAbilityControllerTests 9/9, RealEntityCompositionTests 40/40. Second pass: single snapshot capture, D4 test, docs, UI guard verified in source (EnemyShipAbilityControllerTests 11/11). Online B7: attack-order target replicated to clients (ReconnectOrderBaselineTests 3/3, AbilityTargetCoordinatorTests 11/11, RealEntityCompositionTests 40/40). B5: Laser Beam role Target (Executor fires at an ordered station); tests not run (runner busy). Remaining: Abilities + ExecutorShipTests run, two-machine online check, user battle check.
- [ ] **Attack-move spread fire + formation hold; no idle back line after an attack kill; lower ship focus-fire caps** → [[TODOs/Features/AttackMove_Spread_Fire_And_Formation|AttackMove Spread Fire & Formation]] — 2026-11-27: implemented; 7 categories green; user battle check pending.
- [ ] **Ship hull damage visuals (scorches, burnt plating, breaches in `Ship Lit`)** → [[TODOs/Features/Ship_Hull_Damage_Shader_Plan|Ship Hull Damage Shader Plan]] — 2026-11-20: Phase 1 implemented and tuned with the user (procedural soot scorches, off-centre sunken burnt patches with glowing rim, 31 steps, per-ship auto mark scale). Perf review + optimizations R1–R6 done (plane pre-test, shape skip, far-ship LOD, cheap activation hash, quality tier, dead texture removed). Tests not run. Next (user): in-game check, GPU capture, Phase 2 decision.
- [ ] **Ship UI: icon double-tap camera focus (off-screen only) + tap group entry → select that single unit** → [[TODOs/Features/Ship_Ui_Icon_Focus_And_Entry_Select|Ship UI Icon Focus & Entry Select]] — 2026-11-19: plan drafted; 3 open questions (hero guard, on-screen behavior, collapsed groups).
- [ ] **Forbidden UI SFX** → [[Done/Features/Ui_Sfx_System#Deferred follow-up|Deferred forbidden cue]].

- [ ] **Guided tutorial battle (`GameMode.Tutorial`, Play menu button, 16 chapters, weak controlled Easy enemy, central 4-mine zone → enemy mine → destroy station)** → [[TODOs/Features/Guided_Tutorial_Battle_Plan|Guided Tutorial Battle Plan]]
  - UI spotlight migration 2026-11-11 uses the shared hint view; per-element `IUiHighlight` API and own-graphic pulse added (compile/bindings verified, visual check pending); world markers preserved. Ui 274/274 and Core 150/150 passed; in-game acceptance pending.
  - Status: in progress 2026-11-10. Step 0 done (mode class by `GameMode`, `BattleSetupSave.Supports`). Step 1 done: `GameMode.Tutorial`, `TutorialMode`, `TutorialPreset`, Play menu Tutorial button + faction pick; user confirmed the battle loads. Enemy mine: no existing path, options recorded. Tests not run. Step 2 done: tutorial hint track (fresh progress, always shown) + `TutorialDirector` (enemy groups after lessons, money top-up); compiles clean, not run in-game. Playtest 1 fixes: lessons for capturing a mining site, building facilities to the limit, levelling to max with new units; higher money floor. Playtest 2: facility Shift+drag chain, build-fleet lesson, central zone, expansion and enemy-station lessons, deploy marker beside the station. Playtest 3: facility card mark, open-panel/selected checks, order-based move steps (minimap too), 3× tutorial build speed, level-up filler lessons (home mine, satellite, more ships), Shift deploy hint. Playtest 4: fixed early-listening bug (steps completing unseen), live [count], Shift + LMB chord on stack cards, our-side expansion target, build-deploy-capture expedition, select-all attacks. Next: user playtest; then ship-action lessons, first-time popup, Skirmish setup hints, tutorial map.

- [ ] **Online multiplayer (Mirror host-authoritative, 20 Hz tick, Steam relay via FizzySteamworks) alongside offline** → [[TODOs/Features/Multiplayer_Plan|Multiplayer Plan]]; [[TODOs/Features/Multiplayer_Plan - Research|Research]]
  - Status: in progress 2026-11-07. Scope: Skirmish (PvP/co-op, AI slots) + Survival co-op; 2–4 friends. Done: Mirror 96.11.3 + FizzySteamworks 6.0.1 in `Assets/Plugins/Mirror`, Steamworks.NET 2025.164.1 (UPM); Phase 0 spike scene `Assets/Sandbox/Multiplayer/MultiplayerSpike.unity` (code compiles; not run); Phase 1 `IMatchSession`/`OfflineSession`, issues #1, #2, #3, #13 (N-human rules, `Humans`, AI-ally production host, `HumanPlayerScope` sim/local split). Phase 1 code complete 2026-11-07 (#1–#6, #9, #13, #14): command sink for every player action (orders, production, construction, super weapons, abilities, reinforcement deploy), sequential authority ids, per-team victory, Survival co-op (Medium/Large). EditMode: no new failures vs baseline (18 pre-existing). Next: user smoke-tests offline Skirmish/Survival + runs the Phase 0 spike on two machines; then Phase 2 (needs lobby UI design sign-off) and Phase 3 (needs spike bandwidth numbers).

- [ ] **Finish settings implementation** → [[TODOs/Features/Settings_Implementation_Plan|Settings Implementation Plan]]
  - Remaining implementation and planned checks live in the settings plan. Completed audit follow-ups have their own entry under Done.

- [ ] **Gameplay analytics (UGS Analytics: match wins, factions, duration, performance)** → [[TODOs/Features/Gameplay_Analytics|Gameplay Analytics]]
  - Status: in progress 2026-11-02; Phases 0–3 code done (packages, `IAnalyticsService`, UGS adapter, consent popup + Settings toggle, match/abandon/survival-wave tracking, per-minute performance samples; `BattleSimulation` excluded). Next: user links UGS project + checks popup in-game; Phase 4 schemas/dashboards/dev-build verification.

- [ ] **Merchant Space Dock: capturable, indestructible docks on every Skirmish map (one near each side's station on Medium and Large, one shared dock on Small and in free-for-all, since 2026-12-24); sells 2 pirate ships, the Mandalorian Keldabe (2026-12-24) and 11 faction ships moved out of the station shop** → [[TODOs/Features/Merchant_Space_Dock|Merchant Space Dock]]
  - Status: in progress 2026-12-23; Phases 1–5 coded and committed (`309b826ef` dock on the map, `86875aabf` shop, `b536e8c3d` + `7b195c4a8` AI, `02f0f66d4` 11 ships moved, `97a713974` + `07ff4bbfe` pirate ships). Compile 0 errors; **no tests run, not played**. Next: run the related test categories, user decisions (frigate damage, limit 10, Underworld stock, IPV-1 team color), Phase 6 in-game check.

- [ ] **Underworld faction: 5 station levels, 7 units and the Assault Fighter, plus Tagge, Dor'bulla, Qunaalac and hero Bloodstar (2026-12-24); existing weapons, 2 new Aggressor superweapons** → [[TODOs/Features/Underworld_And_Black_Sun_Import|Underworld and Black Sun Import]]
  - 2026-12-23 (later): Vengeance 4,800; Interceptor IV and Keldabe carry squadrons and gained hull/shields; hero ship Merciless (Tyber Zann's Aggressor, `ShipType` 405) added; compile clean; tests not run, not played.
  - 2026-12-23: faction (`FactionType.Underworld = 4`), 5 ships, 3 squadrons, 2 superweapons and 5 station levels imported; voices, AO maps, auto-cloak, Crusader ability, station point defense and lobby protocol 10 added; compile clean; tests not run. Next: ship prices (user), in-game and listening acceptance.

- [ ] **Import Empire fleet: Procursator, Allegiance, Titan and Tartan** → [[TODOs/Features/Empire_Fleet_Import|Empire Fleet Import]]
  - Next gate: see the linked plan; detailed recorded progress is retained in the historical backlog snapshot.

- [ ] **Finish V-19 Torrent integration acceptance** → [[TODOs/Features/V19Torrent_Import|V-19 Torrent Import]]
  - **Remaining**: Hunt ability decision/implementation, clean-skirmish acceptance and provisional balance review; deployed wing pose is static.

- [ ] **Import NTB-630 Naval Bomber** → [[TODOs/Features/NTB630_Import|NTB-630 Import]]
  - **Remaining**: missing original turret textures (neutral metal used), in-game acceptance and provisional balance review.

- [ ] **Import ARC-170 squadron** → [[TODOs/Features/ARC170_Import|ARC-170 Import]]
  - **Remaining**: Lock S-Foils, Astromech Repair, in-game acceptance and provisional balance review.

- [ ] **Import Pride of the Core / Mandator II** → [[TODOs/Features/Mandator_Import|Mandator Import]]
  - **Remaining**: Tractor Beam ability, independent system damage review, clean-skirmish acceptance and provisional balance review.

- [ ] **Finish Malevolence integration acceptance** → [[TODOs/Features/Malevolence_Import|Malevolence Import]]
  - Ion Pulse now uses a 10 s stun and fills the ring with the existing stun lightning. Unity asset bindings verified.
  - **Remaining**: exact Vulture/bomber squadron assets and launches; in-game combat, placement, ability and destruction acceptance; provisional balance review.

- [ ] **Space hazards: Nebula / Ion Storm map areas (+ future map-wide events)** → [[TODOs/Features/Space_Hazards_Plan|Space Hazards Plan]]; [[TODOs/Features/Space_Hazards_Plan - Visuals|Visual art direction]]
  - Status: implemented; single hazards owner since 2026-10-29 (Rework + Shape Rework merged; current geometry = Shape Rework).
  - 2026-12-04: darker teal Ion Storm banks, denser 42 m-spaced sheets, density-driven flash and two partly obscured branches. Isolated renders checked; `SpaceHazardPresentationTests` 4/4. Pending battle readability, matched 5-vs-3-sheet GPU capture, SDF bake timing and Ion Storm data/material refactor.

### Bugs

- [ ] **Ship overlap after SIPP-IP: combined fix plan M1–M8 + height H1–H4 (9 battles 2026-12-16…19, 67.3 per 1,000; user target: no overlap)** → [[TODOs/Bugs/Ship_Overlap_Fix_Plan]]
  - 2026-12-22: merged from two parallel audits, verified against source and telemetry. User: target 0, M1 approved, height trial resumed (measured on a player build). Order: M1, M2 → H1–H4 → M3–M8.
  - 2026-12-22: all steps built (`553e5fb8b` … `7b38cef01`), tests green. Player-build trial, spectator same seed: toggle off 39.8 → 27.4 per 1,000, toggle on 3.9 → 0.7; plan cost p95 0.73 ms. Scripted line-ups with the toggle off got worse (224.8 vs 33.8 / 49.7, cause not split).
  - 2026-12-22: 40 new scripted steps (attack, crossing, standing) run in the Editor: steps total off 1,219 → on 2.1 pair-seconds. Height separation on by default (user). Open: user look in game; `ProcursatorShipTests` failure not traced.
  - Superseded, kept as evidence: [[TODOs/Bugs/Ship_Overlap_Fix_Plan_545483ad]] (Q1–Q7, height trial record), [[TODOs/Bugs/Ship_Overlap_Fix_Plan_d8cb86ea]] (X1–X6).
- [ ] **Group Move sends ships far from the point (slots in rings spaced by the largest hull; squadrons took hull-sized slots)** → [[TODOs/Bugs/Group_Move_Slots_Spread]]
  - 2026-12-15: user battle `185123`: 15 ships + 18 squadrons with a Mandator → slots up to 2,897 units out; with the Executor 8,489. Fixed: each unit packed by its own size around the point (replay: 663 and 1,325). Compiled, Unity tests not run. Open: user check in game.
- [ ] **Enemy AI: Support job for special-ability ships, grade follows money + income, saved money protected, assault reset (user 2026-12-09)** → [[TODOs/Bugs/Enemy_AI_Support_Job_Cheap_Grade_Saving_And_Assault_Reset|Enemy AI Support Job, Cheap Grade, Saved Money, Assault Reset]] — 2026-12-10: Steps 1–6 and the accepted follow-ups implemented (runs A–D, F–H): busy build line no longer opens Cheap, outdated queued orders are cancelled with guards, saved money held until bought, flagship landing room, emergency needs a weaker fleet, ability checks at 4×. `EnemyAi` 1,247/1,247. Left: three open decisions in the note (retreat with no safe withdraw point, hold on assault/hunt gate inputs, release of a stale kept pick).
  - 2026-12-10 Run M (G1–G4, user battle `134157`) + Run N (H1–H3, spectator battles): push needs no reinforcement plan, staging wait survives a short leave, staging points inside the map, intercept rating counts the hostile base and its reach, a never-seen base counts in the assault rating, must-spend assaults the base when the enemy fleet shelters there or in the end game. `EnemyAi` 1,285/1,285; check battle `183115`: first station kills (2 stations at ~37 min). Open: user battle check, G6 field cap, F1.2, G5 / F3.
  - 2026-12-10 user battle `20261210_113402` read (plan only, nothing implemented): retreat line is 1.0 from a stale fight-start rating (25 of 28 main-force retreats, 13 at ≥ 0.70); ally AI flips between assault staging and the human's fight (46 switches, staging clock resets); `Imperator` never bought (hangar off, loses Anchor value tie to `Tector`). Run L implemented steps 1–4: fight-start rating expires after 60 s (`d13573241`), 20 s rejoin hold on the human push (`2762b60bd`), no staging beside a fighting human (`703e18927`), `Imperator` hangar + CapitalCarrier Quality (`8c3630f28`). `EnemyAi` 1,254/1,254. Next: user battle check.
- [ ] **Enemy AI crosses the hostile fleet, raids beside it and overrates itself (user battle 2026-12-22)** → [[TODOs/Bugs/Enemy_AI_Crosses_Hostile_Fleet_And_Overrates_Itself]] ([[TODOs/Bugs/Enemy_AI_Crosses_Hostile_Fleet_And_Overrates_Itself - Research|Research]]); rules [[Rules/ENEMY_AI_CHANGE_RULES]]
  - 2026-12-22: plan created from battle `20261222_182615` (two independent reads, compared). Retreats cross the hostile fleet, raid outranks a local fight (Raid ↔ Engage every 8 s), trade correction pinned at 2.0 for a losing AI, rating ignores the 2026-12-19 hull damage scale. 4 user decisions open.
  - 2026-12-22 evening: S0–S5 implemented and committed (`6237cff27`, `06cb9e241`, `8cb9cb426`, `fde47fd4a`, `24092c603`, `13a1bc7e6`, `c5af74573`); compile clean; 22 new tests. Tests run the same evening: `Combat` 452/452, `EnemyAi` 1,331/1,332 (1 new test had a wrong must-spend setup, fixed; its fixture 148/148). Left: user check battle (S7), then S6. Found outside the plan: `HealthLossEstimate` ignores the structure damage scale.
- [ ] **Enemy AI: weak ships in mid game, spawn facing, stuck platforms (battle review 2026-12-08)** → [[TODOs/Bugs/Enemy_AI_Fleet_Quality_Spawn_Facing_And_Platforms|Enemy AI Fleet Quality, Spawn Facing and Platform Placement]]; rules [[Rules/ENEMY_AI_CHANGE_RULES]]
  - 2026-12-08: logs read (build-exe battle `103424`, `015149`). Unit cap full of early cheap ships from minute 10; reserve lands smallest hull first; all AI spawns face station → map center; paid platforms retry every 5 s with no refund.
  - Next: user decides D1–D5 (SuperHeavy count, Medium template, landing order, fallback pick, platform refund). 7 steps, none started.
  - 2026-12-08 run 1 (steps 3 + 6): platform cause fixed (hazard-covered zones dropped as targets, bought platforms hold their spot, paid platforms fall back, map retry throttled; no refund scheme); reserve 480; strongest held ship lands first after the opening with a 180 s hold. Commits `06a9e9bc7` `a0b28ffed` `2fd3bcae2` `bd46d5d36` `1887f87db` `2def26e83`.
  - 2026-12-08 run 2 (steps 2 + 4 + 5): one landing facing rule (visible hostile ships within 1000, else enemy spawn) for player auto-heading and AI; AI landings face flank enemy / fight / rally, hull tested with that heading; Rich + Medium templates per D1/D2; SuperHeavy counts from wave 1 after Anchor + CapitalCarrier, capped at what can be bought. Commits `9030894c5` `bcc7f3e11` `90a83cd2f` `37a7d35ce`. EnemyAi, Navigation, Economy, Composition, Balance, DependencyDirectionTests passed. Next: run 3 (steps 7 + 1), user battle.
  - 2026-12-08 run 3 (steps 7 + 1): fallback picks skip a ship whose job holds 1.5 × its target (critical, wings, heroes exempt; nothing else → old choice); purchase `path=`, `fallbackJobFull`, `groupRoster` (also in release) rows; `fleet_report.py` + test; release drops rows via the compact kind list (fleetPlan stays dev-only). Commits `02401a6a3` `bce605aaa` `daa51dbcd` `7ce02ecd3` `2d41ffc21` `c36f93b60` `c9647c711`. EnemyAi 1113, DependencyDirectionTests 4, Economy 153, Composition 50, Python 10 passed. Next: user plays one battle on a new build and reads it with `fleet_report.py`.
  - 2026-12-08 run 4 (spectator battle `141800`): job limit (1.5 × target) now stops every non-critical ship buy, fallback and plan pick alike; all jobs full → no ship, money kept (`shipBuyHeld` row); purchase rows end with `planOff=`; roster label `unlisted`. Commits `c4a3c527c` `70bdf3629` `6af4667cd` `a6f2fe7c6`. EnemyAi 1115, DependencyDirectionTests 4, Economy 153, Balance 79 passed. Open: dreadnought never bought (Empire banks ≤ 20k), fleet emergency has no hold; next battle checks both.
- [ ] **Enemy AI: decision churn, hostile fleet ignored, ally coordination edge cases, fixed late-game limits** → [[TODOs/Bugs/Enemy_AI_Decision_Churn_And_Fleet_Focus]] ([[TODOs/Bugs/Enemy_AI_Decision_Churn_And_Fleet_Focus - Research]])
  - 2026-12-05 faction sweep (12 spectator battles: 8× 1v1, 3× 2v2, 1 FFA; 0 errors): Empire/Rebellion ahead 6/8 each, Republic 3/8, Separatist 0/8. Leader cannot finish: loser station at full hull in 6/8 1v1 while the leader banks 100k–1.18M credits. Kept dwell 6–14 in 1v1 (planner disagreement on one ship), 2.1–4.0 in 4-AI. Station `hull=` row is culture-formatted. Open: N4 decision, finishing sieges, per-ship strike churn.
  - 2026-12-05 P2b proposal added (not implemented): joint attack on the center. Battle 14:58 confirms it: both hostile AIs' ships at the center at once 0 s (Player1 834 s, Player3 383 s alone).
  - 2026-12-05: research only, from source + 2026-12-04 19:33 battle log. F1–F4 confirmed; plan P1–P5 proposed; architecture crosscheck recorded. No code changed, no tests run.
  - 2026-12-05 second review: churn numbers corrected (real AI orders 4.7 per ship-minute, median gap 8.3 s; first count included ship-internal `attackMove` rows). Existing mechanisms and external options recorded; no framework. Plan now P0 (measure) → P1; P2 beside P1; P3 after P1; P4/P5 wait for user decisions. Ready for an agent: P0, P1, P2.
  - 2026-12-05 P0 step 1 done: `Tools/BattleAudit/ai_order_churn.py` + 8 tests (pass). Baselines from 6 current-code and 24 older battles in the research note. Long-battle range: 4.4–4.7 orders per ship-minute, 14–16% within 2 s, 6.1–8.4 refused-by-dwell per ship-minute. Next: P0 telemetry rows, then P1.
  - 2026-12-05 P2 ally bugs 1–5 done, uncommitted: team-fact human siege in `JoinAssault`, no per-AI clear of human-station requests, last resort ignores the 90 s release, most urgent defense request first (tie → lower index), `TeamAiPictureRegistry` reset on simulation reset. 4 new tests; `TeamAiCooperationTests` 18/18, `EnemyAi` 959/959. Open in P2: ally strength by travel time (own commit).
  - 2026-12-05 P0 step 2 + P1 steps 1–3 done, uncommitted: `objectiveSwitch` rows for hunt, raid, strike, gather; early cycle only for own ships and zone ownership; hunt and raid targets through `EnemyTargetCommitment` (they held valid targets forever before; user chose the 10 s / 20% rule anyway). 3 new tests; `EnemyAi` 961/961. Next: user plays a 3-AI battle ≥ 20 min → `ai_order_churn.py` vs `Loading_20261204_193353`.
  - 2026-12-05 second pass (one commit): gather-zone commitment, zone verdict margin, raid "defended" margin, P2 ally strength by arrival, P2b centre `AllyCombined` at once, P1d spawn first + allied support + siege goes on, P6 pathfinder spawn (wing → cheapest corvette, anchor `pathfinder`). `EnemyAi` 989/989. Open: P3 1–2 (needs battle data), P1d arriving-threat rating, P2b team failure count; then one spectator battle → `battle_gates.py`.
  - 2026-12-05 next wave done (commits on main): `group=` on decision/zoneEval; new rows `localRating`, `armadaPick`, `shipLost`, `zoneDefense`; `Tools/BattleAudit/battle_gates.py <stamp>` (pass/fail per AI); fixes P1b (one armada by id, answer margin), P1c F-a (2000 fight radius), F-b, F-c (engage-then-lose retreat), F-d (blocked armada route), strike/assault/last-stand commitment; offline spectator skirmish. `EnemyAi` 975 (1 fixed + rerun), GameFlow/Ui/Skirmish fixtures green. Next: P1d zone defense, P6 pathfinder spawn, P2/P2b, P3 1–2, then one spectator battle.
  - 2026-12-05 battle 13:24 analysed: P1 churn pass marks 3 of 4 fail (churn = strike targets + gather). Opening fix done, uncommitted: free own-side mine ranks first in `EnemyZoneAllocator` (home mine was 168 s, good battles 42–72 s). 2 tests; `EnemyAi` 963/963. Open: held-zone-under-attack takes every ship; strength swings.
- [ ] **Enemy AI fleet plan: wave counter runs ahead (Diamond spam) and cash-only buying** → [[TODOs/Bugs/Enemy_AI_Fleet_Plan_Wave_And_Saving]]
  - 2026-12-01: battle 19:07 analyzed; wave count now uses offered units, small fleets save 30 s of income. Screen job weight fixed at 0.5, bomber counter raise moved to fighter wings. Uncommitted. `EnemyFleetPlanModelTests` 20/20, `FleetJobsDataTests` 8/8, `EnemyProductionDecisionModelTests` 33/33. Next: battle log check.

- [ ] **Ships stand inside each other after combat stops (Attack-Move stops in place, no free-spot check); station range fix of 2026-12-10 recorded** → [[TODOs/Bugs/Ship_Overlap_At_Combat_Stops]]
  - 2026-12-11 revisit: S1 stop gates reverted, uncommitted (ships stop at first reach again in Attack-Move, Attack, Hunt, Guard); S0 telemetry kept; 3 gate tests removed; compile clean, tests not run; backup `Logs/Patches/ship_stop_gate_S0_S1_20261211.patch`. Station fix stays: overlap at stations 24.5 → 22.5 %. Next: one battle after the revert; S2/S3/S4/S6 wait for the height-plan decision.
  - 2026-12-11 height-layer review: the 39–46 % / 40–57 % overlap figures count ships on different height layers; on the ship's own layer: flying 17.0–26.3 %, standing 11.3–20.8 %; S0 + S1 battle 21.5 % / 16.6 % → no measured gain. S1 fly-on after a refused stop is 69.7 % overlapped (314 ship-seconds). Proposed replacement → [[TODOs/Features/Ship_Height_Avoidance]]; user chooses it or S6.
  - 2026-12-11 battle `132006` checked: earlier overlap tables used the turn-arc radius as hull radius (wrong); corrected metric: standing 40.5 % overlapped (was 43–57 %), flying 43.0 % (39–46 % in all 9 logs, unchanged). Cause: nothing separates flying ships (`ShipSpacingJob` skips moving ships). S1 defect fixed, uncommitted: ships flying side by side blocked each other's stop (`ShipDestinationRegistry.HasStopClearance`, 2 tests added, not run; compile clean). Proposed S6: following distance for flying ships. Next: user decision on S6.
  - 2026-12-11: S0 telemetry (`settle:refused reason=`, `clear=0|1` on stop rows, `wait:spotTaken`) and S1 (ships stop for combat only on a free spot: `IShipMovement.CanStopHere` in Attack-Move, Attack, Hunt, Guard) implemented, uncommitted; compile clean; 3 `ShipPursuitTests` added, tests not run. Next: one Editor AI battle ≥ 20 min vs the targets table, then S2/S3.
  - 2026-12-11: plan created. 8 battle logs: 12.9–36.1 % of standing ships overlap after the station fix, 22.6–54.3 % before it → the fix is not the cause. 72 % of new overlaps start at an Attack-Move stop, 0.8 % at an attack on a structure. Proposed: S0 telemetry, S1 stop only on a free spot, S2 occupied slot on arrival, S3 spacing reach check. Next: user approves S0–S3 and answers S4 (may idle ships be spaced).
- [ ] **Ships turn 180° and fly turn-back loops in combat (attack-move slot pull-back, slot beats enemy bearing, AI order churn)** → [[TODOs/Bugs/Ship_Turn_Back_In_Combat]]
  - 2026-11-30: S4 committed (`b9851ef4a`). S1 AI order dwell 8 s (`AiOrderDeduplicator`, `kept=dwell` rows) and S3 no substitute behind the bow implemented, uncommitted; `EnemyAi` 912/912, `Navigation` 442/442, `Ships` 636/636. Next: battle log vs targets (order-type switches < 100, A→B→A 0, swaps 0); S2 only if flips cluster at 8 s.
  - 2026-11-30: F1–F5 implemented and committed (facing in-range first + sticky, brake-pivot-go, no start arc > 180°, AI keeps a fighting ship's order via `AiOrderDeduplicator` + `IShipEngagementFacade`, turn keeps its side); `Combat` 384/384, `Navigation` 440/440, `EnemyAi` 907/907, `Ships` 636/636. Next: F6 battle log check + user battle.
  - 2026-11-30: telemetry (`heading`, `plan`, `turn`, `attackMove` rows), pull-back clamp and pivot start implemented, uncommitted; `Navigation` 436/436, `Combat` 381/381, `Ships` 636/636. 14:32 battle log checked: both fixes work; new cause R9 (start arcs > 180°). Fix plan F1–F5 committed (`a18cdc906`); 16:22 battle: user verdict worse (ships pivot and fly back). Cause R10 found: planner swaps an occupied goal ahead for a ring slot behind. Fixed uncommitted: substitute spot must be closer to the request than the ship; settle hop limit 100° → 90°. `Navigation` 441/441, `Combat` 384/384. 17:32 battle: both fixes work (player backward pivots 27 → 3). Main remaining cause R11: AI flips ships between Attack and AttackMove (1,312 order-type switches within 5 s). S4 committed (`b9851ef4a`); S1 dwell + S3 implemented, uncommitted. 18:10 battle (5.6 min only): AI order switches within 5 s 77 → 26 per min, backward pivots 19 → 7 per min, after an AI attack-move 190 → 10. N1 + N3 committed (`8ad5155b3`, `b2aebdcf8`). 18:44 battle (9.7 min): AI order switches 9.8 per min (was 77), planner swap 0, player backward pivots 0; AI-order pivots with an enemy in gun range 10. 18:56 full battle (34.5 min, user on Rebels): AI switches 5.1 per min, player backward pivots 16 (10 own orders, 5 pull-back). New: R12 bow hunts between out-of-reach facing targets (729 switches on player ships), R13 cleared pull-back re-plans a stopped ship. Both proposed, not implemented. Open also: AI guard pivots (122), N5 flip metric, `kept` log volume.
- [ ] **Audio: quiet battle SFX and hyperjump not seen/heard (mix normalizer, engine budget, start throttle, ducking; linear jump tween, arrival-only cue)** → [[TODOs/Bugs/Audio_Quiet_Sfx_And_Hyperjump]]
  - 2026-11-30 round 2 (read only): weapons too loud (power-sum regression), hyperjump masked, shield impacts blocked by per-ship cap + throttle, hard cut-off at screen edge. Fix R1–R6 implemented (category mix, impact path, gain fade, priority-first stealing, cue preload); `Audio` 139/139. Needs in-game listening.
  - 2026-11-30: P1–P4 + P5 ease/instances implemented and committed; `Audio` 135/135. Open: hyperjump arrival effect (needs asset), in-game acceptance. Jump-in cue dropped: `HyperspaceExit.wav` on arrival is the intended sound.
  - 2026-11-30: plan only; findings from source and assets, no battle run, no tests run.
- [ ] **Enemy AI battle review 2026-11-30 (ally holds centre during a human base push, 1M unspent at the cap, flagships never bought, rotation through hostiles, team flanking)** → [[TODOs/Bugs/Enemy_AI_Battle_Review_2026-11-30]]
  - 2026-11-30: G1, G2, G4, G7, G8 (hero rule, `Xyston` AntiCapital) implemented, uncommitted; `EnemyAi` 874/874, `Balance` 74/74. Open: G3, G5, G6, G9, `Xyston` Artillery decision, in-game acceptance.
  - 2026-11-30: decisions D1–D4 answered; added G8 (heroes, `Xyston`, flagships never bought) and G9 (strength mark). Still plan only.
  - 2026-11-30: plan only, from the 20:17 and 21:25 Player-build logs. Findings G1–G7. Online match not analysed (AI log is on the host's PC). No code changed, no tests run.
- [ ] **Enemy AI battle review 2026-11-29 (Interdictor anchored loop, platforms only at the cap, slow ally help, reserve not deployed, state flapping, order spam)** → [[TODOs/Bugs/Enemy_AI_Battle_Review_2026-11-29]]; overlaps [[TODOs/Bugs/Enemy_AI_Audit_Fixes]]
  - 2026-11-29: F1–F8 code + tests done (EnemyAi 861/861); open: F9 preload (needs Player capture), F8 weak-ship replacement, F7 `settle:refused`, in-game acceptance.
  - 2026-11-29: plan only, from the 17:10 Empire vs Rebels log. 9 findings F1–F9 with proposed fixes; decisions D1–D3 open. No code changed, no tests run.
- [ ] **Multiplayer screen opens behind the Play screen (saved rejoin record; tester report: dead Multiplayer button)** → [[TODOs/Bugs/Multiplayer_Screen_Opens_Behind_Play]] — 2026-11-30: plan only, cause read from source, not reproduced. BF6 key loss ruled out. Open: Backspace report, rejoin record expiry (D1).
- [ ] **Tractor Beam not interactable (Resurgent on spawn; hardpoint-bound abilities audit)** → [[TODOs/Bugs/Tractor_Beam_Not_Interactable]] — 2026-11-29: blocked on repro details; all 15 tractor ships have the hardpoint, spawn test passes.
- [ ] **Mac: neon blocks during wreck dissolve** → [[TODOs/Bugs/Mac_Death_Vfx_Rainbow_Artifacts]]
  - 2026-12-01: Fixed forward dissolve discard ordering. Imported shader verified on Apple M2 / Metal with Executor and ISD I. Wreck material tests passed (189/189). Windows player regression check pending.

- [ ] **Battle facing, attack-move groups and Xyston targeting (#1 #2 #3 #5)** → [[TODOs/Bugs/Battle_Facing_AttackMove_And_Xyston_Fixes]]
  - 2026-11-26: plan created from dev/Editor logs 2026-11-24–26 (last battle was a release build: no `_ai_orders.csv`). Attack-order stern turns gone since `85614d1dc` (0 / 160 samples); Attack-Move still turns away (settle hops, ~30% target churn). Xyston closes in at 602–667 < 667 engage (aft mains rule); superlaser auto-cast ranks class above the ordered target. Not started; decisions D1–D4 open.
  - 2026-11-26: fixes re-checked against source and logs; plan rewritten. #3 is hold ↔ approach flapping (main-battery test has no held margin; 861 / 27,260 legs re-issued). #1 settle hops fly backwards because the planner moves an occupied goal up to 4 hull radii, unchecked. 83% of Attack-Move "stern" samples have no target (en route). Churn 19%, mostly target deaths → stickiness deferred. #5 fix also changes Ion Pulse → new D5. No code changed, no tests run.
  - 2026-11-26: user decided D1, D2, D4, D5 (ordered target is the only auto-cast target for every enemy-target ability, waits when out of range; attack-move rows relative to the group, height levels share slots). Open: D3 confirmation (rows first, route later), D6 (target the ability can never hit). Not started.
  - 2026-11-26: D6 decided (ability skipped while the ordered target cannot be hit); D2 made optional. New D7: Superlaser auto ranking in code (Capital first) differs from the user's stated order (station first). Open: D3, D7.
  - 2026-11-26: all decisions closed. D7: Superlaser and Ion Pulse rank ordered target > station > Dreadnought > BattleCruiser > Capital > other. D3: shared group route built in this plan, with route logging. Back row = `Artillery` and `AntiStrikecraft` roles from `ShipData.Roles`. Not started.
  - 2026-11-26: steps 1–4 and 6 implemented (held main-battery rule, settle refusal + `settle` row, ordered-target-only auto-cast + shared Superlaser/Ion Pulse ranking, role rows + row standoff, `attackMoveDrop` row). Combat, Abilities, BattleInput, Navigation, Squadrons, Ships categories pass. Open: step 5 shared route (needs preset-waypoint planner change; user decision), step 7 Development-build battle.
  - 2026-11-27: battle analysis → front ships overshot the point (block centred on the click, wide gaps, lone front ship) and side ships turned around on re-issued attack-moves (rows rebuilt). Fixed: front line on the point, hull-to-hull lines by tier, nearby re-issue keeps slots. Related tests pass. Gate: user battle check.
- [ ] **Enemy AI audit fixes (rule collisions, dead paths, wrong inputs after Round 10)** → [[TODOs/Bugs/Enemy_AI_Audit_Fixes]]; follows [[Done/Bugs/Enemy_AI_Opening_And_Task_Groups]]
  - 2026-11-23: Phases 1–3 implemented (zones keep their force, production never freezes, no ship without an order); compile clean, 7 new `EnemyAi` tests written, tests not run. Next: user battle gate, then Phases 4–5. P6 reserve decided same day (C + D): at the unit cap money is held from optional satellites only while fighting, sized to the ship one loss makes room for.
  - 2026-11-23: plan created from `Enemy AI Audit.md` (repo root). 68 findings re-checked on `fc774bb4c`: 51 confirmed, 15 narrowed, 1 fixed, 1 never true. 6 phases (zones, production, ship orders, strength picture, wings, cleanup). Not started. User answers the same day: Q1, Q5, Q5a, Q6 decided (bomber escort preferred but never a blocker; mine raids sized to mine hull and damage reduction, read from the enemy's research). Open: Q2–Q4, Q7–Q12 (defaults recorded).
- [ ] **Enemy AI station push and ally assault** → [[TODOs/Bugs/Enemy_AI_Station_Push_And_Ally_Assault]]; follows [[Done/Bugs/Enemy_AI_Opening_And_Task_Groups]]
  - 2026-11-25: plan created from the 2v2 host log 2026-11-24 23:15 (`AssaultBase` 0 of 1,174 state rows; AIs at 118–120 / 120 unit cap with 0.4–1.2 M banked). Main cause: assault rules are off in `DestroyEnemyFleet`, the only mode played. 9 steps (S1–S9), 3 user decisions (D1–D3).
  - 2026-11-25: S1–S7 implemented, S9 tests written (6 new, not run); compile clean. D1 and D2 defaults taken. Open: S8 (needs the new `AssaultGate` row from a battle), user battle gate (next 2v2 host log), carried-over W8 / W29, W58, W44.
- [ ] **Enemy AI economy strategy** → [[TODOs/Bugs/Enemy_AI_Economy_Strategy]]; follows [[Done/Bugs/Enemy_AI_Active_Play_And_Ship_Combat]]
  - Status: in progress (2026-11-19). X1–X5 (`8e2ebefe6`, `28d1a41fd`) and review fixes R1–R9 (`89810dcb2`) committed; map M2/M4/M5 in `ac7ff075c`. EditMode: EnemyAi 503/503, Capture, Map pass. 17:31 battle lost → objective-selection rebuild P1–P7 implemented 2026-11-19 (zone verdicts Go/Assemble/Deny, pull-back to gathering point). 19:05 battle: same issues (allocator missing) → N1–N6 implemented 2026-11-19 evening: ship allocator (one reserve + one force per zone), commit at an even fight, unscouted-zone estimate, route rule, pull-back fix, sabotage when behind, squadron power rule, satellites counted as defenders; `EnemyAi` EditMode 518/527 → 3 stale fixtures fixed → `EnemyUnitCommanderTests` 146/146. Open: tests for R3/R5/R6, UltraHard 1v1 Small battle, then 2v2 Medium + 1v1 Large → [[TODOs/Bugs/Enemy_AI_Economy_Strategy#Status 2026-11-19 (current)]].

- [ ] **Multiplayer slow ships (some or all ships slow in online 3v3)** → [[TODOs/Bugs/Multiplayer_Slow_Ships]]
  - 2026-11-30: plan created from source + client CSV of 2026-11-29 23:56. Sync healthy (host tick 20.0 Hz, host FPS ≥ 67, 0 lost chunks); speed is host simulation only. Cause not confirmed: no log records ship speed. Candidates: group pace, auto power abilities (speed × 0.25–0.55), engine damage, enemy effects. Awaiting user answers + go for Phase 1 speed telemetry.
  - 2026-11-30: Phase 1 done: host `_speed.csv` (slow ships with cause), host `_net.csv` slow-by-cause columns, client `ship_speed_ratio_mean/min`, `_autopower.csv` in every build. Compile clean, `NetworkDiagnosticsTests` 21/21. Next: user plays an online 3v3 on the new build and sends host + client CSVs.
- [ ] **Multiplayer connection analysis (client ships drag while rotating, client weapons fire slower; network status overlay from cheats)** → [[TODOs/Bugs/Multiplayer_Connection_Analysis]]
  - 2026-11-22: plan created and re-validated from source + `Player.log` of 2026-11-21. Logs hold no network or pool numbers. Movement = leftover low-bandwidth design; weapon cause open (pool gate, late targets). Awaiting user go for Phase 1; nothing implemented.
  - 2026-11-22: Phase 1 done (compiles, tests not run): Cheats ▸ Debug network status overlay, per-battle `BattleTelemetry/*_net.csv` on every online machine, release pool counters, `NetworkDebugStatsMessage`. Next: user plays the Phase 2 3v3 match and sends the CSVs.
  - 2026-11-22: Phase 1 review gaps closed (compile clean, tests not run): client squadron drift columns (D1), `_pools.csv` + `_links.csv` per battle, per-second pool max wait, role in file name with `_2` on clash, file errors logged once. Next unchanged: Phase 2 match; send all three CSVs per machine.
  - 2026-11-22: Phase 2 host half recorded (2v2, 1 client, 3037 s, build `0.1.77`). Link clean (RTT ≤ 28 ms, Steam quality 1.0), host tick 20.0 Hz, host shot pools fine. Host sends 4.1 keyframes per entity per second → dead reckoning mispredicts constantly (movement issue A confirmed host-side). Steam cap 262 144 B/s; approach B fits at 20 Hz. Open: client CSV from the same match; user to say whether the rotation drag was on the host or client screen.
  - 2026-11-23: two client matches recorded (build `0.1.77`, RTT 75 ms, 0 lost chunks). Client squadron fighters are 1.5–2 km from the host position, 98% of squadrons (D1 confirmed). Keyframe storm = squadron roots (14 of 20 ticks), ships ≈ 1.3/s. Client fires 90–93% of host shots (73–78% in the first 10 min); pool gate and reliable backlog ruled out. Render buffer erodes 120 → 77 ms, underruns after 20 min. Phase 1 code changes nothing sent or applied; "worse" = user was client, not host. Rotation drag = host screen → ship movement. Next: user approves fix order D1 → squadron roots every tick → render buffer.
  - 2026-11-23: Phase 3 items 1–3 implemented (compile clean, tests not run, not played): client fighters ride the host squadron root (`SquadronReplicaAnchor`, no local target picks on clients), squadron roots sent every tick and interpolated, Mirror catch-up thresholds −0.25/+0.5 tick; client telemetry: corrections exclude squadrons, `squadron_keyframes_s`, `chunk_loss_pct` dropped. Next: user plays an online match as client on the new build and sends `_net.csv` + `Player.log`.
- [ ] **Squadron FPS (icon stacking/grid out of scope: user rebuild)** → [[TODOs/Bugs/Squadron_Count_Stacking_And_FPS]]
  - 2026-11-18: 1v1 Editor peak 127 live squadrons (≈1,000 craft). Fixed (compiled, prefabs saved, tests not run): torpedo-mount per-frame target selection; removed 334 engine trails, 186 fighter colliders, squadron world selection rings (icon-only selection), 212 dead flash meshes, 234 fighter shadow casters. Next: fighters out of root hierarchy, mesh merge/LOD, remove model-embedded muzzle-flash meshes from all models (12 model files + reinforcement/ship prefabs), split fighter/ship projectile pools, radar per-frame tick.
- [ ] **Enemy AI weak base defense + inconsistent UltraHard** → [[TODOs/Bugs/Enemy_AI_Base_Defense_And_Consistency]]
  - 2026-11-18: UltraHard `defenseThreatRatio` 1.5 (highest bar) + whole-fleet commit. "lvl 3" meaning to confirm.
  - 2026-11-18 playtest: AI order churn ≈14k orders/32 min; patrol corvette re-ordered every 0.5 s and flip-flopped with the fleet (the "random direction" ships) → fixed in `EnemyPatrolShipController`. Spikes: AI capture probe +19.7 ms, patrol select +7.9 ms (see Live CPU Sweep). Logs: `Logs/Playtests/20261118T1013Z/`.
- [ ] **Ship hardpoints, firing angles and balance** → [[TODOs/Bugs/Ship_Hardpoint_And_Balance_Plan]]
  - Status: in progress (2026-11-15). Recusant weapon profile swaps saved and verified with existing arcs. Recusant battle output, Peleset/Recalcitrant wrapped yaw, Dispatcher/Resolute/Arquitens arcs, Mandator economics and shared-prefab telemetry remain under review.

- [ ] **Fix enemy AI losing battles and CIS vs Republic balance** → [[TODOs/Bugs/Enemy_AI_And_Faction_Balance|Enemy AI and Faction Balance]]; logs: [[Tooling/Battle_Telemetry|Battle Telemetry]]
  - Evening19:09 CIS battle audit: old-home spawning after primary station loss, retreat→Hold fleet loss and capture oscillation; squadron damage gap3.66×. Fix anchoring/recovery before broad balance tuning; source/log verified, no gameplay edits/tests. Evidence in the dated review's Evening Battle section.
  - Old-home rebuild / recovery placement now owned by [[Done/Features/Enemy_AI_Patrol_And_Recovery_Relocation]] (2026-11-14).
  - 2026-11-13 audit: rapid raid/site-defense switching and order/retreat follow-ups → [[TODOs/Bugs/Enemy_AI_And_Faction_Balance - Battle Review 2026-11-13]]. Ship findings now owned by [[TODOs/Bugs/Ship_Hardpoint_And_Balance_Plan]].
  - Done (commit `6babee5e1`): Republic torpedo nerf, CIS hangar/squadron buffs, Concentrate Fire nerf, AI squadron escort, strength, rally, production, press-advantage and retreat-memory fixes; AI EditMode tests pass.
  - 2026-11-01: mining raid priority/strength checks, capture-squadron reservation and early captured-mine construction fixed; tests authored, not run. Comparison → [[TODOs/Bugs/Enemy_AI_And_Faction_Balance - Research]].
  - Target-specific task forces implemented 2026-11-01: counter-based strike selection, assembly readiness, retained membership and guard screen. Runtime acceptance pending; tests authored, not run.
  - Battle follow-up implemented 2026-11-01: caliber/population valuation, home defense deployment, persistent main-force assembly and active bounded screens. Latest 17:27 battle: capital buying and main-force attacks improved; siege response, emergency production and capture clearance remain open; parent retains broader balance scope. Evidence/priorities → [[TODOs/Bugs/Enemy_AI_And_Faction_Balance - Battle Review]].

### Optimization

- [ ] **Q7 CPU win W2: delete dead capture/reinforcement status-canvas updates** — source: [[TODOs/Refactoring/Clean_Architecture_Review/Q7_CPU_Hot_Path_Protection#Free CPU wins (optional, separate)|Q7 free CPU wins]]. Live 2026-12-04: `CaptureSiteComponent` (`Camera.main`, `LateUpdate`) and `ReinforcementZoneComponent.LateUpdate` still run; canvases off since 2026-11-01. Behaviour change (prefab edit); measure before/after.
- [ ] **Q7 CPU win W3: register `RadarComponent` tickable only in Editor/Development** — `Tick` body is `#if`-gated, callback still dispatched per radar in player builds. Source: Q7 note.
- [ ] **Q7 CPU win W4: radar scans on clients** — scans registered unconditionally; decide first (alarm audio needs `ContactAdded`). Source: Q7 note.
- [ ] **Q7 CPU win W5: remove `SelectionProbe` profiler strings** — `SelectionService` (`SelectionProbe.Notify.` + type name per observer per notify, `SelectionProbe.Replace`), `SelectionModel` (`SelectionProbe.OnSelected.`). Source: Q7 note.
- [ ] **Q7 CPU win W6: audio stops polling `Time.timeScale`** — `AudioListener.pause` is event-driven since W8-f/W8-h (`AudioService.SetGamePaused`); `ShipSfxService` and `ShipAmbienceService` still read `Time.timeScale == 0f` per call/frame. Source: Q7 note.
- [ ] **Q7 CPU win W7: indexed loop instead of LINQ in `HealthModel.DamageHardPointOnly`** (`Where(...).All(...)` per destroyed shield-generator hit). Source: Q7 note.
- [ ] **Q7 CPU win W8: release logging/telemetry on tick paths** — re-check after W8-i (diagnostics toggles); remaining sites per Q7 list (AI purchase logs, deployment strings, economy/capture tick telemetry, `NetworkStatsCollector`, `AutoPowerTelemetry`). Source: Q7 note.
- [ ] **Q7 CPU win W9: client applies host time scale on change only** — `ClientReplicationReceiver.LateTick` calls `BattleOrchestrator.FollowHost` every frame, which writes `Time.timeScale` while Running/Paused. Source: Q7 note.
- [ ] **Q7 CPU win W10: cache static obstacle contacts per map + hull span** — `ShipNavigationService.BuildNavigationContacts` copies all map contacts per `IsPositionClear`/`IsReachable` call (AI loops). Measure first. Source: Q7 note.
- [ ] **Q7 CPU win W11: `EnemyBaseFogLift.Tick` calls `SetFogLifted` only on change** (today every frame per player). Source: Q7 note.
- [ ] **Q7 CPU win W12: `SpawnAreaOverlay` indexed loops** — `foreach` over `IReadOnlyList` (`_vision.Sources`, `_areas.Get(...)`); boxed enumerator likely, not measured. Source: Q7 note (P86).
- [ ] **Q7 CPU win W13: `GetUnitClass` per production sort key** — check whether `ShipData` loads per call (`ProductionUi` → `IProductionPresenter.GetUnitClass`); cache per type if confirmed. Not verified. Source: Q7 note.
- [ ] **Q7 CPU win W1: vision re-registration on `CombatModifiers.Changed`** — re-check: `ShipMoveComponent.HandleModifiersChanged` no longer touches vision (2026-12-04); `SquadronFlightComponent` not checked. Close if both are clean. Source: Q7 note.

- [ ] **Cinematic explosion VFX: pool sizes from `[VfxPools]` log, overdraw capture** → [[TODOs/Optimization/Cinematic_Explosion_Vfx_Optimization|Cinematic Explosion VFX Optimization]]
  - 2026-11-23: textures capped 2048 + compressed (≈ 680 → 49 MB Editor), lights removed, Lit → Unlit, per-pool prewarm + peak logging.

- [ ] **Online battle low FPS (3 humans vs 4 AI, 10–20 FPS) + release-build telemetry** → [[TODOs/Optimization/Online_Battle_Low_FPS]]
  - 2026-11-18: logs archived and split per battle; release `Player.log` has no timing data. Decided: keep `Maximum Allowed Timestep` 0.333 (no slow motion above 3 FPS); move radar scans from fixed steps to one batched pass per frame. Next: Phase 0 release telemetry, Phase 1 Development capture.

- [ ] **Live battle CPU sweep: AI decision spikes, stalls/GC, pool pre-grow, attack state, squadrons, steady costs** → [[TODOs/Optimization/Live_Battle_CPU_Sweep_Plan|Live Battle CPU Sweep Plan]]
  - 2026-11-16: plan written from post-fix captures (frame avg 14.0 ms, p95 26.3, max 420; main-thread bound). Nothing implemented. Next: Phase 0 baseline + user test run, then Phase 1 AI decision markers.

- [ ] **Shared team AI: world snapshot, one planner per team, budgeted AI scheduler, allied cooperation** → [[TODOs/Optimization/Shared_Team_AI_Plan|Shared Team AI Plan]]
  - 2026-11-16: Phases 1–3 committed in `434b9d97a`. HUD teardown and shared AI fixture fixes committed. User confirmed full EditMode passed. Full-route capture evaluation and scheduler/zone cleanup committed in `b1d549d07`; reviewed, no regressions found; `EnemyAi` rerun pending for its 2 new cases. Three-AI battle and scaling checks deferred for the code-only pass. Phase 4 still requires item approvals.

- [ ] **Remove recurring allocations and redundant scans; gate Jobs/Burst candidates behind captures** → [[TODOs/Optimization/CPU_Allocation_And_Jobs_Plan|CPU Allocation and Jobs Plan]]
  - 2026-11-14 · Phases 1–2, Phase 3 scan/HUD work and Phase 5 loading/editor work committed; independent source review found no actionable correctness regressions. Last Unity compilation reports no errors; committed diff check clean. Tests not run; coverage gaps and matched Editor/Development Player captures remain. Replicated-state timer design and measured Jobs/Burst candidates remain active.

- [ ] **Ship facing solve spikes (35.2 ms of a 60.5 ms frame; once-a-second ship-order spikes)** → [[TODOs/Optimization/Ship_Facing_Solve_CPU_Plan|Ship Facing Solve CPU Plan]]
  - 2026-11-14: fast yaw checks, Burst sweep, refresh budget and reusable health buffer implemented. Unity compiled. In-range probe max 1.11 ms; dense 40×30 probe max 4.16 ms. Exact intervals and matched crowded-battle verification remain active.

- [ ] **November 6 optimization fixes — P0 hitch attribution remains** → [[TODOs/Optimization/Optimization_Audit_Fix_Plan|Retained fixes, evidence and next action]]. Mac content −48.7 MB; 54 duplicates → 0; packed memory, loading, smoke, music and nebula fixes verified. Rare large fleet stalls remain unresolved.
  - 2026-11-07: capture metadata and scoped retained fixes verified. P0 native 296 ms stall attributed to synchronous AssetBundle waiting; exact key and other stalls remain open. Separate satellite warmup omission fixed (43–50 ms → 0.0022 ms in isolated packed probe). No general FPS improvement established; tests disabled.
  - Follow-up: new 576 ms / 1.8 s stalls traced to synchronous Metal GPU-program creation. Original 296 ms asset key and historical 198 ms cause remain unresolved. [[TODOs/Optimization/Optimization_Audit_Fix_Plan - Research|All findings, fixes and evidence]].

- [ ] **Remove battle-start stutter at reveal (deferred asset warm-up after `Running`)** → [[TODOs/Optimization/Battle_Start_Hitch_Plan|Battle Start Hitch Plan]]
  - 2026-11-06: Editor Profiler skirmish start: 25 frames > 25 ms between −2.6 s and +4.4 s around activation; visible window +3.9–4.4 s = Addressables integration (35–117 ms) matching `BattleAssetWarmup`. Next: Phase 0 markers, then Development Player baseline. Nothing implemented.

- [ ] **Recover battle FPS lost after the hazard-system decor asteroids (decor culling/LOD, field rock LOD, nebula, presets, particles)** → [[TODOs/Optimization/Battle_FPS_Recovery_Plan|Battle FPS Recovery Plan]]; [[TODOs/Optimization/Battle_FPS_Recovery_Plan - Research|PC capture 2026-10-29 vs Mac audits]]
  - 2026-10-29: Phase 0 tool and Phases 1–6 implementations source-verified. Builds/performance runs deferred by user; absorbed attribution/experiments and visual/performance acceptance remain open.
  - 2026-10-29: re-verified against committed `76e7222f8` (code, prefabs, SceneContext, volume profile, materials); no defects found. Tests/captures not run.
  - In progress 2026-10-29: decor cell/frustum culling + 12,000-unit limit; meshes 1,496/1,196/196 tris; field LOD/material fix; per-quality nebula 48/64/96/128; Performant bloom/motion profile; asynchronous fog and VFX migration. Source/asset verification and exact legacy blend correction complete; live capture and historical Development Player comparison ongoing. No tests run; Mac measurement explicitly skipped by user.
  - 2026-10-29: Phases 0–6 implemented; Mac Editor validation collected under new user authorization: 42 ablation phases, 169-pose culling parity, camera sweep and 3×10 s combat (67–74 FPS). No production changes or automated suite.
  - Findings: nebula ≈7 ms residual frame cost in B view; pan p99 73.54 ms / max 404.51 ms; A ≥90 FPS not sustained. Mac Player blocked by Windows-only BuildInfoWriter callback; capture GPU/resolution/screenshot caveats documented.
  - Remaining: Player/build-support fix, PC matched historical captures, full visual/VFX acceptance and absorbed attribution/experiments; see plan/research. No historical Player build resumed.
  - Single rendering owner since 2026-10-29: absorbed Rendering Audit, Particle Rendering and Projectile VFX plans, plus hazard decor/overdraw measurement; newly absorbed items remain outside this execution's listed phases.

- [ ] **Fix confirmed custom-shader defects, then measure shader optimizations** → [[TODOs/Optimization/Custom_Shader_Fixes_Plan|Custom Shader Fixes Plan]]; [[Artifacts/Audits/Custom_Shader_Audit_2026-11-16|November 16 shader audit]]
  - 2026-11-16: Phases 1–2 resolved: hazard flash guard, wreck noise skip, local soft-particle variant + orthographic depth, wreck zone stencil and ISD III hull alpha fix. User kept rim/fog fade. Compiled output rejected planet/decor edits; 30 targeted D3D stages compiled cleanly. Tests not run. Two Windows Development builds succeeded; startup exposed a shared-Tector catalog defect, now corrected in source. Further builds/tests stopped at user request. Phase 3 matched captures and visual acceptance remain; see [[TODOs/Optimization/Custom_Shader_Fixes_Plan - Research|experiment evidence]].
  - 2026-12-04: Ion Storm art pass split ion filament and Nebula sparkle shader paths. Isolated render verified. Player timing remains pending.

- [ ] **Nebula + hazard GPU optimization and upscaler settings** → [[TODOs/Optimization/Mac_Nebula_Hazard_GPU_Plan|Mac Nebula and Hazard GPU Plan]]
  - 2026-10-29 PC implementation: nebula bake/toggle, hazard H1/H2, resolution + Bilinear/FSR 1/STP, hazard audit pose and BuildInfo path. DLSS/FSR 2 rejected with reasons in plan.
  - 2026-10-29 PC fixes complete: both hazard `_Noise` bindings saved; builder loads textures after both imports; live nebula restored to 48/48/64/96/128/128 with bake-only 128 override. Unity compilation, builder execution and saved bindings verified; no tests or Play Mode run.
  - 2026-10-29 Mac: installed IL2CPP support; ARM64 Development player built (0 errors / 4 warnings), BuildInfo/signature verified after local re-sign, running battle inspected. Matched Player captures/tuning remain open; Xcode 27.1 Metal trace captured: instrumented hazard GPU median 12.42 ms / p95 17.90 ms, fragment-dominated. Fixed-condition acceptance and per-draw attribution remain open; see capture limitations in plan. PC capture gates remain; tests not run.

- [ ] **Pool ship contexts to remove spawn spikes** → [[TODOs/Optimization/Ship_Pooling_Plan|Ship Pooling]]
  - Next gate: see the linked plan; detailed recorded progress is retained in the historical backlog snapshot.

- [ ] **Centralize UI canvas routing and replace custom capture-site screen UI** → [[TODOs/Optimization/UI_Canvas_Routing_Optimization_Plan|UI Canvas Routing Optimization]]; [[TODOs/Optimization/UI_Canvas_Routing_Optimization_Plan - Research|Canvas inventory, view mapping and historical CPU attribution]]
  - **Next**: Play Mode behavior and matched performance/Development Player acceptance. New performance analysis explicitly deferred by the user; no savings claimed.

- [ ] **Apply moderate desktop asset compression** → [[TODOs/Optimization/Desktop_Asset_Compression_Plan|Desktop Asset Compression Plan]]; [[Artifacts/Audits/Asset_Import_Audit_2026-11-16|November 16 asset audit and findings]]
  - **2026-11-16 safe pass**: 266 additional textures compressed (six skybox faces + Providence Specular included), 78 models → Low; 153 textures / 21 models remain as quality, dimension, data/tooling or collider exceptions. Read/Write and already-compressed assets unchanged. Windows/macOS format validity + live import/disk/geometry checks passed; tests/builds/Mac rendering not run. Evidence: `Tools/DesktopAssetCompression/Evidence/SafeDesktop20261116.json`; Read/Write and unused CSVs in `output/DesktopAssetCompression/Audit20261116/`.
  - **2026-11-12 selected retry**: 6/10 large textures retained as explicit Standalone BC7; four restored for alpha-error gate failures. Import/disk readback verified, no new Console errors; no tests/build/runtime memory measurement. Evidence: `Tools/DesktopAssetCompression/Evidence/SelectedTextures20261112.json`.
  - **Pass 2 (2026-10-24)**: 462/507 model textures compressed under screening, 47 meshes Low; Addressables bundles 1.53 GB → 1.03 GB, payload 6.46 → 2.66 GB; related EditMode tests pass. Mesh gate 3° rerun: 478 models at Low, bundles → 989.8 MB. In-game visual check pending.
  - **Next**: remaining categories, matched gameplay memory/loading/DSP captures, audio listening/startup/loop/crossfade and intended-scale visual acceptance; macOS module + actual Mac validation. Plan stays active.

- [ ] **Attribute and reduce remaining battle CPU cost** → [[TODOs/Optimization/Battle_CPU_Performance_Plan|CPU profiling and follow-up]]; [[TODOs/Optimization/Battle_CPU_Performance_Plan - Research|2026-10-11 capture comparison and agent findings]]
  - 2026-11-06 M2 Editor: FPS history and hitch rows verified live. Detailed summaries misreported Game view resolution; follow-up recorded in the plan.
  - Frame 41354 follow-up: a reproduced 2.040 s Editor hitch traced to GC during Unity Pipeline command-list encoding. Original 721.25 ms cause remains unconfirmed. See the CPU plan.
  - Experimental catalog patch reverted; project uses the official registry package. Editor GC hitches persisted during the patched fleet run; see the CPU plan for the GUI allocation stack.
  - **Next**: fixed-camera matched workload + Development Player acceptance and longer repair/respawn coverage. Current frame median **33.76 ms** vs 36.10, with more squadrons and different rendering workload; no isolated speedup claim. Broader attribution remains open.
  - Single battle CPU owner: absorbed open items from Battle CPU Fixes, Battle Attack, Burst Jobs and [[Done/Optimization/Late_Battle_CPU_Fix_Plan|Late Battle CPU]]. Historical M2 spikes, matched runs and late-battle visual checks → [[TODOs/Optimization/Battle_CPU_Performance_Plan#Late-battle CPU follow-up]].
  - 2026-10-29 live audit: M2 Editor/Performant/1× conventional median 264.521 ms, p95 411.922 ms; prewarm Awake 27.244 ms/frame in later Profiler window. CSV + CPU/allocation ancestry + graph/debug evidence → repository `Docs/Audits/2026-10-29-Live-Battle-CPU/analysis.md`. No stop/pause, tests or gameplay edits; broader optimization remains active.

- [ ] **Faster loading: Player baseline, zero bundle duplicates, battle preload in the menu** → [[TODOs/Optimization/Loading_Speed_And_Prewarm_Plan|Loading Speed and Prewarm Plan]]
  - Status 2026-12-24: plan written from source and the 22 December layout, then reviewed by a second model and corrected; nothing built or run. 127 duplicated assets / 216 MB (three Empire wrecks left in `View`); 57 planets in both player data and `Ui` bundle.
  - Baseline 2026-12-24 (development player, 16 tours): Start → battle visible 2.7 s small / 7.4 s 8-player at 60 FPS; squadron prewarm is 1.3 s / 5.2 s of it and frame-bound (0.28 s uncapped). Launch → menu 5.7 s with one 2.7 s frame. 0 frames > 33 ms after reveal. No memory growth over 12 battles.
  - Done 2026-12-24, each measured in the player: squadron prewarm time budget `2d88ae7ee`, bundle duplicates back to 0 `eaaeb7d5f`, planet catalog `a88bafe54`, loading screens at 240 FPS `213fde4c9`, battle preload on the setup screen `3c0ed7c2a`, one planet per battle `45eb78dba`. Start → battle visible 2.7 → 0.9 s (2 players, small) and 7.4 → 1.8 s (8 players, large); graphics memory −270 MB in the menu, −480 MB in battle.
  - Done 2026-12-25: restart reuse `425224a1a`, hangar squadrons built in the battle `dadd6255b`, shot pools with the map `ad45aa4e7`. Start → battle visible now 0.71 s (2 players, small) and 1.10 s (8 players, large).
  - Audit 2026-12-25: every checked plan item is in the code. Added the same day, uncommitted, compile clean, `Ui` 516/516 and `Core` 249/249 pass: online lobby preload, rules-tooltip and invite-popup warm-up.
  - Mac check 2026-12-25 (MacBook Air M2, development player, 25 of 25 runs clean): Start → battle visible, levers off → default, 3.2 → 0.97 s (2 players, small), 8.1 → 1.38 s (8 players, large). Second audit found 4 defects, fixed uncommitted: squadron prewarm outliving its player scope (simulation restart, AI takeover), unlogged preload failure, loading frame pacing left on after a failed load, duplicate comment. Tests after the fixes: `Squadrons` 289/289, `Core` 251/251, `Ui` 516/516, `GameFlow` 326/327 (one macOS-only save-name test, not this plan), `RealEntityCompositionTests` 55/55.
  - Open: one 44–63 ms frame ~2 s after the reveal in the second small battle on the Mac (cause not found); blocking waits not 0 (7 per first start, 3 on first skirmish open); user checks in game (list in the plan); measure the lobby preload; launch stays ~5.7 s on Windows (engine start + first render-pipeline creation); cold-disk runs; memory over 12 battles not repeated.
  - Status: async loads, deferred warm-up, additive scene load, CRC off implemented 2026-10-23; Editor freezes remain.
  - Next: Player baseline + matched captures; IL2CPP decision; spinner/transition/leak acceptance.

- [ ] **Shrink remaining build size and runtime memory (textures, UI, music, SFX, Read/Write, player build)** → [[TODOs/Optimization/Asset_Size_Followup_Plan|Asset Size Follow-up]]
  - Start 2026-10-24: 989.8 MB bundles, payload 2,564 MB (textures 90 %). Top levers: unused alpha → DXT1 (≤ −400 MB est.), texel-density resolution caps, 45 restored sharp-alpha textures, music out of `Model` bundle.
  - Providence Albedo/Emissive/Normal pilot completed November 7; Specular compressed to Standalone DXT5 on November 16 under the unchanged pixel gate. No new packed-size measurement; current static reachability does not prove packed inclusion. Preserve known sharp-alpha exceptions. Broader unused-alpha/resolution/audio/runtime work remains.

- [ ] **Remove Addressables bundle duplication and fix asset-mapping tools** → [[TODOs/Optimization/Addressables_Bundle_Remediation_Plan|Addressables Bundle Remediation]]; [[TODOs/Optimization/Addressables_Bundle_Remediation_Plan - Research|Audit 2026-10-24 findings]]
  - Status: Phases 0–6 done 2026-10-24; 0 duplicated payload (1.53 GB content). Phases 3–6 + music fix uncommitted.
  - Next: commit; user packed-player placement, audio mix/ducking, early-spawn sync-load timing.
  - November 6 audit → produce a valid current layout for the Providence pilot, then trial the five shared View entries against that baseline.

### Refactoring

- [ ] **RTS Core SDK: one package with all gameplay code; a new game adds only content (factions, ships, weapon types, weapons, damage matrix, planets)** → [[TODOs/Refactoring/RTS_Core_SDK|RTS Core SDK]]; [[TODOs/Refactoring/RTS_Core_SDK - Research|Survey]]; small plans 05 and 07–11 in `TODOs/Refactoring/RTS_Core_SDK/`; 01–04 and 06 done 2026-12-25 in `Done/Refactoring/RTS_Core_SDK/`
  - 2026-12-24: plan only, no source edits. Survey by 5 agents, key claims rechecked in source. User rejected shipped templates → package = all gameplay code (~2,400 files) + shared prefabs at `Assets/RtsCore/`; content identity moves from enums to definition assets.
  - Order: 01 units and factions (= [[TODOs/Refactoring/Faction_Scalability|Faction Scalability]] Phases 2–3), 02 weapons and damage matrix, 03 planets in parallel → 04 optional modules → 05 game-only code out → 06 package layout and assembly → 07 setup + validator → 09 publish → 10 proof project; 08 feature override after 06.
  - Blocked on user: 7 open questions in the plan (namespace rename; package id/repo; fixed 12 size classes; networking optional; hand-made levels dropped; unused `WeaponDefinition.faction` / `scope`; `zoneOwner` telemetry default). None blocks plans 01–05.
  - 2026-12-25, end of the in-repo run: plans 04 and 06 → Awaiting Review; validator `8a73d16a6` and create commands `521188794` (plan 07), override ladder note (plan 08). Proof project removed on the user's request → plan 10 blocked; the package has never compiled outside this project. State table → [[TODOs/Refactoring/RTS_Core_SDK#State (2026-12-25, end of the in-repo run)]].
  - 2026-12-25: [[TODOs/Refactoring/RTS_Core_SDK/11_Space_RTS_Target_Project|plan 11]] written: user's target project `F:\Private\space-rts`. Phase 1 (rules, MCP configs, vault, ship authoring guide, first Blender ship) needs no package; phase 2 (package, scenes, one planet map, playable ship) waits for plan 07. Open: target Unity `6000.7.1f1` vs donor `6000.4.7f1`.
  - 2026-12-25: plans 05 and 06 built (`7867f8a14` … `a74482c69`): game-only code in `Assets/Game`, reusable code = assembly `RtsCore`; plan 09 build tool `2c8354ce9` → `F:\Private\rts-core` 0.1.0. Related tests pass. Running: package compile in an empty proof project.
  - 2026-12-25: plans 01, 02, 03 → Awaiting Review (entries below); play checks in [[TODOs/User_Acceptance_Queue#RTS Core SDK]]. Plan 04 stays active: part B not built, super weapons toggle gap, parts-off battle not played. Optional follow-ups from 01–03 → [[TODOs/Refactoring/RTS_Core_SDK#Follow-ups from plans 01–03 (optional)]].
  - 2026-12-24: [[Done/Refactoring/RTS_Core_SDK/03_Planets_As_Data|plan 03]] built (`125ed0260`) and [[Done/Refactoring/RTS_Core_SDK/02_Weapons_And_Damage_As_Data|plan 02]] built (`8fee10ef8`); planets, weapons, families and damage types are data. Tests pass after `c07272478`. Open for both: user play check.
  - 2026-12-25: [[Done/Refactoring/RTS_Core_SDK/04_Optional_Battle_Modules|plan 04]] part A built (`d42d0d234`): `GameFeaturesData` switches optional parts off for a whole game; platforms and mining are then not loaded. Related tests pass; open: one battle with parts off, one normal skirmish. Part B steps 8 and 9 built (`a6495b24d`, `758765494`, `394c06f0a`): platforms, mining facilities, super weapons and research lines are data; capture site slots stay a fixed list. Step 10 built (`588f2f444`): ship abilities are data; open: the Balance window refuses a new ability kind.
  - 2026-12-24: plan 01 started (user: "do it") → [[Done/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data|plan 01]] with two inventory companions.
    - U1 `8d0b939f8`: 142 unit definitions + `UnitCatalog` + sync tool + parity test (additive).
    - U2a-i `eb044d0ca`: runtime loads unit data, views, icons, previews through the catalog (41 files). Compile clean; tests updated, not run; not yet played.
    - U2b `db51fdfdb`: hangar saves and tutorial rows use their own plain data types; JSON byte-identical.
    - F1: `FactionId` + `key` / `displayName` on the 5 faction definitions (additive).
    - Tests 2026-12-24 (user request): `Composition` 53/53, `Core` 214/214, `GameFlow` 299/299. Other categories not run.
    - U2c-1 `0bb776f98`: rosters, dock ships, AI fleet jobs, tutorial rows reference unit definitions (accessor dump identical before/after). Tests updated, not run.
    - U3a `6971d1be7` unit ids as numbers in saves; F2 `1e3d633d2` faction names and dropdowns from the catalog; F3 + F4 `4881faadb` tutorial opponent and menu sound as data, faction text output uses keys. Compile clean; tests not run on U2c-1 and later.
    - N1 `cfaaa3683` unit names in text from definition keys; N2 + N4 `7d3713088` constants; N3 + N5 + N6 `18c527177` enum members deleted, Inspector pickers; N7 `782a7d16f` old registries deleted. The three enums are typed numbers; `UnitCatalog` is the only unit source.
    - N8 `4ac6ee4e9`: 19 test categories, 7,032 / 7,037 pass; 5 older `Health` prefab failures (IPV-1, Aggressor, Crusader, Kandosii, Merciless) are not from this plan. Explicit and `EditorPlayMode` tests not run.
    - Pending user: one skirmish per faction, one online match (with the save check below).
    - Pending user: one skirmish, one simulation setup screen, load one save.

- [ ] **Clean Architecture review: structure, contracts, naming (analysis → synthesis → refactor waves)** → [[TODOs/Refactoring/Clean_Architecture_Review|Clean Architecture Review]]; module plans in `TODOs/Refactoring/Clean_Architecture_Review/` (22); guidance [[Rules/CLEAN_ARCHITECTURE_RULES]], [[Rules/CLEAN_ARCHITECTURE_AGENT_CHECKLIST]]
  - Phase 4 active. 21 of 22 module notes at `review`; Tests and Editor pending. Before synthesis, [[TODOs/Refactoring/Clean_Architecture_Review#User decisions and follow-up (2026-12-02)|rewrite open questions with evidence and tradeoffs]] and [[TODOs/Refactoring/Clean_Architecture_Review#HUD proposal audit (2026-12-02)|recheck HUD scope]].
  - 2026-12-02: first pass done (2,126 files scanned; 119 of 133 folders in one dependency cycle; 12 guidance conflicts listed). No source edits.
  - 2026-12-02: user decided C1–C12; feature-first hierarchy and dependency test approved.
  - 2026-12-02 (evening): 21 of 22 module reviews done; follow-up notes Q1–Q6 written; user decisions recorded (`Decisions after the follow-up pass`). HUD moves cut from ~150 types to 21. New fixed rule: Jobs/Burst/native data stay.
  - 2026-12-02 (night): all 22 reviews + Q1–Q8 done. Executable draft → [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves|Refactor Waves]] (W0–W9, awaiting user approval). Consolidated rename/move map `S1_Consolidated_Map` being compiled.
  - 2026-12-02 (night): consolidated map `S1_Consolidated_Map` done (133 folders, 57 renames, 46 deletes, 68 overruled proposals). User approved naming, folder refactor, dead code and the facade renames; locked-unit check dropped ("do not change current business logic").
  - Facade names settled: `IHealthFacade → IDamageableFacade`, `IHealthDamageFacade → IDamageObserverFacade` (all 16 facade renames approved).
  - 2026-12-02: W0-b done — four rename-safety fixtures (`Core`), commit `76f8ca210`, all passed. W0-d done (uncommitted).
  - 2026-12-02: W0-c done — `ShipPrefabCharacterizationTests` (`Ships`, 81 ships, 47 carriers) + `BattleScopeTickOrderSnapshotTests` (`Composition`, 54 order-0 Ticks, 3 PostTicks), commit `691b7baf4`, all passed.
  - 2026-12-02: W0-a done — `DependencyDirectionTests` (`Core`, Mono.Cecil pinned 1.11.6), 2,182 types mapped, first exception list 214 edges (7 standing; R1 1 · R2 25 · R3 120 · R4 9 · R5 1 · R6 56 · R7 2), 4/4 passed, analysis ~2 s.
  - 2026-12-02: W1 done — 13 commits `3d0021756` … `f14298a9b` (dead base types + `Id`s, `IVisitor`, `CoroutineService`, `FleetCommandService`, `MoveTo(Vector2)`, dead serialized fields, 79 `using VContainer`, `[Squadrons]` log, small 0-caller members). Each step compiled and its categories passed. Kept by user decision: `CaptureSite` tooltip path (hover is on the site root, not under the dead canvas), `AutoPowerCombatSnapshot.Decide`, Fleet Command remnants on `CombatModifiers`.
  - 2026-12-03: W2 done except the telemetry sink — 3 commits `1ed9d8ff4` (Core/ moves, R1 = 0), `e88346c86` (`IGameFlow`, per-screen `UiSlot`), `146c9f0af` (`Platform/Diagnostics`, capture ↔ combat cycle cut). Namespaces unchanged until W4. Step 4 `367073d7d`: 7 telemetry writers share `TelemetryLog` / `TelemetryFiles`; user checks the CSVs in game.
  - 2026-12-03: W3 done — 8 commits `38460d3e0` … `b6a5a2176`: ~57 type renames + 16 facade renames + 12 fixtures, rename only (folders/namespaces unchanged). `FactionUi → ProductionUi` with its Addressables address, mapping key and prefab in the same commit. Each step compiled and its categories passed. Held: H1–H6. Pending user: open each renamed screen once in game (production panel, ship panel, unit actions, pause menu, super weapon, end game, heroes, reinforcements, simulation setup); next Jenkins player build checks player-only `#else` code.
  - 2026-12-03: W4 done — 22 feature commits `c94c97a53` … `237c73232` + fix-ups, wrap-up `a873e4a49`: ~2,100 files moved to `Battle/*`, `Ui/{Base,Hud,Menu}`, `Tutorial`, `Platform/*`, `Composition`, `Core`; one namespace per feature; 33 Mirror messages, `EmpireAtWar.Lifecycle`, root `INotifier`/`IObserver<T>` kept; 24 ability settings carry `[MovedFrom]`. Tests once at the end: 20 categories, 5,873 run, 1 stale path fixed. Held in old folders: cheats (H11), cinematic camera (H2), `ShipOrderTelemetry` (W5-f). Pending user: Burst inspector, one skirmish, main menu, one online match.
  - 2026-12-03: W5 mostly done — 27 commits `95a1f8bfb` … `937a9a941`, compile clean at each: snapshots for Survival/Simulation/LateTick; facades to features; `IEntity.Status` + `IHealthObserverFacade`; container use out of pure C# (+ `ResearchHealthData` factory fix); tooltips built by UI; Battle → EnemyAi/Ui/Networking ports; `GameData` → `BattleSession` (asset + Addressables entry removed); `OutcomeRule` removed; 17 save DTOs moved; `BattleScope` split (168 statements, same order). Exception list 202 → 78 lines. Open: W5-h load handoff (`IPendingBattleLoad`) + validator split + golden fixtures. Tests: one partial run before the fake fixes (Composition 43/43, Capture/Economy/GameFlow/Map/Networking clean; Ships+ not reached); fixes not yet run (user stopped test runs). Pending user: wave-end checks in the plan note.
  - 2026-12-03: W6 code done — 17 class splits, commits `455e50904` … `f28e71e47`; 15 categories 4,808 tests green after 2 W5 fake fixes; `DependencyDirectionTests` 4/4. Pending user: one skirmish vs AI, BattleAudit comparison, two-PC session.
  - 2026-12-03: W7 partly done — 24 commits `17c62eec9` … `6c6405a92`:
    - Done: `AddBaseTarget`, `PurchaseLimits`, `HealthLossEstimate`, ability values in `ShipAbilityCatalog`, 7 enum key/map commits, 12 static-visibility/merge commits.
    - Tests: 17 categories, 5,223 tests green (Abilities after a W5-b fake fix); `DependencyDirectionTests` 4/4; no new exceptions.
    - Step 5 done `5a437ecb1` (starting credits from `EconomyData`, loaded by `ProjectScope`); related categories green.
    - Step 7 completed (`0284e8e67` … `ccd0def79`): cross-class statics moved to named static homes; 22 identical distance helpers merged into `EnemyZoneGeometry`.
    - Tests: 5,236 of 5,237 pass. The 1 failure belongs to W8-b and was handed to the W8 session. `DependencyDirectionTests` 4/4.
    - Open, waiting on the user: brief Open list only.
    - Pending user: W7 checks in the acceptance queue.
  - 2026-12-03: W8 code done except k (blocked by the pursuit trial) and l (stopped: intel clock) — 19 commits `3ace7ce47` … `64a3e902b`, each compiled:
    - b `3ace7ce47` (+ test fix `05a35843b`), c `20d1ab749`, d0–d4 `35ac46e0f` `a753a2e16` `cdbf797f3` `aac086e85` `3596956d7`, e `8bcf280b2`, f `33746c2ed`, g `fa3cbd92e`, h `edb2945b1`, i `a4bf68b2b`, j `a3c9cea00`, m `a9820f342`, o `7c0d7536b`, wave-end fixes `64a3e902b`.
    - Tests: 13 categories 4,343 tests green after fixes (Ui, Audio, Composition rerun); `DependencyDirectionTests` 4/4; exception list −3 lines (W8-o), proposed == current.
    - W8-l done 2026-12-04 `688399a02` (user: move the intel clock): whole EnemyAi on `BattleClock`; EnemyAi 947/947, Composition 49/49. Only k remains (blocked by the pursuit trial).
    - W8-k done 2026-12-04 `d9039f144` + `a0ff08eab` (user accepted the pursuit trial): arc-tracking movement removed, follower fixes; Navigation 463/463, Composition 49/49, `DependencyDirectionTests` 4/4. W8 code complete.
    - Pending user: W8 checks in the acceptance queue (one skirmish, one survival, one two-PC session).
  - 2026-12-04: W9 done except the Open items — `RenderAuditCaptureTool` rename; `AGENTS.md` rules (feature tree, naming, change safety, hot paths, conventions, test table); `PROJECT_ORGANIZATION` rewritten; 7 stale notes + 38 reference notes fixed; Q7 conditions in `Rules/BATTLE_PERFORMANCE_GUIDELINES`; 13 Q7 CPU-win items under Optimization; `TEST_INVENTORY.md` regenerated. `Core` 163/163, `DependencyDirectionTests` 4/4. Open for the user: W9 brief `Open` list.
  - Next: rerun the W5 categories when the user allows, then the W5-h remainder, W0-e braces commit, W7 and W9 Open decisions.

- [ ] **Apply the new code rules to existing sites** → [[Rules/CODE_RULES]] (decided 2026-12-04)
  - [x] Hint card preview → Option B done 2026-12-04: `HintDefinition.preview` references a typed `HintPreviewView` prefab (`AutoPowerButtonPreview.prefab`, visuals only), spawned once with `Instantiate<T>`; `HintElementPreviewView` deleted (4th component lookup gone). Not done: a face prefab shared with the HUD button (needs the HUD button's image moved off its root) → preview can drift if the HUD button art changes.
  - [x] Runtime-built IMGUI views in composition roots → `RegisterComponentOnNewGameObject` (2026-12-04): `CheatView`, `EnemyEconomyDebugView`, `NetworkStatusOverlayView`, `HardPointOverlayView`.
  - [x] `SkirmishServiceRegistrations` (2026-12-04): `MarqueeSelectionView`, `HealthOverlayView`, `BattleMarkerLayer` → `RegisterComponentOnNewGameObject` at the same registration position (tick-order snapshot unchanged); marker materials via `WithParameter` into `Construct`.
  - [x] `BattleAssetPreload` / `BattleAssetWarmup` typed (2026-12-04): Ui screens preloaded by `UiBattlePreload` with `nameof`; structure keys from `DefendPlatformAssets` / `MiningFacilityAssets`.
  - [x] Magic strings (2026-12-04): 12 real sites fixed; the other ~95 lines were already `static readonly` shader ids (earlier count was wrong).
  - [x] `VisionService` `Time.time` overload deleted; 136 test calls pass `() => 0f` (2026-12-04).

- [ ] **Unit behaviour and group navigation: stance, one intent writer, deterministic group plan** → [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation|Unit Behaviour And Group Navigation]] — 2026-12-01: idle self-orders removed; facing dwell, rear-row close-in and heading-aware escape fixed; stances built then removed at user request; ping-pong facing fixed (sticky bow-on, guns-vs-bow hysteresis); siege stacking fixed (settle substitutes, spacing deadlock); 4a-1 deterministic non-crossing slots done. 4a-2 shared route open; split logging added (`group_splits.py`), awaiting a battle; 4b–5 (group plan, pure pursuit follower) open.

- [ ] **Derive the Carrier role from the AI hangar profile (one rule for AI, tooltip, matchups, tutorial)** → [[TODOs/Refactoring/Derived_Carrier_Role|Derived Carrier Role]] — 2026-11-26: plan only; open question: should 1-bay ships count as carriers?

- [ ] **Refresh the RTS HUD and menus with the navy and gold palette** → [[TODOs/Refactoring/RTS_UI_Refresh_Plan|RTS UI Refresh Plan]] · [[TODOs/Refactoring/RTS_UI_Refresh_Plan - Research|Research and audit evidence]]
  - Dropdown correction (2026-11-13): 38 dropdowns share brighter slate fill, clearer borders/chevrons and popup states. Skirmish section numbers removed; Players/Battle Settings heights match at 712. Saved read-back and previews verified; tests not run. Broader phases remain active.
  - First phase implemented (2026-11-12): verified Penpot → shared common/primary/destructive menu prefabs → all-UI palette, Rajdhani/Inter Tight and modest sizing. Follow-up: 47 menu actions across 11 screens inherit shared styles; 156 prefabs pass missing-reference checks; Unity saves/import checks clean. Tests not run.
  - Hover feedback strengthened across project controls; 275 saved controls checked, HUD/menu hover previews inspected. Live battle check blocked by separate map DI cycle; tests not run.
  - HUD correction: faction cards and controls use flat #202E40; card gradient disabled, gold borders retained. Six action labels share size 11.5 and fit; white enabled icons and three removed strips retained. Saved read-back and HUD preview verified; live visual acceptance pending.
  - Later phases: overflow/readability, feedback/input, aspect-ratio captures and large-fleet verification. Plan remains active.

- [ ] **Project organization follow-up** → [[TODOs/Refactoring/Project_Organization_Followup|Project Organization Follow-up]]
  - Next gate: see the linked plan; detailed recorded progress is retained in the historical backlog snapshot.

- [ ] **Rebalance to original Republic at War values; remove range classes; simplify Republic and CIS hardpoints** → [[TODOs/Refactoring/Original_Values_Rebalance|Original Values Rebalance]]; [[TODOs/Refactoring/Original_Values_Rebalance - Research|Original vs live tables and range-removal impact]]
  - Status: Phases 0–4 done 2026-10-25; class win rates still uneven (Separatist cruisers 12 %); WIP uncommitted.
  - Next: user playtest; decide Empire/Rebellion DPS tuning (hardpoint simplification).


- [ ] **Settings, hardpoint data and Unity Remote Config (A settings → B hardpoints → C remote config)** → [[TODOs/Refactoring/Settings_Hardpoints_Remote_Config]]; research [[TODOs/Refactoring/Settings_Hardpoints_Remote_Config - Research]]
  - 2026-12-14: research done, plan written. Blocked on user answers Q1–Q6 (hardpoint pain points, health source, value location, naming, remote scope, multiplayer sync). No source edits.

- [ ] **Faction scalability (per-faction data, unit/faction definitions)** → [[TODOs/Refactoring/Faction_Scalability|Faction Scalability]]
  - **Remaining**: Phase 1 playtest; Phases 2–5.

### Tooling

- [ ] **Battle hitch and GC attribution instruments (built-in markers + GC counters in hitch CSV, per-system alloc, hitch-triggered Profiler snapshot, allocation sweep, memory snapshots)** → [[TODOs/Tooling/Battle_Hitch_And_GC_Attribution_Instruments]]
  - 2026-11-18: written after the playtest left the ~300 ms hitch (every ~35 s, outside all recorded scopes) and 189 KB/frame GC unattributed. All seven tooling phases implemented; Unity compilation and source checks complete. Tests/replay baselines and H1/H2/H3 verdicts deferred; acceptance pending in the user queue.
  - 2026-11-18: reopened — H1 confirmed (blocking GC 288–296 ms); the recorder's own save/decode causes 4–17 s stalls during play → defer export to disarm, mark `instrument_busy`, fix `uncovered_ms` in the Editor.

- [ ] **Crash and error reporting (Unity Diagnostics)** → [[TODOs/Tooling/Crash_And_Error_Reporting|Crash And Error Reporting]]
  - Status: in progress 2026-11-02; user chose Diagnostics independent of usage consent. Local capture/context, consent wording, development probes and optional Jenkins symbols implemented; Editor/player-branch compilation clean, tests not run. Setup rechecked 2026-11-02: Cloud linked, effective Diagnostics enabled, Editor exceptions disabled, compilation clean. Company set to `GolinSkyCompany` and saved 2026-11-02; symbol credential, installed uploader and live job upload stage absent. Standalone upload verification remains pending. Guidance → [[Tooling/Crash_Reporting]].

- [ ] **Unify ALO imports with recipe-driven tools and concurrent-agent coordination** → [[TODOs/Tooling/Unified_ALO_Import_Pipeline|Unified ALO Import Pipeline]]; [[TODOs/Tooling/Unified_ALO_Import_Pipeline - Research|Tooling audit and reuse candidates]]
  - Status: in progress; job/lock/journal infrastructure and Rothana recipe implemented; `apply` disabled. On 2026-11-16, aligned Rothana and Endurance recipe group GUIDs and prefab paths with saved assets; Editor migration gates remain open.
  - Next: production conversion + Editor acceptance; Endurance/Rebel recipes; station/derivative adapters; concurrency recovery acceptance.

- [ ] **Add Jenkins GitHub draft releases** → [[TODOs/Tooling/Jenkins_GitHub_Releases|Jenkins GitHub Releases]]
  - **Remaining**: user adds `github-releases` credential and selects source build/tag; first live upload and recovery acceptance.
  - Rechecked 2026-11-08: installed tools match `main`; only `github-releases` credential missing (Jenkins has `unity-diagnostics-service-account` only). Build 37 (`v0.1.37`, commit pushed) is a valid source.

- [ ] **Game installer and auto-updater (Velopack + GitHub Releases)** → [[TODOs/Tooling/Game_Installer_Velopack|Game Installer Velopack]]
  - Status: in progress 2026-11-08. Launcher (`Tools/Launcher`, Velopack 1.2.161) and Jenkins pack stage (`New-VelopackRelease.ps1`) implemented and dry-run verified locally. Committed `b532d9bad`, publish job installed and `github-releases` credential present (2026-11-08). Remaining: push, new player build with launcher, install/update acceptance.

- [ ] **Set up Jenkins local Windows builds**
  - Ownership/acceptance gate remains unassigned; retained as an open backlog item.

### Documentation

## Awaiting Review

Code complete; only user acceptance left. Gates → [[TODOs/User_Acceptance_Queue]]. Policy → root `AGENTS.md` Plan Lifecycle step 4.

### Features

- [ ] **Dust sun god light: sun scattering on map/asteroid/hazard dust + light-shaft render feature (High Fidelity/Ultra/Cinematic)** → [[Review/Features/Dust_Sun_God_Light|Dust Sun God Light]] — 2026-12-14: implemented; compile clean, shaders compile D3D + Metal, offscreen High Fidelity render without errors. Tests not run. User acceptance pending.
- [ ] **Ambient space depth VFX: smoother map dust + pebbles/junk/deep motes, asteroid field pebbles/haze/rings, junk props retuned, firing haze** → [[Review/Features/Ambient_Space_Depth_Vfx|Ambient Space Depth VFX]] — 2026-12-05: implemented; dust one draw (35,880 verts), field cards ≤ 6000 baked at load, haze one shared particle system (160). `MapSpaceDustTests` 7/7, `AsteroidFieldAmbienceTests` 5/5, `UnitFiringHazeTests` 6/6, `RealEntityCompositionTests` 47/47 + 4 more fixtures green. 2026-12-13: rounded layered clouds on all 10 biomes. Hoth Ice haze checked in Cinematic and Performant at two zooms. `MapSpaceDustTests` 8/8. User acceptance pending.
- [ ] **Enemy AI fleet jobs and budget tiers (buy by job: anchor, carriers, line, artillery, screen, bombers, fighters; Quality → Standard → Cheap → LastResort by money, level and time)** → [[Review/Features/Enemy_AI_Fleet_Jobs_And_Budget_Tiers|Enemy AI Fleet Jobs and Budget Tiers]] — 2026-12-01: Phases 1–4 implemented (fleet plan model, 4 job lists + shared templates, `Ordnance` role, hero ships D7, rebuild pool removed D8, `fleetPlan` telemetry). `EnemyFleetPlanModelTests` 19/19, `FleetJobsDataTests` 8/8, `EnemyAi` 932/932, `Ships` 645/645, `Economy` 149/149, `Balance` 74/74, `Composition` 40/40. User battle check pending (Phase 5 log targets).
- [ ] **Seismic Charge: travelling wave damage + cinematic visuals (reuse ship-death distortion, blue XZ ring, fuse build-up; audio unchanged)** → [[Review/Features/Seismic_Charge_Travelling_Wave|Seismic Charge Travelling Wave]] — 2026-11-30: implemented; front reaches 336 at ~1.07 s with a strong ease-out (radius 210 → 420 → 336 by user), each target hit once as it arrives. `HarmonicBombTests` 9/9, `SerializedReferenceTests` 2/2, `Composition` 40/40, `Combat` 384/384. 2026-12-03: the `18%` sphere expands, holds, and implodes within the fuse before the planar XZ wave. `HarmonicBombTests` 10/10. User battle check pending (timing vs fighters, visuals).
- [ ] **Weapon opening volley stagger (all mounts of a ship opened fire on one frame; seen on Executor)** → [[Review/Features/Weapon_Opening_Volley_Stagger|Weapon Opening Volley Stagger]] — 2026-11-29: implemented; idle mounts start 0–0.75 s apart on a target change, reloading mounts unaffected. `Combat` 367/367. User battle check pending.

- [ ] **Enemy AI: heroes lead the fleet and are used by role; jobs for ships without one (MC50, MC80 Freedom, Stealth Corvette) (user 2026-12-09)** → [[Review/Features/Enemy_AI_Heroes_Lead_Fleet_And_Ships_Without_Job|Enemy AI Heroes Lead the Fleet, Ships Without a Job]] — 2026-12-10: implemented (hero jobs, hero-first buying, flagship in the main force, hero wing scout/strike duty, Republic stealth scout). `EnemyAi` 1,247/1,247. Left: user battle check.
- [ ] **Enemy AI hit-and-run vs capitals (strike group attacks a hostile big ship, pulls back together to repairer/station/main fleet, recovers, strikes again; also when defending the station)** → [[Review/Features/Enemy_AI_Hit_And_Run|Enemy AI Hit And Run]] — 2026-11-26: implemented (cycle model, striker selection, safe point, executor orders, disengage block, fleet-emergency buying, settings asset). EditMode: `EnemyAi` 843/843, `CombatMatchupTests` 44/44, `RealEntityCompositionTests` 37/37, `VContainerCompositionTests` 7/7. Not written: real-runner Navigation tests, production-strategy and context-builder tests for the new paths. User in-game check and threshold tuning pending. Related: [[Review/Bugs/Enemy_AI_Rebuild_And_Reserve]].
- [ ] **Squadron icon clustering rebuild (screen-space matrix grid, smooth, ship-aware, cheap)** → [[Review/Features/Squadron_Icon_Clustering_Rebuild|Squadron Icon Clustering Rebuild]] — 2026-11-18: phases 1–6 implemented and compiled (tests not run); remaining: user capture, station hull obstacles, optional mesh batching.
  - 2026-11-26: moved to Review by user decision; only user acceptance left (see plan "Review 2026-11-26").
- [ ] **Squadron bay rotation: ship-wide active squadron cap (Bulwark = 1)** → [[Review/Features/Squadron_Bay_Rotation_Plan|Squadron Bay Rotation Plan]]
  - 2026-11-18: Gemini per-bay data edit reverted (`8925de639`); code/data back to pre-Gemini state. Plan: Phase 1 per-ship `HangarMaxActive` code, Phase 2 values (12 ships → 0, 28 → 1), Phase 3 cap-aware AI/preload readers, Phase 4 rotation for all except Venator/VenatorII/Lucrehulk/Secutor/MC80Independence/HomeOne/ImperialVenator/ISDI/ISDII. Bulwark Mk1 = 0 (confirmed).
  - 2026-11-26: moved to Review by user decision; only user acceptance left (see plan "Review 2026-11-26").
- [ ] **Dynamic in-game tutorial (in-match hints: camera, select, move, minimap, build, counters tooltip, build queue, abilities + auto-power, level up, research, map systems)** → [[Review/Features/Ingame_Tutorial_Plan|In-Game Tutorial Plan]]
  - UI spotlight migration 2026-11-11: shared UI frames replaced by a 65% dim overlay with target cutout; added per-element `IUiHighlight` API and own-graphic 1.2 s pulse (compile/bindings verified, visual check pending); optional pointer blocking defaults off. Loading-time minimap `HideTarget` exception fixed 2026-11-11 with marker lifecycle tracking; compiled, startup replay pending. User-authorized tests: Ui 274/274 and Core 150/150 passed; visual acceptance pending.
  - Status: in progress. Phase 0 decided 2026-11-09: in-match hints only (guided battle deferred), plain text, text-only coach card (layout A) + pulsing ring, 3 s gap, basics pause during combat. Phases 1–7 + settings done 2026-11-09 (compiles clean; tests not run; not run in-game): hint card UI, HUD anchors, 10 basics + 18 event hints, Show/Reset hints in Settings, Turn off on card. Remaining: audio cue (needs clip), optional analytics, tests, user in-game check.
  - Input glyphs added 2026-11-09: white mouse/keycaps, red active mouse control, live settings bindings and station-selection prerequisite prompts. Imported/saved and visually previewed; tests not run.
  - Onboarding redesign 2026-11-09: lessons of small steps, auto-inserted prerequisite steps (select unit / station), world targets (mine near station, satellite pad), mine-first order, pause/speed, shortcuts, split research, level up after station. 50 steps, 14 onboarding + 8 event lessons. Compiles clean; tests not run; in-game check pending; audio cue remains open.
  - 2026-11-26: moved to Review by user decision; only user acceptance left (see plan "Review 2026-11-26").
- [ ] **Defense satellites: capturable pads around mining points, 5 satellite types, AI use** → [[Review/Features/Defense_Satellites_Plan|Defense Satellites Plan]]
  - Status: implemented 2026-10-28; satellite prefabs have uncommitted changes.
  - Next: commit prefab WIP; user in-game acceptance (combat, visuals, capture/build flow, AI).
  - 2026-11-26: moved to Review by user decision; only user acceptance left (see plan "Review 2026-11-26").

### Bugs

- [ ] **Player crashed on every exit (engine shutdown, Engine Diagnostics)** → [[Review/Bugs/Player_Exit_Crash|Player Exit Crash]] — 2026-12-24: Engine Diagnostics turned off; development player exits clean (0 of 2 crash, control build 3 of 3). Waiting for a release build check.
- [ ] **Enemy AI: station assault rated on the whole fleet, kept below the entry line, center push, must-spend hold, no 1-ship raids (user battle 2026-12-14)** → [[Review/Bugs/Enemy_AI_Station_Assault_Gate_And_Center_Hold|Enemy AI Station Assault Gate and Center Hold]]; rules [[Rules/ENEMY_AI_CHANGE_RULES]] — 2026-12-14: F1–F5, F7 implemented (`65182c42a`, `3e1a29bdb`, `bb16df456`); F6 closed on evidence. D1–D3 took the proposals (push 1.5, keep 0.75 / 45 s, reserve unchanged). `EnemyAi` 1,314/1,314. Gate: user check battle.
- [ ] **Ship AO re-baked on UV2: 103 maps, no shared texels** → [[Review/Bugs/Ship_AO_UV2_Rebake|Ship AO UV2 Rebake]] — 2026-12-10: `_OcclusionUV` switch in Ship Lit/Wreck, UV2 layout + import unwrap, raycast baker ([[AssetPipeline/Guides/SHIP_AO_BAKE]]); UV2 sharing ≤ 1.0× on all 103 (UV0 up to 280×). Tests not run. Gate: in-game look.
- [ ] **Squadron class rebalance: Avenger interceptor, Belbullab fighter, V-19 price cut** → [[Review/Bugs/Squadron_Class_Rebalance|Squadron Class Rebalance]] — 2026-12-01: implemented and verified in Unity EditMode. Battle acceptance pending.
- [ ] **Shield impact spam, beam-on-shield rings, laser white line at distance, tractor beam look** → [[Review/Bugs/Shield_And_Beam_Vfx_Fixes]]
  - 2026-11-29: implemented. Shield contact spots (merge, no eviction, repeating rings, 1 material write/frame); beams re-pulse shields every 0.2 s + `ShieldContact` flare; laser 3 px min width in shader + core fade at distance; tractor wide (3.5) white glow, no core. Tests: Combat, Health, Composition, TractorBeamSettingsTests pass. Gate: in-game look.
- [ ] **Squadron faction identity rebalance (price, strength, deployment)** → [[Review/Bugs/Squadron_Faction_Identity_Rebalance]]
  - 2026-11-28: CIS had ~2× value per credit. Built `Tools/SquadronRebalance/PairTuner.py` (fair price from tie counts); applied tuned fighter/interceptor stats (fair prices within 3%), weapon bolts, bomber warheads, prices + build time = price / 40, hero prices, station bays `3/9`, carriers equalized by ship size (ship cap 1/2/3/4). Corrected: Acclamator was fine; CIS carriers launched the fewest (9). Tests: Squadrons, Combat, Balance, Economy, Ships, GameFlow, EnemyAi pass. Gate: user battle check. Not committed.
- [ ] **Enemy AI rebuild after wipe, reserve past the fleet cap, Executor deploy, refund telemetry** → [[Review/Bugs/Enemy_AI_Rebuild_And_Reserve]]
  - 2026-11-26: from the 20:55 player-build battle (Rebel P1 zero-ship stall, Empire AI 606k bank). Role rebuild pool, reserve = 1 fleet past the cap with FIFO landing, aggregated `capitalRefunded` + 60 s pause. `EnemyAi` 769/769 and `RealEntityCompositionTests` 37/37 passed; in-game check left. Hit-and-run tactics split off.
- [ ] **Carrier role on ships with 0 squadrons (12 ships keep `UnitRole.Carrier`; `IsCarrier` ignores `HangarMaxActive`)** → [[Review/Bugs/Carrier_Role_On_Zero_Squadron_Ships]] — 2026-11-26: fixed (both `IsCarrier` checks + 12 ships + 3 texts); related tests passed; tooltip check left.
- [ ] **Hardpoint-based weapon reach (Praetor/big ships hold with guns out of range; radar + planar leftovers)** → [[Review/Bugs/Hardpoint_Based_Weapon_Reach]] — 2026-11-20: multipliers baked on 16 big-ship prefabs, radar raised on 15 ships; planar leftovers and in-game check remain.
  - 2026-11-26: moved to Review by user decision; only user acceptance left (see plan "Review 2026-11-26").
- [ ] **Weapon fire rate drops at low FPS (shots gated on visual projectile pool, 1 bolt/frame growth)** → [[Review/Bugs/Weapon_Fire_Rate_Low_FPS]]
  - 2026-11-18: cause from source after online battles 2026-11-17 (logs `Logs/OnlineBattles/20261117T1650Z/`). Nothing implemented; Phase 1 measurement next.
  - 2026-11-26: moved to Review by user decision; only user acceptance left (see plan "Review 2026-11-26").
- [ ] **Attack order: hold while in range, no run-away / map-edge legs** → [[Review/Bugs/Attack_Order_Hold_In_Range]]
  - 2026-11-18: attack arc, hold band, same-target refresh and telemetry implemented. The 18:25 battle logged 453 inward or level approach legs and one permitted outward hull-contact retreat. Active: launcher-only artillery fallback, retreat facing verification, and affected Navigation/BattleInput/Combat regression coverage.
  - 2026-11-26: moved to Review by user decision; only user acceptance left (see plan "Review 2026-11-26").
- [ ] **Squadron icon anchor lag (0.8 s filter outside Travel mode)** → [[Review/Bugs/Squadron_Icon_Anchor_Lag|Squadron Icon Anchor Lag]] — 2026-11-18: plan created; not started.
  - 2026-11-26: moved to Review by user decision; only user acceptance left (see plan "Review 2026-11-26").
- [ ] **Rebalance carrier deployment and squadron stats** → [[Review/Bugs/Carrier_and_Squadron_Rebalance|Carrier and Squadron Rebalance]]
  - 2026-11-14 exact target sheet: 17 regular types with craft/DPS/hull/shield/recovery/weapon budgets; all 34 carriers assigned 1–2 squads per supported role plus total stock. CIS fixed at 13/11/10 F/I/B; per-craft quality verified Rebel > Republic > Empire > CIS. [[Review/Bugs/Carrier_and_Squadron_Rebalance - Unit Amount Research|Calculations]]. Implemented:17 regular stats,14 resized prefabs,34 carrier targets, descriptions and AI live/pending launch counting. Unity compilation, saved bindings and live DPS verified; tests not run. Station/purchase economics and gameplay acceptance remain.
  - Reopened 2026-11-12 after failed fresh-match balance acceptance. Original 29 loadouts match; telemetry confirms Republic/Rebel squadron kill advantage. Implemented 1 s CIS launches, no loss-triggered cooldown reset, 5 s recent window and faction station counts 5/4/3/2. Applied approved direct-purchase prices. 2026-11-14 live/reserve counting and34-carrier coverage implemented. Remaining: strength playtest and station/purchase economics; [[Review/Bugs/Carrier_and_Squadron_Rebalance - Research|audit evidence]].
  - 2026-11-26: moved to Review by user decision; only user acceptance left (see plan "Review 2026-11-26").
- [ ] **Fix defense satellite review findings** → [[Review/Bugs/Defense_Satellites_Review_Fixes|Defense Satellites Review Fixes]]; parent: [[Review/Features/Defense_Satellites_Plan|Defense Satellites Plan]]
  - Status: fixes #1–#10 implemented 2026-10-28; #3 kept by user.
  - Next: user in-game check (#4 build order, #5 raids, #10 cues, #11 rings, #12 home mines).
  - 2026-11-26: moved to Review by user decision; only user acceptance left (see plan "Review 2026-11-26").
- [ ] **Replace silent null returns with fail-fast/Try APIs** (Wave 1) → [[Review/Bugs/Fail_Fast_Null_Returns|Fail-Fast Null Returns]]
  - Next gate: see the linked plan; detailed recorded progress is retained in the historical backlog snapshot.
  - 2026-11-26: moved to Review by user decision; only user acceptance left (see plan "Review 2026-11-26").

### Optimization

- [ ] **Job System audit: flush target-selection reads, collected due pass, persistent facing buffers, polled-job flushes** → [[Review/Optimization/Job_System_Audit_Plan|Job System Audit Plan]]
  - 2026-11-26: static audit of 30 jobs; 3 real + 2 minor findings, sorted by priority. Nothing implemented. Next: Phase 1 `ScheduleBatchedJobs()` in `TargetSelectionBatch`.
  - 2026-11-26 source review: all 4 findings confirmed. Phase 1 → "cheap, unmeasured" (+ `Capture` tests); Phase 2 gate → `ProcessDueEventsSerialCollected` via existing microbenchmark; Phase 4 → optional.
  - 2026-11-26 implementation: all 4 phases done; due job replaced by a collected pass after microbenchmark; compile clean; `Combat`, `Capture`, `Navigation`, `Audio`, `Core` passed. Gates: Phase 1 worker-overlap capture, in-battle combat check.

### Refactoring

- [ ] **Enemy AI layers and group states (user review 2026-12-07)** → [[Review/Refactoring/Enemy_AI_Layers_And_Group_States|Enemy AI Layers and Group States]]; evidence [[Review/Refactoring/Enemy_AI_Layers_And_Group_States - Research|Research]]
  - 2026-12-07: plan approved. 8 steps: folders by layer → strings to enums → split `EnemyTeamRequestPlanner` → group state classes → team answers → economy/battle shared models → purchase steps → telemetry and large classes.
  - Run A (steps 1–3, `5e597702b`…`d551dc720`): layer folders, enums, 4 team answers. EnemyAi 1048/1048.
  - Run B (step 4, `a0310b27c`…`86667cd07`): 11 state classes, `EnemyGroupStateMachine` only switches, state list per group kind.
  - Run C (step 5, `c08018ae9`…`c40a3ed7a`): answers own their feature; a layer above the machine, not machine states (plan Decision).
  - Runs D–E (steps 6–7, `30c037d35`…`616443ce6`): economy reads named facts; 7 purchase steps; strategy 997 → 716.
  - Runs F–G (step 8, `4cd9aee93`…`592be95f1`): context builder 1792 → 1363 (`Build` 500 → 54); 9 telemetry recorders.
  - Runs H–I (step 8, `7372e1c98`…`23f22cbcd`): planner 948 → 565, commander 794 → 522, strike orders 904 → 411, target finder 957 → 460, route safety 730 → 465, placement 989 → 743.
  - 2026-12-08: code-complete. EnemyAi 1095/1095, DependencyDirectionTests 4/4, Composition 50/50, Economy 153/153, SuperWeaponTests 31/31, PlayerSaveTests 20/20. Next: user gates in [[TODOs/User_Acceptance_Queue#Enemy AI Layers And Group States]].

- [ ] **Enemy AI code cleanup (user review 2026-12-07)** → [[Review/Refactoring/Enemy_AI_Code_Cleanup|Enemy AI Code Cleanup]]
  - 2026-12-07: request chain fix, group id, braces, alias, decision model, team requests, deployment, 5 class splits. Comment removal skipped.
  - 2026-12-07: `EnemyAi` 1,039 / 1,039 passed after 23 stale tests were fixed (`66595a394`).
  - Next: user in-game check (one skirmish vs AI).

- [ ] **Derive hardpoint HP from hull HP (budget ratio, type weights, per-class minimum)** → [[Review/Refactoring/Hardpoint_Health_From_Hull_Plan|Hardpoint Health From Hull]]; [[Review/Refactoring/Hardpoint_Health_From_Hull_Plan - Research|Current Σ HP / hull table]]
  - Status: implemented 2026-10-29 (`R = 1.15`, 62 data / 61 prefabs migrated); tests not run.
  - Next: user skirmish/tuning acceptance; refresh ALO recipe HP baselines before next import.
  - 2026-11-26: moved to Review by user decision; only user acceptance left (see plan "Review 2026-11-26").

## Architecture Backlog

- [ ] Audit gameplay services for direct `IUiService` or `BaseUi` references.
  - Ownership/acceptance gate remains unassigned; retained as an open backlog item.

- [ ] Migrate UI creation calls from services into feature UI controllers / presenters.
  - Ownership/acceptance gate remains unassigned; retained as an open backlog item.

- [ ] Ensure all feature data container classes (`<Feature>Data`) inherit from `Data` ScriptableObject.
  - Ownership/acceptance gate remains unassigned; retained as an open backlog item.

## Superseded Plans

- **Capital attack movement + class rework fixes** → [[Done/Bugs/Capital_Movement_And_Class_Rework_Fixes]]
  - Status: in progress (2026-11-17). Done: map seed/layout log (`BattleMapTelemetry` → `_map.csv`). ISD I spawn fixed and user-confirmed 2026-11-17 (a station-centred origin tied between the main region and a corner pocket; the larger region now wins). Next: Phase 1/2 movement issues and the uncommitted class-rework edits. Then the Titan/Allegiance freeze, Executor holding out of reach, Tector stern-first retreat at stations, and class-rework review defects.
  - 2026-11-26: closed by user decision (duplicate / superseded); disposition in the plan.
- **[AGY] Weapon Fire Rate Degradation and Ability Sync Crash at Low FPS** → [[Done/Bugs/Weapon_Fire_Rate_And_Network_Sync_Low_FPS_AGY|Plan]]
  - 2026-11-26: closed by user decision (duplicate / superseded); disposition in the plan.
- **[AGY] Capital Movement and Class Rework Fixes (Audit & Reconciled Plan)** → [[Done/Bugs/Capital_Movement_And_Class_Rework_Fixes_AGY|Plan]]
  - 2026-11-26: closed by user decision (duplicate / superseded); disposition in the plan.
- **[AGY] Ship Attack Order Hold-in-Range Band and Formation Offset Fix** → [[Done/Bugs/Attack_Order_Hold_In_Range_And_Formation_Offsets_AGY|Plan]]
  - 2026-11-26: closed by user decision (duplicate / superseded); disposition in the plan.
- **[AGY] Enemy AI Mid-Fight Base Defense at Level 3 and Difficulty Consistency** → [[Done/Bugs/Enemy_AI_Base_Defense_And_MidGame_Consistency_AGY|Plan]]
  - 2026-11-26: closed by user decision (duplicate / superseded); disposition in the plan.
- **[AGY] Online Battle 10-20 FPS Host and Client Performance Optimization** → [[Done/Optimization/Online_Battle_Low_FPS_Host_And_Client_AGY|Plan]]
  - 2026-11-26: closed by user decision (duplicate / superseded); disposition in the plan.

- **UltraHard AI follow-up (22:12 battle) + end-game crash + player ships idle after kill** → [[Done/Bugs/Enemy_AI_UltraHard_Followup_And_Ship_Idle]]; follows [[Done/Bugs/Enemy_AI_UltraHard_Collapse_And_Attack_Order_Loss]] (acceptance failed)
  - Status: blocked (2026-11-19). Superseded by [[Done/Bugs/Enemy_AI_Active_Play_And_Ship_Combat]] after the 00:49 battle (AI Medium, idle, no top-left capture, second station, stern-first firing).

## Done

### Optimization

- [x] **Bolt noise reduction: 1-shot salvos (PD 2), bolts +35% speed, DPS and reload unchanged** → [[Done/Optimization/Bolt_Noise_Reduction|Bolt Noise Reduction]] — 2026-11-24: shots/s −47%; all 111 weapon DPS identical; in-game check pending.
- [x] **Weapon cadence spread (reverted)** → [[Done/Optimization/Weapon_Cadence_Spread_Plan|Weapon Cadence Spread Plan]] — 2026-11-24: cadence spread, speed ×2 and single-shot DPS passes tried, then fully reverted by user; not a completed feature. Survivability-per-slot finding kept in the plan.
- [x] **Projectile visual reduction: missiles/torpedoes 1 shot, reload ×2, speed ×2, short trails; milder bolt pass** → [[Done/Optimization/Projectile_Visual_Reduction_Plan|Projectile Visual Reduction Plan]] — 2026-11-19: plan drafted from source values; decided: missile and torpedo salvo = 1, fighter warheads speed + trail only, torpedo size unchanged; missile defense stays with a 50–75% stop target (Phase 1b); TIE Avenger seeker countermeasure to be removed (Phase 1c, only squadron with missile defense); ship defense = one roll per mount per missile (Phase 1b); all questions decided.
  - 2026-11-19: Phases 1, 1b, 1c implemented and compiled (family data, trails, one-roll-per-mount defense, 8 mount values, seeker removed). DPS identical for all units; simulator TTK −8…−20% from speed ×2 alone (salvo change alone ±1.5%) → user decision. Tests not run. Next: user in-game check, accept/adjust speed, Phase 2 needs per-family projectile counters, then a battle capture.
  - 2026-11-19: missile "N-burst" descriptions fixed; unrelated failing test `TooltipDisplaysFixedCancelBinding` fixed in `InputBindingService` (key names from binding path); rerun pending.
  - 2026-11-19: Phase 2 bolt cuts applied (DPS identical for all units); missiles accepted in game. Done with acceptance pending: bolt look in battle → [[TODOs/User_Acceptance_Queue]].

- [x] **Live battle CPU and pool demand** → [[Done/Optimization/Live_Battle_CPU_And_Pool_Demand]] — implemented/tested; heavy-capital/Boost live verification complete; moving-target cost and admission-latency limitations recorded.

- [x] **Remove enemy AI production spikes** → [[Done/Optimization/Enemy_Production_CPU_Spike_Plan|Enemy Production CPU Spike Plan]]
  - 2026-11-14: cheap checks, threat snapshot and per-frame query reuse. Same map and AI after restoring an autosave: production tick max 4.55 ms versus 294.08 ms in the original live capture. Twelve full-map scans peaked at 3.30 ms. Unity compiled with zero errors. Automated tests not run.

- [x] **Restore FPS during ship reinforcement placement (spawn grid overlay)** → [[Done/Optimization/Spawn_Grid_Overlay_Performance_Plan|Spawn Grid Overlay Performance Plan]]
  - Completed 2026-11-14: all four phases implemented — deduplicated clearance, allocation-free contact filtering, cached asynchronous reachability and bucketed point checks. Source/diff checks passed; full compile blocked by 3 unrelated ShipSelectionReuseTests CS1501 errors. Tests and runtime FPS unmeasured; acceptance → [[TODOs/User_Acceptance_Queue]].

- [x] **Switch ship pathfinding from raster grid to Burst triangle graph (BurstTriangulator + triangle A* + funnel)** → [[Done/Optimization/Graph_Pathfinding_Plan|Graph Pathfinding Plan]]; [[Done/Optimization/Graph_Pathfinding_Plan - Research|Verified data and package research]]
  - 2026-11-06: switched the runtime planner to the triangle graph and moved the raster baseline into Editor parity fixtures. Unity compiled both assemblies and Burst emitted native code for eight jobs. Navigation acceptance pending → [[TODOs/User_Acceptance_Queue]].

- [x] **Mac GPU fixes: 77% + FSR 1 Mac default, FXAA off, hazard tight mesh, shader prewarm, Mac re-sign** → [[Done/Optimization/Mac_GPU_Frame_Budget_Plan|Mac GPU Frame Budget Plan]]
  - 2026-10-30 fix plan from existing Mac Metal trace (2940×1846, MSAA 2× + FXAA, 452 ms hitch). No code changed yet.
  - Implemented 2026-10-30; Unity compile/import and diff checks passed. No tests, measurements or Mac build. User acceptance → [[TODOs/User_Acceptance_Queue]].

- [x] **Fix decorative asteroid rendering and follow up both performance audits** → [[Done/Optimization/Battle_Rendering_Performance_Audit|Battle Rendering Performance Audit]]; [[Done/Optimization/Battle_Rendering_Performance_Audit - Research|Both audits, measurements and VFX findings]]
  - **Audited 2026-10-28**: asteroid on/off/restored = 39.228 → 100.912 → 39.353 FPS; Performant = 19.318 → 48.634 → 19.350 FPS. Camera fixed within each comparison; no cross-preset regression claim.
  - **Required**: retain verified instanced asteroid materials/draws; reject asteroids wholly outside the camera frustum using transformed bounds. Distance-only filtering is insufficient.
  - **Remaining**: implement/measure culling and geometry reduction; attribute 128-sample nebula and post-processing cost; review legacy explosion materials/shadow flags; repair Frame Debugger and stale-camera capture errors. No code changes or tests in audit.
  - Merged 2026-10-29 into [[TODOs/Optimization/Battle_FPS_Recovery_Plan]].

- [x] **Optimize projectile VFX for PC without logic changes** → [[Done/Optimization/Projectile_VFX_PC_Optimization_Plan|Projectile VFX PC Optimization]]; [[Done/Optimization/Projectile_VFX_PC_Optimization_Plan - Research|Prefab, material and runtime variation audit]]
  - **Next**: verify equivalent head/trail material sharing, remove unnecessary bolt texture CPU copies, measure scoped fade/shader experiments and validate the full faction/mount/ability/superweapon variation matrix.
  - Merged 2026-10-29 into [[TODOs/Optimization/Battle_FPS_Recovery_Plan]].

- [x] **Consolidate the late-battle CPU fix record** → [[Done/Optimization/Late_Battle_CPU_Fix_Plan|Late Battle CPU Fix Record]]; evidence `Docs/Audits/2026-10-29-Live-Battle-CPU`
  - Remaining tests completed 2026-10-30: `BattleInput` 206, `Squadrons` 81, `EnemyAi` 193, `Map` 37, `Ui` 224, `Vision` 61, `Navigation` 164, `Core` 127 — all passed (1,093 executions / 1,078 distinct names). Marker tag assertion casing fixed; Map/Core/Ui transient failures passed on rerun. Reports → `Logs/Tests/20261030-LateBattleCPU/summary.json`.
  - 2026-10-30: selection shader/attack-only updates, shared shot storage + loading prewarm, capped squadron/capture updates, shared spatial targeting, transform snapshot job, centralized icon projection and allocation fixes implemented. Unity compilation/shader/import and source checks passed; tests not run.
  - Follow-up 2026-10-30: user-authorized crowded PC battle; capture geometry scan microbenchmark −42.0% with identical tallies; destroyed-target pilot exception fixed. Post-fix capture max 1.2845 ms / Console 0 errors. Actual prewarm 72 creations / 6 prefabs, maximum Awake 0.2357 ms; old 27 ms cost not reproduced.
  - Review fixes 2026-10-30: roster/completion prewarm share a 4 ms loading budget; Add/Invalidate refresh all capture areas on the next tick. Added unrun Capture regressions; scripts imported/compiled, diff check passed. Mac/Metal + PC multi-selection/attack visual checks remain open.
  - Remaining: historical M2 shot/capture root causes and matched Editor + Development Player acceptance. New evidence → `Docs/Audits/2026-10-30-Late-Battle-CPU/analysis.md`; tests not run. These investigations and acceptance transferred to [[TODOs/Optimization/Battle_CPU_Performance_Plan#Late-battle CPU follow-up]] on 2026-11-16.

- [x] **Apply battle CPU fixes (targeting, due events, audio mix, navigation, squadrons)** → [[Done/Optimization/Battle_CPU_Fixes_Plan|Battle CPU Fixes Plan]]; [[Done/Optimization/Battle_CPU_Fixes_Plan - Research|Phase 8 acceptance checklist]]
  - **Remaining**: matched ≥3×10 s captures at 1×/4×, controlled warm-selection/visual and combat behavior gates, Development Player confirmation, with remaining scope in the active CPU plan. Phase 7 readiness was implemented in [[Done/Bugs/Boost_Weapon_Power_Fire_Rate_Fix]].
  - Merged 2026-10-29 into [[TODOs/Optimization/Battle_CPU_Performance_Plan]].

- [x] **Optimize battle attacks and projectile reuse** → [[Done/Optimization/Battle_Attack_Optimization_Plan|Attack preparation, commit and pooling]]; [[Done/Optimization/Battle_Attack_Optimization_Plan - Research|Implementation history and phase gates]]
  - **Next**: target snapshot/fallback attribution, measured shared work, due-event lookup/emission/impact breakdown, warm-pool creation/lifecycle checks; preserve combat parity.
  - Merged 2026-10-29 into [[TODOs/Optimization/Battle_CPU_Performance_Plan]].

- [x] **Optimize battle particle rendering** → [[Done/Optimization/Battle_Particle_Rendering_Optimization_Plan|Effects and squadron indicators]]; [[Done/Optimization/Battle_Particle_Rendering_Optimization_Plan - Research|Verified rendering and historical navigation evidence]]
  - **Next**: combat appearance/lifecycle acceptance and measured muzzle/bolt/smoke submission work; skip broad idle-session profiling. Shadows/motion blur only after higher-priority effects.
  - Merged 2026-10-29 into [[TODOs/Optimization/Battle_FPS_Recovery_Plan]].

- [x] **Optimize Burst jobs (lengthsq, select/SIMD, scheduling)** → [[Done/Optimization/Burst_Jobs_Optimization_Plan|Burst Jobs Optimization]]; [[Done/Optimization/Burst_Jobs_Optimization_Plan - Research|17-job audit and findings]]
  - **Phase 1 harness done 2026-10-22**: perf package + `Tests/Benchmarks` (radar + target-filter if/?:/select kernels); parity 18/18; Editor timings favour branch-free except at low pass ratios.
  - **2026-10-22 execution**: target/fog, shield SoA clipping, radar eligibility/XZ layout, due predicate and navigation stamps/raster/LOS implemented. SSE2/AVX2 assembly captured; 156 distinct EditMode cases pass after Burst cache invalidation, including earlier-kernel reruns and shield-swap integration.
  - **Scheduling 2026-10-22**: bolt Update → LateTick; radar preparation overlap within FixedTick (83 distinct tests pass). Fighter PostTick → pre-combat LateTick now implemented through ordered lifecycle bridge, with spawn/pool/root-write/teardown guards; 73 distinct follow-up tests pass. Compile clean; composition logs unrelated ambience EditMode destruction errors.
  - **Remaining**: user Player baseline + ≥3 `PlayerBranchVariant*` runs, battle pass ratios, matched timing acceptance, batch/branch winners, fighter scheduling performance acceptance, Phase 6 tuning and deferred shield batching decision. Plan remains active.
  - Merged 2026-10-29 into [[TODOs/Optimization/Battle_CPU_Performance_Plan]].

- [x] **Pool squadron contexts to remove launch spikes** → [[Done/Optimization/Squadron_Pooling_Plan|Squadron Pooling]]
  - **Next**: restart Editor → rerun EditMode → user checks launches/deaths/reinforcements in-game.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

### Bugs
- [x] **Spacing nudge turns holding ships 180° away from their target (multi-select Attack / Attack-Move)** → [[Done/Bugs/Spacing_Nudge_Turns_Ship_Away|Spacing Nudge Turns Ship Away]]
  - 2026-11-25: done (`acceptance: pending-user`). Nudge slides sideways around the hold target; goals > 100° off the heading are refused; settle hops longer than 2× their distance fail instead of looping. Compile clean; `Navigation` tests added, not run. Gates → [[TODOs/User_Acceptance_Queue#Spacing Nudge]].
  - 2026-11-25: cause found from source and Nov 24 telemetry; plan created.
- [x] **Targeting mode input lock (armed Attack / Guard / Waypoint / orbital weapon blocks left-click; action cursors; target markers)** → [[Done/Bugs/Targeting_Mode_Input_Lock]]
  - 2026-11-25: done (`acceptance: pending-user`). World left-click cancels every armed mode; wrong right-click on Attack / Guard cancels; action icon cursor per mode; target markers for ability, orbital and attack-move. Waypoint left-click discards points (default). Compile clean; `BattleInput` / `Ui` / `Abilities` tests updated, not run. Gates → [[TODOs/User_Acceptance_Queue#Targeting Mode Input Lock]].
  - 2026-11-25: plan created from source inspection (not reproduced in-game).
- [x] **Enemy AI opening and task groups** → [[Done/Bugs/Enemy_AI_Opening_And_Task_Groups]]; follows [[TODOs/Bugs/Enemy_AI_Economy_Strategy]]
  - 2026-11-25: **closed on the user's request** (`acceptance: pending-user`). 2v2 host log 2026-11-24 23:15: opening and mid game work; no AI assaults a station and the allied AI does not join a push → [[TODOs/Bugs/Enemy_AI_Station_Push_And_Ally_Assault]]. W8 / W29, W58, W44 gaps carried there. No tests run for the closure.
  - 2026-11-23: Round 10 implemented (W46–W57, W59, W61–W69), related test categories green. Open: W58 (dev-build capture), W60 playtest gates.
  - 2026-11-22: online 2v2 20:12 reviewed → Round 10 (W46–W60) planned, not started.
  - 2026-11-22 late: **Round 9 implemented** on "read and execute" (defaults W34 c, W36 a, W41 skip): zone forces commit every ship, leftovers hold; local rating from the committed body + death re-rate; assault at the unit cap and kept at 2 : 1; critical = time-to-loss < 2 × quickest defender arrival; critical buys by value per slot; armada by strength (2 capitals or not beaten 2 : 1), 15 s response hold; capitals skip unsafe relays; no saving target that does not fit; station ring 4 at the cap; wider forward spawn ring; Interdict auto-use only near hostile stations / relays / retreats; W43 telemetry. Compiled 0 errors; tests written, not run. Open: W44 gaps, W45 playtest gates, W8 / W29, W14, W28.
  - Battle 14:32 (2026-11-22, Medium 1v1, Empire AI vs Rebellion human, first on W15–W30 + hull × 2 + Rebellion buff): AI lost after 55 min (151 of 153 ships lost; human 81 of 91). User: "all working not bad". **Round 9 planned, not approved, not started:** W31 zone forces commit every ship (4 of 14 idle 4 min while the rest died), W32 local rating from the fighting body (read "no hostiles" during the loss), W33 assault at the unit cap (34 s assault against 0 hostile ships), W35 critical-station buying by capacity slot (26 Arquitens with 126,000 banked), W36 "critical" by time-to-loss (critical 19 min on stripped shields), W37 armada by strength, W38 capital landing (Executor dead in 74 s), W34 money at the cap (bank > 50,000 for 37.5 min; user decision), W39 Interdict cancel, W40 late spawn points, W41 Field Repairs (decision), W42 satellite throttle (watch), W43 telemetry, W44 tests, W45 playtest gates. Confirmed in the log: W18, W11 / W20, W1 / W2, W27, W16c, W19. Roles (W8) need a re-proposal after today's balance.
  - Online 2v2 20:13 (2026-11-21, host log, build v0.1.75 without W15–W22), read 2026-11-22: late game the AI is tied to zones — Player3 held the centre with 13 ships (no hostile near) while its ally's station fell; ally help needs a critical station and a responder outside recovery, so it never fired. 2026-11-22: W23 zone takes only the force it needs, W24 ally help at first pressure and in recovery (combined strength), W25 hostile armada tracking + intercept / gather, W26 counter-selection against a threatening armada, W27 platforms never outbid ships, W28 logging (`production-wait`, `armadaResponse`, missing purchase rows), W30 tests — implemented, compile clean, tests not run. Open: W28 cause fix from the next host log, W29 unit choice by role (waits for the user's W8 flag review). Opening to mid game unchanged (user rule).
  - Battle 16:04 (2026-11-21, first on W1–W13 code, after shield-regen / repair / platform buffs): AI lost 134 ships (median life 86 s). Planned, not started: W15 shield regeneration in the strength math (77 % of AI damage ended in shields), W16 repair in the math + repair satellite as target + AI builds repair satellites (accepted: one per pad group beside an armed satellite), W17 platforms in local fights, W18 no same-type stacking in the build queue (34 Diamonds held the cap at 120 / 120 with 34,000 unspent), W19 bombers without a raid join the ship fight (accepted), W20 retarget reason telemetry, W21 tests, W22 ready for [[Done/Features/Map_Satellite_Pad_Expansion]] (satellite spending, free pads, wings per point not per pad). W9 failed in the log (0 raids); W1, W2, W3 (platform), W6 confirmed.
  - 2026-11-21 late: W15–W22 implemented (regen + repair in the strength math, repair satellites built and shot first, platforms in local fights, one waiting build per ship type, idle bombers take the ship fight's target, `retarget=` telemetry, free pads / merged overlapping pads / one satellite build at a time). Compile clean; W21 tests green 2026-11-22 (`EnemyAi` 613, `Combat` 329). Open: W8 flag review, W14, battle check → [[TODOs/User_Acceptance_Queue]].
  - Status: in progress (2026-11-21). One open-work list W1–W14 in the plan replaces the rounds: W1 second station levels up, W2 second station early (price reserved), W3 placement follows the living base, W4 wing commander vs squadron rework, W5 capture pull-back after the attack-move change, W6 capture wings = cheapest fighter + interceptor with spare money, W7 every ability on the auto system, W8 ship role flags, W9 bomber raids, W10 stall by site changes (accepted), W11 keep the attack target (accepted), W12 Survival mining normalized, W13 relation-only tests, W14 owed verification. 2026-11-21: W1–W7, W9–W13 implemented, tests green except 2 unrelated Balance failures; open: W8 flag review (AI not reading roles yet), W14. Rounds 1–7, Rebellion balance, economy normalization and the compact AI log are implemented and committed; playtests pending.
  - Round 7 (2026-11-20, acceptance pending → [[TODOs/User_Acceptance_Queue]]): round-6 playtest 17:44 (Rebellion AI) — start good, ship selection awful: 55 Nebulon-B, first level-4 ship at 12:08; 22,000 of the opening 30,000 went to two platforms. Fixed: ships only from the station level and one below (`SHIP_TIER_SPAN`); a fleet below 10 ships takes only the cheapest platform. Compiled, tests updated, not run, uncommitted.
  - Status: done 2026-11-20, acceptance pending (round-6 playtest → [[TODOs/User_Acceptance_Queue]]). Round 6 implemented: G1 forward spawns keep a top-down footprint (the 15:48 pairs were different ship types at different hull heights), G2 platforms counted by purchasable type + station ring (1 from level 2, 2 from level 4) + centre 2 + contested zones, G3 anchors by distance to the task, hostile structures/stations rejected, deep and capital anchors need escorts, G4 save only with ≥ 10 ships and advantage ≥ 1 (else buy affordable; surplus ship at 2 × price from level 2), G5 one battle asteroid per zone, attacked = known ship or 3 wings, G6 second station from level 2 on the home ring corner side, no refund loop, G8 `raidSkip` and G9 `ai_orders.issuer` telemetry. Compile 0 errors; tests written, not run (local override).
  - Round 6 reopen (history): reopened 2026-11-20 after the round-5 playtest (15:48). User: start and early mid-game perfect; mid-to-late bad. Found: capital saving while the fleet fell 22 → 3; two ships on one spawn point (no landing reservation); anchors sorted by kind, so ships scatter; battle asteroids replaced mines (income 504 → 350); satellites counted as platforms, so no platforms; second station late (10:26) and placed 870 from hostiles. Round 6 planned (G1 landing reservation, G2 platforms, G3 anchor choice, G4 buy what fights now, G5 one asteroid per zone, G6 second station early and behind the main station, G7–G10, G11 tests). Not started: whole round first, then one playtest. G4 accepted by the user 2026-11-20.
  - Round 5 closed 2026-11-20 (history; playtest played 15:48). E1 forward spawn beside beacon/wings/ships/structures (rear only for a defended station), patrol wing + spawn beacon from level 2; E2 income 30/level, miner 30, second station +50 %, skirmish money 5,000–30,000; E3 group A spread, battle asteroid, zone guard; E4 route defenders, centre detour, stall by result; E5 turtle; E6 bomber hold; E8 lone wing; E9 pad churn wait + AI order filter; E10 shared auto-ability decision; E11 urgent shield below 40 %. EditMode: EnemyAi 574/574, Ships 225/225, Economy 129/129, Ui 400/400, Core 169/169, Abilities 229/230 (unrelated SuperWeaponTests failure).
  - Before round 5 (reopened 2026-11-20): in progress, reopened 2026-11-20. Battle 13:11 on round-4 code failed the gate: 88 / 88 ships spawned at a station (`hasRear` always true in `EnemyFactionController`), ships died in transit in pairs, no site changed hands 8:42–19:28, turtle leaked, bombers did not raid, patrol empty from 4:20. Round 5 planned (E1 spawn modes: rear under station pressure, else forward at relays, beacons and own wings; E2 economy: starting credits 5,000–30,000 and income floor; E3 held centre + battle asteroid; E4 route rating; E5–E9; E10 one auto-ability system for player and AI; E11 shield boost below 40 % with a ship nearby; E12 tests). Not started: whole round first, then one user playtest. E1 simplified to one cheap call (units in, point out; 8 fixed points per unit, no reachability check); E2 income values accepted; E11 keeps the old shield rule and adds the 40 % rule with priority.
  - Rounds 1–4 closed 2026-11-20 (history). Rounds 1–4 implemented: wing groups and mining-spot capture, wing cap, held-zone defence and deployment, satellite rating by type, joint raids, no shared wing zones, stall release, no drip-feed, remembered platforms, turtle after a station loss, patrol bait, centre waypoint, own side from fixed relays. `EnemyAi` 561/561. Gate: next battle (+ Rebellion vs Empire).
  - 2026-11-19: plan created from the 20:45 and 21:11 battles. 18 issues (station wings never leave, no centre strike at second 0, wings turned into escorts, fleet waits at a gathering point, weak fleet aims at the centre, siege defenders chase wings, wing raids 0). Emergency corvette fallback removed (compiled, tests not run). Plan rewritten with the user's opening rules (wings ordered at 0–6 s: 1–2 to the own-side zone, rest to centre base-side pads; satellites first; fighter + interceptor; no corvette before 30 s or from level 2; centre never excluded; weak-phase attack / retreat / switch loop). A1–A7 committed (`318997f8f`, `70a3e0bb5`; `EnemyAi` 542/542). Battle 22:29: opening better (centre relay 37 s, 3 satellites), then 9 faults: centre mines never taken (capture radii were read reversed: mine 60, pad 500), 12–27 wings circling at the zone edge, 36 wings bought, held centre gets no ships, ships deploy only at home. Round 2 steps B1–B10 planned, not started.
  - 2026-11-19 late: A1–A7 implemented and committed (wing groups A/B, station wings free, in-zone pad choice + hold order, carrier-only escorts, group B raids by power rule; corvette 30 s / level-1-only / max 2, ships wait for satellites and mines, fighter + interceptor first, single-ship deployment; no idle reserve, strongest ship to centre, own satellites count, weak-phase switch loop, route deny removed; relay-first in hostile zones (partial A5); station defence targets ships first and keeps them). Unity compile 0 errors; `EnemyAi` EditMode 542/542 after 9 fixes. Open: A8 battles, I18, I19.
  - 2026-11-19 night: Round 2 B1–B6 + B9 implemented (wings land on mining spots and hold, one wing group per outer zone with zone commitment, opening wing cap 6/4 + bomber cap, held zones under attack top tier and defended around own satellites, new ships arrive at the held anchor nearest the zone that needs them). Unity compile 0 errors; tests updated, not run. Open: B4 satellite threat by type, B7 route waypoint, B8 satellite-first ship order, B10 battle, I18, I19.
  - 2026-11-19 night (2): B4 satellite threat by platform type (real weapon loadouts), bombers raid satellites after mines, B8 ships destroy known hostile satellites before the relay. Compile 0 errors; tests written, not run. Open: B7, B10, I18, I19.
  - 2026-11-20: battle 23:11 analysed (user: best battle so far; AI sabotages, retakes mines, holds one outer mine). Round 3: C1 bombers raid together, C2 outer groups never share a zone + defend a held home zone, C3 stalled sieges released after 90 s. `EnemyAi` 557/557. Open: C4–C7, B7, I18, I19, next battle.

- [x] **ISD I vs Venator: ISD I medium duals → heavy duals, price 7,000; Venator beam halved; Imperator Laser Beam → Boost Weapon Power** → [[Done/Bugs/ISD_I_Venator_Balance|ISD I vs Venator Balance]] — 2026-11-24: ISD I 779 → 1,000 shield DPS, fires 98% at hold; in-game check pending.
- [x] **Capitals hold where every bearing main battery reaches (ISD II fired 47% vs Venator)** → [[Done/Bugs/Main_Battery_Hold_Distance|Main Battery Hold Distance]] — 2026-11-24: `MainBatteryReaches` needs all bearing mains in range, skips mains that cannot help; ISD II hold 595 → 576, fires 27% → 89%; in-game check pending.
- [x] **Engine hardpoints match visual engines: Invincible, Recusant Dreadnought, Procurator, Secutor (Invincible slow: single engine → 40% speed after one loss)** → [[Done/Bugs/Invincible_Single_Engine_Slowdown]] — Completed 2026-11-22: main engines only (user). Invincible 1 → 3 engine hardpoints + plumes moved onto nozzles; Secutor 2 → 3 (existing two moved onto the side engines); Recusant Dreadnought and Procurator already matched. Save migration for both. Validator 0 issues, compile clean; tests updated, not run → [[TODOs/User_Acceptance_Queue]].
- [x] **Ion Pulse: no wave on online clients (client re-decided cannon side and fire moment)** → [[Done/Bugs/Ion_Pulse_Client_No_Wave|Ion Pulse Client No Wave]] — Completed 2026-11-22: host sends `ShipAbilityFireMessage` with the wave geometry; client replicas never aim or fire on their own. Compile clean; 3 `Abilities` tests added, not run. Open: cooldown rule for a pulse that never fired → [[TODOs/User_Acceptance_Queue]].
- [x] **Fighter and interceptor rebalance (equal matrix rows, stronger interceptor bolts, tougher fighters)** → [[Done/Bugs/Fighter_Interceptor_Rebalance|Fighter and Interceptor Rebalance]] — Completed 2026-11-21: matrix rows 13/14 equal vs strikecraft, interceptor bolts ×2–2.5 (A-Wing 10.9, V-Wing 7.3 after tuning), new prices (Belbullab kept 300), Empire squadron speeds, Rebel X/A-Wing ×1.25, Avenger hull 78, Defender buff, Gladiator TIE Fighter bay. DuelSim extended; compile clean; tests updated, not run → [[TODOs/User_Acceptance_Queue]].
- [x] **Squadron idle and guard engagement (idle radius 70, guard radius 800, no leash, idle drift)** → [[Done/Bugs/Squadron_Idle_And_Guard_Engagement|Squadron Idle and Guard Engagement]] — Completed 2026-11-21: idle radius 250, guard radius 400, leash ×1.3 for Guard + idle (bomber exemption for the carrier's target), idle squadrons fly back to their post. Compile passed; tests authored, not run → [[TODOs/User_Acceptance_Queue]].
- [x] **Empire bombers weak against capitals: less ship flak on bombers, TIE Bomber/Punisher torpedo +30%** → [[Done/Bugs/Empire_Bomber_Capital_Damage|Empire Bomber Capital Damage]]
- [x] **Squadron faction balance after gun consolidation and bay rotation** → [[Done/Bugs/Squadron_Faction_Balance|Squadron Faction Balance]]
  - Completed 2026-11-19. Model-tuned stats (DuelSim): strength follows price, X-Wing ≈ 2.7 TIE squadrons in a row (retuned 2026-11-19 after the salvo-targeting model fix); torpedo volleys follow price; Rebel station → X-Wing 2/6; Vader escorts follow TIE. Tests not run; battle check → [[TODOs/User_Acceptance_Queue]].
- [x] **Map generation: enemy station too near allied stations (2v2 / 3v3, Medium + Large)** → [[Done/Bugs/Map_Enemy_Station_Near_Allies_Fix|Map Enemy Station Near Allies Fix]] — Completed 2026-11-19: weighted ring team gaps + legacy Open Field corner pull; Medium/Large nearest enemy ≥ 1.5 × nearest ally (diagnostic eval). Tests authored, not run → [[TODOs/User_Acceptance_Queue]].
- [x] **Enemy AI active play + ship combat** → [[Done/Bugs/Enemy_AI_Active_Play_And_Ship_Combat]]
  - Completed 2026-11-19. Reopened R1–R7 and R9–R11 implemented. Standalone C# compilation passed. Battle and EditMode acceptance pending.
  - 12:39 battle (2026-11-19): user — huge improvement; sabotage and centre retake pass. Remaining strategy issues → [[TODOs/Bugs/Enemy_AI_Economy_Strategy]]. EditMode gate still pending.

- [x] **Ship ability event throws for destroyed caster (online host, 9× per session)** → [[Done/Bugs/Ship_Ability_Event_Destroyed_Caster]]
  - Completed 2026-11-18: events use stable `EntityId`; regression test added, not run.
- [x] **Fix 63 EditMode failures from the 2026-11-16 full run (31 from one tutorial-anchor `Destroy`, 4 shared-AI, rest content/HUD/input)** → [[Done/Bugs/EditMode_Failures_2026-11-16_Plan|EditMode Failures 2026-11-16]]
  - Completed 2026-11-16: fixed the full failure set. User confirmed full EditMode passed after the offscreen projection fix.

- [x] **Fix structure status icon projection and unseen expiry** → [[Done/Bugs/Structure_Status_Icons_Projection]]
  - Completed 2026-11-16: viewport-relative placement, fresh-event reprojection and actual-position regressions. Unity compilation and EditMode passed; live battle acceptance pending.

- [x] **Fog hull visibility — review fixes** → [[Done/Bugs/Fog_Hull_Visibility_Review_Fixes]]
  - Completed 2026-11-16: all-attacker reveal, staggered 10 Hz ships, serialized duration, hull bake guard, audio and replication coverage. Tooltip finding disproved. Unity compilation/save verified; tests, gameplay and matched CPU capture → acceptance queue.

- [x] **Multiselect Attack / Attack Move leaves ships overlapped** → [[Done/Bugs/Multiselect_Attack_Overlap|Implementation and acceptance]]
  - Review fixes 2026-11-16: ignore passing ships, re-close from the current target side, clear completed/failed settling intent. Unity compilation: 0 errors; Navigation regression cases added, not run.
  - Initial investigation 2026-11-16: source-verified range-stop bypass, collapsed combat offsets and bounded arrival repair; no runtime reproduction or baseline CPU capture.
  - 2026-11-16: revalidated; added Guard/Hunt/minimum-range stops, clamp-inside-hull case, group replacement-target convergence, O(N) registry clearance cost.
  - Completed 2026-11-16: distinct angular attack slots, replacement intent, shared bounded Burst settling and spatial reservation checks. Existing four-plan/2 ms budget preserved; Unity compilation 0 errors, source/diff review complete. Tests not run; gameplay and matched CPU acceptance queued.

- [x] **Online Skirmish friend join / second-slot closure breaks lobby** → [[Done/Bugs/Online_Skirmish_Join_Slot_Race|Completed fix]]
  - 2026-11-16: authoritative seating before broadcast; closed rows auto-open through 8 humans; stale dropdown actions blocked. Unity compilation and source/diff checks clean; regression tests added, not run. User declined reproduction prerequisite; test execution gate queued.

- [x] **Fix remaining tangent line-repair loop** → [[Done/Bugs/Ship_Tangent_Line_Repair_Loop]]
  - Completed 2026-11-15: remove covered obsolete corner and insert blocker in the same repair. Six failing seeded/mirrored regressions now pass; Navigation 280/280 passed. Live battle acceptance remains queued.

- [x] **Fix captured tangent arc-repair loop** → [[Done/Bugs/Ship_Tangent_Arc_Repair_Loop]]
  - Completed 2026-11-15: captured battle replay fixed (near-180° winding), obsolete arc-copy reinsertion removed, native repair counters corrected. Navigation 270/270 passed; live battle acceptance pending.

- [x] **Fix ship rotation snaps and tangent route failures** → [[Done/Bugs/Ship_Rotation_Snaps_And_Tangent_Failures]]
  - Verification 2026-11-15: residual remove/reinsert loop confirmed in direct job inputs (both mirrors: code 2, 33/32 repairs); normal builder passes the same layout. That probe did not establish gameplay reachability; subsequent battle capture and repair → [[Done/Bugs/Ship_Tangent_Arc_Repair_Loop]].
  - Completed 2026-11-15: bounded heading recovery, actual-hull handoff, corner-safe braking, reproduced overlapping-disk winding repair and Editor/Development-only four-file failure snapshots. EditMode Navigation 260/260 and Ships 209/209 passed; battle/online acceptance → [[TODOs/User_Acceptance_Queue]].

- [x] **Restore a dropped/crashed multiplayer session through in-game Reconnect** → [[Done/Bugs/Multiplayer_Reconnect_Flow|Multiplayer Reconnect Flow]]
  - Initial report/proposal 2026-11-15. Missing recovery UI; running battles hidden from browser; Steam Join Game failure reported, cause unknown. Persist session destination/credential for crash-restart rejoin; add Reconnect/Leave and startup Rejoin. Proposed 5 min grace + bounded 3 min loading allowance; host owns expiry. Parent: [[TODOs/Features/Multiplayer_Plan]].
  - Implemented 2026-11-15: persisted recovery, credential/verified-Steam rebind, fixed 300 s/180 s deadlines, loading progress and lifecycle fixes. Unity compiled; tests not run. Two-PC acceptance and historical host-log diagnosis → [[TODOs/User_Acceptance_Queue]].

- [x] **Boost Weapon Power firing rate** → [[Done/Bugs/Boost_Weapon_Power_Fire_Rate_Fix|Boost Weapon Power Fire Rate Fix]]
  - Completed 2026-11-14: faster burst spacing/reloads, bounded overlap and prewarm admission, pending-wait retiming and effective-interval audio. Unity compile/import verified; tests not run. User accepted on 2026-11-16.

- [x] **Fix AI battle-log follow-ups (capture safety bounce, patrol shutdown, stuck recovery latch, locale log numbers)** → [[Done/Bugs/Enemy_AI_Battle_Log_Followup_Fixes]]
  - Completed 2026-11-14 from battle `Loading_20261114_125624` (checks 3–5 failed). Unity compile clean; tests not run; battle replay → [[TODOs/User_Acceptance_Queue]].

- [x] **Fix AI patrol/recovery review regressions** → [[Done/Bugs/Enemy_AI_Patrol_Recovery_Review_Fixes]]
  - Completed 2026-11-14: threatened-site preemption, defendable-station protection during backup construction, scoped pressure bypass and parseable recovery telemetry. Unity compilation/source checks passed; tests not run. Battle/profiling gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Executor depth, planet clearance and big-ship targeting** → [[Done/Bugs/Executor_Depth_And_Big_Ship_Targeting_Fix]]
  - Completed 2026-11-14: Executor −576, planet ceiling −701, station-over-deep-ship clicks, rotated attack-stall retries. Unity compilation and asset persistence verified; tests authored/not run. Visual, battle and test gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Fix reinforcement spawn near/above station and ship spawn grid** → [[Done/Bugs/Reinforcement_Spawn_Near_Station_Fix]]
  - Completed 2026-11-14: live station hull spans, ship-aware physics/reachability grid, cell-centred preview/drop positions and safe batch spacing. Unity compilation/import and source checks passed; tests not run. In-game and large-map profiling gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Preserve planet decorations during battle loading and spawning** → [[Done/Bugs/Planet_Decorations_Loading_Fix]]
  - Completed 2026-11-13: loader forwards decorations through its site-filtering layout copy; spawn preserves imported rotation under world yaw. Kuat visibility confirmed by user; rotation/Tatooine acceptance pending. Regressions authored; tests not run.

- [x] **Ship routes not curved; ships slow/stop at graph corners** → [[Done/Bugs/Ship_Route_Curvature_Plan]]; research → [[Done/Bugs/Ship_Route_Curvature_Plan - Research]]
  - Completed 2026-11-13, `acceptance: pending-user`. Tangent lines/arcs, local disk repair, persistent buckets, speed profile and tangent follower replaced the Bezier rejection chain. Unity compilation and source/diff checks passed. Tests, archetype sweeps, runtime CPU and online traffic checks → [[TODOs/User_Acceptance_Queue]].

- [x] **Fix enemy AI endgame siege defense, emergency production and capture oscillation** → [[Done/Bugs/Enemy_AI_Endgame_Defense_And_Capture_Fix|Endgame Defense and Capture Fix]]; parent: [[TODOs/Bugs/Enemy_AI_And_Faction_Balance]]
  - Completed 2026-11-02, `acceptance: pending-user`. Phases 1–4 (`cf4a22850`), 4b (`1dff4330e`), 4c (`aa7fcaffa`), Phase 5 (strikecraft-specialist cap, raid route safety). Compilation/diff checks passed; tests not run. Gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Independent AI ship groups and squadron capture distribution** → [[Done/Bugs/Enemy_AI_Independent_Task_Groups]]
  - Completed 2026-10-31: group-local retreat/capture and distributed squadron objectives; Unity compilation passed. User gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Fix enemy AI recovery review findings** → [[Done/Bugs/Enemy_AI_Recovery_Review_Fixes]]
  - 2026-10-31: strategic retreat anchors ignore transient reservations; capture stall budget tracks executed capture time and pauses across other strategies. Four regressions authored; Unity compilation and diff checks passed. Tests/gameplay acceptance → [[TODOs/User_Acceptance_Queue]].

- [x] **Fix enemy station defense, retreat lock and reinforcement-zone recovery** → [[Done/Bugs/Enemy_AI_Defense_And_Zone_Recovery_Plan|Enemy AI Defense and Zone Recovery]]; [[Done/Bugs/Enemy_AI_Defense_And_Zone_Recovery_Plan - Research|Battle evidence]]
  - Completed 2026-10-31; source/diff and Unity compilation clean; user acceptance pending. Covers long-range interception, recovery/home loss, typed zone objectives, capture progress and idle Providence diagnostics.
  - Follow-up to [[TODOs/Bugs/Enemy_AI_And_Faction_Balance]]; tests authored, not run; remaining gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Fix Play Mode shader-warmup keyword errors** → [[Done/Bugs/Shader_Warmup_Keyword_Errors|Shader Warmup Keyword Errors]]
  - Completed 2026-10-30: removed broad `Shader.WarmupAllShaders`; retained covered frame and pool prewarming. Reproduced 28 errors before; fresh/restored Play Mode startup now 0 new errors. `GameFlow` 153, `Combat` 220, `Capture` 101 passed; `GameFlow` repeated after fix.

- [x] **Fix scene-teardown pool errors and material leaks** (Wave 1) → [[Done/Bugs/Scene_Teardown_And_Material_Leaks|Scene Teardown and Material Leaks]]
  - Next gate: see the linked plan; detailed recorded progress is retained in the historical backlog snapshot.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

### Documentation

- [x] **Add searchable note flags and extract durable guidance from high-impact plans** → [[Done/Documentation/Note_Flags_And_Durable_Guidance_Plan|Note Flags and Durable Guidance]]
  - Planned 2026-10-29: five native flags; Addressables and battle FPS pilots; known issues/solutions; shared AGENTS.md routing and plan-close handoff.
  - Completed 2026-10-29: flag contract/dashboard, source-verified pilot guides and shared routing/handoff; pilot plans retain unfinished scope. Dashboard visual gate → [[TODOs/User_Acceptance_Queue]]. No tests/builds/captures run.

- [x] **Triage backlog (close code-complete plans), then fix vault guidance and navigation** → [[Done/Documentation/Vault_Guidance_And_Backlog_Cleanup|Cleanup plan]]; [[Done/Documentation/Vault_Guidance_And_Backlog_Cleanup - Research|Audit + triage 2026-10-29]]
  - Done 2026-10-29: active plans 80 → 30, acceptance queue added, guidance G1–G8 and navigation N1–N3 fixed.

- [x] **Vault organization and GameDesign references** → [[Done/Documentation/Vault_Organization_And_GameDesign_References]]
  - Preserve settings/credentials; verify moves, current references and links.
  - Completed 2026-10-20: 65 content moves, 10 current GameDesign references, repaired navigation and historical/proposal labels; static checks passed.

### Tooling

- [x] **PlantUML diagram tooling (move generator to ThirdParty, CLI commands, local render, Rider/Editor/browser preview)** → [[Done/Tooling/PlantUml_Diagram_Tooling|PlantUML Diagram Tooling]]; [[Done/Tooling/PlantUml_Diagram_Tooling - Research|Research]]
  - Completed 2026-11-22: package in `Assets/ThirdParty`, pinned MIT `plantuml.jar` 1.2026.10, `diagram_generate`/`diagram_render`/`diagram_open`, `DiagramPreviewWindow`, guide [[Tooling/Diagrams]]. Compile clean, commands verified; `Core` tests not run. Rider/browser viewing in acceptance queue.

- [x] **Update Unity Pipeline package 0.6.0-exp.1 → 1.0.0 and CLI 1.0.0 → 1.0.1** → [[Done/Tooling/Unity_Pipeline_1_0_Update|Unity Pipeline 1.0 Update]]
  - Completed 2026-11-20: package + CLI updated, compile clean, AGENTS.md 1.0 command section, `GEMINI.md` added, worker/PS1 + ~80 docs swept; smoke commands passed. Tests not run. Jenkins build gate in acceptance queue.

- [x] **Battle logic simulator (Editor Hub)** → [[Done/Tooling/Battle_Logic_Simulator|Battle Logic Simulator]]

- [x] **Implement Game Design Balance Editor** → [[Done/Tooling/GameDesign_Balance_Editor|Game Design Balance Editor]]; [[Done/Tooling/GameDesign_Balance_Editor - Research|Data ownership and feasibility]]

### Features

- [x] **Hull blast VFX on every hull hit, with per-unit / global / visibility limits** → [[Done/Features/Hull_Hit_Blast_Vfx_Plan|Hull Hit Blast VFX Plan]] — Completed 2026-11-26 (`acceptance: pending-user`): `HealthModel.HullDamaged` → blast near hit hardpoint with inward/upward random offset; level-rise blasts and precision-strike blasts removed; pool skips fog/off-camera/<6 px, caps 24 active / 4 per frame, never grows; per-unit 0.6 s interval stretching with load. Compile clean; tests added/updated, not run → [[TODOs/User_Acceptance_Queue#Hull Hit Blasts]].
- [x] **Unified unit tooltip: stats from data, research bonus, roles, one matchup source** → [[Done/Features/Unified_Unit_Tooltip|Unified Unit Tooltip]] — Completed 2026-11-26 (`acceptance: pending-user`): `UnitSheetCatalog` reads `ShipData`/`SquadronData`; `base +bonus` research rows; `UnitRole` on ships and squadrons; `MatchupRules` replaces `ShipClassMatchupData` + 91 `UnitMatchupData` for tooltips and AI. Compile clean; tests added/updated, not run → [[TODOs/User_Acceptance_Queue#Unified Unit Tooltip]].
- [x] **Focus fire cap: limited attackers per target by ship class (player + AI), AI spread by difficulty** → [[Done/Features/Focus_Fire_Cap_Plan|Focus Fire Cap Plan]] — Completed 2026-11-25 (`acceptance: pending-user`): slot registry by `ShipClass` (ships/squadrons apart, allies shared, hero +1, structures unlimited); attack overflow → attack-move; unordered picks prefer free slots; AI fills cap × difficulty scale; target counter UI with host → client count replication. Compile clean; tests added/updated, not run → [[TODOs/User_Acceptance_Queue#Focus Fire Cap]].
- [x] **Import Resurgent-class Star Destroyer (Empire `ShipType` 221, battlecruiser brawler + anti-capital + carrier, level 5)** → [[Done/Features/Resurgent_Import|Resurgent Import]] — Completed 2026-11-23: Remake Reforged 5.2 model, 2,915.81 m (306.16 units), 64 weapons + 8 systems (2,757 DPS / 2,259 vs capital), 68k/32k provisional, price 35,000, 3-bay hangar; no team colour (source albedo has no hue). Saved-asset audit passed, compile clean; tests written/reviewed, not run → [[TODOs/User_Acceptance_Queue]].
- [x] **Import Xyston-class Star Destroyer (Empire `ShipType` 220, superlaser glass cannon, level 5)** → [[Done/Features/Xyston_Import|Xyston Import]] — Completed 2026-11-23: new `XystonSuperlaser` ability (46.8k Beam / 6 s / 60 s, frigate+), 28k/11k hull/shields, 21 source-mapped guns (912 DPS), no hangar. Saved-asset audit passed, compile clean; tests written/reviewed, not run → [[TODOs/User_Acceptance_Queue]].
- [x] **Import Viscount Prototype (3 km battlecruiser, `ShipType` 331) and Viscount Dreadnought (17 km Executor counterpart, 332)** → [[Done/Features/Viscount_Import|Viscount Import]] — Completed 2026-11-22: every source weapon bone mounted with existing weapon types (54 / 102 weapons), DPS-balanced vs Executor / battlecruisers, Rebellion roster + all registries. Saved-asset audit passed, compile clean; tests reviewed, not run → [[TODOs/User_Acceptance_Queue]].
- [x] **Map generation: fewer outer relay zones (S2 / M2 / L4, same for every roster), placed far apart and far from the main relay** → [[Done/Features/Map_Outer_Zone_Reduction|Map Outer Zone Reduction]] — 2026-11-22: done, `acceptance: pending-user`. Pairs `1/1/2`, roster term removed from `ForArchetype`, new `AdditionalZoneSpacing` `3000/3400/3400`, main distance `1500/1700/2900`, best of 24 candidates. 630 scripted layouts, 0 failures; compile clean; tests updated, not run. Old Small saves load onto new geometry (no geometry version) → accepted. Gates → [[TODOs/User_Acceptance_Queue]].
- [x] **Map satellite pad expansion: 4 home pads, 4 outer-zone pads, 8 main-zone pads, free pads on routes (2/6/10 by map size)** → [[Done/Features/Map_Satellite_Pad_Expansion|Map Satellite Pad Expansion]] — 2026-11-21: done, `acceptance: pending-user`. New `HomeSatelliteCount` / `FreeSatelliteCount`, home pad fan, main pad phase `22.5°`, `FreeSatellitePlacer` (lane corridors, mirrored pairs, unique `PointId`), save count formula. Open questions taken at recommended defaults (old Full saves stop loading; lane-only free pads). Compile clean; 315 scripted layouts generated, 0 failures; tests updated, not run. Gates → [[TODOs/User_Acceptance_Queue]].
- [x] **Repair feature: reusable repairer (ship / squadron / satellite) restores hull + alive hardpoints of ships and structures** → [[Done/Features/Repair_Feature_Plan|Repair Feature Plan]] — 2026-11-21: done, `acceptance: pending-user`. `RepairService` + `IRepairableFacade` (ships/structures) + `RegisterRepair` carrier binding; first carrier Repair Satellite (`SiteFacilityType 7` / `DefendPlatformType 9`, `500` / `25 s`, `0.5 %/s`, radius `400`, `10` targets, `2` healers per target), radius ring on selection; enemy AI skips it. Compile clean; tests written, not run. Ship beams (step 9) only on request. Gates → [[TODOs/User_Acceptance_Queue]].
- [x] **Ship engine plumes on all 73 ships (shared scalable prefab, replaces CR70 trail)** → [[Done/Features/Ship_Engine_Plume_Rollout_Plan|Ship Engine Plume Rollout]] — 2026-11-20: done, `acceptance: pending-user`. 73 ship views, 1–5 engine `TrailRenderer`s each; lifetime = 14 × width / pace so length follows speed and trails bend (fixed-length plume dropped after user check). Chimaera/Devastator inherit ISD II plumes; Chimaera fog list fixed. Compile clean; tests not run. Guide → [[AssetPipeline/Guides/SHIP_ENGINE_TRAIL_GUIDE]].
- [x] **Chimaera hero capital (ISD II base, +2 dual medium turbolasers, rust + gold hull, ventral emblem)** → [[Done/Features/Chimaera_Hero_Capital|Chimaera Hero Capital]] — 2026-11-20: done, `acceptance: pending-user`. `ShipType 218`; hull/shields `28,000`, regen delay `0.9`, price `12,000`, max 1. Variant of `ISDIIShipView`, procedural weathering textures, emblem plate, own wreck/icon. Compile clean; `EmpireHeroCapitalTests` not run.
- [x] **Darth Vader — Devastator hero capital (6 Imperial heavy dual TL + 2 heavy dual ion mains, +2 medium ion)** → [[Done/Features/Devastator_Hero_Capital|Devastator Hero Capital]] — 2026-11-20: done, `acceptance: pending-user`. `ShipType 219`; same stats/price; ISD II look and wreck. Compile clean; tests not run.
- [x] **Tractor Beam targets every lower ship class (caster class decides), tooltips + tests** → [[Done/Features/Tractor_Beam_Lower_Class_Targeting|Tractor Beam Lower-Class Targeting]]
  - Completed 2026-11-19, `acceptance: pending-user`. `ShipClass.HullTier()` rule in `TractorBeamSettings`, `targetClasses` removed, tooltips + design doc updated; Unity compile clean; `Abilities` 223/223 and `Core` 169/169 passed. Gates → [[TODOs/User_Acceptance_Queue]].
- [x] **Shift + left-click a unit → add it to the current selection (toggle off on second Shift + click)** → [[Done/Features/Shift_Click_Add_To_Selection|Shift Click Add To Selection]]
  - Completed 2026-11-19, `acceptance: pending-user`. Rebindable `Battle/AddToSelection` (Shift), `SelectionContext.Add`, `SelectionService.ToggleInSelection`; Unity compile clean; `BattleInput` 433/433 passed. Gates → [[TODOs/User_Acceptance_Queue]].
- [x] **Planet biome atmosphere: per-biome sun, ambient and colour grade (Tatooine orange, Coruscant warm, Hoth cold)** → [[Done/Features/Planet_Biome_Atmosphere_Plan|Planet Biome Atmosphere Plan]]
  - Completed 2026-11-19, `acceptance: pending-user`. 10 biomes from surface albedo, 57 planets assigned; `PlanetAtmosphereSettings` + sparse grade Volume (priority 50) + `BattleAtmosphereView` in `SceneContext.prefab`; tints softened ×0.85 after user feedback. Unity compile clean; `PlanetAtmosphereTests` and `Core` 166/166 passed. Gates → [[TODOs/User_Acceptance_Queue]].
- [x] **Spatial pace clusters: per-cluster formation speed, double right-click loose move (green wave)** → [[Done/Features/Spatial_Pace_Clusters_Plan|Spatial Pace Clusters Plan]]
  - Completed 2026-11-19, `acceptance: pending-user`. Replaced `GroupPace` with `PaceCluster` + `PaceClusterBuilder` + `PaceClusterMergeService` for `Move` (formation), `Attack`, hard-point attack, and `AttackMove`; lag correction, straggler/stuck detach, double right-click `MovePace.Loose` + green wave feedback (incl. network). Unity compile clean (`0` errors); tests not run (local override). Gates → [[TODOs/User_Acceptance_Queue]].
- [x] **Group attack speed matching (ships move at slowest selected ship's speed)** → [[Done/Features/Group_Attack_Speed_Matching_Plan|Group Attack Speed Matching Plan]]
  - Completed 2026-11-18, `acceptance: pending-user`. `GroupPace` shared per group `Attack`/hard-point attack (ships only, ≥ 2), `ShipMoveModel.SpeedCap`, release at firing range / new order. Unity compile clean; tests not run (local override). Gates → [[TODOs/User_Acceptance_Queue]].
- [x] **Interdictor Gravity Well follow-up: anchor ship while active (orders rejected, turn + fire allowed), range ring only when selected, dome generator VFX** → [[Done/Features/Interdictor_Gravity_Well_Anchor_And_Vfx_Plan|Gravity Well Anchor & VFX Plan]]
  - Completed 2026-11-17, `acceptance: pending-user`. `CombatModifiers` movement anchor, `ShipMoveComponent` brake/refuse, `ShipOrderRunner` rejects move-type orders (`Retreat` cancels the well), selected-only ring, `GravityWellEmitter` dome VFX on the view prefab. Compile clean; tests not run (local override). Gates → [[TODOs/User_Acceptance_Queue]].
- [x] **Interdictor ability "Activate Gravity Well" (block hostile reinforcement drop-ins in an adjustable bubble around the ship; default range 900)** → [[Done/Features/Interdictor_Gravity_Well_Plan|Interdictor Gravity Well Plan]]
  - Completed 2026-11-17, `acceptance: pending-user`. `Interdict = 57` (`30 s` active, `60 s` recovery, cancellable, `900` range, `HardPointType.Any`), `BattleAreaLayer.SpawnBlock` registration, pooled `GravityWellField.prefab` ring VFX, `InterdictIcon.png` Sprite, `InterdictorStarDestroyerShipData` (`[DauntlessSensorJamming, Interdict]`), save migrations, balance adapter and test updates. Unity compile, reserialization and Console (`0` errors) verified; tests not run (local override). User gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Squad control groups (10 slots, 1–9 then 0, preview + shared replacement confirmation)** → [[Done/Features/Squad_Control_Groups_Plan|Squad Control Groups Plan]]
  - Implemented 2026-11-16: fixed top-row keys, optional Mac Command, heroes-first icons, battle saves, notifier feedback and Alt-tab-preserved replacement popup. Top-center squad preview with slate slots and larger icons. Unity prefab read-back and 1920×1080 preview verified. Tests not run under local override. Play/platform gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Mining, satellite and relay state icons in world/minimap** → [[Done/Features/Structure_Status_Icons_Plan|Structure Status Icons Plan]]; [[Done/Features/Structure_Status_Icons_Plan - Research|Source research]] · Solid Emblems follow-up verified 2026-11-19.
  - Planned 2026-11-16: mining/satellite captured until built; built/destroyed and relay captured until seen on screen for 2 s, regardless of fog; all minimap event icons hold 3 s then fade. Event-driven state, pooled views, independent timers. Battle Asteroid uses mining rules (user-confirmed).
  - Completed 2026-11-16 (`e35feafc0`): event-driven pooled world/minimap icons, independent clocks, shared artwork and per-map snapshot suppression. Unity compilation/assets/isolated preview verified; tests not run. User gates → [[TODOs/User_Acceptance_Queue]].
  - Review fixes 2026-11-16: unified rebuild/live facility anchors, removed unused capture/loss pings, added deterministic presenter coverage and updated interface doubles. Source/diff verified; final Unity compilation successful, tests not run. See plan and acceptance queue.
  - Purchase/fade correction 2026-11-16: satellite reminder dismissed on purchase; all status icons fade/crossfade, independent clocks retained. Ui/Capture/Networking regressions updated; live acceptance pending.

- [x] **Darth Vader hero squadron: Remake TIE Advanced + 6 escorts** → [[Done/Features/DarthVader_Squadron_Import]]
  - Completed 2026-11-16: mixed leader/escort durability, Replenish Wingmen, Empire registrations and saved visual/stat verification; tests not run, user gates in acceptance queue.

- [x] **Import the Recusant Dreadnought as a CIS Heavy Capital** → [[Done/Features/Recusant_Dreadnought_Import|Recusant Dreadnought Import]]
  - Completed 2026-11-16. Saved 2,542 m scale, 30,000 hull, 35,000 shields, 29 weapon hardpoints and Boost Weapon Power. Verified 26 forward-capable mounts at 300 units and 1,393.184 raw all-mount DPS. In-game acceptance is queued.

- [x] **Rejoin an online battle after Pause Exit** → [[Done/Features/Rejoin_After_Battle_Exit_Plan|Rejoin After Battle Exit Plan]]
  - Review fix 2026-11-16: leaving another Steam lobby preserves the saved battle; source and related GameFlow/Networking/Ui tests reviewed, tests not run. Acceptance remains pending.
  - Completed 2026-11-16. Client Exit preserves the 300 s reservation for Multiplayer, Steam, Server Browser and matching IP recovery. Unity compiled. Tests and two-PC acceptance → [[TODOs/User_Acceptance_Queue#Multiplayer Reconnect]]. Parent → [[TODOs/Features/Multiplayer_Plan]].

- [x] **Artillery ships keep launcher distance; ordinary combat after launcher destruction** → [[Done/Features/Artillery_Ship_Standoff_Plan|Artillery Ship Standoff Plan]]
  - 2026-11-15: verified six loadouts; five opted in, Profundity excluded. Explicit Attack uses surviving launcher reach, with ordinary pursuit after launcher loss. Editor and Windows player scripts compiled and five assets saved. Tests not run. Gameplay and CPU acceptance → [[TODOs/User_Acceptance_Queue]].

- [x] **Destroy one ship from its UI card** → [[Done/Features/Ship_Ui_Destroy_Plan|Ship UI destruction plan]]
  - Completed 2026-11-15: right-click → Destroy ship → generic Yes/No confirmation and authoritative normal death. Ownership, card reuse, and replication regressions authored. Unity compilation and saved bindings verified. Source/prefab review of `30e6162ea` on 2026-11-15 found no concrete implementation defects; coverage limits recorded in the plan. Tests not run; offline and online acceptance → [[TODOs/User_Acceptance_Queue]].

- [x] **Capital siege damage and forward main batteries** → [[Done/Features/Capital_Siege_And_Forward_Batteries_Plan]]
  - Completed 2026-11-14. Super-heavy mounted weapons deal ×1.5 against stations and defense platforms. Added forward main-battery arcs, main-battery-first hull facing and a closer Executor siege approach where the live hull permits.
  - Unity compilation and 20 prefab saves verified. Evidence → [[Rules/WEAPON_EFFECTIVE_DPS_LIMITATIONS]]. Cadence → [[Done/Bugs/Boost_Weapon_Power_Fire_Rate_Fix]]. Unrun tests and player checks → [[TODOs/User_Acceptance_Queue#Gameplay and Balance]].

- [x] **Enemy AI map patrol and safe recovery relocation** → [[Done/Features/Enemy_AI_Patrol_And_Recovery_Relocation|Enemy AI Patrol and Recovery Relocation]]
  - Completed 2026-11-14; acceptance pending-user. Patrol memory with visit staleness; recovery anchor (safe allied zone / empty sector) for station, mining and platform placement after station loss or critical pressure. Owns old-home rebuild finding from [[TODOs/Bugs/Enemy_AI_And_Faction_Balance|Enemy AI and Faction Balance]]. Decisions recorded 2026-11-14: patrol ship on Normal+, trigger = losing badly (fleet advantage), distance scales with power, any ally zone, fog-based empty areas incl. capturing a neutral relay. Step 0 adds decision stability (fixes engage↔retreat flip t230–255 and capture flip t293). New `_ai.csv` event kinds + 10 log acceptance checks. All implementation scope complete; Unity compilation/source checks passed. Tests not run; battle-log gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Small-ship battle icons + stable squadron icon grids** → [[Done/Features/Small_Ship_Icons_And_Squadron_Grid_Plan|Small Ship Icons and Squadron Grid Plan]]
  - Implemented 2026-11-14. Unity compilation and saved asset bindings verified. Live visuals, Development Player profiling and explicitly requested tests → [[TODOs/User_Acceptance_Queue#Small Ship Icons and Squadron Icon Grid]].

- [x] **Planet decorations (Kuat docks, space junk, resource containers)** → [[Done/Features/Planet_Decorations_Plan|Planet Decorations Plan]]
  - Completed 2026-11-13: six imported props, three sets, 13 planet assignments, independent seeded clearance placement. Unity compile/import checks clean; sampled placement counts recorded. Tests not run; planet-list and battle visual acceptance queued.
  - 2026-11-13 follow-up: junk scale 3× (0.18–0.30), central 70% footprint bounds; saved/compiled, sampled Tatooine counts 3/7/7. Normal-zoom visual acceptance pending.

- [x] **Map archetypes: per-planet layout patterns, free station placement, 6–8 players** → [[Done/Features/Map_Archetypes_Plan|Map Archetypes Plan]]; [[Done/Features/Map_Archetypes_Plan - Research|Assignments and decisions]]
  - Completed 2026-11-13, `acceptance: pending-user`. Seven archetypes, 57 profiles/previews, grouped-first station fallback, 4/6/8-player limits, setup/gallery/save/network integration. Optional biome visuals deferred.
  - Verified: Map 83/83, MapGeneration 224/224, MapExhaustive 164/164, Ui 278/278, GameFlow 187/187, Capture 111/111, Networking 31/31, Core 151/151. Assignment/visual, eight-fleet performance and multiplayer gates → [[TODOs/User_Acceptance_Queue]].

- [x] **UI SFX system (button click via global listener, selection sounds station/ship/unit/enemy)** → [[Done/Features/Ui_Sfx_System|UI SFX System]]
  - Completed 2026-11-12. Unity compiled and verified the saved binding, mixer and 15 clips. Tests not run. In-game listening → [[TODOs/User_Acceptance_Queue]].

- [x] **Tactical markers (B ping + radial: Look/Attack/Capture/Defend/Rally/Retreat; team-only online sync; allied AI accepts/declines and sends its own)** → [[Done/Features/Tactical_Markers_Plan|Tactical Markers Plan]]
  - Completed/reviewed 2026-11-12: startup DI cycle, site identity, input cancellation, AI objectives and lifecycle fixed; BattleInput 296/296, Ui 276/276, Networking 30/30, EnemyAi 360/360, Core 151/151 passed. In-game/two-client/visual acceptance queued.

- [x] **Play menu reroute (Single Player / Multiplayer / AI vs AI / Tutorial; Host Game with mode picked in lobby; Server Browser; START GAME everywhere)** → [[Done/Features/Play_Menu_Reroute_Plan|Play Menu Reroute Plan]]
  - Completed 2026-11-11: Single Player screen (Skirmish, Survival, Load Game), Multiplayer (Host Game, Join Game → Server Browser of public Steam lobbies + IP join), host-only Skirmish/Survival switch in the lobby (Survival refused over 3 members), START GAME labels.
  - Unity compile, prefab references, Addressables and preview renders verified; tests not run. In-game routes and 2-PC lobby/browser checks → [[TODOs/User_Acceptance_Queue]].

- [x] **Seismic Charge — shared Boba/Jango bomb rework** → [[Done/Features/Harmonic_Bomb_Ability|Implementation plan]]
  - Completed 2026-11-11: 360 base damage ×2 against squadron members, 210-unit sphere, 1.5 s fuse, 20 s activation cooldown and pooled flat blue Shader Graph shockwaves. Supersedes the 2026-11-06 Harmonic Bomb behavior/visuals; original pilot voices and seismic detonation retained.
  - Unity compile/import, saved bindings, shader passes and isolated render verified; tests not run. In-battle gameplay, visuals and listening → [[TODOs/User_Acceptance_Queue]].

- [x] **Battle notifications (dismissible top-center text cards for urgent, tactical, progress, feedback and outcome events)** → [[Done/Features/Battle_Notifications_Plan|Battle Notifications Plan]]
  - Done 2026-11-09: feed + `BattleNotificationUi` prefab/Addressable, 9 event sources, rejection reasons, survival and outcome cards. Compiled clean; tests authored, not run. In-game checks → [[TODOs/User_Acceptance_Queue]].

- [x] **Jango Fett — Slave I — single-fighter skirmish hero for CIS (`Separatist`)** → [[Done/Features/Jango_Fett_Slave_I|Implementation plan]] · [[Done/Features/Skirmish_Hero_Fighters - Research|Balance research]]
  - Ship, guns, recruitment, audio and Harmonic Bomb equipped. In-game flight, balance and lifecycle checks → [[TODOs/User_Acceptance_Queue]].

- [x] **Han Solo & Chewbacca — Millennium Falcon — single-fighter skirmish hero for Rebellion** → [[Done/Features/Han_Solo_Millennium_Falcon|Completed plan]] · [[Done/Features/Skirmish_Hero_Fighters - Research|Balance research]]
  - Completed 2026-11-06. Unity wiring, 40 stationary matchups and live shop visibility after the hero prewarm fix verified. Remaining flight, audio and skirmish acceptance → [[TODOs/User_Acceptance_Queue]].

- [x] **Boba Fett — Slave I — single-fighter skirmish hero for Empire** → [[Done/Features/Boba_Fett_Slave_I|Implementation plan]] · [[Done/Features/Skirmish_Hero_Fighters - Research|Balance research]]
  - Hero, primary guns, shop, Harmonic Bomb slot and activation voice verified. Stationary duel results recorded; live checks → [[TODOs/User_Acceptance_Queue]].
- [x] **Display settings: resolution in all window modes, refresh rate, monitor selection (Win + macOS)** → [[Done/Features/Display_Modes_And_Monitors_Plan|Display Modes and Monitors Plan]]
  - Completed 2026-11-04: all four phases, macOS native fullscreen and monitor FPS preset. Unity compile/import, saved prefab and Penpot layout verified. Ui 245/245 + Core 136/136 passed on 2026-11-04; no fixes needed. Windows/macOS hardware acceptance → [[TODOs/User_Acceptance_Queue]].

- [x] **Reinforcement drag fix (second drag does nothing) + Shift-drag deploy-all** → [[Done/Features/Reinforcement_Drag_Batch_Spawn|Reinforcement Drag Batch Spawn]]
  - 2026-11-03: silent 1 s `SPAWN_COOLDOWN` removed; Shift-drag deploys min(reserve, population fit) in a grid. Compile clean; tests authored, not run; in-game gate queued.

- [x] **Auto power abilities: player ships auto-use Power to Shields / Power to Weapons / Power to Main Batteries; global + per-ship "A" toggle; one Power to Shields for all ships** → [[Done/Features/Auto_Power_Abilities_Plan|Auto Power Abilities Plan]]
  - 2026-11-01: Main Batteries enabled for Allegiance / ISD II; source diagnostics and Unity refresh clean; two Core lifecycle regressions authored, not run under checkout override.
  - Completed 2026-10-30: ordinary-lifecycle automation, shared shield id 3/save migration, Gameplay setting, per-ship persistence and single/group A controls.
  - Independent source review 2026-10-30: no actionable defect found across runtime, settings/UI and migration/save; scoped diagnostics/diff checks passed. No tests or Play Mode rerun; user acceptance remains pending.
  - Verified: Abilities 142/142; full EditMode 2,542/2,550, with eight unrelated baseline balance/AI failures. User battle/balance/UI gates → [[TODOs/User_Acceptance_Queue]]. Research → [[Done/Features/Auto_Power_Abilities_Plan - Research]].

- [x] **Main relay map layout adjustments: exact-center main relay, edge additional zones, no straight shortcuts, home sites behind station, main mines at half relay radius** → [[Done/Features/Main_Relay_Map_Layout_Adjustments|Main Relay Map Layout Adjustments]]
  - Planned 2026-10-29 from in-game review of [[Done/Features/Main_Relay_Zone_Map_Rework|Main Relay Zone Map Rework]].
  - Decided: main relay only gets range `540` (mines at half radius); additional zones on free map edges; random station corner offset with home mine + pad close behind; no straight line main ↔ additional.
  - Completed 2026-10-29: placement, separate main prefab, edge fill and blockers/lane detours; Unity compilation/import and source checks passed. Tests not run; user-only gates → [[TODOs/User_Acceptance_Queue]].
  - Review fixes completed: 1250–1275-wide connected fields, local-width obstacle checks, preferred hazard placement, behind-site jitter clearance and even-ring validation. Unity compilation passed; tests not run.

- [x] **Main relay zone map rework: central contested relay (4 mines + 6 satellites), 1 home mine + 1 satellite, additional relay zones S2/M4/L6** → [[Done/Features/Main_Relay_Zone_Map_Rework|Main Relay Zone Map Rework]]
  - Status: implemented 2026-10-29; generation, capture-site merge, settings, prefab migration, save validation and test expectations complete.
  - Verification: Unity compilation/import and source review; tests not run. User gameplay/tests and post-acceptance GameDesign update → [[TODOs/User_Acceptance_Queue]].

- [x] **Review ship abilities implementation** → [[Done/Features/Ship_Abilities_Plan|Ship Abilities Plan]]
  - **Remaining**: implementation review and acceptance evidence; commit `dc869bbb` recorded review as needed.
  - Closed 2026-10-29 by user decision; see plan banner for unfinished scope.

- [x] **Space hazards rework: level-design bands + asteroid/dust edge continuation** → [[Done/Features/Space_Hazards_Rework_Plan|Space Hazards Rework Plan]]
  - **Implemented 2026-10-28**: shared band geometry, center membership, ribbon/minimap rendering, hazard-first fields, decorative asteroid ring and dust continuation; prefab/preset bindings saved.
  - **Verified**: 29/29 focused hazard tests, including 180 layouts across sizes/player counts and loader integration; visual captures and rock-surface clearance checks saved in `Logs/SpaceHazardsRework/`.
  - **Integration verified**: deterministic final Small-band candidates fix seed-7 sampling with satellite nodes; combined current map-generator suite `33/33` passes.
  - **Final hazard rerun**: `29/29` pass after the fallback and satellite integration; saved current-source evidence.
  - **Acceptance pending**: clean full-suite comparison, matched frame-performance check and user in-game review. Old saves regenerate with the new layout.
  - Merged 2026-10-29 into [[TODOs/Features/Space_Hazards_Plan]].

- [x] **Space hazards shape rework: organic lobed clouds + SDF geometry** → [[Done/Features/Space_Hazards_Shape_Rework_Plan|Space Hazards Shape Rework Plan]]
  - **Review 2026-10-28**: spindle profile (`sin` widths, pointed tips), straight collinear Small bands (dashed wall), cut-out shader edge + rim, flat stacked sheets, outline-tracing asteroid fringe, `HazardBand` rebuilt in 6 places.
  - **Implemented 2026-10-28**: lobe-chain clouds on curved spines, signed-distance grid shared by gameplay/fields/navigation/shader/minimap, Small islands folded across the team-equidistant axis, clumped fringe, 5-sheet noise shader with local ion flashes.
  - **Verified**: compile clean; focused fixtures 67/67 (zone, service, height, presentation, navigation, AI, decor); captures + boundary overlays in `Logs/SpaceHazardsShapeRework/`.
  - **Remaining**: `Map` category + `MapExhaustive` runs (lost to bridge disconnects), bake/overdraw measurement, `HazardType` view branches, user in-game review.
  - Merged 2026-10-29 into [[TODOs/Features/Space_Hazards_Plan]].

- [x] **Faction interface and ship ability audio — listening acceptance** → [[Done/Features/Faction_Interface_And_Ability_Audio_Plan|Faction Interface and Ship Ability Audio Plan]]
  - **Menu unload fix 2026-10-26**: cache/destroy the owned GameObject directly; no access through an already-destroyed AudioSource. Exact exception reproduced before fix; compilation clean, menu tests 10/10 after fix. User battle-load acceptance pending.
  - **Review fixes 2026-10-26**: single mine destruction cue, orbital interruption priority, cooldowns only after accepted playback, deterministic construction follow-up; simple cleanup complete, larger class split deferred. Compilation and 71/71 focused EditMode tests pass. Listening/wording acceptance remains open.
  - **Implemented 2026-10-26**: 62 mapped WAV imports (4.91 MB source), 21 ability mappings, faction announcements and priorities, restore-safe hooks, unit-ready/warnings/loss/cap/fog cues, human menu selection sounds. Republic/CIS → Rebellion voices.
  - **Verified**: compilation/import/save; EditMode Audio 63/63, Sfx 10/10, Faction 88/88, fog 1/1; health 23/24 (unrelated unchanged point-defense timer test fails at EditMode time zero). Counts overlap; evidence in `Logs/FactionAudio/`.
  - **Startup fix**: menu mixer lookup now selects exact `Sfx`, excluding child `Ducked`; compiled; focused menu tests now pass 9/9, including real-mixer initialization.
  - **Audio tuning**: ability gain doubled (166 saved volume values); ship-loss speech requires current camera visibility or ≤5 s since seen, evaluated at actual death. Announcement tests 22/22 passed. Production-order voices now imported/wired across four factions (Empire/Separatist: “Constructing Unit”; Republic/Rebellion: “Unit in production”); announcement tests now 30/30 passed.
  - **Building/mix/ion follow-up**: mining/battle asteroid start voices wired; shield cues centered 2D/high-priority and independent of weapon burst budget; music ducks to 20% under speech; native orbital ion firing SFX wired. Tests: announcements 36/36, ShipSfx 18/18, construction 13/13, superweapons 17/17, music duck 1/1. Plasma effect selected/wired; ion/hypervelocity now use dedicated charging/ready/firing voices, plasma ready now says “Magnepulse Cannon Available” (user-selected 2026-10-28); Planetary Turbolaser charging/firing remain. Superweapon tests now 44/44.
  - **Remaining**: user listening acceptance (volume/priority/timing/duplicates), verify `I000_EHD5503_ENG.wav` wording, choose optional ability-recharge/superweapon-ready replacements. No agent Play Mode.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Extend audio system with Republic at War SFX (interface, orbital announcer, ambience, shields, per-unit engines/explosions, alarms)** → [[Done/Features/Audio_System_Extension_Plan|Audio System Extension Plan]]; [[Done/Features/Audio_System_Extension_Plan - Research|Clip inventory and unit mapping]]
  - **Implemented 2026-10-22**: 33 mapped imports, interface/orbital cues, Burst ambience, shield/ability sounds, per-unit engines/explosions and alarms; compile passed, 73 distinct recorded EditMode cases passed.
  - **Remaining**: user in-game listening acceptance (balance, flyby loop seams, shield cadence, ambience fade and announcer timing); no agent Play Mode.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Replace battle and menu music with categorized Republic at War tracks** → [[Done/Features/Music_Replacement_Plan|Music Replacement Plan]]; [[Done/Features/Music_Replacement_Plan - Research|Exact track inventory]]
  - **Implemented (2026-10-22)**: 22 battle + 31 menu tracks; 41 legacy MP3s removed; Vorbis streaming; loading-state fix; 8/8 tests and Windows Editor menu playback/pause/mute/completion smoke passed. Windows build Succeeded (3.80 GiB), built playlists verified; unrelated planet shader error recorded.
  - **Remaining**: standalone/battle-scene and listening acceptance, strict single-source review (pre-existing idle scene clone), representative audio profiling; macOS build module/runtime unavailable.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Game modes: Survival and Battle Simulation** → [[Done/Features/Game_Modes_Survival_And_Simulation|Game Modes Survival And Simulation]]
  - **Remaining**: Phase 0 full-suite green gate: 13 SensorJamming allowlist failures, Allegiance radar/weapon-scope checks, and stale entity-prefab count. Plan stays active for these pre-existing failures.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **AI composition analysis and counter measures** → [[Done/Features/AI_Composition_Counters|AI Composition Counters]]
  - **Remaining**: skirmish Play Mode acceptance and threshold tuning against current balance.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify MC80 Independence integration acceptance** → [[Done/Features/MC80Independence_Import|MC80 Independence Import]]
  - **Remaining**: clean-skirmish acceptance and provisional balance/source-difference review.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify BTL-A4 Y-Wing Bomber integration acceptance** → [[Done/Features/YWingBomber_Import|BTL-A4 Y-Wing Bomber Import]]
  - **Remaining**: clean-skirmish acceptance; provisional economy/weapon/flight balance and source-difference review. Passive AOTR ion-stunner slowdown is not ported.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify ArquitensImperialCruiser integration acceptance** → [[Done/Features/ArquitensAdvanced_Import|ArquitensImperialCruiser Import]]
  - **Remaining**: clean-skirmish acceptance and remaining provisional balance/source-difference review.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify Victory II integration acceptance** → [[Done/Features/VictoryII_Import|Victory II Import]]
  - **Remaining**: clean-skirmish acceptance; review provisional balance and documented engine-effect precision/source differences.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify Victory I integration acceptance** → [[Done/Features/VictoryI_Import|Victory I Import]]
  - **Remaining**: clean-skirmish acceptance and provisional scale/movement/weapon/system/ability/economy/launch balance review.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify MC75 Profundity integration acceptance** → [[Done/Features/MC75_Profundity_Import|MC75 Profundity Import]]
  - **Remaining**: clean-skirmish hardpoint/combat/launch/ability/destruction acceptance and provisional balance review.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify T-65 X-Wing import acceptance** → [[Done/Features/XWing_Import|X-Wing Import]]
  - **Remaining**: clean-scene in-game acceptance and provisional movement/range/balance review. No automated tests or Play Mode run.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify Imperial Victory integration acceptance** → [[Done/Features/Victory_Import|Victory Import]]
  - **Remaining**: clean-skirmish acceptance and provisional scale/movement/weapon/system/limit/launch balance review; supplied hull retains Republic roundels.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify V-Wing squadron integration acceptance** → [[Done/Features/VWing_Import|V-Wing Integration]]
  - **Remaining**: clean-skirmish acceptance and provisional flight/repair/weapon/tech/limit/matchup balance review.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify IPV-2C Stealth Corvette integration acceptance** → [[Done/Features/StealthCorvette_Import|Stealth Corvette Import]]
  - **Remaining**: clean-skirmish cloak/combat/placement/destruction acceptance and provisional scale/movement/weapon/armor/audio balance review.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify Imperator-class Star Destroyer integration acceptance** → [[Done/Features/Imperator_Import|Imperator Import]]
  - Next gate: see the linked plan; detailed recorded progress is retained in the historical backlog snapshot.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify Dispatcher-class Frigate integration acceptance** → [[Done/Features/Dispatcher_Import|Dispatcher Import]]
  - **Remaining**: clean-skirmish acceptance and provisional movement/weapon/system/limit/matchup balance review; source death ALA remains outside static conversion.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify C-9979 Lander integration acceptance** → [[Done/Features/C9979_Import|C-9979 Import]]
  - **Remaining**: clean-skirmish acceptance and provisional balance review; project uses Corvette damage category because Transport armor is unavailable.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify BTL-B Y-Wing integration acceptance** → [[Done/Features/YWing_Import|Y-Wing Import]]
  - **Remaining**: clean-skirmish acceptance and provisional ability/repair/economy/weapon/flight balance review.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Import Resolute hero Venator** → [[Done/Features/Resolute_Import|Resolute Import]]
  - Next gate: see the linked plan; detailed recorded progress is retained in the historical backlog snapshot.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Import CIS Patrol Frigate** → [[Done/Features/Patrol_Frigate_Import|Patrol Frigate Import]]
  - **Remaining**: in-game acceptance and provisional movement/hardpoint balance review.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Import Captor-class Carrier** → [[Done/Features/Captor_Import|Captor Import]]
  - **Remaining**: in-game acceptance, including Vulture/Droid Bomber launches, and provisional balance review.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Implement UI tooltip system** → [[Done/Features/Tooltip_System_Plan|Tooltip System Plan]]; [[Done/Features/Tooltip_System_Plan - Research|Tooltip coverage catalog and codebase findings]]
  - **Remaining**: in-game acceptance (disabled cards, live refresh/rebind, fog/drag/HUD/route lifecycle, screen edges and teardown). EditMode tests authored; execute only on request.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **More mining sites; 2 home mines beside each station + central mines** → [[Done/Features/More_Mining_Sites|More Mining Sites]]
  - **Implemented 2026-10-26**: counts 8/10/14 with 1/1/2 central pairs; second home mine steps outward until clear; Small pocket 100, Large spacing 300 to fit 3–4 players. Map 23/23, save 21/21, survival-spawn 2/2 EditMode pass.
  - **Remaining**: user in-game check of generated maps and economy/AI feel.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Close settings audit follow-ups** (Wave 1) → [[Done/Features/Settings_Audit_Followups|Settings Audit Follow-ups]]
  - **Remaining**: remaining settings core EditMode tests; live category/rebind interaction; manual restart-persistence, display Keep/Revert/timeout, and corrupt-file checks.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Unified on-map structure construction** → [[Done/Features/Structure_Construction_Flow|Structure Construction Flow]]
  - Follow-up 2026-10-28: restored human structure production delay, added white construction silhouette, disabled construction hardpoint markers/picking; Unity compilation and shader checks clean. Tests not run.
  - Completed 2026-10-28: immediate spawn, shared health, hologram reveal and saved progress; compilation/shader checks and 12 prefab reloads clean. Tests not run.

- [x] **Import Wavecrest-class frigate into CIS** → [[Done/Features/Wavecrest_Import|Wavecrest Import]]
  - 2026-10-27: 17 mounts and Medium weapons; source art/data integration verified. Power to Shields added:20s active/60s recovery,300 shields/s,20% speed penalty; saved bindings/audio checks pass. No Play Mode or automated Unity tests run.

- [x] **Add Peleset-class Cruiser to CIS** → [[Done/Features/Peleset_Import|Peleset Import]]
  - Completed 2026-10-27: complete art/roster integration, 15 targetable mounts, Medium weapons, cruiser regeneration and per-mount 500 HP turrets.
  - Source round trip, saved asset/HP/reference checks and renders pass; no automated tests or Play Mode run.

- [x] **Import Invincible as a separate Separatist ship** → [[Done/Features/Invincible_Import|Invincible Import]]
  - Providence × `2.785714` size; `10000` hull / `6000` shields; `28` weapons, existing system counts.
  - Source import completed 2026-10-24; saved references/geometry checks pass. No Play Mode combat or automated tests run.
  - Follow-up completed 2026-10-24: lowered selection/global-overlay anchor, darker hull/wreck/lights, price/population `12000/10`; saved verification and builder compilation pass.

- [x] **Unit hover/selection highlight in Ship Lit (EaW 2005 style)** → [[Done/Features/Unit_Highlight_Plan|Unit Highlight Plan]]; [[Done/Features/Unit_Highlight_Plan - Research|Shader, batching and material-change inventory]]
  - **Completed 2026-10-22**: render state, settings, entity facade and shared hover/tooltip picking; 95 distinct EditMode tests passed. Runtime battle acceptance/profiling skipped by user request.

- [x] **Battle session save (Skirmish + Survival)** → [[Done/Features/Battle_Session_Save|Battle Session Save]]

- [x] **Import MC30c Frigate** → [[Done/Features/MC30c_Import|MC30c Frigate Import]]

- [x] **Replace existing Tector model with Remake artwork** → [[Done/Features/Tector_Model_Replacement|Tector Model Replacement]]

- [x] **Integrate Imperial Venator into Empire** → [[Done/Features/ImperialVenator_Import|Imperial Venator Import]]

- [x] **Replace ISD I model from Remake** → [[Done/Features/ISDI_Model_Replacement|ISD I Model Replacement]]

- [x] **Add Raider Corvette to Empire** → [[Done/Features/RaiderCorvette_Import|Raider Corvette Import]]

- [x] **Replace ISD II visuals from Workshop 1770851727** → [[Done/Features/ISDII_Import|ISD II Import]]; [[Done/Features/ISDII_Import - Research|Source mappings and evidence]]

- [x] **Spawn blockers and relays (replace reinforcement-zone spawning)** → [[Done/Features/Spawn_Blockers_And_Relays|Spawn Blockers and Relays]]

- [x] **Implement unit actions (ship orders)** → [[Done/Features/SHIP_ACTIONS_PLAN|Unit Actions (Ship Orders) implementation plan]]

### Refactoring

- [x] **RTS Core SDK 01: units and factions as data** → [[Done/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data|plan 01]]; inventories [[Done/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data - Inventory Units|units]], [[Done/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data - Inventory Factions|factions]]; parent [[TODOs/Refactoring/RTS_Core_SDK|RTS Core SDK]] (active)
  - 2026-12-25 → Review. 13 commits `8d0b939f8` … `4ac6ee4e9`: a new ship, squadron or faction = definition asset + catalog row; `ShipType`, `SquadronType`, `FactionType` are typed numbers with no members.
  - Tests: all 19 categories ran after the last code step, 7,032 / 7,037; the 5 `Health` failures are older prefab issues, not from this plan.
  - Done 2026-12-25: the user played the current project and confirmed ("i checked - it worked"); plan moved to `Done/Refactoring/RTS_Core_SDK/`.
- [x] **RTS Core SDK 02: weapons, weapon types and damage matrix as data** → [[Done/Refactoring/RTS_Core_SDK/02_Weapons_And_Damage_As_Data|plan 02]]
  - 2026-12-25 → Review. `8fee10ef8`: a new weapon, weapon family or damage type = one row in `WeaponsData` / `DamageMatrixData`; 153 weapon profiles and 18 damage rows identical before and after. Tests pass after `c07272478`.
  - Done 2026-12-25: the user played the current project and confirmed ("i checked - it worked"); plan moved to `Done/Refactoring/RTS_Core_SDK/`.
- [x] **RTS Core SDK 03: planets as data** → [[Done/Refactoring/RTS_Core_SDK/03_Planets_As_Data|plan 03]]
  - 2026-12-25 → Review. `125ed0260`: a new planet = definition asset + prefab + catalog row + gallery row; 171 generated layouts identical before and after. Tests pass after `c07272478`; `MapGeneration` (explicit) not run.
  - Done 2026-12-25: the user played the current project and confirmed ("i checked - it worked"); plan moved to `Done/Refactoring/RTS_Core_SDK/`.
- [x] **RTS Core SDK 04: optional battle parts and secondary content as data** → [[Done/Refactoring/RTS_Core_SDK/04_Optional_Battle_Modules|plan 04]]
  - 2026-12-25 → Review. `d42d0d234` one asset switches optional parts off; `93d1c2bc9` setup screens hide the super weapons switch; `a6495b24d`, `758765494`, `394c06f0a`, `588f2f444` platforms, mining facilities, super weapons, research lines and ship abilities are data. Capture site facility kinds stay code by decision.
  - Tests: 3,572 pass after the last step (Core, Composition, Abilities, GameFlow, Ships, Squadrons, EnemyAi, Balance); Economy, Capture, Ui passed one step earlier.
  - Done 2026-12-25: the user played the current project and confirmed ("i checked - it worked"); plan moved to `Done/Refactoring/RTS_Core_SDK/`.
- [x] **RTS Core SDK 06: reusable code in its own assembly** → [[Done/Refactoring/RTS_Core_SDK/06_Package_Layout_And_Assembly|plan 06]]
  - 2026-12-25 → Review. `a74482c69`: `Assets/Scripts` = `RtsCore`, cannot reference the game (`Assets/Game` = `EmpireAtWar.Game`); no file moved, namespace kept. Tests pass (Core, Composition, Abilities, Networking, GameFlow); player scripts compile.
  - Done 2026-12-25: the user played the current project and confirmed ("i checked - it worked"); plan moved to `Done/Refactoring/RTS_Core_SDK/`.
- [x] **Split multi-type files and fix placement** → [[Done/Refactoring/Type_File_Split_And_Placement|Type File Split and Placement]]
  - Completed 2026-12-04 (Clean Architecture W9 follow-up): 34 files → 43 new files, one commit per feature (`778ab8112` … `acd0b595d`), move only, GUIDs unchanged. Left: `ShipNavigationService`, `FormationModel` → [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]]; generic pairs `Controllers.cs`, `UnitRequest.cs` stay together (user 2026-12-04: allowed by rule). 18 categories green except unrelated `HangarModelTests` (W7 `cef9d3bb8`) and 2 beacon tests (user tuning).
- [x] **Apply injection and guard conventions** → [[Done/Refactoring/Injection_And_Guard_Conventions|Injection and Guard Conventions]]
  - Completed 2026-12-04: injection part done earlier (VContainer migration, W5-i); 26 method-level `ArgumentNullException` guards removed in 16 files (`b513c770b`). Left: 9 guards in `ShipNavigationService`, `FormationModel` → [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]].

- [x] **Remove ISD III and Thranta from the project; move content to `D:\EmpireAtWarUnusedContent`** → [[Done/Refactoring/ISDIII_Thranta_Removal|ISD III and Thranta Removal]]
  - Completed 2026-11-17, `acceptance: pending-user`. Removed enum values, guards, data/Addressables entries, tests and 107 files (+`.meta`); kept one window texture used by VictoryII. Unity compiles, Console 0 errors; tests not run (local override). User gate → [[TODOs/User_Acceptance_Queue]].

- [x] **Rework ship classes: add HeavyCruiser/Dreadnought, HeavyCapital → BattleCruiser, reassign ships, damage matrix, shield regen, Nebulon-B 600 m** → [[Done/Refactoring/Ship_Class_Rework_Plan|Ship Class Rework Plan]]
  - Completed 2026-11-17, `acceptance: pending-user`. Added `HeavyCruiser` and `Dreadnought`, renamed `HeavyCapital` → `BattleCruiser` (preserving enum IDs + `[FormerlySerializedAs]`), updated siege multipliers (`1.5x`/`1.2x`), rule/matrix/regen/research assets, 27 `ShipData` reassignments, 600 m `NebulonB` resize + vision hull rebake, and 13 EditMode test files. `BalanceInventory.Build()` 0 errors / 157 units; 76/76 `ShipData` verified; Console 0 errors; Unity tests not run (local override). User gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Replace inline namespace-qualified type references with usings (429 lines / 143 files)** → [[Done/Refactoring/Namespace_Qualified_Type_Cleanup|Namespace-Qualified Type Cleanup]]
  - Completed 2026-11-12. Shortened 428 lines across 140 C# files, including test source. Four collision cases retained. All six batches compiled in Unity. Tests not run.

- [x] **Popup core + feature popup services; shared Invite Friends popup** → [[Done/Refactoring/Shared_Invite_Friends_Popup_Plan|Shared Invite Friends Popup Plan]] · contract: [[Architecture/POPUP_SYSTEM]]
  - Completed 2026-11-11. Both lobbies share a picker. Unity EditMode `Ui` 274 passed and `Core` 150 passed. Live Steam checks are in [[TODOs/User_Acceptance_Queue]].

- [x] **Remove empty interface members (simulation launcher pause, save-screen SelectMode)** → [[Done/Refactoring/Empty_Interface_Members|Empty Interface Members]]
  - Completed 2026-11-06. Split battle pause from launch and moved mode selection to the load route. Editor analytics retains its disabled implementation.

- [x] **Delete empty SelectionComponent hooks and empty MenuData** → [[Done/Refactoring/Empty_Code_Cleanup|Empty Code Cleanup]]
  - Completed 2026-11-06. Removed the unused hooks and field from 96 prefabs and retired the menu asset, mapping, preload and registration.

- [x] **Remove NoFogOfWar and RevealedMiniMapFogMask** → [[Done/Refactoring/Fog_Disabled_Stand_Ins|Fog Disabled Stand-Ins]]
  - Completed 2026-11-06. Startup reveal, map bounds and minimap overlay use optional contributors. Unity compilation verified; gameplay and targeted test checks queued.

- [x] **Remove NoCaptureSites and centralize reinforcement area access** → [[Done/Refactoring/Battle_Area_Access|Battle Area Access]]; [[Done/Refactoring/Battle_Area_Access - Research|Source investigation]]
  - Completed 2026-11-06. Layered battle areas and capture contributors implemented; Unity compiler verified. Tests and gameplay acceptance queued.

- [x] **Harden DI scope teardown and build rollback (VContainer)** → [[Done/Refactoring/DI_Container_Failure_Handling|DI Container Failure Handling]]
  - Completed 2026-11-06. Ordered cleanup, child rollback, shared AI combat data and entity decoupling verified. Unity EditMode: 62/62 targeted cases passed.

- [x] **Auto power refactor (data eligibility, remove static rules, dedupe snapshot/monitor)** → [[Done/Refactoring/Auto_Power_Refactor|Auto Power Refactor]]
  - Completed 2026-11-02, `acceptance: pending-user`. All 5 phases; compiles; EditMode tests not run (`Abilities`, `Ships`, `Core`, `EnemyAi`, `Balance`).

- [x] **Finish ship movement simplification verification and remaining phases** → [[Done/Refactoring/Ship_Movement_Simplification_Plan|Ship Movement Simplification Plan]]
  - **Remaining**: reconcile the recorded initialization-order retry and later phases against current behavior.
  - Closed 2026-10-29 by user decision; see plan banner for unfinished scope.

- [x] **Reconcile SkirmishOrchestrator refactor acceptance** → [[Done/Refactoring/SkirmishOrchestrator_Refactoring_Plan|SkirmishOrchestrator Refactoring Plan]]
  - **Remaining**: route, visibility, teardown, and prefab verification; implementation exists despite the historical proposed status.
  - Closed 2026-10-29 by user decision; see plan banner for unfinished scope.

- [x] **Coordinate audit remediation (parallel plans)** → [[Done/Refactoring/Audit_Remediation_Coordination|Audit Remediation Coordination]]
  - **Remaining**: Wave 1 (6 plans) → Wave 2 (2 plans). Input system deferred.
  - Closed 2026-10-29 by user decision; see plan banner for unfinished scope.

- [x] **Normalize ship scales from original length targets (Venator = 1137 m)** → [[Done/Refactoring/Ship_Scale_Original_Values_Plan|Ship Scale Original Values Plan]]
  - **Implemented 2026-10-26**: 27 ship/wreck pairs and geometry data normalized; Home One/MC80 Independence unchanged, Captor restored, Patrol Frigate 400 m. All 56 dimensions and 253324 dependency checks passed; engine particle geometry 98/98 passed.
  - **Remaining**: Unity tests and in-game visual acceptance. User requested commit with Unity tests pending; plan stays active.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Weapon taxonomy and balance system** → [[Done/Refactoring/Weapon_Taxonomy_Balance_System|Weapon Taxonomy and Balance System]]; [[Done/Refactoring/Weapon_Taxonomy_Balance_System - Mapping|Mapping]]
  - **Remaining**: user playtest; balance tuning (stations outranged, ISD II +200 %, missile reach vs radar); resolve existing StrikeFighterProtonTorpedo variant metadata.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Migrate Zenject to VContainer** → [[Done/Refactoring/Zenject_To_VContainer_Migration|Zenject to VContainer Migration]]; [[Done/Refactoring/Zenject_To_VContainer_Migration - Research|Injection audit, scopes, factories and lifecycle mapping]]; [[Done/Refactoring/UI_Service_Refactoring|UI rework]]
  - **Cleanup 2026-10-22**: removed 24 stale generated projects (Zenject, legacy MCP/framework/samples, Postprocessing and an obsolete URP test player project) and refreshed the IDE solution/editor inventory. `com.script-utils.math` still names its active math assembly `ScriptUtils.Zenject`; upstream naming correction remains.
  - **Remaining**: matched startup/spawn/teardown/frame measurements. `9c072d3c5` facade-lookup allocation fix confirmed (GC median 89 → 27 KB/frame) and per-tickable markers restored. [Capture](<F:/Private/empire-at-war/Logs/BattleAudit/20261013T1854Z-vcontainer/analysis.md>)
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Verify ship and squadron entity simplification behavior** → [[Done/Refactoring/Ship_Squadron_Entity_Simplification_Plan|Ship and Squadron Entity Simplification Plan]]
  - **Remaining**: recorded behavior checks; implementation and compilation were previously recorded as complete.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Approve Ship Lit Autodesk conversion visuals** → [[Done/Refactoring/ShipLit_Autodesk_Material_Conversion_Plan|Ship Lit Autodesk Material Conversion Plan]]
  - **Blocked**: recorded user visual approval of `Logs/ShipLitConversion/2026-09-28/review.html`.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Deduplicate capture/reinforcement squadron tally** (Wave 1) → [[Done/Refactoring/Capture_Reinforcement_Tally_Dedup|Capture Reinforcement Tally Dedup]]
  - **Remaining**: code + tests committed; manual capture/zone playtest pending.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Type unit request / reinforcement identity keys** (Wave 1) → [[Done/Refactoring/Unit_Request_Identity_Keys|Unit Request Identity Keys]]
  - **Remaining**: code committed (`cd7b6edb`), compiles clean; manual build-queue + all four reinforcement kinds playtest pending.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Remove runtime component lookups** (Wave 1) → [[Done/Refactoring/Explicit_Component_Binding|Explicit Component Binding]]
  - Next gate: see the linked plan; detailed recorded progress is retained in the historical backlog snapshot.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Refactor audio system (AudioService / Music / Ship SFX)** → [[Done/Refactoring/Audio_System_Refactor_Plan|Audio System Refactor Plan]]
  - **Remaining**: step 8 listening, ≥20-ship profiler, pause/music/exit acceptance. Open `MainMenuScene` has unsaved changes; no Play Mode or automated tests run.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Refactor camera system (input guard, smoothing util, scroll fix, cinematic data)** → [[Done/Refactoring/Camera_System_Refactor_Plan|Camera System Refactor Plan]]
  - **Remaining**: manual lock/release, zoom/invert/rebind and cinematic visual acceptance. `MainMenuScene` was clean on 2026-10-09; no Play Mode run.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Battle startup sequence (state/speed notifiers, async map, gated systems)** → [[Done/Refactoring/Battle_Startup_Sequence_Plan|Battle Startup Sequence Plan]]
  - **Remaining**: Play Mode acceptance (fade, fog, camera drift, hitch, VContainer battle-scope startup, Esc during loading, pause/speed/menu/end/exit). Fader added 2026-10-04.
  - Closed 2026-10-29 by backlog triage; user gates → [[TODOs/User_Acceptance_Queue]].

- [x] **Rework UI before VContainer migration** → [[Done/Refactoring/UI_Service_Refactoring|UI Rework Before VContainer]]; [[Done/Refactoring/UI_Service_Refactoring - Research|UI inventory, placement and SoulsLikeTemplate comparison]]

- [x] **Resolve codebase audit 2026-09-27** → [[Done/Refactoring/Codebase Audit 2026-09-27/00 Overview|Codebase audit overview]]; [[Done/Refactoring/Codebase Audit 2026-09-27/11 Re-audit 2026-09-30|the re-audit]]

- [x] **Fix Project Organization & Asset Naming Defects** → [[Done/Refactoring/Project_Organization_Remediation_Plan|Project Organization & Asset Naming Remediation Plan]]; [[Done/Refactoring/Project_Organization_Remediation_Plan - Research|Full Audit & Naming Mapping Catalog]]
