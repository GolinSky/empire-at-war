---
category: Refactoring
status: in-progress
created: 2026-12-02
tags:
  - architecture
  - code-audit
  - clean-architecture
  - HUD
  - flag/revisit
---
# Clean Architecture Review

> [!IMPORTANT] Rework the open questions and recheck HUD scope before synthesis
> The first question list mixed decisions, investigations, and unrelated changes. Rewrite every unanswered question in plain language. Start with the concrete issue, show the current behavior and evidence, then explain each option's pros, cons, and risks. Include keeping the current behavior when it is viable. Ask for one decision at a time and take source checks out of the user's decision list.
>
> Start with the [[#HUD proposal audit (2026-12-02)|HUD audit]]. Input, gameplay selection, and camera behavior stay with their owning features. Preserve working UI. A UI move needs a concrete reason and a clear presentation responsibility. These review decisions supersede conflicting module proposals. Implementation still requires synthesis approval.

## User decisions and follow-up (2026-12-02)

Phase 4 is still active. Modules 01–21 are marked `review`. Module 22 (Tests and Editor) remains `todo`. Phase 5, synthesis, and implementation approval are pending.

### Foundation, Composition and Entity Core (01–03)

- Keep `ICrashContext` and `IUniqueIdGenerator`. Relocate `INotifier` and `IObserver` to their owning namespaces and preserve their names. Delete the recurring `[Squadrons]` diagnostics log (also plan 09).
- Keep `[Key(EntityBindType.ViewTransform)]` as a C2 exception. Keep `EmpireAtWar.Lifecycle` when moving the files.
- During implementation, investigate the **whole `LifecycleOrders` class**, including what requires `ORDER_INPUT_INITIALIZE = -100`. Trace ordering dependencies and preserve them until verified.
- Keep concrete factories in `PlayerUnitFactories`. Allow composition-built concrete factories across feature boundaries as a C6 exception.
- Retype callers to `IEntity.Status` and remove Shared → Health. ~~Merge `IWeaponReachFacade` into `IUnitCombatObserverFacade`; have stations implement it.~~ Merge dropped by the user 2026-12-02 (night): 25 call sites use the combat facade as "is a mobile combat unit", so stations gaining it would change AI, repair and threat behaviour.
- Place `PaceCluster*` with Navigation, alongside its owning service `PaceClusterMergeService`. Confirm helper usage before filing individual types.
- Rename `ISquadron` to `ISquadronFacade` and retain its API. Before setting any further facade suffix or prefix rules, show every proposed old → new name and its reason.

### Game Flow (04)

- Replace runtime `GameData` with plain `BattleSession` and delete the asset. This supersedes plan 02's proposal to keep it.
- Move `PlayerFactoryLookup` to `Battle/Players`. Replace `SimulationResetService` with feature-registered `IBattleResettable` entries.
- Rename `BattleVictoryModel` → `EliminationOutcomeRule` and `BattleVictoryService` → `BattleOutcomeService`. Fold `ISimulationSetupPause` into `ISimulationLauncher`.
- **Investigate pause first.** Plan 04 traces menu commands through `UserNotifierState` to battle flow, with analytics observing them. Direct calls could simplify restart, exit, and pause routing. They would also require preserving analytics and checking whether the former initialization cycle is gone. Keep the existing path pending that evidence.
- **Investigate Survival defeat.** Trace Skirmish host and client outcome handling, then use it as the reference. The user's expectation is that the host calls `Lose()`. Check client replication and the two current Survival call paths before choosing an owner.
- **Clarify two yes answers.** The mode question offered mode-owned registration versus `BattleDefinition` capabilities. The outcome question offered keeping `OutcomeRule` versus replacing its simulation checks. Neither answer identified a branch. Rewrite them as separate proposals. Explain what each change buys, which code uses it, and how the two affected test fixtures retain simulation behavior.
- **Naming.** `SimulationOrchestrator` and `SurvivalWaveOrchestrator` are tentative. Check whether each is a real entry point under the approved rule. Keep `BattleStartupSequence`, `ControlGroupAssignmentFlow`, `CinematicShotSequencer`, `ShipDestroyFlow`, and `SceneActivationFlow` as named per the latest feedback. Reconcile this with the earlier general naming rule before proposing any further rename.

### Ship and Navigation (05–06)

- Use `Ships` for the folder and namespace. Keep single-implementation entity component interfaces in Ships and Squadrons. Keep the `IArtilleryCapability` check in `ShipEngagement`.
- Verify that arc tracking has no live use before deleting it. Check runtime callers, serialized settings, and test-only references.
- **Ship roster.** `IShipService` acts like a ship locator with events. The user tentatively prefers `IEntityLocator`. Identify the duplicate responsibilities, list which callers require add/remove events or typed access, and compare the existing roster with locator queries for semantics and AI loop cost. Decide after that comparison.
- **Ship factory premise corrected.** `Ship.OnRelease` is declared on the returned `Ship`; the question incorrectly attributed it to `ShipFactory`. Trace publisher, subscribers, and death versus ordinary release semantics before proposing a contract.
- Delete unregistered `FleetCommandService` and its passive modifier path. Keep the name `FormationPoint`.
- Move and rename `RadarContact` → Navigation's `ObstacleContact`. Remove the unused `Plan` parameters.
- **Clarify movement placement.** The yes answer followed two alternatives. Re-ask with the actual boundary: plan 06 found 9 of 15 sampled Navigation commits also touched movement; keeping the component in Ships keeps its entity lifecycle with the ship. Compare moving the component against moving only route and kinematics types.
- **Reinvestigate station facing.** Station income does not establish ownership of its rotation. Trace initial station placement, home rotation, and reinforcement facing separately. Assign ownership from who computes and consumes each value.

### Combat and Health (07–08)

- Put ability multipliers in the corresponding ability data assets. Combat counted six Fleet Command, two Fighter Coordination, and one Sensor Jamming constants. Since the Fleet Command path is approved for deletion, verify which constants remain live and migrate those. This is a source check.
- Apply all proposed `<Effect>Vfx` renames, including optional and legacy health effects. Use `*Ui` and `*UiController` for the approved presentation overlays. Follow the HUD audit for interaction, geometry, and gameplay behavior.
- Rename `AttackData` → `TargetGroup`. Use one `EmpireAtWar.Battle.Combat` namespace. Keep `TargetSelectionCapture` and `AttackSequenceDiagnostics` in Combat.
- Move `EstimateLoss` into `HealthModel` if its size and responsibilities support it. Check both during implementation.
- Repair beams are planned. Retain the repair target contract.
- Keep authority enforcement in `HealthFacade`. `ReplicaHealthFacade` is the no-op implementation used by `ClientAttackDataFactory` on the client weapon path. Networking proposes removing that redundant path. Verify replication and client damage behavior before removing anything.
- Share death-effects logic across entity mediators. Consider `MonoComponent<TModel>` if the effects need a Unity component and own model state.
- **Rework the `CombatModifiers` decision.** Abilities, hazards, super weapons, and research write it. Weapons, health, and other features read it. Keeping it in Combat preserves a clear combat owner but makes shared consumers depend on Combat. Moving it to Shared removes those edges but risks making Shared own feature-specific policy. A read-only observer limits who can mutate the model but changes reader bindings and may add interface dispatch. Inventory hot readers and check CPU, allocations, and Burst-facing data flow before choosing. A namespace move alone does not require changing runtime representation.
- **Rework the Combat ↔ Health decision.** Health reads Combat's `DamageType`, `DamageMatrixData`, `CombatModifiers`, and weapon profile types. Combat uses health state and hardpoint contracts for targeting. Moving just the shared damage vocabulary could narrow the cycle but may scatter policy. Allowing a narrow documented reference preserves current code but permits a dependency in both directions. Show the exact call paths and the smallest change that would remove a real dependency.

### Squadrons and Structures (09–10)

- Put guard-carrier behavior in `HangarComponent`. Once save restore can use the interface, have `ISquadronSpawner` return the renamed `ISquadronFacade`.
- For `HangarMaxActive == 0`, continue prewarming the ship type and skip its squadrons. Verify the two prewarm paths independently.
- Have structure factories return `IEntity` and use health events and facades. Put `IsPlayerBase()` in SpaceStation. Keep `HostedFactionLevel` in Composition.
- Rename `StructureStatusIcons` → `SiteStatusIcon*`. Move platform and mining facility type-to-address mappings into catalogs.
- **Defer station death behavior until after the refactor.** Preserve current Dead-layer, vision, and spawn-block timing. The user will revisit those differences later.
- **Rework loss tracking.** `BattleLossTracker` reads `Kind` and `TypeId` from the save facade. Reusing that path avoids a second accessor but couples loss reporting to the persistence contract. A gameplay identity facade may be a better owner if save and loss reporting can both read the same source. Trace all consumers and propose one entry point for the operation.

### Abilities and Orders (11–12)

- Treat the super-weapon cooldown override as cheat behavior. Keep the cheat panel available everywhere for now, including online and release. Keep telemetry available in development and release for now. Logs and telemetry must have settings to turn them on and off.
- Move shared force-rating types to `Battle/Combat/Rating`.
- Retain `IShipAbilityFacade` pending a clear replacement design. Remove verified duplicate members, including duplicate health and modifiers access where a canonical owner already provides it. No cast-based workaround.
- **Rework ability cancellation.** `ShipOrderRunner` calls `TryCancel(Cloak)` in several order paths and `TryCancel(Interdict)` on retreat. `EndsOn` is a proposed setting declaring when an ability stops. Shared handling could avoid repeated ID checks but puts gameplay behavior into settings and creates an asset migration risk. Show who cancels what today, why that causes maintenance problems, and whether the same behavior can be kept with a smaller change.
- Keep `PlayerOrderInputHandler`, `WorldSelectionInput`, and `UnitHoverService` outside HUD. Keep cinematic camera behavior outside HUD. The HUD button can trigger the camera feature.
- Keep `ISelectionSubject` and the selection profiler probes. Use `BattleClock` for AI marker timing.
- **Rework authority questions one path at a time.** Start with AI wing orders, which call entity facades directly today. Compare the same example order on the player and AI paths. Show what forwarding the AI order through `IUnitOrderService` would change in target splitting, movement or order events, and why that matters. Separate orders, purchases, markers, abilities, cheats, and restore into their own cases. No routing changes approved.

### Economy, Map and Vision (13–15)

- Human and AI station unlock and upgrade rules are intended to be shared. The user understands they already are. Verify R9–R11 end to end because the module review reports differences between UI checks, purchase authority, and AI checks. Preserve intended behavior until the apparent differences are reconciled.
- Preserve current human and AI reserve population caps. Preserve today's enum numbers as stable IDs for saves and networking. Use `ProductionModel`, `ProductionService`, and `ProductionUi`.
- Keep `LargeResearchTiles` pending inspection. A prefab toggle does not establish project-wide usage. Inspect actual layout callers and the mixture of serialized state and static helpers before proposing cleanup.
- Keep `FactionDefinition.fleetJobs` pending a demonstrated reason to move it. Trace its authoring and consumers. A separate AI asset could remove a type reference but would add a faction-keyed lookup and another place to configure the faction.
- Remove `EconomyData.StartMoneyAmount` only if it is obsolete. Current references include the `EconomyModel(EconomyData)` constructor, `BalanceGlobalAdapter`, and `EconomyTuningTests`. Trace which constructor runtime composition selects and whether gameplay reads or overrides the value. Keep the min/max starting-money range as ScriptableObject data.
- **Rework `OwnedCircle*`.** It stores a per-frame snapshot used by `VisionService` and `BattleAreaService`. Map's review records a Vision geometry helper in the snapshot and a separate Vision listener for map bounds. Trace who builds the circles and who reads them. Compare owning the snapshot in Vision with keeping it alongside battle areas. Show which exact arrows each option removes, what happens to `IMapBoundsListener`, and whether a shared snapshot avoids duplicated work.

## Decisions after the follow-up pass (2026-12-02, evening)

User: "apply all with your recommendations", with the explicit answers marked **(user)**. Detail and evidence live in the `Q*` notes in `TODOs/Refactoring/Clean_Architecture_Review/`. These override earlier answers where a source check disproved the premise (marked ↺). Implementation still needs synthesis approval. `Q7_CPU_Hot_Path_Protection` can veto any item below that touches a hot path.

### Flow and modes — [[TODOs/Refactoring/Clean_Architecture_Review/Q1_Flow_And_Modes]]

- Pause menu calls the battle directly; one orchestrator event stays for analytics (the old injection cycle is gone since `c0520d8cd`).
- Survival defeat: only the host decides; the wave runner is the only `Lose()` caller. **Behaviour change**: own wave, 2 tests move, two-PC check by the user.
- Simulation special cases: one `BattleDefinition.IsPlayerMatch` flag replaces the 12 `GameMode` checks in 8 files that mean "not a player match".
- `OutcomeRule` enum goes; the 4 reads use `Mode == BattleSimulation`. Simulation behaviour and its 5 test fixtures stay.
- `SkirmishOrchestrator → BattleOrchestrator` (rename only). `GameController → GameFlow`. `SimulationDirector`, `SurvivalWaveDirector` keep their names: they are mode workers, not entry points.
- One `BattleSession` (project scope) holds battle, pending save and load error. Overrides plan 18's split. Keep the 8 handoff rules in Q1 (map load → restore → prewarm).
- The battle orchestrator is the single `Time.timeScale` writer: resets to 1 on teardown, applies the host's scale on online clients.

### Authority and economy — [[TODOs/Refactoring/Clean_Architecture_Review/Q4_Authority_And_Economy]]

- AI wings keep ordering through the wing directly. No routing change and **no change to the current AI wing business logic** (user, confirmed twice). **(user)**
- Second-station upgrade: **no change**. The human may upgrade past the main station; the AI keeps its own cap. The difference is intended for now and must be documented, not unified. **(user)**
- Second station needs main level 2 for human and AI, read from data (today: human data says 1, AI hard-codes 2). **Behaviour change** for the human. **(user)**
- Rebuilding a lost second station: **no change**. The human can rebuild; the AI builds one per battle. **(user)**
- ~~The host rejects purchase commands for locked units.~~ **Dropped by the user (2026-12-02, night): "just ignore it, don't change current business logic."** No unlock check is added. The three sub-bullets below are kept as the record of what was checked, not as work.
  - User condition: do not add a guard that already exists; most operations already go through the host.
  - Checked 2026-12-02 (main agent, grep of every `AvailableLevel` use): on the human path it is read only by UI (`FactionUiController.cs:159,161,282`, tooltips, notifications). `FactionService.TryPurchaseUnit` (`:190–199`) and `PlayerFactionModel.CanQueueUnit` (`:103`) do not check it. The AI checks it in its own code. So no existing guard is duplicated.
  - Implementation rule: exactly **one** check, inside `FactionService.TryPurchaseUnit` (the method offline play, the host and client commands all reach). No extra checks in command handlers, sinks or network receivers. The UI check stays for button state only.
- AI purchase code: one shared rule class for the checks both sides really share (move only). The intended differences above stay outside it.
- `LargeResearchTiles`: keep until the user picks a layout. `FactionDefinition.fleetJobs`: stays on the faction asset.
- Delete `EconomyData.StartMoneyAmount` (0 runtime callers). Move the starting-credits min/max/default from `SkirmishModel.cs:17–19` constants into `EconomyData`.
- One Diagnostics settings group with 2 toggles (logs, telemetry), default on, covering the AI, auto-power and network files written in release.
- Verified, no decision: AI ship orders skipping the command sink has no effect (AI runs on the host); the AI wing focus-fire cap is the same registry and caps as the human one; cheats, save restore and order-issuing abilities bypass by design.

### Ships, navigation, structures — [[TODOs/Refactoring/Clean_Architecture_Review/Q2_Ships_Navigation_Structures]]

- ↺ Keep the ship roster (`IShipService`) and trim it. The locator costs more facade scans, has different death timing and touches 229 AI references.
- Movement: move only the 5 route and kinematics types to Navigation; `ShipMoveComponent` stays with Ships (20 of its last 30 commits touch ship orders and states).
- `Ship.OnRelease` → the health death event; the ship factory returns `IEntity`. **Small behaviour change**: a ship that dies while inactive frees its slot.
- Spawn facing: `StationFacingService → SpawnFacingService`, home `Battle/Map` (stations spawn with identity rotation; the code orients ships and reinforcement previews).
- Arc-tracking mode: delete only after the user accepts the pursuit trial in game. Dead in game today (0 of 77 prefabs set the flag; ~33 test call sites use it).
- Loss identity: add `TypeId` to `IStructureKindFacade`, register it on `MiningFacility`, `BattleLossTracker` reads it; drop `Kind` / `TypeId` from the save facade.
- `OwnedCircle*` → `Battle/Vision`.
- ↺ Pace cluster types → `Battle/Orders`, beside `PaceClusterMergeService` (it sits in `Services/UnitOrders`, not Navigation).
- Approved earlier, now sized: `RadarContact → ObstacleContact` (13 production + 11 test files; managed type, reaches jobs as `float3`); unused `Plan` parameters removed in the Navigation wave (2 production + 14 test calls).

### Combat, health, abilities — [[TODOs/Refactoring/Clean_Architecture_Review/Q3_Combat_Health_Abilities]]

- `CombatModifiers` → Shared as a pure move (35 files name Combat only for it; no Burst job reads it). No read-only interface for readers (it would add calls on per-shot and per-frame paths).
- Combat ↔ Health: keep, documented as one narrow exception in the dependency test.
- With Fleet Command deleted, also delete the hull/shield/vision multipliers only it drives. The 3 live ability constants → `FighterCoordinationSettings`, `SensorJammingSettings`; `FighterCoordinationModifierTests` reads the asset.
- Cloak / Interdict cancel calls in `ShipOrderRunner` stay explicit. The Interdict "owner may end it" type check becomes a virtual property on the settings class.
- `EstimateLoss`: move unchanged into a static class beside `HealthModel`. Do not merge with `ApplyDamage` (7 differences; behaviour change).
- `ReplicaHealthFacade`: keep for now. Removing it changes `HasTarget` / `IsAttacking` on clients (`AttackData.IsFrom` compares facades by reference).
- ↺ `IShipAbilityFacade`: keep all members. `Modifiers` and `Health` are read every frame after the caster dies, so they are not duplicates.
- ↺ Death effects: keep per-entity code (the four entities share 2 calls). A small plain helper is the fallback.
- `<Effect>Vfx`: the 11 renames + `ImpactEffectPresenter → ImpactEffects` are safe (no class name is a load key).

### HUD — [[TODOs/Refactoring/Clean_Architecture_Review/Q5_HUD_Move_Audit]]

- Audit result replaces every earlier UI move proposal: 156 types → Stay 113, Move to Ui 21, Split 5, Rename only 17. 11 `Ui/Hud` folders, not 26. 48 types the reviews sent to Ui stay with their Battle feature.
- Marker layer → `Battle/Entities/Shared/Markers`; Selection owns its own read interface for picking. The Burst clustering job stays with it.
- Control-group "Replace squad?" popup: `ControlGroupAssignmentFlow` stays in Orders as one listed dependency-test exception.
- Child panels keep the `View` suffix (plans 11 and 12 proposals to rename them `*Ui` are dropped).
- Open detail for synthesis: the approved overlays do not derive `UiController` and have no prefab → check whether `*UiController` fits before renaming.

### Platform, menu, AI structure — [[TODOs/Refactoring/Clean_Architecture_Review/Q6_Platform_Menu_AI_Questions]]

- AI sees its own station's attackers through fog: keep the code, fix [[Architecture/Enemy_AI_Objectives]]. AI reading site/zone strength and enemy mine income through fog: keep, document as a known AI advantage.
- The 4 ship sound cooldowns move into the SFX service and keep **game time** (identical behaviour).
- "Enemy fleet approaching" quiet period → battle time, changed in both copies together (`ThreatNotifier.cs:25`, `FactionAnnouncementService.cs:32,275`). **Behaviour change.**
- Orbital shots go through the world sound service; the marker ping stays UI feedback.
- Radar keeps scanning on clients.
- Saves: each feature owns its snapshot type and capture/restore; `Platform/Saves` owns file, version, migrations, IO. Safeguards: rejected save keeps its data; version 5 keeps accepting 4; enum ints stay.
- `Tutorial/` becomes a top-level folder; anchors → `Ui/Base/Anchors`.
- A test fake counts as a second implementation (keeps the 5 AI and 7 menu route interfaces).
- Each screen declares its `UiSlot` (27 one-line overrides, 0 prefab edits).
- Tooltips: UI builds them from battle facades; confirm against Q5 in synthesis (`IHealthTooltipObserver` is not reachable from `IEntity` today, so 1 health facade is added).
- First menu screen at launch: one decision in `MainMenuOrchestrator`.
- Static methods: private static helpers allowed; public static only for `Create` / `From` / `Parse`.
- Keep the `Enemy*` prefix (~300 files otherwise). AI role-word list applies only to classes that are split or created anyway.
- Keep `XUiController` + `IXPresenter`; rename only the 5 misnamed classes. Widgets inside screens use `View` (11 renames).
- The 15 engineering defaults listed in Q6 apply.
- Wire rule: the 36 `*Message` types keep their namespaces during folder moves; one later commit changes them with a protocol bump (4 → 5). `*ReplicatedState` classes are JSON inside one message → wire-safe to move.

### CPU hot-path verdicts — [[TODOs/Refactoring/Clean_Architecture_Review/Q7_CPU_Hot_Path_Protection]] (inventory: [[TODOs/Refactoring/Clean_Architecture_Review/Q7_CPU_Hot_Path_Protection - Inventory]])

- 37 optimization units (29 Burst job structs in 15 of them). 115 check rows over ~170 proposals: **59 Safe, 52 Needs care, 4 Rework/reject.** No proposal removes a job, Burst path or native container. No cost was measured; Burst state after moves is inferred, not checked in the Burst inspector.
- **Rejected / reworked (binding):**
  - No `IWeaponTargeting` / `IWeaponReach` on the target-selection batch path. The batch keeps direct access to the concrete classes; interfaces only for outside callers.
  - No single `Capture()` / `Restore()` shared by save and network. The 20 Hz replication tick must not build save-shaped snapshots. This narrows the Saves decision above: the feature owns its save snapshot; network keeps its change-only cadence and buffers; they may share a per-feature field writer only.
  - No `BattleLateTickPipeline`; keep the 4 late-tick order constants. No "rebuild radar targets from the locator each scan"; use the queue fix.
- **Conditions every implementing agent must meet (Needs care, most important):**
  - `WeaponComponent` split: the batch still reads the managed `int[]` / `byte[]` candidate arrays directly; group candidates stay contiguous; one prepare per weapon per batch; no slot acquired between `BeginPositionRead` and `Refresh`.
  - `SHIP_SFX_TICK → IPostTickable`: PostTick also schedules the fighter and bolt jobs → SFX needs an explicit PostTick order before them, or keep Tick 1000.
  - Model creation moved into `Construct`: pooled squadrons respawn through `Initialize`; hardpoint generations must still advance, or stale impacts hit a respawned unit.
  - `BattleScope` registration split: many hot services run at order 0 where ties follow registration order → dump the battle-scope tick order before and after; it must be identical.
  - `IEntity.Status` retype: hot readers keep concrete types; no facade lookup per read.
  - `ShipRoutePiece` → Navigation: Burst job element; struct members unchanged.
  - Reachability split: the cache is keyed by the caller's array identity; callers keep passing the same array.
  - Enemy AI splits and one clock: cached delegates stay with their scratch fields; `Time.frameCount` stamps stay for per-frame caches.
- **Coverage gaps:** `Tests/Benchmarks` covers no production code; no fixture for `OwnedCircleSet`, `NativeArrayBuffer`, `NavMeshReachabilityJob`; no test pins the order-0 tick order or the PostTick order; ambience add/remove has no test. Reflection tests break under the `WeaponComponent` and `Squadron` splits.
- 13 optional CPU wins are listed in Q7 as separate waves (not part of the structural refactor), e.g. vision re-registered on every modifier change, dead capture-zone canvases, a string allocated per observer in `SelectionService.cs:469`.
- Fixed in W9 (2026-12-04): [[Rules/UNITY_JOBS_AND_THREADING_RULES]] no longer names `AttackDueJob`.

### `todo:review` sweep and convention scans — [[TODOs/Refactoring/Clean_Architecture_Review/Q8_Todo_Review_Sweep]] (lists: [[TODOs/Refactoring/Clean_Architecture_Review/Q8_Todo_Review_Sweep - Lists]])

- 28 marker lines (21 from commit `de0bf56a4`, 7 older; none uncommitted). Verdicts: 17 valid, 6 partly, 5 not valid. 27 already answered in module notes; new: `BattleLossTracker:47` (todo can go).
- Disagreements to settle in synthesis: `BattleNotificationFeed:174` (plan 19 keeps the `private static` method; the user's marker asks to move it); `ProjectScope:74` (plan 02 keeps the `GameData` copy; superseded by `BattleSession`).
- 17 implicit user rules derived from the markers (Q8) → input for the `AGENTS.md` rules in phase 8.
- Scans (regex, production code): static methods in instance classes 526 (356 private, 170 non-private); braces missing on 6,931 bodies in 827 files; 147 files break field/state order, 321 types put a public method after a private one; enum conversions: 6 parallel-enum maps (2 by offset arithmetic), 15 files build asset keys from enum names, 16 files map enums to player text (two `ShipClass` label maps disagree).
- **Decided by the user (2026-12-02, night):** static methods → `private static` helpers allowed (127 methods in 83 files move); the user's real aim is reuse, so identical helper bodies in several classes become one shared helper. One mapping per enum → yes. Braces → one formatting-only commit before wave 1. Member order → enforce when a file is touched.
- **Corrections from a second cross-check, all verified in source by the main agent and applied to the waves note:** `IModelObserver` must stay (`IModel : IModelObserver`); the dependency test must index every type declaration per file and follow generic method arguments; the UI address test must check actual load sites (`LoadingUi` comes from its scene); `HealthModel.RefreshStatModifiers` and the hull/shield multipliers are used by live research, so the Fleet Command deletion must not remove them; factory return types cannot change before `OnRelease` subscribers migrate (10 subscription sites) → same step, in W8-d; `UnitRequest.Id` strings travel on the wire (`CancelPurchaseCommand`) → frozen; message namespace change needs an app version bump as well as a protocol bump (Steam lobby filter uses `Application.version`).

### Tests and Editor — [[TODOs/Refactoring/Clean_Architecture_Review/22_Tests_Editor]] (companions: [[TODOs/Refactoring/Clean_Architecture_Review/22_Tests_Editor - Impact Matrix]], [[TODOs/Refactoring/Clean_Architecture_Review/22_Tests_Editor - Dependency Test Spec]])

- All 22 module reviews are at `status: review`. Counts below are text scans unless stated.
- Test cost, by files broken: folder/namespace moves → `using` edits in 438 of 483 test files + 84 Editor files (mechanical); `IEntity.HealthModel → Status` → 48 fake `IEntity` classes + 55 observer fakes (~14 categories → ask the user for one full EditMode run on that wave); `CombatModifiers` → Shared: 56 test files; facade renames: 36 files (full old → new list still to be shown to the user). Real rewrites: the six class splits, arc-mode removal (~33 call sites), `GameData → BattleSession`.
- Reflection in tests: 1,684 uses in 195 files. State-corruption tests: 15 uses in 4 files (checked by hand). Legitimate wiring: 866. Convertible: ~780 in 83 files; the six classes to be split account for ~250. Split beyond the hand-checked part is a guess from member names.
- **10 rename hazards tests do not catch:** UI prefabs by class name (`UiService.cs:24`); data assets by class name (`AssetRegistrations.cs:11`, 24 types); Mirror ids from full type name (33 types); ability catalog `[SerializeReference]` (24 settings classes, 0 `[MovedFrom]` in production); type names in telemetry and profiler markers; tool scripts reading code names or CSV column positions (`group_splits.py:17`); 12 player-only `#else` branches the Editor compile misses; 216 string lookups of serialized fields in Editor tools.
- **Dependency test is feasible at method-body level:** Mono.Cecil 1.11.6 is already present through `com.unity.collections`. Modules come from each type's folder path read from source (namespaces alone misplace 44 files). 7 rules; exception list fails on a new violation and on a stale entry; first list ≈ 170–200 lines (estimate). Inlined constants and enum literals stay invisible.
- **Before wave 1:** dependency test + module map + exception list; rename-safety tests (UI addresses, data-asset addresses, message-id snapshot, ability catalog entries); checks that every ship's weapons are targetable, every ship's hangar bays are set, and the battle-scope tick order is unchanged; category fixes (`TargetSelectionCaptureTests`, missing rows for tutorial / station / status icons, stale `TEST_INVENTORY.md` 313 → 435 fixture files); fix pinned value `ShipAbilityCatalogTests:45`.
- Open — user decisions (3): pin Cecil in `manifest.json`; convert each split class's reflection tests in a test-only commit before its split; plural namespaces `Ships` / `Squadrons`.
- Executable plan: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves]] (draft, awaiting approval).

### Possible defects — separate from the refactor, not scheduled

- Confirmed by path trace: F5/F9 quicksave and quickload work in online battles; ships play no destruction sound; one throwing AI work unit stalls all AI (`EnemyAiScheduler.cs:236–244`).
- Code read only: host trusts client purchase numbers (station level, research tier); host does not validate targets, hardpoint ids, NaN points, rate; `HostTickReplicator.Advance:50–58` replay; AI wing attacks never send the attack message to online clients; `BattleVictoryService` counts ships twice.
- Triage list: Q6 `Possible defects to triage`, Q4 `Possible defects`.
- **User triage (2026-12-02):** online quicksave/quickload → ignore. No ship destruction sound → ignore (never existed). AI scheduler stall and host trusting client numbers → acknowledged; fix later, outside the refactor. Any host-side validation follows the same rule as the unlock check: one check at the single authority method, no duplicated guards.

## HUD proposal audit (2026-12-02)

The blanket move to `Ui/Hud/<Feature>` and the 26-folder proposal need another pass. Preserve existing screen and MVP structure unless there is a specific issue. The approved `ProductionUi` rename and presentation overlay naming are scoped decisions.

| Area | Finding and follow-up |
|---|---|
| Input, hover, selection (05, 09, 12, 19) | Keep pointer input, selection queries, unit hit tests, hull geometry, and order interpretation with their features. Marquee drawing, cursor feedback, and visible marker widgets are presentation. Audit mixed marker interfaces by member. A picking contract should follow its Selection consumer; a rendering method does not establish ownership of hull geometry. |
| Cinematic camera (12, 19) | Drop the HUD placement proposal. Shot selection, camera pose, tracking, and return handling are camera responsibilities. Keep the CoreGame UI trigger and HUD visibility integration at the boundary. Resolve the final camera namespace during synthesis only if there is a concrete benefit. |
| Capture-site building (14, 19) | The proposed `CaptureSiteBuildSelection` handles world input, selected site, and build submission as well as screen position and cancel focus. Separate presentation from world picking and command handling. Construction rules and authority stay with Battle. |
| Reinforcement and production (05, 13, 19) | The proposed HUD move mixes drag preview and tooltip feedback with facing, placement, deploy input, and reserve authority. Keep rules and command handling with their owners. Review the real responsibilities of `SpawnAreaOverlay` and `ProductionTutorialMarks` before moving them. |
| Control groups and super weapons (11, 12, 19) | A popup dependency alone does not justify moving assignment or construction cancellation to HUD. Leave confirmation and notification rendering in UI. Trace ownership of changing the group or cancelling construction. |
| Minimap, tooltips and notifications (08, 19) | Screen drawing and player-facing copy are presentation. Check model ownership, tooltip stat and matchup calculations, notification timing, fog checks, and player-name consumers individually before moving them or adding models. |
| Working UI | Existing panels and widgets can remain where they are. For each proposed change, state the issue and the benefit, and account for prefab, registration, and test impact. Folder consistency alone does not justify moving mixed behavior. |

**Next review pass:** Rewrite the remaining questions and check the flagged proposals against live callers. Keep the undecided items and all unanswered modules open. The user has approved these decisions for synthesis, with implementation approval still pending.

## Fixed rules and verified corrections (2026-12-02, after batch 5)

### New fixed rule: CPU optimization stays (user)

- Unity Jobs, Burst and native unmanaged data must remain. No proposal may replace a job, a Burst-compiled path, a native container, a struct-of-arrays layout or a batch with managed objects, interfaces, events or per-entity calls.
- A move or rename of such code is allowed only when the data layout, scheduling and call frequency stay identical. Type and namespace moves of Burst types need a check of function-pointer and `[BurstCompile]` discovery after the move.
- Production files with job / Burst / native code (grep, 2026-12-02): `Services/ShipNavigation` 21, `Components/Weapon` 8, `Components/ViewComponents` 7, `Entities/FogOfWar` 6, `Services/Radar` 3, `Services/Audio` 3, `Components/Squadron` 2, `Components/Ship` 1, `Entities/SpawnArea` 1, `Utils/Collections` 1.
- Any module proposal that adds an interface, observer or facade on a path read by these files is suspended until the hot-path inventory is done (follow-up pass).

### Cross-check claims verified by main agent (source read)

- **`IModel` must stay.** `Controller<TModel> : Controller where TModel : IModel` (`BaseSystem/Controllers.cs:8`). `Controller<TModel>` is kept, so `IModel` comes off the delete list (or the constraint is migrated in the same change).
- **Mirror message ids come from the full type name.** `typeof(T).FullName.GetStableHashCode16()` (`Plugins/Mirror/Core/NetworkMessages.cs:27`). Moving or renaming a `*Message` type changes its wire id → builds on each side of the move cannot talk. Message namespace moves need a protocol version bump in the same release, or the types keep their names and namespaces. This was "not verified" in plan 17.
- **UI prefabs load by C# type name.** `UiService.CreateUi<TUi>()` calls `LoadComponent<TUi>(typeof(TUi).Name)` (`BaseSystem/Ui/UiService.cs:24`). Renaming any `XUi` class (e.g. `FactionUi → ProductionUi`) also needs the Addressables address and any preload list changed in the same step.
- **Save version:** `CURRENT_VERSION = 5`, `IsCompatible` accepts 5 and 4 (`BattleSaveHeader.cs:12,30`). A bump to 6 must add 5 to the accepted set. Plan 18's "migrate before validate" must keep today's behaviour: a rejected save keeps its original data.
- **`todo:review` markers: 19 lines** in `Assets/Scripts` (phase 5 text said 1). Several are already answered inside module notes 01, 02, 19.
- **Dependency test timing:** it must exist before wave 1 (with the exception list), not in phase 8. A `using` scan misses fully qualified names → the test must inspect referenced types, not `using` lines.

### Behaviour changes hidden inside "cleanup" proposals (do not bundle with moves)

- Ship stall-bearing: the three copies are not identical (increment order, retry cap) → unifying changes approach behaviour (plan 05).
- Audio cooldowns moved into the service: real time vs game time differs at Fast speed (plan 21).
- `EstimateLoss`: moving it is safe; sharing one formula with `HealthModel.ApplyDamage` changes target selection (plan 07).
- AI orders through `IUnitOrderService`, AI purchases through the human path, shared unlock rules (plans 12, 13, 16).
- Survival defeat ownership; station death timing (deferred by user); host validation of client commands.
- Rule for synthesis: every wave is either **move/rename only** (no behaviour change, verified by compile + related tests) or **behaviour change** (own plan, own tests). Never both.

### Batch 5 results (plans 18–21 at `status: review`; 21 of 22 done; 22 Tests and Editor still `todo`)

- Plan 18: recommends "feature owns its snapshot, Saves owns the file"; `BattleClock` (21 files) and `StructureKind` (17 files) are gameplay types sitting in the save folder; 5 saved enums have implicit values; 4 telemetry writers run in release; `group_splits.py` reads `_ai_orders.csv` by column position.
- Plan 19: `UiPlacement` fix = per-screen slot property (27 one-line overrides, 0 prefab edits); 8 `UiController` subclasses run with a null cancel router; 26 Battle files name Ui types; all user todos in `Services/BattleNotifications` answered.
- Plan 20: `MainMenuOrchestrator` is the menu entry point; offline/online lobby screens are look-alikes, not duplicates; hint engine (87 files) has no tests; proposes top-level `Tutorial/`.
- Plan 21: 43 play/refuse rules tabled; moving the 4 component rules into `ShipSfxService` is small; `GraphicsSettingsApplier` does no prefs/JSON IO (earlier claim wrong).
- Possible defects reported (code read only): F5/F9 quicksave/quickload not blocked online; ships play no destruction sound; "enemy fleet approaching" quiet period uses real time.
- User notes file `temp refactor notes.md` (vault root) lists extra checks for the code pass: static methods in non-static classes, enum → enum/string conversions, analytics system, audio system, braces on every `if/else`, field/state order.

## Goal

- Restructure, rename and clean the codebase so it is readable, simple and correct by Clean Architecture, with a Unity hybrid where the book does not fit.
- This plan and its 22 module plans are **analysis only**: findings + proposed solutions. No source edits until the user approves the synthesis.
- Guidance: [[Rules/CLEAN_ARCHITECTURE_RULES]] (rule IDs), [[Rules/CLEAN_ARCHITECTURE_AGENT_CHECKLIST]]. Root `AGENTS.md` wins on conflict.

## Phases

1. [x] Place the two docs in `Rules/` as review guidance (2026-12-02, verbatim copy + status callout).
2. [x] First pass: structure, contracts, dependency scan, guidance conflicts (2026-12-02, below).
3. [x] User decided all conflicts C1–C12, the feature-first hierarchy and the dependency test (2026-12-02, `User decisions`).
4. [x] Module reviews: 22 of 22 at `status: review` (2026-12-02). Follow-up notes `Q1`–`Q8` done (questions reworked, HUD audit, CPU hot-path protection, `todo:review` sweep).
5. [ ] User `todo:review` pass: user marks code with `// todo:review` (placement, naming, class scope). Agent collects every marker (`grep -rniE "todo\s*:\s*review" Assets/Scripts`), answers each one, and files it under the owning module plan. 19 marker lines on 2026-12-02; those in scopes 01, 02, 19 are answered in their notes; the rest need one sweep. Extra checks requested in vault `temp refactor notes.md`.
5a. [ ] Dependency test with exception list, before wave 1 (checks referenced types, not `using` lines).
6. [ ] Synthesis: main agent reads all module plans + `todo:review` answers together → one target structure, rename map, ordered refactor waves, cross-module contract list.
7. [ ] User approves the synthesis → execution plans (separate notes, per wave).
8. [ ] After the refactor: write project-specific rules and limits into `AGENTS.md` (kept rules from the two docs + hybrid exceptions); update [[Architecture/PROJECT_ORGANIZATION]]; add an automated dependency test.

## First-pass facts (2026-12-02)

- Scope: `Assets/Scripts` without `Tests`, `Editor` → 2,126 files, 2,273 types. Layers: `Services` 988, `Entities` 818, `Components` 279, `BaseSystem` 29, `Utils` 12. Tests 482 files / 92 k lines; Editor 197.
- Method: name-based type reference scan (`arch_scan.py`, session scratchpad). Common nested names (`Kind`, `Hull`, `Target`, `Request`, `Bounds`) inflate some edges → verify with Serena before acting.
- No `.asmdef` for production code → one assembly, nothing enforces a boundary (C11).
- 119 of 133 folders sit in one dependency cycle; 320 folder pairs depend on each other both ways (C4).
- Layer references: `Services → Entities` 2,876; `Entities → Services` 971; `Entities → Components` 447; `Components → Entities` 287; `Components → Services` 185; `BaseSystem → Entities` 38.
- 163 files ≥ 200 lines, 47 > 400. Largest: `EnemyStrategicContextBuilder` 4,029; `EnemyProductionStrategy` 1,956; `EnemyTaskForceExecutor` 1,542; `WeaponComponent` 1,373; `EnemySquadronCommander` 1,355; `EnemyFactionController` 1,149; `OnlineMatchService` 1,024; `Squadron` 925.
- 454 interfaces. Suffix census: `Service` 72, `Data` 69, `Model` 58, `View` 57, `Ui` 49, `Facade` 45, `UiController` 40, `Presenter` 21, `Controller` 11, `System` 3, `Orchestrator` 2, `Manager` 1.

### Already good

- Models are pure: 58 of 62 model files have no `UnityEngine` (exceptions: `RadarModel`, `MapModel`, `HullTarget`, `IHardPointModel`).
- Mirror stays in `Services/Networking` (1 leak: `Entities/ShipUi/ShipDestroyFlow.cs`). Networking and Enemy AI are near-leaf modules.
- `GetComponent*` in 2 files; 2 static mutable holders; no `is Ship` type switches; `ShipType`/`FactionType` special cases in 6 files.
- Test categories already follow features (vertical slices).

### Findings

- **F1 Layers do not layer.** `Components / Entities / Services` is a type-first split with references in every direction. It cannot express the Dependency Rule (D1, P9, X9).
- **F2 `Entities/` is not entities.** 818 files: 48 `*Ui`, 39 `*UiController`, `MainMenu` (94), installers, factories, MonoBehaviour unit classes, plus the real models. `Ship : EntityView : MonoBehaviour` is a Unity adapter, not a book entity (E1, X3).
- **F3 Base layer points up.** `BaseSystem/Ui/UiPlacement` names 30+ concrete UIs; `BaseSystem/IGameCommand` names `BattleSave`, `BattleDefinition`; `UiCancelRouter` names `Services/Input` (C5, D1).
- **F4 Composition root is also the most depended-on folder.** `Services/VContainer` Ca = 98 because lifecycle interfaces (`IInitializable`, `ITickable`, `LifecycleOrders`) live there. `using VContainer` in 149 files outside it; `builder.Register` 642 lines outside vs 488 inside (X5).
- **F5 `Entities/BaseEntity` is a hub.** 45 facade interfaces; `EntityBindings` names every concrete component; base `Entity` knows `ISquadron` + hangar (`HandleSquadronLaunched → Guard`); `IEntityLocator` takes `Collider`/`RaycastHit` and calls `GetComponentInParent`; facades expose save DTOs from `Services/Saves` (S4, D5, AGENTS explicit-binding rule).
- **F6 Enemy AI is split in two and oversized.** `Entities/EnemyFaction` (6 k lines) + `Services/Enemy` (18 k); 202 references one way; 5 files > 1,100 lines; `EnemyFactionController` owns spawn logic (user todo).
- **F7 Namespace ≠ folder.** ~150 files in legacy roots `EmpireAtWar.Models`, `.Controllers`, `.Views`, `.Presenters`, `.Ship`, `.Mvc`, `.Commands`; `Entities/MiniMap` uses 4 roots; `EntityMediator.cs` holds `IEntityLocator`.
- **F8 Legacy MVC names.** 57 non-UI `*View`, 21 `*Presenter` (5 outside `Entities`), `Controller<TModel>` base still used (`GameController`, `EnemyFactionController`, `PlayerController`), dead `IFrameworkObject.Id` / `MonoComponent.Id` ("remove this").
- **F9 IO spread.** 39 files touch `File` / `Json` / `PlayerPrefs`: telemetry writers inside `Components/Weapon`, `Services/Enemy`, `Services/Squadron`, `Services/ShipAbilities`; 2 lobby UI controllers (D5, X1).
- **F10 Policy code leans on engine time and math.** 456 of 988 `Services` files and 347 of 818 `Entities` files import `UnityEngine`; 103 non-Mono files read `Time.*` (D7).
- **F11 Tests mirror structure.** 133 of 482 test files use `BindingFlags.NonPublic` (X6, B10).

### Corrections after batch 1 (2026-12-02; plans 01, 02, 03 at `status: review`)

- F4: of 149 `using VContainer` files outside composition, 75 are unused imports (Zenject leftover). Real C2 violations: 24 pure C# files. Registration outside composition: 139 lines in 9 production files (642 included tests).
- F4: the Foundation → Composition edges are only the `EmpireAtWar.Lifecycle` namespace; it moves to `Core` without code changes.
- F5: 64 facade interfaces + 1 facade class (43 in `BaseEntity/EntityFacades`, 21 elsewhere), not 45. None is dead.
- F8: only `GameController` and `EnemyFactionController` derive `Controller<TModel>`. `PlayerController` is an enum; `MatchRules`, `PlayerSlot` do not derive `Controller`.
- `Utils/Math/PlanarGeometry → Bounds` was a name collision (`UnityEngine.Bounds`).
- Static mutable holders: 4 in Foundation alone (all dev-only), not 2 project-wide.
- Tree additions proposed by reviews, not yet approved: `Platform/Diagnostics` (plan 01), `Battle/Players` (plan 03).
- Not done by any batch 1 review: the diagram step (needs the Unity Editor).

### Corrections and cross-module items after batch 2 (2026-12-02; plans 04–08 at `status: review`)

- Refuted name-scan leads: `Hull` (private nested struct in `ShipSpawnClearance`), `Request`, `Corner`, `Target`, "AttackComponent → Weapon 4" (real: 0), "abilities are the top consumer of weapon internals".
- F8: `Time.timeScale` has 4 writers (`SkirmishOrchestrator`, `GameController`, `ClientReplicationReceiver`, `HostLeftBattleExit`), not one owner.
- Impure-model list: drop `HullTarget`, `IHardPointModel` (aim-point contracts, not models).
- Dead code found: `FleetCommandService` (registration removed 2026-11-15), `IPauseMenuRoute`, `ISelectableView`, `MoveTo(Vector2)`, 2 defense-spawn methods, `HealthModel.OnFullyRepaired`, `IHealthComponent.Equal`, arc-tracking motion path (tests only).
- **For synthesis to settle (reviews disagree or cross scopes):**
  - `ShipMoveComponent`: plan 06 wants it in `Battle/Navigation/Movement`; plan 05 keeps it with Ship. Both agree `ShipRoute*`, `ShipRotationKinematics`, `ShipAvoidancePlanner` → Navigation.
  - `GameData`: plan 04 replaces it with a plain `BattleSession`; plan 02 keeps the ScriptableObject copy.
  - `GameMode` switches: plan 02 allows only `BattleModes`; plan 04 adds capability flags on `BattleDefinition`.
  - `IEntity.HealthModel`: plan 03 `IEntityStatus` base (no caller change) vs plan 08 retype (~35 files; the only way to remove Shared → Health).
  - `CombatModifiers`: plan 03 puts it in Combat; plan 07 notes 12 features read it → Shared `UnitModifiers`?
  - `TargetSelectionCapture`, `AttackSequenceDiagnostics`: plan 01 → Diagnostics; plan 07 → stay in Combat (Burst slot table).
  - Combat ↔ Health two-way dependency: plan 07 proposes Combat → Health, Health may name only `Combat/Data` and `Combat/Modifiers`.
  - Non-UI `*View` / `*Presenter` names: plan 07 proposes `<Effect>Vfx`; plan 08 proposes overlays → `Ui/Hud` as `*Ui` + `*UiController`.
- Outside review scope, reported by plan 08: [[Review/Refactoring/Hardpoint_Health_From_Hull_Plan]] is out of date (note says `R = 1.15`, flat structure health; code uses 1.35 since 2026-11-13, structures opt in at 2.0 since 2026-11-30). Not edited here.
- Test gaps reported: point-defense 360° has no test (plan 07); "every weapon targetable" test covers 3 ships (plan 08). Both from grep only.
- Structural changes to `ShipNavigationService`, spacing, `FormationModel` wait for [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]] steps 4a-2, 4b, 4c.
- No batch 2 review produced a diagram; most reference counts are text matches, not Serena.

