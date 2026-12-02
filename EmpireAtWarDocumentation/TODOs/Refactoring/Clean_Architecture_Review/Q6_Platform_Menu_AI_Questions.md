---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - follow-up
---
# Q6 — Open questions of modules 16–21, rewritten

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Scope: unanswered questions of [[TODOs/Refactoring/Clean_Architecture_Review/16_Enemy_AI]] (structure only), [[TODOs/Refactoring/Clean_Architecture_Review/17_Networking]], [[TODOs/Refactoring/Clean_Architecture_Review/18_Persistence]], [[TODOs/Refactoring/Clean_Architecture_Review/19_Battle_UI]] (not HUD moves), [[TODOs/Refactoring/Clean_Architecture_Review/20_Menu_Tutorial]], [[TODOs/Refactoring/Clean_Architecture_Review/21_Audio_Graphics]]. Analysis only; source read 2026-12-02; no tests, no Play Mode.

- Collected: 54 question entries → 46 unique after merging duplicates.
- Settled by earlier decisions: 4. Handed to parallel follow-ups (Q4 AI authority/economy, Q5 HUD moves): 5.
- Closed by source check: 4. Defaults: 15. Left for the user: **17 questions** (cover 18 items).
- Every option is labelled **move only** or **behaviour change**. Jobs, Burst and native data are untouched by every item here.

## Settled by earlier decisions

| Question | Source note | Decision that settles it |
|---|---|---|
| Keep the 1 Hz network CSV + `NetworkDebugStatsMessage` in release? | 17 Q1 | "Telemetry stays in dev and release for now; logs and telemetry get on/off settings." Add the setting; no build gate. |
| Keep AI CSV, auto-power CSV, tangent snapshots in release? | 18 Q3 | Same decision. Prune + IO-error latch are defaults (shared telemetry sink), not a choice. |
| Keep the AI compact CSV; remove the 5 AI `Debug.Log`? | 16-B Q5 | Same decision: logs stay, behind the log on/off setting (content below). |
| `MainMenuOrchestrator` keeps its name; drop plan 04's `MainMenuFlow`? | 20 Q2 | "`Orchestrator` = entry point, one per scene"; `Flow` rejected. Keep. |
| Removing `ReplicaHealthFacade` / `ClientAttackDataFactory` | 17 (proposal) | "Keep authority in `HealthFacade`; verify client damage before removing anything." Stays a verified-later cleanup. |
| AI buys/lands through the human production path? | 16 Q1, 16-A Q6 | → **Q4** follow-up (AI authority and economy rules). |
| AI wing orders through `IUnitOrderService`? | 16 Q2, 16-B Q4 | → **Q4** ("rework authority one path at a time; start with AI wing orders"). |
| Forward landing: AI-only privilege or rule for both? | 16 Q3, 16-A Q1 | → **Q4**. |
| AI station level in a model shared with the human? | 16 Q8, 16-A Q4 | → **Q4** (shared unlock/upgrade rules). |
| `PlayerDisplayNames`: `Ui/Hud/Shared` or `Battle/Players`? | 19 Q6, 17 | → **Q5** HUD audit ("player-name consumers individually"). |

## Resolved by source check

- **Test fakes for the 5 AI interfaces** (feeds question 9):
  - `IEnemyStructurePlacementService`: 4 fakes in 3 fixtures (`EnemyFactionControllerLifecycleTests:1752,1782`, `EnemyProductionDecisionModelTests:1910`, `EnemyUnitCommanderTests:1145`).
  - `IEnemyForwardSpawnAnchors`: shared `NoForwardSpawnAnchors` (21 uses, all in `EnemyFactionControllerLifecycleTests`) + `FixedForwardAnchors:1492`.
  - `IEnemySquadronCommander`: `NoPatrolSquadronCommander`, 13 uses in `EnemyProductionDecisionModelTests`.
  - `IEnemyRecoveryPolicy`: `RecoveryPolicyStub` (`EnemyStructurePlacementServiceTests:140`). `Tests/Editor/EnemyAi/EnemyRecoveryPolicyStub.cs` has **0 users** (dead helper).
  - `IEnemyStrikeSituation`: `FakeStrikeSituation`, 1 use (`EnemyUnitCommanderTests:4589`).
