---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - follow-up
---
# Q4 Authority paths and economy data — reworked questions

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Sources: plans [[TODOs/Refactoring/Clean_Architecture_Review/12_Orders_Input_Selection|12]], [[TODOs/Refactoring/Clean_Architecture_Review/13_Economy_Factions|13]], [[TODOs/Refactoring/Clean_Architecture_Review/16_Enemy_AI|16]], 11, 17, 18. Analysis only: no source edits, no tests, no Play Mode. Line numbers = working tree 2026-12-02. Paths are relative to `Assets/Scripts`.

## Resolved by source check

### R9–R11: human and AI rules are NOT shared today

- **Verdict: the module review is right; the rules differ in 2 of 3 points.** Unlock level (a) differs in code but gives the same result for the AI today, because of (b).
- **(a) Unit unlock level.**
  - UI: `UnlockedLevel = Math.Max(_model.CurrentLevel, _secondStation.IsBuilt ? _secondStation.CurrentLevel : 1)` → `IsUnitAvailable` hides locked cards (`Entities/Faction/Ui/FactionUiController.cs:156–159`, `FactionUi.cs:526`). Super weapon menu uses the same max (`Entities/SuperWeapon/Controller/SuperWeaponPresenter.cs:443–444`).
  - Human authority: no check. `HumanProductionCommandHandler.Purchase` → `UnitRequestKey.ToRequest` → `FactionService.TryPurchaseUnit` (`Services/PlayerCommands/HumanProductionCommandHandler.cs:34–36`, `Services/Faction/FactionService.cs:191–215`). `AvailableLevel` appears nowhere on that path.
  - AI: main level only — ships `EnemyProductionStrategy.cs:771,1962`, `EnemyFactionController.cs:343,405`; super weapons `EnemySuperWeaponController.cs:143`.
  - Same result today: the AI caps its second station below the main level (b), so `max(main, second) == main` for every AI. The formulas only diverge if (b) changes.
- **(b) Second-station upgrade cap.**
  - Human authority: `IsBuilt && Level == CurrentLevel` only (`FactionService.cs:196–197`). UI offers the next level up to `MaxLevel` with no main-level cap (`FactionUi.cs:347–350`, `StationLevelData.cs:35–39`).
  - AI: adds `_secondStation.CurrentLevel < Model.CurrentLevel` (`EnemyFactionController.cs:1034–1036`, strategy `EnemyProductionStrategy.cs:629`).
  - Scenario: main station L2, second station L2. Human can upgrade the second station to L3, L4, L5 and then buy L5 units through (a). AI stops at L2 until the main station reaches L3.
  - Data: every second-station level has `AvailableLevel 1` and the same price as the matching main upgrade (`Settings/Data/Factions/Shared/StationLevelData.asset`).
- **(c) Second station purchase.**
  - Human: data `AvailableLevel 1`, `MaxCount 1` (same asset, `secondStation`). The card shows at main level 1; authority checks only the structure count (`PlayerFactionModel.cs:120–124`).
  - Human rebuild: the count is released when the station dies (`Services/Reinforcement/SecondStationReinforcementPlacement.cs:51–52`), so a lost second station can be bought again.
  - AI: `AdditionalStationsBuilt == 0 && CurrentLevel >= 2` (`EnemyFactionController.cs:126–130`, `EnemyProductionStrategy.cs:589–591`). `AdditionalStationsBuilt` only goes up (`EnemyFactionController.cs:880,972`), so the AI buys one second station per battle, never a replacement.
  - Scenario: at main level 1 the human can buy a second station; the AI waits for level 2. After the second station dies the human can rebuild it; the AI cannot.
- **Authority gap confirmed (code read):** `FactionService.TryPurchaseUnit` accepts a command for a locked unit or super weapon if money, queue and limits allow. Only a client that sends a crafted command reaches it; the offline UI hides locked cards. → Question 6.