### Corrections and cross-module items after batch 3 (2026-12-02; plans 09, 10, 11, 13, 15 at `status: review`; 13 of 22 done)

- Refuted name-scan leads: `SquadronTargetIndex.Target`, fog-job `Target` (a `NativeArray` field), Tutorial `Kind`. Out of date: `RootModel` inject properties (removed 2026-11-06), observer interfaces inside `*Data.cs`.
- `HangarMaxActive`: `-1` = no cap, `0` = never launches (main agent's brief for plan 09 said "0 = no cap" — wrong; the note follows the code).
- `FogOfWarSystem` is 225 lines, not 193.
- **Possible defects found by reviews (outside refactor scope; not fixed, not reproduced unless stated):**
  - `CheatPresenter.cs:19` `SUPER_WEAPON_COOLDOWN_DISABLED_BY_DEFAULT = true`, applied at battle start (`:79`); `EconomyModule.cs:52–58` registers cheat services, presenter and view with no build guard (both confirmed by main agent source read). Release hotkey and online-host cheating: agent claim, not verified.
  - Unlock level is checked only in `FactionUiController`; `FactionService.TryPurchaseUnit` does not check `AvailableLevel` (plan 13, code read only).
  - `SpaceStation` death differs from platform/mine: no Dead layer, death event after release (plan 10).
  - `RadarScanService.ApplyPendingTargets`: one throwing entry stops every radar for the match (plan 15).
  - Launch-capacity rule in 6 places with 3 readings; `SquadronPool` ignores the cap (plan 09).
  - `AutoPowerTelemetry` writes CSV in release (plan 11; file has `UNITY_EDITOR` guards, extent not traced).
  - Assault ability may issue orders on online clients (plan 11, likely).
- **Cross-module patterns confirmed by 2+ reviews:**
  - Human and AI implement the same economy rules separately: 12 rules (plan 13 R1–R12); refund-on-base-loss exists 3 times.
  - Radar → weapon base-target rule copied in 4 entities → one `AddBaseTarget` (plans 07, 09, 10).
  - `DefendPlatform` + `MiningFacility` are true duplicates (25 of ~30 commits shared); `SpaceStation` is not (plan 10).
  - Feature HUD panels → `Ui/Hud/<Feature>` (plans 08, 09, 10, 11, 13 all recommend it).
  - `Battle` naming `EnemyAi`: `HostedFactionLevel`, `AutoPowerCombatSnapshot` (force rating types), `EconomyService`, `FactionDefinition` (`FleetJobsData`), `IShipSpawnPoints`, ship order telemetry.
  - `FleetCommandService` being dead explains: 6 of 9 constants in `CombatModifiers`, `VisionMultiplier` always 1, ship vision re-registration.
- **For synthesis to settle (new):** guard-carrier rule in `HangarComponent.Launch` (plan 09) vs carrier mediators (plan 03); `RadarContact` → Navigation `ObstacleContact` (plan 15) vs keep (plan 06); `IsPlayerBase()` Shared (plan 10) vs SpaceStation (plan 03); `HostedFactionLevel` EnemyAi (plan 10) vs composition (plan 02); `IShipAbilityFacade` split names (plans 03, 11).
- **Refactor risks recorded:** ability catalog asset stores settings classes with namespace → `[MovedFrom]` needed on 24 classes (plan 11); saves and network store enum ints → definition assets need a stable persisted id (plan 13).
- Stale notes reported, fixed in W9 (2026-12-04): [[TODOs/Refactoring/Faction_Scalability]] (`ShipType` has 81 values, not 21; Resolute aura sits in dead code).
- Economy refactor waves are tied to Faction_Scalability phases (plan 13: A, B now; C with phase 2; D with phase 3).
- No diagrams; counts mostly whole-word grep.

### Corrections and cross-module items after batch 4 (2026-12-02; plans 12, 14, 16, 17 at `status: review`; 17 of 22 done)

- F6 / plan 16 lead "Enemy AI is near-leaf" → refuted: ~39 non-AI files name AI types. Networking is the near-plugin: 2 battle files + 1 Mirror leak in UI; 3 battle-owned interfaces remove them (plan 17).
- Impure-model list: drop `MapModel` too (not a `Model`; only `Vector3`). Remaining real case: `RadarModel` (`ObservableList`).
- Enemy AI decision models are pure and deterministic (71 of 72 files in `Entities/EnemyFaction`).
- **Authority path (plans 12, 16, 17, 11, 13 together):** humans (local, host, client) share `IPlayerCommandSink` → `AuthorityCommandSink` → `IUnitOrderService`. Bypasses: AI squadron/wing orders (facades direct), AI abilities, AI super weapons, AI purchases, AI markers, cheats, save restore, abilities that issue orders. The synthesis must decide which bypasses are intended.
- **Possible defects (not fixed; code read only unless stated):**
  - `EnemyAiScheduler.cs:236–244`: a throwing work unit never advances `DueTime` → all AI stalls (pattern confirmed by main agent).
  - Same replay pattern: `HostTickReplicator.Advance:50–58`, `HostUnitOrderSender.Flush:84–96` (+ the 3 known senders).
  - Host does not validate client commands: hostile target, hardpoint id range, NaN order points, unknown action byte, site command with sites off, empty waypoint order, unlock level / tier, rate limit (plans 12, 17, 13).
  - `EnemyUnitCommander.cs:597–606` drops 7 snapshot fields.
  - Client-only "mining destroyed" announcement (`CaptureSitesSystem.cs:201–205`); cinematic camera follows a fog-hidden target; AI reads through fog in several places.
  - Dead per-frame work: site/zone status canvases off since 2026-11-01 still format text and raycast (plan 14).
- **Refactor safety rules recorded:** enums go on the wire and into JSON as ints; all local builds report version `0.1.0`, so the protocol check cannot catch dev-build mismatches (plan 17 has a 6-point rule). `UnitActionId` has implicit values and is sent as a byte → give explicit values before moving it (plan 12).
- **For synthesis to settle (new):** `OwnedCircle*` Vision (plan 14) vs Map/Areas (plan 06); `PlayerDisplayNames` Battle/Players (plan 17) vs `Ui/Hud` (plan 03); `IBattleMarkerLayer` HUD (plan 09) vs Selection-owned picking interface (plan 12); network diagnostics stay under `Platform/Networking/Diagnostics` (plan 17) vs `Platform/Diagnostics` (plan 01); ship order telemetry owner (plans 01, 05, 16); player-control classes `Battle/Orders` vs `Ui/Hud` (plan 12); replicated state classes into feature folders (plan 17).
- **Existing names using rejected words:** `ControlGroupAssignmentFlow`, `CinematicShotSequencer`, `ShipDestroyFlow`, `SceneActivationFlow`, `BattleStartupSequence`, `SimulationDirector`, `SurvivalWaveDirector` → renames in synthesis.
- Stale vault notes reported, fixed in W9 (2026-12-04): [[Architecture/Multiplayer_Reconnect]] (protocol 1 vs code 4), [[Architecture/Enemy_AI_Objectives]] (fog rule vs code), [[Architecture/Map_Archetypes]] / [[Architecture/Map_Generation]] (`PlanetView` → `PlanetComponent`).
- No diagrams; no agent used Serena in this batch; no `todo` comments found in these scopes.

## Conflicts: the two docs vs existing guidance

| # | Clean Architecture docs | Existing guidance / code | Proposed hybrid |
|---|---|---|---|
| C1 | E1, X3: an entity is pure, never derives from an engine class | `AGENTS.md`: "Entity" = `Ship`, `Squadron` (`MonoBehaviour` mediators) + MonoBehaviour components | Keep the Unity shape. Rename the concept: unit classes are **adapters**; `XModel` + rules are the domain. Stop calling the folder `Entities`. |
| C2 | X5, checklist 8: DI container only in Main | `[Inject] Construct` on every component; installers in `Entities/*`; lifecycle interfaces in `Services/VContainer` | Allow `[Inject]` on MonoBehaviours only. Move lifecycle interfaces to a foundation module. Pure C# never imports `VContainer`. |
| C3 | P9, X9: structure shows features; layout must block bad dependencies | [[Architecture/PROJECT_ORGANIZATION]]: type-first `Components / Entities / Services`; it also says Components = MVP View, Services = MVP Presenter, which `AGENTS.md` forbids | Feature-first under `Scripts/`, rings inside a feature. Rewrite the organization note. |
| C4 | D3, E6: only plain data crosses a boundary, never entities | `AGENTS.md` Entity Communication: `IEntity` + facades passed everywhere; facades return models and concrete `CombatModifiers` | Keep `IEntity` + facades inside the battle simulation. Plain data only at outer boundaries: save, network, UI, analytics. |
| C5 | D8: presenter builds a view model; the view only copies | `AGENTS.md` MVP: the view subscribes to the model observer | Keep observers for live HUD values. No rules or formatting decisions in views. |
| C6 | S5: depend on abstractions only for volatile code; B8: no boundary without need | `AGENTS.md`: always depend on interfaces; 454 interfaces, many one-implementation pairs | Interface only at a module boundary or with 2+ implementations. Inside a module, concrete classes are fine. |
| C7 | X6, B10: test through a stable API, not private structure | [[Rules/RUNTIME_STATE_SAFETY]] tells tests to corrupt state by reflection; 133 files do | Reflection allowed only for state-corruption safety tests. New tests use the module's public API. |
| C8 | S1: one **actor** per module, not "one thing" | `AGENTS.md`: "one reason to change per class" + 200-line check | Reword to actors (player input, AI, network, save, UI, designer data). Keep the 200-line check as a smell. |
| C9 | C4, C11: no cycles; compiler enforces | No rule, one assembly, 119-folder cycle | Few assemblies (foundation, domain contracts, features, composition) + a dependency test. Not one asmdef per folder. |
| C10 | D7: rules run without the framework | Services use `Vector3`, `Mathf`, `Time` directly | Accept Unity value types as a deliberate X4 dependency. Ban `MonoBehaviour`, `GameObject`, `Transform`, `Time`, `Physics` in domain and application code; inject time. |
| C11 | Ch 24: a facade is the weakest partial boundary | `AGENTS.md`: facades are the main contract between entities | Keep. Move each facade interface to the module that owns the behaviour; `BaseEntity` keeps only `IEntity`, locator, transform. |
| C12 | A4: do not merge look-alikes | `AGENTS.md` Code Simplicity: one source of truth, fewer types | Merge only code that always changes together. Module plans must name the actor before proposing a merge. |

- No conflict, additive: checklist items 1–3 (name use case + actor), 10 (no type special-casing), 19 (list broken rule IDs in the final response).

## User decisions (2026-12-02) — these override the hybrid column above

- **C1 decided.** Game entities (`Ship`, `SpaceStation`, `Squadron`…) stay `MonoBehaviour` and stay "entities". No "adapter" term. No hard border between Unity and logic.
- **C3 decided: feature-first hierarchy approved** (tree below). No ring folders. MVP folders in [[Architecture/PROJECT_ORGANIZATION]] are deprecated text → remove them from that note.
- **C4 clarified, almost no change.** `IEntity` + facades stay the battle communication. "Plain data" = fields of primitives, enums, ids, Unity value types; no reference to a live object (`IEntity`, model, component); no behaviour. A DTO is plain data made for transfer. Rule applies only where data leaves the battle: save file, network message, telemetry, menu → battle setup. Those carry `long` entity ids. Review task: confirm, list exceptions.
- **C5 decided: do not add UI models.** Investigated (below). Keep "model only when the screen owns state".
- **C8 decided.** Do not only reword. Each module review takes real class groups (one screen, one entity, one service + helpers) and checks SRP and Common Closure: does one change request touch one group, and does one group change for one actor.
- **C9 decided: dependency test, not assemblies.** One EditMode test fails on a forbidden namespace reference; it starts with a list of known exceptions that shrinks per refactor wave. `.asmdef` only for `Core`, later, once it is clean.
- **C2 decided.** `[Inject]` allowed on MonoBehaviours only. Pure C# never imports `VContainer` (constructor injection). Lifecycle interfaces move to `Core`. Registrations stay in installers and `Composition`.
- **C6 decided.** Interface only at a feature boundary or with 2+ implementations. Inside a feature, concrete classes are fine; one-implementation interfaces there are removal candidates.
- **C7 decided.** Reflection in tests only for state-corruption safety tests ([[Rules/RUNTIME_STATE_SAFETY]]). Other tests use the public API; convert when the class is refactored.
- **C12 decided.** Merge only code that always changes together; name the actor before proposing a merge.
- **C10 decided: no new ban.** `Transform` and other Unity types stay allowed in services (passing `Vector3` instead cost more code and capability). Existing rule only: `XModel : Model` stays pure C#.
- **C11 decided + audit.** Facades stay. Plan 03 audits every facade: name, owner, callers, what it returns, whether it should exist.
- All 12 conflicts are decided. Module reviews apply these decisions, not the hybrid column where they differ.
- Still open from older plans: interface + implementation in one file ([[TODOs/Refactoring/Type_File_Split_And_Placement]]); MonoBehaviour `[Inject]` style ([[TODOs/Refactoring/Injection_And_Guard_Conventions]]).

### Decisions after batch 1 (2026-12-02)

- **Facades move from `BaseEntity` to their feature folders** (reverses commit `753b7ddf0`, 2026-11-26). Naming rule `I<Capability>Facade`. Details: [[TODOs/Refactoring/Clean_Architecture_Review/03_Entity_Core - Facade Audit]].
- **Tree additions approved:** `Battle/Players`, `Platform/Diagnostics`.
- **Dead base types: delete** `IFrameworkObject`, `IService`, `IController`, `IComponent`, `IModel`, `IModelObserver`, `Service`, `Controller`, `Controller<TModel>`, all `Id` properties. **Keep** `Model`, `MonoComponent<TModel>`, `IMonoComponent` (real constraint or lifecycle contract) and **keep `Data`** (user: one swap point if the ScriptableObject base changes, e.g. Odin `SerializedScriptableObject`; 49 classes derive from it).
- **`SkirmishScope` → `BattleScope`**, split into per-feature registration classes.
- **Raycast → entity** (user left the choice to the agent): keep one documented `GetComponentInParent` call, moved from `IEntityLocator` into Selection. Why: a serialized collider list means editing every unit prefab for no behaviour gain. `IEntityLocator` loses its `Collider`/`RaycastHit` overloads. Record the exception in `AGENTS.md` in phase 8.
- Module reviews from batch 2 on treat these as fixed.

### Decisions after batch 2 (2026-12-02)

- **`Controller` and `Controller<TModel>` stay for now** (user: the generic base assigns the model in its constructor and keeps that noise out of implementations). This reverses their deletion above; the other dead base types still go.
- **`IGameCommand → IGameFlow` approved.**
- **Naming: `Orchestrator` = entry point.** One per app, one per scene. Keep the word; do not use it for anything else. `Director`, `Flow`, `Sequence` as class-role names are rejected (user) — reviews must not propose them. Synthesis picks names for the mode runners (`SimulationDirector`, `SurvivalWaveDirector`) and startup (`BattleStartupSequence`).
- **Time scale gets one entry point** (a time service or the battle orchestrator). No other class writes `Time.timeScale`. Today: 4 writers.
- **`OutcomeRule`:** user objects to deletion because simulations are used by tests and tools. Check Tests/Editor usage before any proposal (see the answer recorded in plan 04).
- Batch 3 on treat these as fixed.
- Checked 2026-12-02 (main agent, source read):
  - `OutcomeRule` enum: production reads are 4, all `!= / == OutcomeRule.Simulation` (`SkirmishOrchestrator:146,155`, `MatchRules:14,33`); `Skirmish` and `Survival` values are never read. Tests: `ModalRouteInputTests`, `BattleDefinitionTests`. No `Editor/` use. Simulation mode itself (`SimulationMode`, `SimulationOutcomeRule`, simulator tools) does not depend on the enum.
  - `GameData` is not plain data and not config: a `ScriptableObject` with no serialized fields holding runtime session state (`Battle`, `PendingBattleSave`, `PendingLoadError`).
  - Raycast → entity: with the kept `GetComponentInParent` call, `IViewEntity` / `ViewEntity` stay (plan 03's deletion applies only to the collider-list option).
  - Stall-bearing angle formula is written 3 times in `AttackTargetState` (`:375`, `:446`, `:471`); Guard and Hunt share the hold-or-pursue block (`GuardState:136–145`, `HuntState:82–91`).
  - `AudioShipComponent` holds 3 refusal rules of its own: alarm cooldown (`:124`), hardpoint-lost 1 s cooldown (`:148`), local-owner filter for the restore cue (`:110`); shield cue cooldown via `ShipShieldAudioState`.

### UI investigation (C5)

- 38 `BaseUi` views, 41 `UiController` subclasses; 27 controllers implement an `IXPresenter`.
- 24 of 38 views have no model: `XUi` + `XUiController` only. The user's description is correct for the majority.
- 8 views read an existing game model through an observer (economy, faction, reinforcement, health, survival, simulation). These are not UI models.
- 7 screens own a model: `SkirmishModel` 266 lines (lobby slots, `CanStart`), `SettingsModel` 151 (draft vs saved), `TutorialSetupModel` 95, `TooltipModel` 48, `ShipUiModel` 45, `PerformanceOverlayModel` 45, `MarkerRadialModel` 37. All hold real state → justified.
- Naming is mixed, not the structure: class `XUiController`, interface `IXPresenter`. Pick one word in synthesis.
- `UiController` subclasses that are not screens or are misnamed: `CinematicCameraPresenter`, `SuperWeaponPresenter`, `UnitActionsPresenter`, `MarkerInputController`, `TutorialSetupHintsController`.
- Old MVC left: `Controller<TModel>` base used by `GameController`, `EnemyFactionController` only. Old triplet folders: `Entities/UnitActions` (`Ui`/`Controller`/`Model`), `Entities/SuperWeapon` (`Controller`/`Model`/`Ui`), `Entities/CinematicCamera`, `Entities/Cheats`, `Entities/MiniMap` (4 namespace roots).
- 17 non-UI `*Presenter` classes (minimap markers, health/hardpoint overlays, tooltip, hazards, cheats) and 54 `*View` MonoBehaviours (row widgets + spawned effects).
- SRP candidates: `FactionUi` 589 lines (view), `ShipUiController` 460, `SettingsRouteUiController` 453, `SuperWeaponPresenter` 463.

## Target hierarchy (approved 2026-12-02)

- No ring folders, no adapter layer. One folder per feature; files of a feature sit together.
- Sub-folders inside a feature only when it is large: `Data/`, `Ui/`, `States/`.

```
Scripts/
  Core/            BaseSystem + Utils + lifecycle interfaces + Timing
  Battle/
    Entities/      Shared (IEntity, locator, facades base), Ship, Squadron, SpaceStation, DefendPlatform, MiningFacility
    Players/       PlayerId, roster, local player, match session, relations
    Combat/        Weapon, AttackComponent, CombatModifiers, shot effects
    Health/        Health, Repair, UnitExplosion, UnitWreck
    Navigation/    ShipNavigation, Formation, SpawnBlocking, StationFacing
    Vision/        FogOfWar, Radar, Vision
    Abilities/     ShipAbilities, SuperWeapons
    Orders/        UnitOrders, PlayerCommands, Selection, ControlGroups, TacticalMarkers
    Economy/       Economy, Faction, Reinforcement, Station production
    Map/           Map, Planet, CaptureSites, ReinforcementZones, Hazards, Environment
    EnemyAi/       EnemyFaction + Services/Enemy
    Flow/          Game, CoreGame, BattleService (modes, victory, startup)
  Ui/
    Base/          BaseUi, UiController, UiService, Tooltip, Popups
    Hud/           CoreGameUi, ShipUi, MiniMap, EndGameUi, notifications, feature HUD panels
    Menu/          MainMenu, Loading, Saves UI, Tutorial UI
  Platform/        Networking, Saves, Settings, Audio, Graphics, Input, Camera, Assets (Repository), Analytics, Diagnostics
  Composition/     VContainer scopes, modules, registrations
  Editor/  Tests/
```

- Example, Health today: `Components/Health` + `Components/Repair` + `Services/Repair` + `Services/UnitExplosion` + `Services/UnitWreck` + `Components/ViewComponents/Health` → `Battle/Health/`.
- One-way rules only: `Core` uses nothing above it; nothing uses `Composition`; `Battle` does not name `Ui`, `Platform/Networking` or `EnemyAi` types except through interfaces it owns.
- Feature HUD placement remains open for individual presentation types. Use the [[#HUD proposal audit (2026-12-02)|HUD audit]] before proposing any move.

## Phase 4 — module plans

Folder: `TODOs/Refactoring/Clean_Architecture_Review/`. Size = production files / lines.

| Plan | Scope | Size |
|---|---|---|
| [[TODOs/Refactoring/Clean_Architecture_Review/01_Foundation]] | BaseSystem, Utils, Timing, small shared services | 69 / 3.9 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/02_Composition]] | VContainer scopes, Factory, SceneService, Repository | 60 / 3.5 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/03_Entity_Core]] | BaseEntity, Units, Players, Player services | 129 / 4.3 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/04_Game_Flow]] | Game, CoreGame, Loading, BattleService | 80 / 3.5 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/05_Ship]] | Ship entity, ship components, spawning | 83 / 8.9 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/06_Navigation]] | ShipNavigation, formation, spawn blocking | 55 / 5.6 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/07_Combat]] | Attack, Weapon, CombatModifiers, ViewComponents | 113 / 10.9 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/08_Health]] | Health, Repair, Explosion, Wreck | 63 / 4.3 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/09_Squadrons]] | Squadron, Hangar | 74 / 6.4 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/10_Structures]] | SpaceStation, DefendPlatform, MiningFacility | 58 / 2.4 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/11_Abilities]] | ShipAbilities, SuperWeapons, Cheats | 123 / 7.2 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/12_Orders_Input_Selection]] | UnitOrders, PlayerCommands, Input, Selection, Camera, markers | 155 / 13.1 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/13_Economy_Factions]] | Economy, Faction, Reinforcement, Heroes | 97 / 6.8 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/14_Map_Capture]] | Map, Planet, CaptureSites, ReinforcementZones, Hazards | 140 / 9.9 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/15_Vision]] | FogOfWar, Radar, Vision | 33 / 2.0 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/16_Enemy_AI]] | EnemyFaction, Services/Enemy | 145 / 26.3 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/17_Networking]] | Services/Networking | 149 / 8.2 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/18_Persistence]] | Saves, Settings | 83 / 4.7 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/19_Battle_UI]] | BaseSystem/Ui, HUD, MiniMap, Tooltip, Popups | 172 / 10.2 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/20_Menu_Tutorial]] | MainMenu, TutorialUi, Services/Tutorial | 194 / 11.8 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/21_Audio_Graphics]] | Audio, Graphics | 51 / 3.2 k |
| [[TODOs/Refactoring/Clean_Architecture_Review/22_Tests_Editor]] | Tests, Editor tooling | 679 files |