- **Test fakes for the 7 menu routes:** one `RouteStub` (`MainMenuUiControllerLifecycleTests:419`) implements 6 of 7 (`IPlay`, `ISinglePlayer`, `ISkirmish`, `ISurvival`, `IOnline`, `ITutorial`); ~6 tests use it. `IServerBrowserRoute` has no fake.
- **`JsonUtility` and `[FormerlySerializedAs]`: unconfirmed.** Unity 6 docs (Context7) say `FromJson` "uses the Unity serializer" and describe `FormerlySerializedAs` as an **Editor-only** attribute. Treat it as not honoured in player builds → never rename a saved field; a rename needs a migration that reads the old name.
- **F5/F9 work in online battles — confirmed by code read.** `SkirmishMode.cs:22`, `SurvivalMode.cs:33` register `BattleSaveInput` for every role; `InputLockService.cs:29` enables the `Battle` action map with no online check; `BattleSaveService.GetRefusal:83–89` and `CanLoad:28` check mode and state only; host `OnlineHostGameCommand.cs:25` forwards `LoadBattle` to the offline `GameController`. → Possible defects.
- **Ships play no destruction sound — confirmed.** `AudioShipComponent.Release:159` calls `ReleaseShip(_ship)` with no explosion; `Ship.cs:241` plays VFX only; `Services/UnitExplosion` has no audio; no explosion/destruction prefab holds an `AudioSource`. Squadrons do (`Squadron.cs:909–910`). → Possible defects.
- **`EntityAdded`/`EntityRemoved` fire on pooled respawn — yes.** `Entity.cs:56–60` subscribes pool events; `HandleRespawned:78` → `AddEntity` → `EntityAdded` (`EntityMediator.cs:39–43`); despawn → `EntityRemoved`. Same object, same `Id` (`Entity.cs:31`, get-only). Plan 19's battle-wide minimap marks can rely on it.
- **`IHealthTooltipObserver` is not reachable from `IEntity`.** Implemented by `HealthComponent` and `SquadronHealthComponent`; only injected into entity scopes (5 tooltip facades, `ShipAutoPowerFacade`). `IEntity.HealthModel` and `IHealthFacade` expose no shield-recovery members. `ShipUi.cs:93` reaches it by a cast. → Question 11 needs one more facade.
- **`Tools/BattleAudit` CSV readers** (plan 18 table confirmed): `group_splits.py:17` reads `_ai_orders.csv` **by position** (`KIND, PLAYER, ENTITY, X, Z, REASON, SHIP_TYPE = 2,3,4,10,11,26,29`); `battle_audit.py combat-facing` and `squadron_summary.py` read by column name; `battle_attribution.py`/`battle_history.py` read hitch and fps CSVs. No script reads `_ai.csv`, `_autopower.csv`, `_map.csv`, `_net*.csv`. No script names a C# class.
- **Radar scan on clients** (feeds question 6): its results reach the ship alarm SFX (`Ship.HandleEnemyAdded` → `AudioShipComponent.HandleEnemyDetected:122–127`), the selected unit's alarm voice, and the squadron alarm voice. Weapons ignore it (`WeaponComponent.cs:329`). Vision uses only the radar **range number** (`ShipMoveComponent.cs:272`). Other readers (`ShipOrderRunner:553`, `ShipCombatObserverFacade`, AI, `FieldRepairService`) run on the host or skip replicas (likely; client run not traced).
- **The 5 AI `Debug.Log` lines:** `EnemyProductionStrategy.cs:543` (every AI purchase: category, unit, cost, money), `:1311` (every scout purchase), `EnemySuperWeaponController.cs:153` (super weapon bought), `:186` (super weapon fired), `EnemyUnitCommander.cs:747` (fleet group decision changed: state, committed ships, advantage). Per AI player; frequency not measured.
- **`*ReplicatedState` are plain classes, not Mirror messages.** One `ReplicatedStateMessage { string Key; string Json; }` carries them (`Messages/ReplicatedStateMessage.cs:6–10`); each state writes `JsonUtility` JSON of its own `Snapshot` (`CaptureSitesReplicatedState.cs:26–31`). JSON holds field names, never type names → moving the classes changes nothing on the wire if `Key` strings and field names stay.
- **Mirror message ids:** 26 battle messages in `EmpireAtWar.Services.Networking.Messages`, 10 lobby messages (incl. `LobbyHelloMessage`) in `…Networking.Online.Messages`. Id = hash of full type name (`NetworkMessages.cs:27`). An unknown id → warning + disconnect (`NetworkServer.cs:880–883`). A build with moved namespaces fails at the **hello** message, before `OnHello` can report a version mismatch.
- **`EnemyEconomyDebugView` is not dead:** created only in Editor/development builds, disabled, enabled by hand in the hierarchy (`EconomyModule.cs:80–86`). 16-B Q6 → default below.
- **`BattleClock` vs `Time.time`:** `BattleClock` advances by scaled delta only while `BattleState.Running` (`BattleClock.cs:31–36`) and is restored from saves; `Time.time` also runs during startup and after battle end. AI production already reads the static `BattleClock.CurrentElapsed` (18 reads); fleet code reads `Time.time` (`EnemyStrategicContextBuilder.cs:3730`).
- **Host validation gaps** (17 Q5) are defects, not structure → table below.