### Authority paths that need no decision

- **AI ship orders skip `IPlayerCommandSink` — no effect.** The sink adds 3 things (`Services/PlayerCommands/AuthorityCommandSink.cs:33–86`): id → entity lookup, an owner filter (`entity.Owner == issuer`), and on an online client the forward to the host (`NetworkCommandSink`). The AI already holds live entities of its own, and AI scopes exist only on the host (`Services/Networking/States/AiStationLevelReplicatedState.cs:9,30`). Recommendation: keep.
- **AI focus-fire cap is the same rule, not a different one.** AI wings ask the shared `IFocusFireSlots.HasSlotFor` (`Services/Enemy/EnemySquadronCommander.cs:472–478`, `Services/UnitOrders/FocusFireSlots.cs:55–56`), the same registry and caps (`UnitOrderSettings.cs:40–68`) that `UnitOrderService.SplitFocusFire` uses (`UnitOrderService.cs:136–175`). The code comment states the intent (`EnemySquadronCommander.cs:467–471`).
- **Markers — same rule.** AI `AllyAiMarkerEmitter.Emit` builds a `PlaceMarkerCommand` and calls `TacticalMarkerRegistry.TryPlace` (`Services/TacticalMarkers/AllyAiMarkerEmitter.cs:178`); the human sink calls the same method (`AuthorityCommandSink.cs:88`). All rules (authority, issuer, rate window, max per player) live in `TryPlace` (`TacticalMarkerRegistry.cs:64–101`). The AI adds its own emission interval. Nothing skipped.
- **Ability casts — same rules.** AI `ShipAbilityService.TryActivate` checks slot ready, visible hostile target, target rule and range (`Services/ShipAbilities/ShipAbilityService.cs:311–316,471–478`). The human `Execute` does the same checks and also moves an out-of-range caster into range (`:169–206`). Both raise `Activated`, so network relay is the same (`HostCombatEventSender.cs:49,139–148`). Difference is AI policy (cast only in range), not a skipped rule.
- **Super weapons — same rules, separate code.** AI checks: state `Unavailable`, station alive, queue slot, unlock (main level), money; refund when the charge ends without a station (`EnemySuperWeaponController.cs:87–98,126–136,139–155`). Human: `FactionService.cs:193–212` + completion refund `:145–164`; fire `HumanSuperWeaponCommandHandler.cs:30–35`. The spend difference is cosmetic: `IWallet.TrySpend(UnitRequest)` is a one-line wrapper over `EconomyModel.TrySpend(price)` (`Services/Economy/EconomyService.cs:127–135`). Routing AI super weapons through `IWallet` is a **move only** cleanup.
- **Cheats, save restore, abilities that order units — bypass by design.** `CheatService` edits models and spawns directly (user keeps cheats everywhere). Restore rebuilds state from the file (`Services/Saves/UnitOrderSave.cs:61–87`). Assault, Concentrate Fire and Lucky Shot call `IAttackFacade.Attack` directly — a documented exemption from the focus-fire split (`AssaultAbility.cs:25`, `ConcentrateFireAbility.cs:43,57`, `LuckyShotAbility.cs:71`). Not questions.

### Reserve population caps (preserve both)

- **Human:** no population cap at purchase. `FactionService.TryPurchaseUnit` has no capacity check (`FactionService.cs:191–215`); only the per-type queue limit and 7 pipelines bound it (`PlayerFactionModel.cs:103–143`). Population is checked at deploy: `usesCapacity && !_model.HasRoomFor(request)` (`Services/Reinforcement/ReinforcementService.cs:348,360`; `Entities/Reinforcement/ReinforcementModel.cs:91–102`). Placed units add capacity (`ShipReinforcementPlacement.cs:65`, `SquadronReinforcementPlacement.cs:52`).
- **AI:** paid population ≤ `MaxUnitCapacity × (1 + RESERVE_FLEETS)`, `RESERVE_FLEETS = 1` → 2 × fleet cap, counted at purchase (`Entities/EnemyFaction/Models/EnemyUnitLimitModel.cs:15,42–47,71`; call `EnemyFactionController.cs:999–1000`). Deploy only into live capacity: `DeployedUnitCapacity + capacity ≤ EnemyFieldCapacityRule.GetFieldCapacity(...)`, oldest waiter first (`EnemyFactionController.cs:904–922`).
- Both count only ships and squadrons (`ReinforcementModel.UsesCapacity`, reused by `EnemyUnitLimitModel.cs:81–83`). A refactor must keep both rules and both counting points.