- Suggested order: 01 → 03 → 02 first (everything depends on them), then the rest in parallel. 16 needs two agents (split by `Entities/EnemyFaction` and `Services/Enemy`).

## Phase 4 — review procedure (every module plan)

1. Read this plan, both `Rules/CLEAN_ARCHITECTURE_*` notes, `AGENTS.md` architecture sections.
2. Inventory the scope: every type → actor, ring (domain / application / presentation / infrastructure / composition), public or internal.
3. List the module's contracts: what it exposes, what it consumes. Follow each contract into the other module's code and check both sides. Use Serena for references; do not trust the name scan.
4. Record findings with rule IDs: wrong-direction dependency, cycle, framework leak, IO leak, fat interface, one-implementation interface, wrong name, wrong folder or namespace, oversized class, dead code, duplicated rule.
5. SRP + Common Closure check on real class groups (user decision C8): pick each screen, entity or service with its helper classes; list the last few kinds of change it had or will have; record whether one change stays inside the group and whether the group serves one actor.
6. Propose: target folder + namespace, rename map (`Old → New`), splits and merges (name the actor), interfaces to move / add / delete, tests affected.
7. Write results into the module plan under `Inventory`, `Contracts`, `Findings`, `Proposal`, `Risks`, `Open questions`. For each decision, give the issue, current behavior and evidence, options with pros and cons, and the precise decision needed. Record source investigations with the reviewer. Follow the vault writing rules. This is analysis only.
8. Diagram when 3+ types change: `unity command diagram_generate` (see `AGENTS.md` Diagrams).
9. Set the module plan `status: review` when complete; leave it in this folder for the synthesis.

## User `// todo` notes found (to answer in phase 5)

- `BaseSystem/Patterns/Visitor/IVisitor.cs:3` — `todo:review` do we need that GoF pattern → plan 01.
- `Entities/EnemyFaction/Controllers/EnemyFactionController.cs:39` — why spawn logic here → plan 16.
- `Entities/Faction/Model/ShipType.cs:3` — not scalable → plan 13, [[TODOs/Refactoring/Faction_Scalability]].
- `Services/Settings/ISettingsService.cs:8,17,18` — async save; share behaviour not data → plan 18.
- `Services/VContainer/Lifecycle/LifecycleOrders.cs:3` — order control is bad → plan 02.
- `Entities/BaseEntity/EntityFacades/IHealthFacade.cs:8` — add `HasCommand<T>` → plan 03.

## Files

- Scan scripts (temporary, session scratchpad): `arch_scan.py`, `groups.py`. Re-create from this note's method if needed.
- Related: [[TODOs/Refactoring/Project_Organization_Followup]], [[TODOs/Refactoring/Type_File_Split_And_Placement]], [[TODOs/Refactoring/Injection_And_Guard_Conventions]], [[TODOs/Refactoring/Faction_Scalability]], [[Architecture/VCONTAINER_LIFECYCLE]].