## Defaults I will apply unless you object

- **One AI clock:** extend your "BattleClock for AI marker timing" decision to every AI timer, as its own behaviour-change wave. Visible effect: AI timers stop during startup and after battle end. (16 Q6, 16-B Q9)
- **AI folder by concern** (fleet, zones, production, wings, structures, team, intel), one namespace. Both AI halves agree; stage folders split every change over 3 folders. Move only. (16-A Q3 layout, 16-B Q8)
- **`MatchupRules` scoring stays with the matchup data;** only the rating types move to `Battle/Combat/Rating`. Tooltips read `MatchupRules` too. Move only. (16-A Q5)
- **`EnemyEconomyDebugView` stays** as a dev overlay; moves with diagnostics. (16-B Q6)
- **Steam stays one concrete class;** no interface for a second store until one exists. (17 Q4)
- **Mirror message types keep their namespaces** during folder waves (file moves only). Namespace change for all 36 at once, in one commit, with `LOBBY_PROTOCOL_VERSION` 4 → 5, two-PC test from that commit. Steam lobby filter then hides old builds; direct-IP joins from old builds disconnect without a clear message. (17 proposal)
- **`*ReplicatedState` move with their feature** in the same wave as question 7; `Key` strings and snapshot field names frozen. Move only. (17 Q2)
- **`BattleSetupSave` location follows question 7** (feature-owned → `Battle/Flow`; otherwise `Platform/Saves`). (18 Q2)
- **Save list:** keep the full-file parse; revisit only after measuring real save sizes. (18 Q4)
- **Save version:** bump `CURRENT_VERSION` only when the file shape cannot identify the old format; widen `IsCompatible`; one saved-JSON fixture per version. Never rename saved fields. (18 Q6)
- **`IHudVisibilityObserver` → `Core`** (one-line interface; `UnitHoverService` and UI both read it). Move only. (19 Q5)
- **Planet display names → planet data** in `Battle/Map`; UI reads them. Move only. (19 Q8)
- **Split `ThreatNotifier`** into structure-attack, unit-loss and enemy-contact notifiers — your todo asks to remove the nested class. Move only. (19 Q9)
- **`SkirmishScreenText`:** move the screen's text rules out of `SkirmishUi` into a static helper the view calls; no model added. Move only. (20 Q5)
- **"Only the selected unit speaks" stays in `AudioDialogShipComponent`** — it picks the speaker, not the mix. (21 Q2)
- **Voice/announcer channel split dropped** — no concrete gain over today. (21 Q5)

## Questions for the user

### 1. AI sees who attacks its station through fog `[gameplay]`

- **Today:**
  - When the AI's own station took damage in the last 5 s, the AI reports every hostile unit now attacking it — live position, hull, shields — into its team intel, even if no one sees it (`EnemyStrategicContextBuilder.cs:3733–3734, 3877–3889`, `DAMAGE_REVEAL_SECONDS = 5` `:243`). Allied AIs get it through team intel.
  - Every player (human or AI) already sees a shooter for a short time after each shot at them (`WeaponComponent.cs:320–325`; same for Ion Shot, Lucky Shot, sustained beams).
  - So the AI's extra knowledge: attackers whose firing reveal ran out or who are ordered onto the station but have not fired yet. Cloaked units are excluded.
  - Vault rule [[Architecture/Enemy_AI_Objectives]] says hidden attackers give no position. Commit `136268bb2` (2026-11-18) added the reveal on purpose.
- **Why it matters:** code and design note disagree; small fairness gap.
- **Options:**
  - A = keep the code, fix the vault note. No behaviour change.
  - B = remove the extra reveal; the AI relies on the firing reveal like the human. Behaviour change: AI base defence reacts later to long-range or pre-ordered attackers; needs an in-game check.
- **Recommendation:** A — the human gets almost the same signal from the firing reveal; the gap is a few seconds.
- **Decision needed:** A or B?

### 2. AI reads capture-site and zone strength and hostile mine income through fog `[gameplay]`