### Economy data

- **`LargeResearchTiles` is live code switched off by one prefab bool.** Flag `useLargeResearchTiles` (`Entities/Faction/Ui/FactionProductionMenus.cs:28–31`) is read at `Initialize` (`:48`) and on each card/buff/popup call (`:71,78,83,118,137`); no setter → **not switchable at runtime**. Only prefab: `Prefabs/Ui/SkirmishGame/CoreGameUi.prefab:7739` (`0`, component with 10 card and 10 status sprites assigned, `:7741–7777`). Callers: `FactionUi.cs:143,278,321`. Static helpers `Place`, `FormatTier`, `CARD_SIZE` used by `FactionUnitUi.cs:93–119` and `ResearchBuffIcon.cs:17–31`. Tests drive both layouts (`Tests/Editor/Economy/FactionUnitAvailabilityTests.cs:41,63,136,197,221`). Added in commit `cffa2cbe1` "wip" (2026-11-28). → Question 7.
- **`FactionDefinition.fleetJobs` is AI-only.** Authored on all 4 faction assets (`Settings/Data/Factions/{Empire,Rebellion,Republic,Separatist}/*Faction.asset`). One runtime reader: AI composition `new EnemyFleetPlanModel(resolver.Resolve<FactionRoster>().Definition.FleetJobs)` (`Services/VContainer/Battle/Modules/EconomyModule.cs:74`). Test `FleetJobsDataTests.cs:57–58` checks each faction's jobs exist and match. `FleetJobsData` already stores its own `faction` (`Services/Enemy/FleetJobsData.cs:19,26`). → Question 8.
- **`EconomyData.StartMoneyAmount` is not used by gameplay.** VContainer picks the `[Inject]` constructor `EconomyModel(IGameModelObserver, EconomyData)` → `gameModel.StartingMoney` = battle definition (`Entities/Economy/Model/EconomyModel.cs:34–37`; registration `EconomyModule.cs:40`). The 1-arg constructor that reads `StartMoneyAmount` (`EconomyModel.cs:29–31`) has **0 callers**, tests included. Remaining readers: Editor balance list `Editor/Balance/BalanceGlobalAdapter.cs:19`, test `EconomyTuningTests.cs:88`. Asset value 15000 (`Settings/Data/Economy/EconomyData.asset:16`) vs skirmish default 12000 → the field misleads anyone tuning it. Recommendation: delete (question 9).
- **The starting-money range is NOT ScriptableObject data today.** It is `const` in the menu model: `MIN_STARTING_MONEY 5000`, `MAX_STARTING_MONEY 30000`, `DEFAULT_STARTING_MONEY 12000` (`Entities/MainMenu/Skirmish/SkirmishModel.cs:17–19`, clamp `:207–212`). Tutorial 1000 (`TutorialPreset.cs:20`); Survival sets none → builder default 1000 (`BattleDefinitionBuilder.cs:16`, `SurvivalPreset.cs`). The user's rule "range is SO data" needs a move. → Question 10.

## Path comparisons

### 1. Squadron attack order (example: attack an enemy frigate with one wing)