- **Today:**
  - AI reads friendly/hostile strength numbers at every site and zone (`EnemySiteObjectives.cs:72,149`, `TeamAiPicture.cs:127`) and "hostile units present" (`EnemyDefenseSnapshotBuilder.cs:124,189`, `EnemySiteConstructionController.cs:274,286,309`).
  - AI reads the income of every hostile mine, hidden ones included (`EnemyZoneObjectiveCollector.cs:203–238`), and learns when a remembered, unseen mine dies (`EnemySquadronCommander.cs:1228–1230`).
  - The human sees: the site ring always, with capturer/contested colour (`CaptureSite.cs:157–168`, `CaptureSiteComponent.cs:101–104`; whether fog rendering hides the ring is not verified); progress bar and tooltip only on revealed sites; the minimap shows the last-seen owner of unrevealed sites (`CaptureSiteMiniMapPresenter.cs:86–97`); no strength numbers; no enemy income.
- **Why it matters:** the AI knows "how many ships" where the human knows only "someone is there". AI tuning (battle logs) was done with this knowledge.
- **Options:**
  - A = keep; record it as a known AI advantage in [[Architecture/Enemy_AI_Objectives]]. No behaviour change.
  - B = for unseen sites and zones the AI gets only what the ring shows (contested yes/no, capturer); mine income only from last sighting. Behaviour change; AI retuning and in-game check.
  - C = strengths only for visible sites; unseen sites look empty. Behaviour change; largest AI play shift.
- **Recommendation:** A now — B/C change AI play and need a tuning round; decide them with AI work, not the refactor.
- **Decision needed:** A, B or C?

### 3. Ship sound cooldowns: game time or real time `[gameplay]`

- **Today:** 4 cooldowns live in unit code, on `Time.time` (game time, 4× faster at Fast, frozen when paused):
  - alarm: random 45–90 s (`AudioShipComponent.cs:124–126`, `ShipSfxData.asset` `alarmDelay`);
  - hardpoint lost: 1 s (`:148–150`);
  - shields down / shields up: 4 s each (`ShipShieldAudioState.cs:29–31,36–38`).
  - The sound service has its own clock: real seconds while unpaused (`ShipSfxService.cs:289–294`).
- **Why it matters:** your rule "the audio service owns play/refuse decisions" asks to move them into the service; the clock decides how often cues repeat at Fast.

| Cue | Today at Fast (real s) | Real-time clock at Fast (real s) | Paused |
|---|---|---|---|
| Alarm | 11–22 | 45–90 | no cue either way (service refuses starts) |
| Hardpoint lost | 0.25 | 1 | same |
| Shields down/up | 1 | 4 | same |

- **Options:**
  - A = keep the cooldowns in the unit component. No change.
  - B = move them into `ShipSfxService`, keep game time (`Time.time` for these 4). Move only; sounds identical.
  - C = move them and use the service's real-time clock. Behaviour change: fewer repeated cues at Fast.
- **Recommendation:** B — follows your service rule with no audible change; C can follow later as a sound-design choice.
- **Decision needed:** A, B or C?

### 4. "Enemy fleet approaching" quiet period: real seconds or battle seconds `[gameplay]`

- **Today:** the same rule exists twice, both on `Time.unscaledTime` (real time, counts while paused):
  - text card: `ThreatNotifier.cs:158,162` (your todo there asks why);
  - voice line: `FactionAnnouncementService.cs:271–275`.
  - Rule: alert when an enemy becomes visible after 20 s with none visible.
- **Why it matters:** at Fast, 20 real s = 80 battle s; pausing counts toward the quiet time. Changing only one copy makes text and voice disagree.
- **Options:**
  - A = keep real time in both.
  - B = battle time (`BattleClock`) in both. Behaviour change: at Fast the alert can repeat after 5 real s; pausing no longer counts.
- **Recommendation:** B, both copies in one change — the rule describes battle events.
- **Decision needed:** A or B?

### 5. Orbital shots and marker pings skip the sound rules `[gameplay]`

- **Today:**
  - Super-weapon orbital shots play on their own `AudioSource` for every shot: no camera distance, fog or budget check (`SuperWeaponFireService.cs:42,205–206`).
  - Tactical marker pings play on their own source for fresh friendly markers (`WorldMarkerController.cs:57,63–64`).
- **Why it matters:** two sounds outside the service; a shot under fog still sounds full volume.
- **Options:**
  - A = keep both as documented exceptions. No change.
  - B = route both through the services. Behaviour change: off-camera/fogged shots get quieter or dropped by the budget; pings follow UI cue rules (one per frame).
  - C = route orbital shots through `IWorldSfxService`; keep the marker ping as UI feedback that always plays. Behaviour change for shots only.
- **Recommendation:** C — shots are world sounds; a ping is like a button click.
- **Decision needed:** A, B or C?

### 6. Radar scanning on online clients `[online]`

- **Today:** `RadarScanService` is registered for every role (`SkirmishServiceRegistrations.cs:99`). On a client its only effects are the alarm SFX and alarm voices (see source check). CPU cost on clients: not measured.
- **Why it matters:** clients scan for 3 sound cues; no real cost known today.
- **Options:**
  - A = keep. No change.
  - B = stop scanning on clients; the host sends a "new contact" event per unit. Behaviour change: new message type (protocol bump), one message per contact per unit.
  - C = stop scanning on clients; play the alarm when a hostile becomes visible in the client's fog. Behaviour change: alarm timing follows fog range, not radar range.
- **Recommendation:** A — no measured cost; revisit if a client profile shows it.
- **Decision needed:** A, B or C?

### 7. Feature owns its save snapshot; Saves owns the file `[saves]`

- **Today:**
  - 17 save data types live in `Services/Saves`; features fill or read them in 3–4 places.
  - Hangar example — adding one field touches `Services/Saves/HangarSave.cs` + `Components/Hangar/HangarComponent.cs` (`Capture`/`Restore`) + often `BattleSaveValidator.cs` and `HangarStockMigration.cs`: 2 folders.
  - Capture-site example — the same capture code exists in `CaptureSitesSaveSource.cs:22,33–60`, `CaptureSitesReplicatedState.cs:26–31` and `AbandonedPlayerTakeover.cs:146–161`.
  - 38 of 68 outside references to `Services/Saves` are 2 gameplay types (`BattleClock`, `StructureKind`) that do not belong there.
- **Why it matters:** a new field or section edits feature, Saves and Networking; 7 of the last 20 Saves commits were design-data migrations in the validator.
- **Options:**
  - A = keep today's layout. No change.
  - B = rule (a): each feature keeps its snapshot type and `Capture()`/`Restore()` beside its code (`HangarSave` beside `HangarComponent`; one `CaptureSitesSystem.Capture()` used by save, network and takeover); `Platform/Saves` keeps the file, header, version, validator, migrations and the adapters that call features. Mostly move only (17 types, ~45 `using` lines); 6 types lose behaviour into feature code (`UnitOrderSave.Apply`, salvo/stun `Restore`, `ResearchSave`, `UnitRequestSave`, `AbilitySlotSave.Id` → migrator).
  - Safeguards kept in B: a rejected save keeps its original data; version 5 still loads version 4; enum ints and field names frozen; one feature per wave with its network state; JSON round-trip tests per feature.
  - After B, the hangar field touches `HangarSave` + `HangarComponent` in one folder (+ migrator only for old files); the capture-site field touches one `Capture()`.
- **Recommendation:** B — removes the 3 capture copies and the gameplay types from Saves; files stay readable because type names are not in the JSON.
- **Decision needed:** A or B?

### 8. Where the tutorial lives `[structure]`

- **Today:** hint engine + guided tutorial in `Services/Tutorial` (87 files, 0 tests), card UI in `Entities/TutorialUi` (13).
  - Tutorial depends on: Battle (selection, orders, economy, capture sites, vision, abilities, entities), 5 HUD observers (`IMiniMapInputObserver`, `ITooltipModelObserver`, `IAutoPowerToggleObserver`, `IBuildQueueCancelObserver`, `IReinforcementPanelObserver`), Settings, its progress file.
  - Depend on tutorial: composition (`BattleModes`, `HintRegistrations`, `HumanPlayerScope`, `ProjectScope`), menu tutorial setup (3 files), settings screen (reset hints), 3 HUD views (`FactionUi`, `ReinforcementUi`, `ShipAbilityBarUi`) + 12 prefabs through `TutorialAnchor`, `UiPlacement`, 2 editor tools.
- **Why it matters:** the approved tree has no slot; in `Battle` it would break "Battle names no Ui"; anchors create a HUD ↔ tutorial loop.
- **Options (all move only; anchors go to `Ui/Base/Anchors` in every option):**
  - A = `Ui/Tutorial/` (engine + card). Rules sit among UI panels.
  - B = top-level `Tutorial/` (`Hints`, `Guided`, `Card`); depends on Battle, Ui, Platform; only composition and menu depend on it.
  - C = split: engine in `Battle/Tutorial`, card in `Ui`. Needs 5 new Battle-owned interfaces for the HUD observers.
- **Recommendation:** B — one owner (tutorial design), one-way dependencies, no new interfaces.
- **Decision needed:** A, B or C?

### 9. Does a test fake count as the second implementation? `[structure]`