| Step | Human | AI |
|---|---|---|
| Input | `PlayerOrderInputHandler` → `PlayerUnitOrders.IssueAttack` → `UnitOrderCommand` (`PlayerUnitOrders.cs:29`) | `EnemySquadronCommander.IssueOrder` (`:480–566`), strike or raid branch (`:501–522`) |
| Authority | `IPlayerCommandSink.Submit` → `AuthorityCommandSink.Submit` (owner filter `:77–86`) | none (host only) |
| Cap | `UnitOrderService.IssueAttack` → `IssueCappedAttack` → `ById` → `SplitFocusFire` (`UnitOrderService.cs:100–175`) | `AttackWithinCap` → `IFocusFireSlots.HasSlotFor` (`EnemySquadronCommander.cs:472–478`) |
| Order | `IAttackFacade.Attack(target, offset, pace)` (`UnitOrderService.cs:311–315`) | `IAttackFacade.Attack(target, zero, null)` (`:476`) |
| No slot | overflow attack-moves to engagement range on its own bearing (`:199–219`) | attack-moves onto the target's position (`:477`) |
| Events | `OrderIssued` (`:697–705`), `AttackIssued` (`:325`) | none |

What differs, for one wing:

- **Same:** cap registry and caps. Formation offset and pace mean nothing to a wing: `Squadron.Attack` ignores the offset (`Entities/Squadron/Squadron.cs:338–340`), `Guard` ignores it (`:546–554`), one receiver gets no pace cluster.
- **Overflow point:** human stops at engagement range; AI flies to the target centre. Visible only when the cap is full.
- **`OrderIssued` listeners** (8): `UnitOrderFeedbackUiController:178`, `HardPointOverlayPresenter:366`, `UnitHighlightService:66`, `GravityWellOrderNotifier:37`, tutorial conditions `MoveIntoFog:28`, `OrderIntoSite:38`, `OrderIssued:25`, `SquadronOrdered:29` — all drop non-local issuers. Order feedback to clients goes only to the issuer (`HostCombatEventSender.cs:111–119`). AI orders would change nothing here.
- **`AttackIssued` → `AttackTargetMessage` to every online client** (`HostCombatEventSender.cs:48,131–137`). The client replays it so fighters swarm the target (`ClientCombatEventReceiver.cs:60–76`, `SquadronReplicaAnchor.cs:7–9`). AI wing attacks never send it. Online-with-AI only (AI ally, Survival attacker, takeover).
- **Attack-move side effect:** `IssueAttackMove` stores the slot layout per owner (`UnitOrderService.cs:409–411,641–648`). AI wings sent there would overwrite the layout of the AI's own ships and break their slot reuse.
- **Cost:** about 4–5 short-lived lists per call (`:107–110,126–128`, `ById :592–597`). The wing pass runs every 3 s per AI (plan 16 pipeline). Small.

### 2. Ship order (example: AI task force attack-move)

| Step | Human | AI |
|---|---|---|
| Entry | input → `UnitOrderCommand` → `AuthorityCommandSink` | `EnemyTaskForceExecutor` → `AiOrderDeduplicator : IUnitOrderService` |
| Adds | id lookup, owner filter, client → host forward | dedupe, 8 s dwell, gravity-well and in-reach holds (`AiOrderDeduplicator.cs:11–42`) |
| Service | `UnitOrderService.IssueAttackMove` | same |

Difference: the AI adds its own order filter; it skips nothing that matters on the host.

### 3. Purchase (example: buy one frigate)