- **Today:** the rule "interface only with 2+ implementations or at a feature border" leaves 12 interfaces with one production class plus test fakes: 5 AI (`IEnemyStructurePlacementService` 4 fakes/3 fixtures, `IEnemyForwardSpawnAnchors` 2/1, `IEnemySquadronCommander` 1/1, `IEnemyRecoveryPolicy` 1/1, `IEnemyStrikeSituation` 1/1) and 7 menu routes (one `RouteStub`, 1 fixture; `IServerBrowserRoute` unfaked).
- **Why it matters:** the AI fakes replace heavy services (map, economy) in unit tests; the menu stub only counts `Open()` calls.
- **Options:**
  - A = a fake used by a test counts; all 12 stay (`IServerBrowserRoute` too, as a route handle). No change.
  - B = fakes do not count; delete all 12; tests build real classes. Move only, but heavy test rewrites (AI tests need map + economy setup).
  - C = keep the 5 AI interfaces, delete the 7 route interfaces; parents take concrete route controllers; the menu test builds real controllers. Move only.
- **Recommendation:** A — zero cost, keeps fast AI tests; write the rule as "a production class plus at least one test fake".
- **Decision needed:** A, B or C?

### 10. Who knows each screen's parent slot `[structure]`

- **Today:** `BaseSystem/Ui/UiPlacement.cs:3–33,72–111` maps 37 menu and HUD screen types to 13 slots; the base layer names every screen; 4 of its last 15 commits only added a screen.
- **Why it matters:** each new screen edits the shared base file.
- **Options:**
  - A = keep the central map. No change.
  - B = each screen declares `UiSlot Slot` (27 one-line overrides); `UiPlacement` keeps 13 slot fields. 0 prefab edits; `UiCanvasArchitectureTests` changes. Move only.
  - C = move the map into composition (`UiRegistrations`). 1 file; new screens still edit a central list. Move only.
- **Recommendation:** B — the screen owns its slot; the base stops naming screens.
- **Decision needed:** A, B or C?

### 11. Unit tooltip text built in Battle or in UI `[structure]`

- **Today:** 5 entity tooltip facades in Battle (`ShipTooltipFacade`, `SquadronTooltipFacade`, `SpaceStationTooltipFacade`, `DefendPlatformTooltipFacade`, `MiningFacilityTooltipFacade`) implement UI's `IEntityTooltipFacade` and build UI tooltip content; one caller. Commit `578f1b9ec` (superlaser balance) edited tooltip code. Shield-recovery data reaches them only by injection (source check). Overlaps the Q5 HUD audit tooltip row.
- **Why it matters:** 5 Battle files name UI types.
- **Options:**
  - A = keep. No change.
  - B = delete the 6 types; UI builds tooltips from existing facades (unit type, squadron members, station level, platform type, mine) plus **one new health-tooltip facade** (shield recovery). −6 types, +1 interface, 5 installer lines. Move only (same text).
  - C = Battle keeps a description facade returning plain data (title, rows); UI formats. +2 types. Move only.
- **Recommendation:** B — removes the Battle → UI dependency with net −5 types; confirm with Q5 before doing it.
- **Decision needed:** A, B or C?

### 12. Who decides the first menu screen at launch `[structure]`

- **Today:** `MainMenuOrchestrator.Initialize` opens Main (or Load on a pending load error); `OnlineRouteUiController.Initialize:42–45` also opens Online on its own (launch join, rejoin record, host-left error). 4 `SetAsLastSibling()` calls patch the draw order (`OnlineRouteUiController:69`, `ServerBrowserRouteUiController:55`, both lobbies).
- **Why it matters:** two entry decisions; both can fire at the same launch and the order depends on registration order.
- **Options:**
  - A = keep. No change.
  - B = the orchestrator asks the online route `ShowLaunchStateIfAny()` after its own choice; remove the sibling patches. Behaviour change only when a load error and an online state exist at the same launch.
- **Recommendation:** B — one entry decision, matching the `Orchestrator` naming rule.
- **Decision needed:** A or B?

### 13. Static methods inside non-static classes `[structure]`

- **Today:** ~878 `private static` methods in ~365 production files; 101 files have `public static` methods in non-static classes (many are named constructors like `CaptureSiteSave.Create`). Your todo (`BattleNotificationFeed.cs:174`, `EconomyNotifier.cs:145`) and `temp refactor notes` flag them.
- **Why it matters:** no rule exists; a full ban is a project-wide rewrite.
- **Options:**
  - A = no rule. No change.
  - B = rule: `private static` pure helpers allowed; `public static` only for named constructors (`Create`, `From`, `Parse`); other public static helpers go to a static class. Apply when a file is touched. Move only.
  - C = ban static methods in non-static classes. Move only; ~365+ files.
- **Recommendation:** B — answers the todo without churn; `EconomyNotifier.IsUnit` disappears anyway (type test removed with plan 13).
- **Decision needed:** A, B or C?

### 14. `Enemy*` → `Ai*` prefix `[naming]`

- **Today:** 143 `Enemy*` types in 101 production files; 207 production + 92 test files reference them; 32 test files named `Enemy*`. The same classes drive allied AI.
  - Assets: 6 data assets in `Settings/Data/AI` reference scripts by GUID (safe); 1 Addressables key `EnemyHitAndRunSettings` loaded by `nameof` (`SkirmishScope.cs:160`) → rename key with the class. No `[SerializeReference]` on AI types.
  - Tools/CSV: no script names a class; `_ai.csv` suffix and columns hold no class names.
  - Vault: 172 notes name `Enemy*` types (63 outside `Done/` and this review).
  - Not AI, keep: `EnemyBaseFogLift`, `EnemySeenHintCondition` ("enemy" = hostile).
- **Why it matters:** the name says "enemy" for an allied AI. No bug.
- **Options:**
  - A = keep `Enemy*`; folder `Battle/EnemyAi` as approved; glossary line "Enemy* = AI-controlled player". No change.
  - B = rename all to `Ai*`, folder `Battle/Ai`. Move only; ~300 files, 1 address, vault search noise.
  - C = rename only classes that are split or renamed anyway (question 15). Move only; mixed prefixes for a long time.
- **Recommendation:** A — the cost is high and the gain is a word.
- **Decision needed:** A, B or C?

### 15. AI role words (class suffixes) `[naming]`

- **Today:** AI classes use 15+ role words (`Strategy`, `Executor`, `Assessor`, `Collector`, `Allocator`, `Controller`, `Gate`, `Smoother`…). Notes A and B each propose a vocabulary; they conflict on 3 words:
  - `Service` (A: buys/lands/places) vs `Buyer`/`Finder` (B; B retires `Service`);
  - `Memory` (A) vs `Intel`/`Tracker` (B) for remembered observations;
  - `Latch` (A) vs `Tracker` (B) for timed holds.
  - Merged proposal: `Snapshot`, `Decision`, `Model`, `Rules`, `Latch`, `Memory`, `Tuning`, `Builder`, `Planner`, `Finder`, `Commander`, `Service` (AGENTS term), `Telemetry`. Full old → new map (~40 classes) is in notes A (Proposal 4) and B (Rename map).
- **Why it matters:** names do not tell the stage; each rename costs test and vault churn and must keep telemetry row strings.
- **Options:**
  - A = keep current names. No change.
  - B = merged vocabulary, one rename commit per concern folder (~40 classes). Move only.
  - C = merged vocabulary, applied only to classes created or split by the AI refactor. Move only; old names remain elsewhere.
- **Recommendation:** C — names improve where code changes anyway; no standalone rename wave.
- **Decision needed:** A, B or C? (If B or C: accept the merged word list?)

### 16. Screen class + interface naming pair `[naming]`

- **Today:** 36 `XUiController : UiController` classes; 28 `IXPresenter` interfaces the views call. `AGENTS.md` and [[Rules/UI_CODE_BUILD_GUIDE]] prescribe this pair. 5 `UiController` subclasses are misnamed (`CinematicCameraPresenter`, `SuperWeaponPresenter`, `UnitActionsPresenter`, `MarkerInputController`, `TutorialSetupHintsController`).
- **Why it matters:** your C5 note asked to pick one word; class and interface use different words.
- **Options:**
  - A = keep `XUiController` + `IXPresenter`; rename only the 5 misnamed classes. 5 renames.
  - B = `XPresenter : UiController` + `IXPresenter`. 36 class renames + docs + tests.
  - C = `XUiController` + `IXUiController`. 28 interface renames.
- **Recommendation:** A — documented, smallest change; the interface word describes what the view calls.
- **Decision needed:** A, B or C?

### 17. Suffix for widgets inside a screen prefab `[naming]`

- **Today:** `XUi` = screen (`BaseUi`, prefab key = class name; 38 screens). Widgets: ~27 named `…View`, 10 named `…Ui` (`ShipAbilityBarUi`, `ShipAbilityButtonUi`, `ShipAutoPowerButtonUi`, `ShipDestroyMenuUi`, `ShipSelectionGroupUi`, `ShipStateUi`, `FactionUnitUi`, `HeroIconUi`, `SimulationFleetRowUi`, `SpawnShipUi`) + `EndGameLossRow`. Widgets are not Addressable keys.
- **Why it matters:** `…Ui` widgets look like screens; decides plan 12's `ControlGroupSlotView`.
- **Options:**
  - A = leave names as they are. 0 renames.
  - B = widgets end in `View`: 11 renames (file + class; prefabs keep GUIDs). Move only.
  - C = widgets end in `Ui`: ~27 renames; "Ui" then means screen and widget. Move only.
  - D = widgets end in `Widget`: ~38 renames. Move only.