| Rule | Human (`FactionService.TryPurchaseUnit`, `PlayerFactionModel`) | AI (`EnemyFactionController.Purchase`, strategy) |
|---|---|---|
| Money | `IWallet.TrySpend` (`FactionService.cs:204`) | `IWallet.TrySpend` (`EnemyFactionController.cs:1007`) |
| Unlock level | UI only, max(main, second) | strategy only, main level |
| Unique hero/dreadnought | `_reservedUniqueUnits` incl. alive (`PlayerFactionModel.cs:118`, `FactionService.cs:228–237`) | `GetPurchaseLimit` → 1 (`EnemyUnitLimitModel.cs:67–68`) |
| Structure `MaxCount` | `_structureCounts` (`PlayerFactionModel.cs:120–124`) | reserved count (`EnemyUnitLimitModel.cs:108`) |
| Per-type queue limit | `GetQueueLimit` (`PlayerFactionModel.cs:127–143`) | same function (`EnemyFactionController.cs:238`) |
| 7 pipelines | `CanQueueUnit` (`:103–109`) | own build queue with the same constant (plan 13 R4) |
| Population | at deploy only | at purchase, 2 × fleet cap |
| Production gate | `CanProduce`; level needs own host + base (`FactionService.cs:193–195`) | same checks (`EnemyFactionController.cs:240–242`) |
| Second station | count only, from level 1, rebuildable | level ≥ 2, once per battle, needs a placement spot (`:239`) |
| Second-station level | built + level match | + below main level |
| Refund on base loss | `BuildUnit` (`FactionService.cs:145–164`) | `ExecuteBuild` (`EnemyFactionController.cs:1047–1059`) |
| Research tier, level key | not checked (defects 2, 3) | AI builds its own requests |

### 4. Markers, abilities, super weapons, cheats, restore

See `Resolved`. Only the wing order path and the three purchase rules (unlock, second-station cap, second-station purchase) carry a real difference.

## Questions for the user

### 1. AI fighter wings: keep sending orders straight to the wing?

- **Today:**
  - AI wings get orders straight from `EnemySquadronCommander` (`:472–566`); ships go through the shared order service.
  - The focus-fire limit is already the same for both (see Resolved).
  - In game: when a target's fighter slots are full, a human wing stops at weapon range, an AI wing flies to the target centre (`UnitOrderService.cs:199–219` vs `EnemySquadronCommander.cs:477`).
  - Online only: clients get no "attack this" message for AI wings (`HostCombatEventSender.cs:131–137`), so client-side AI fighters may orbit instead of swarm. Unverified (Still unknown 1).
- **Why it matters:** offline, nothing beyond the overflow point. Online, possibly how AI fighters look on a client's screen.
- **Options:**
  - **A — keep as is.** No change. Move only.
  - **B — send only AI wing *attacks* through `IUnitOrderService.IssueAttack`.** Gains the client attack message and the same overflow point. Cost: ~10 lines, a few lists per call. Risk: AI fighters at a full target now hold at range. **Behaviour change (AI gameplay).**
  - **C — send every AI wing order through the service.** Attack-move would overwrite the AI ships' remembered slot layout (`UnitOrderService.cs:409–411`) and needs a guard. **Behaviour change (AI gameplay), larger.**
- **Recommendation:** A now; revisit B only if an online check shows AI fighters not swarming on clients.
- **Decision needed:** A, B or C?

### 2. Should the AI keep its own purchase code?

- **Today:**
  - Human buys through `FactionService` + `PlayerFactionModel`; AI through `EnemyFactionController` + `EnemyUnitLimitModel` + own build queue (comparison table 3).
  - Most checks are equal copies; 3 differ (questions 3–5) and the population rule differs on purpose.
  - One rule change already had to edit 5 files on both sides (commit `14685b67e`, plan 13).
- **Why it matters:** each production rule change must be made twice; the copies drift (R9–R11 drifted).
- **Options:**
  - **A — keep two purchase paths.** No change.
  - **B — one shared rule class both sides call** (queue limit, unique, structure count, unlock, second-station rules). Purchase flow, AI build queue, waves and capacity holds stay AI-owned. **Move only** for rules that are equal today; differing rules wait for questions 3–5.
  - **C — AI buys through the human production model.** Needs a "completed, waiting to deploy" reserve for AI waves. Large. **Behaviour change (AI gameplay).**
- **Recommendation:** B — removes the duplicate edits without touching AI build order.
- **Decision needed:** A, B or C?

### 3. Can a second station be upgraded past the main station?

- **Today:**
  - Human: yes, up to level 5, while the main station stays lower (`FactionService.cs:196–197`, `FactionUi.cs:347–350`).
  - Because units unlock by the higher station (`FactionUiController.cs:156–159`), a human with main L2 can unlock L5 units through the second station.
  - AI: no, its second station stays below the main one (`EnemyFactionController.cs:1034–1036`).
- **Why it matters:** the human has a path to top units that the AI never takes; the user believes the rule is shared.
- **Options:**
  - **A — keep both rules.** No change.
  - **B — human gets the AI cap** (second station < main level), in authority and UI. **Behaviour change (human gameplay).**
  - **C — AI may also upgrade past the main station**, and the AI unlock switches to the higher station. **Behaviour change (AI gameplay and build order).**
- **Recommendation:** B — keeps the main station as the tech path and matches what the user expects; the AI needs no change.
- **Decision needed:** A, B or C?

### 4. At which main level can a second station be bought?

- **Today:**
  - Human: level 1 (data `AvailableLevel 1` in `StationLevelData.asset`, `secondStation`).
  - AI: level 2 (hard-coded `CurrentLevel >= 2`, `EnemyFactionController.cs:128`, `EnemyProductionStrategy.cs:589`).
- **Why it matters:** same unit, two sources of truth (data vs code).
- **Options:**
  - **A — keep.** No change.
  - **B — level 2 for both:** set the data to 2 and have the AI read the data instead of the literal. **Behaviour change (human).**
  - **C — level 1 for both:** AI reads the data. **Behaviour change (AI build order).**
- **Recommendation:** B — one value in data; human loses only the very early second station.
- **Decision needed:** A, B or C?

### 5. Can a lost second station be rebuilt?

- **Today:**
  - Human: yes; its slot frees when it dies (`SecondStationReinforcementPlacement.cs:51–52`).
  - AI: no; it counts stations ever built and never lowers the count (`EnemyFactionController.cs:880,972`, check `:128`).
- **Why it matters:** a late-game AI that loses its second station never replaces it; a human can.
- **Options:**
  - **A — keep.** No change.
  - **B — AI may rebuild** (count only standing or queued second stations). **Behaviour change (AI gameplay)**; check AI save field `aiAdditionalStationsBuilt` (`Services/Saves/AiProductionSaveSource.cs:50–65`).
  - **C — human may not rebuild.** **Behaviour change (human).**
- **Recommendation:** B — the human rule is the data rule (`MaxCount 1` alive at a time).
- **Decision needed:** A, B or C?

### 6. Should the host reject purchases of locked units?

- **Today:**
  - Locked units are only hidden in the UI (`FactionUi.cs:526`, `SuperWeaponPresenter.cs:443–444`).
  - The host accepts a purchase command for any unit the player can afford (`FactionService.cs:191–215`). Only a crafted online command reaches this; cheats and tutorial do not call `TryPurchaseUnit` (only caller: `HumanProductionCommandHandler.cs:35`).
- **Why it matters:** an online client can buy units above its station level. No offline effect.
- **Options:**
  - **A — keep.** Trusts clients.
  - **B — check `AvailableLevel` on the host** with the same unlock rule as the UI (after question 3). Rejects only invalid commands. **Behaviour change (invalid input only).**
- **Recommendation:** B — small, and closes a multiplayer cheat.
- **Decision needed:** yes or no to B?

### 7. Research panel: which layout?

- **Today:**
  - Two layouts exist; the six-column "large tiles" layout is off in the only prefab (`CoreGameUi.prefab:7739`) and labelled "Temporary research layout" (`FactionProductionMenus.cs:28–29`).
  - It cannot change while the game runs; tests cover both.
  - Added 2026-11-28 in a "wip" commit.