- **Recommendation:** B — fewest renames that separate screens from widgets; `AGENTS.md` allows `View` for UI.
- **Decision needed:** A, B, C or D?

## Possible defects to triage

Code read only; nothing reproduced. Ordered by player impact.

| # | Defect | Where | How sure |
|---|---|---|---|
| 1 | One throwing AI work unit never advances `DueTime` → every AI worker of every player stalls for the match | `EnemyAiScheduler.cs:236–244` | High (pattern confirmed by main agent) |
| 2 | F5/F9 save and load in online battles; F9 loads an offline battle out of the session | `BattleSaveInput.cs:29–30,58–59`, `BattleSaveService.cs:28,83–89`, `InputLockService.cs:29`, `OnlineHostGameCommand.cs:25` | High (path traced) |
| 3 | Ships play no destruction sound (squadrons do) | `AudioShipComponent.cs:155–160`, `Squadron.cs:909–910` | High (code + prefabs); fix needs your yes |
| 4 | Host does not validate client commands: hostile target, hardpoint id range, NaN points, tier/unlock, rate limit | `AuthorityCommandSink.cs:44–60`, `HumanProductionCommandHandler.cs:35`, `HostCommandReceiver.cs:30` | Medium |
| 5 | A throwing spawn capture replays every frame and stops all replication for the match | `HostTickReplicator.cs:50–58` | Medium |
| 6 | Ambience freezes for the match after one failed transform lookup | `ShipAmbienceService.cs:124–125,153` | Medium |
| 7 | AI `LastSnapshot` drops 7 fields → `IsFightingUnequal` never sees strength ratio or must-spend; CSV prints constants | `EnemyUnitCommander.cs:597–606` | High |
| 8 | Auto-power CSV in release: an `IOException` reaches the auto-power caller; files never pruned | `AutoPowerTelemetry.cs:118–125` | Medium |
| 9 | Human site construction skips the hostile-units and owner checks the AI entry has | `CaptureSitesSystem.cs:331–338` | Medium (UI may block) |
| 10 | Deleting a copied save deletes the original (path from header slot name) | `JsonBattleSaveRepository` `Load`/`Delete` | Medium (needs a manual file copy) |
| 11 | One bad header slot name hides every save of that mode | `SaveBrowserUi.SetLoadSaves` → `BattleSaveSlot.Named` | Medium |
| 12 | Unreadable `hint_progress.json` is overwritten → completed hints return | `JsonHintProgressRepository.Read:57–61` | Medium |
| 13 | AI with a dead base and held reserve counts as defeated; a human does not | `BattleVictoryModel.cs:126–129`, `PlayerRegistry.cs:122–125` | Medium |
| 14 | AI at station level 1 with 0 ships and too little money buys nothing | `EnemyProductionDecisionModel.cs:150–151,182–184` | Low-medium (overrides not traced) |
| 15 | Host cannot kick a disconnected player during the 300 s grace | `OnlineMatchService.cs:502–504` | Medium |
| 16 | Network stats CSVs never pruned; one `IOException` swallowed | `NetworkStatsFiles:178` | High |
| 17 | `ShipDestroyFlow` can leave a handler on static `NetworkClient.OnDisconnectedEvent` | `ShipDestroyFlow.cs:60–61,118–119` | Low |
| 18 | `GraphicsSettingsApplier.Apply` changes the caller's settings (`Saved` differs from disk) | `GraphicsSettingsApplier.cs:95–96` | Medium |
| 19 | Ally-siege platform loses its siege role after one failed search; expected landing failure logged as error | `EnemyFactionController.cs:1113–1116, 831, 1071–1084` | Medium |
| 20 | `LocalUnitOwnedHintCondition` un-latches a met condition | `LocalUnitOwnedHintCondition.Poll:29` | Low |

- Dead test helper (not a defect): `Tests/Editor/EnemyAi/EnemyRecoveryPolicyStub.cs`, 0 users.

## Still unknown

- `JsonUtility` + `[FormerlySerializedAs]` in player builds → one EditMode test deserializing old JSON into a renamed field, plus one player-build check.
- Whether fog rendering hides the capture ring (question 2) → look at a fogged site in a battle, or read the ring renderer's layer against the fog pass.
- Client-side radar consumers at runtime (question 6) → trace `ShipOrderRunner` and states under `IsReplica` on a client.
- Real frequency of the 5 AI log lines → count them in one `Player.log`.
- Whether `SuperWeaponFireService` plays shots on online clients (question 5).
- Real save file sizes and `List` cost (save list default).
- `IReadOnlyList<SurvivalModel>` resolution for the hint lookups (plan 20) → `RealEntityCompositionTests` after the change.