- **Why it matters:** ~110 lines and 20 prefab sprite references kept for a layout players never see; every research-card change must work in both.
- **Options:**
  - **A — keep the switch.** No change.
  - **B — delete the large layout.** Players see no change. Move only (removal).
  - **C — make the large layout the only one, delete the old.** Visible UI change.
- **Recommendation:** A until you choose a layout; then B or C. The "wip" commit suggests the work is unfinished.
- **Decision needed:** which layout should ship — old (B), large (C), or undecided (A)?

### 8. Keep the AI fleet-job list on the faction asset?

- **Today:**
  - Each faction asset holds a link to its AI job list (`FactionDefinition.cs:34,44`).
  - Only the AI setup reads it (`EconomyModule.cs:74`).
- **Why it matters:** one data reference from battle faction data to AI data; the planned dependency test will list it as an exception. No gameplay cost.
- **Options:**
  - **A — keep it on `FactionDefinition`** and record the dependency-test exception. Move only.
  - **B — AI catalog asset, looked up by faction** (`FleetJobsData` already stores its faction). Adds a lookup and a second place to set up a new faction. Move only.
- **Recommendation:** A — one reader, no defect, and B adds setup steps for every new faction.
- **Decision needed:** A or B?

### 9. Delete `EconomyData.StartMoneyAmount`?

- **Today:**
  - The battle reads starting credits from the battle setup (`EconomyModel.cs:34–37`).
  - `StartMoneyAmount` (15000) feeds only an unused constructor, the Editor balance list and one test (`EconomyModel.cs:29–31`, `BalanceGlobalAdapter.cs:19`, `EconomyTuningTests.cs:88`).
- **Why it matters:** the balance tool shows an editable "start money" that changes nothing.
- **Options:**
  - **A — keep.**
  - **B — delete the field, the unused constructor and the balance entry; give the test its own value.** No gameplay change. Move only (removal).
- **Recommendation:** B.
- **Decision needed:** yes or no to B?

### 10. Where should the starting-credits range live?

- **Today:**
  - Min 5000, max 30000, default 12000 are constants in the menu model (`SkirmishModel.cs:17–19`).
  - Tutorial 1000 is a constant (`TutorialPreset.cs:20`); Survival uses the builder default 1000 (`BattleDefinitionBuilder.cs:16`).
  - The user's rule: keep the range as ScriptableObject data.
- **Why it matters:** the rule is not met; tuning the range needs a code change.
- **Options:**
  - **A — keep constants.** Breaks the stated rule.
  - **B — min/default/max in `EconomyData`** (replacing `StartMoneyAmount`). One economy asset; the menu must load it. Move only.
  - **C — a menu setup asset** (skirmish options). Keeps battle data out of the menu. Move only.
- **Recommendation:** B — one economy asset, and it reuses the slot freed by question 9.
- **Decision needed:** B or C? Should Survival and Tutorial values move too (yes/no)?

### 11. Log and telemetry switches: one "Diagnostics" settings group?

- **Today** (writers in plans 11, 16, 17, 18):

| Writer | File | Current switch |
|---|---|---|
| `EnemyAiTelemetry` | `_ai.csv`, keeps newest 20 | release writes compact rows; no off (`Services/Enemy/EnemyAiTelemetry.cs:38–42`) |
| `AutoPowerTelemetry` | `_autopower.csv` | every build; none (`Services/ShipAbilities/AutoPowerTelemetry.cs:14–16`) |
| `NetworkStatsCollector` | `_net/_pools/_links/_speed.csv` | every online machine; none (`NetworkBattleRegistrations.cs:68–71`) |
| `ShipTangentFailureSnapshot` | `ShipNavigationFailures/*.json` + log | every build, on failure; none (`ShipTangentFailureSnapshot.cs:95–96`) |
| `BattleTelemetry`, `BattleMapTelemetry`, `ShipOrderTelemetry`, `SquadronTelemetry` | CSVs | `#if UNITY_EDITOR || DEVELOPMENT_BUILD` |
| `Debug.Log` in release | console / player log | none: `EnemyProductionStrategy.cs:543,1311`, `EnemySuperWeaponController.cs:153,186`, `EnemyUnitCommander.cs:747`, `EnemyFactionController.cs:861`, `AbandonedPlayerTakeover.cs:68,108`, `OnlineMatchService.cs:747,934`, `SteamPlatform.cs:71`, `HostCommandReceiver.cs:35` |

  - Usage analytics already has a setting: `Privacy.ShareUsageData` applied by `AnalyticsConsentApplier` (`Services/Analytics/AnalyticsConsentApplier.cs:15–17`).
- **Why it matters:** user requirement; today release players cannot stop AI, auto-power or network files.
- **Options:**
  - **A — no settings.** Breaks the requirement.
  - **B — one `Diagnostics` group in `SettingsData`** (`Services/Settings/SettingsData.cs:14–21`) with 2 toggles: "Write battle log files" (all CSV/JSON writers) and "Detailed console logs" (the release `Debug.Log` lines). One `ISettingsApplier` sets one static switch the writers read. Defaults on → no behaviour change. Settings schema bump needed (`CURRENT_SCHEMA_VERSION = 1`).
  - **C — one toggle per writer.** ~10 toggles; more UI, no real gain.
- **Recommendation:** B — smallest surface that meets the requirement, and it follows the existing analytics-consent pattern.
- **Decision needed:** B (2 toggles), a single master toggle, or C?

## Possible defects

Code read only; none reproduced.

1. **Locked units purchasable by command.** `FactionService.TryPurchaseUnit` never checks `AvailableLevel` (`Services/Faction/FactionService.cs:191–215`). Question 6.
2. **Station level number trusted from the command.** `ToRequest` prices the level the client sends (`Entities/Faction/Controller/Requests/UnitRequestKey.cs:44`); `TryPurchaseUnit` does not compare it with `CurrentLevel`. A lower key buys the upgrade at a cheaper price; completion still adds 1 with no max check (`PlayerFactionModel.cs:57–61`). A key ≥ `MaxLevel` gives a null price row (`StationLevelData.cs:24`) → exception on the host at `TrySpend` (`EconomyService.cs:129`). Crafted online command only.
3. **Research tier trusted from the command.** Price comes from `Tiers[Tier - 1]` (`UnitRequestKey.cs:49–50`); completion applies the next tier whatever was sent (`FactionResearchModel.cs:37–44`). Tier 1 always buys the next tier at tier-1 price; `Tier = 0` → index exception on the host. Crafted online command only.
4. **AI wing attacks not shown as attacks on online clients.** `AttackTargetMessage` comes only from `UnitOrderService.AttackIssued` (`UnitOrderService.cs:325`, `HostCombatEventSender.cs:48,131–137`); AI wings bypass it (`EnemySquadronCommander.cs:476`). Effect on screen unverified (Still unknown 1).

## Still unknown

1. Whether client-side AI fighters swarm anyway via their own radar (`SquadronPilot`, `SquadronReplicaAnchor.cs:47`). How to settle it: an online match with an AI ally or Survival attacker, watching AI bombers on the client. User check; agents do not enter Play Mode.
2. Whether a human second station above the main level (question 3) is intended design. Only the user can say.
3. Whether the large research layout is unfinished work (question 7). Commit `cffa2cbe1` is "wip"; only the user can say.
4. Gating of `BattlePerformanceCapture`/`BattleBuiltinRecorders` beyond `#if UNITY_EDITOR || DEVELOPMENT_BUILD` at `BattlePerformanceCapture.cs:12` was not traced; they are capture tools, not telemetry.
5. Whether `AiOrderDeduplicator` would filter wing orders if option 1C is chosen: it is written for ships (dwell, gravity well); not traced for squadrons.
