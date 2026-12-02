---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 13 Economy, Factions, Production — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only; no source edits, no tests run. Active related plan: [[TODOs/Refactoring/Faction_Scalability]] (FS; phase 1 done, phases 2–5 open). Full type table: [[TODOs/Refactoring/Clean_Architecture_Review/13_Economy_Factions - Inventory]].

## Scope

- `Entities/Economy`, `Entities/Faction`, `Entities/Reinforcement`, `Entities/Heroes`, `Services/Economy`, `Services/Faction`, `Services/Reinforcement`.
- 97 files / 6.8 k lines (verified: 325 + 3,396 + 1,032 + 286 + 291 + 297 + 1,210 = 6,837).
- Contract checked outside scope: `Services/Station/IProductionAccess` (plan 10), AI side in `Entities/EnemyFaction`, `Services/Enemy` (plan 16), commands in `Services/PlayerCommands` (plan 12), saves/network DTOs (plans 17, 18).

## First-pass leads (verdicts)

| Lead | Verdict | Evidence |
|---|---|---|
| Business rules should be pure domain + use cases | **Changed** | Models have no `UnityEngine` import, but: `EconomyModel` imports `VContainer` + `Entities.Game`; models take ScriptableObjects (`StationLevelData`, `ReinforcementData`, `FactionData` holds a `Sprite`). Use cases are spread over `FactionService` (human), `EnemyFactionController` + `EnemySuperWeaponController` (AI) and `FactionUiController` (unlock level) → F6, F10 |
| `Entities/Faction` mixes domain, enums, data, UI | **Confirmed** | 14 request files, 24 model/research/data files, 16 UI files in one folder |
| Namespaces are legacy roots | **Confirmed** | 13 namespaces in 97 files: `Models.Factions` 23, `Controllers.Factions` 14, `Services.Reinforcement` 18, `Entities.Faction.Ui` 16, root `EmpireAtWar` 2 (`SpawnShipUi`, `ISpawnShipUi`), … |
| Module → Battle UI 97 refs, UI → module 61 | **Changed** | Name-scan count is mostly `*Ui`/`*UiController` files that *are* UI. Non-UI files naming UI types: 4 (`FactionData`, `StationLevelData`, `ReinforcementData`, `ReinforcementService`) → F4, F11 |
| `Services/Faction` is one 261-line file | **Confirmed** (297 lines) | `IFactionService` + `FactionService` in one file; 2 dead interface members (F14) |
| `EconomyService` has `Debug.Log` | **Confirmed, worse** | 2 × `Debug.LogError` then continues: adds a duplicate provider / removes a missing one (F13) |
| `ReinforcementService` 455 lines | **Confirmed** (454) | 3 actors in one class (F11) |
| `IWallet`, `IEconomyProvider`, `IIncomeProvider` implemented by `EnemyFactionController` | **Changed** | AI implements only `IIncomeProvider`; `IWallet`/`IEconomyProvider` have 1 impl (`EconomyService`), AI consumes them. AI super weapons bypass `IWallet` entirely (F10 R12) |
| `FactionType.*` in 4 files, `ShipType.*` in 2 | **Changed** | 15 production files hold real special cases (table under Findings) |

## Inventory (summary)

| Group | Files / lines | Kinds | Main verdict |
|---|---|---|---|
| Economy model + data | 4 / 143 | `EconomyModel`, `EconomyData`, 2 static formulas | K → `Battle/Economy`; fix ctor (F5) |
| Economy service + contracts | 5 / 291 | `EconomyService`, 4 interfaces, `TeamIncomeSource` | K; remove AI coupling (F1, F2); rename contracts |
| Unit requests | 14 / 346 | purchase value objects, factory, keys | K → `Battle/Economy/Production`; one key (F12) |
| Faction / production / research models + data | 24 / 1,213 | 3 models, 4 SOs, enums, wrappers | Split identity enums out; `PlayerFactionModel` → `ProductionModel` minus selection (F7) |
| Production UI | 16 / 1,646 | 2 screens + widgets | → `Ui/Hud/Production`; rules out of view/presenter (F6) |
| Reinforcement model/data/UI | 10 / 1,032 | model, SO, preview, screen | Model → Economy; screen → `Ui/Hud/Reinforcement` |
| Heroes | 4 / 286 | HUD list only | → `Ui/Hud/Heroes` |
| `FactionService` | 1 / 297 | human production use cases | R `ProductionService`; split selection |
| Reinforcement services | 18 / 1,210 | placement strategies, spawn rule, service | Split service by actor (F11); `SpawnType` dead |

## Use cases

Actors: **H** human (UI → `IPlayerCommandSink` → authority), **C** network client (same command, applied on host), **AI** enemy AI, **S** save restore, **N** network host snapshot, **Ch** cheats.

| Use case | Actor | Input → output | Human path | AI path | One path? |
|---|---|---|---|---|---|
| Earn income | tick (host) | providers, `IncomeDelay` → money | `EconomyService.Tick` → `EconomyModel.AddMoney` | same service per AI slot | **Yes**; but station income provider exists twice (R7) |
| Client income | N | snapshot → money, breakdown | `PlayerEconomyReplicatedState` → `EconomyService.ApplyReplicatedIncome`, `EconomyModel.Restore` | — | Yes |
| Spend / refund | H, C, AI | price → money | `FactionService` → `IWallet` (`EconomyService`) | units: `IWallet`; super weapons: `EconomyModel.TrySpend(float)` directly | **No** (2 spend APIs) |
| Buy ship / squadron / hero | H, C, AI | `UnitRequest` → queued item | `FactionUiController.TryPurchaseUnit` (money + queue pre-check, feedback) → `PurchaseUnitCommand` → `HumanProductionCommandHandler` → `FactionService.TryPurchaseUnit` → `PlayerFactionModel.QueueUnit` | `EnemyProductionStrategy` → `IEnemyPurchaseProcessor.Purchase` (`EnemyFactionController`) → `EnemyUnitLimitModel.TryReserve` → `EnemyBuildQueue` | **No** |
| Buy structure (mining, platform, 2nd station) | H, C, AI | request → queued → reserve → placed | same as above + `ReinforcementService` placement | `EnemyFactionController` + `EnemyStructurePlacementService` | **No** |
| Build queue + pipelines | tick | dt → completed requests | `PlayerFactionModel.Advance` (7 pipelines, per-type limit) | `EnemyBuildQueue` (own queue, capacity holds, external pipelines; reuses `MAX_ACTIVE_PIPELINES`) | **No** |
| Complete a build | tick | request → level / research / super weapon / reserve | `FactionService.BuildUnit` | `EnemyFactionController.Build` / `ExecuteBuild` | **No** |
| Research | H, C, AI | `ResearchUnitRequest` → tier, multipliers | → `FactionResearchModel.Complete` | → same model | model shared, path twice |
| Station level up | H, C, AI, Ch | `LevelUnitRequest` → level + 1, income recalculated | `PlayerFactionModel.CompleteLevelUpgrade` | `EnemyFactionModel.CompleteLevelUpgrade` | **No** (2 level models) |
| Unlock by level | H, C, AI | `FactionData.AvailableLevel` | **UI only**: `FactionUiController.UnlockedLevel` = max(main, second) | `EnemyProductionStrategy` filters by main level only | **No** + authority gap (F6) |
| Unit limits (unique heroes/dreadnoughts, `MaxCount` structures, queue limit) | H, C, AI | request → allowed? | `PlayerFactionModel` (+ `FactionService` entity add/remove for live uniques) | `EnemyUnitLimitModel.GetPurchaseLimit` (+ shared `GetQueueLimit`) | **No** |
| Population cap | H, AI | `UnitCapacity` | `ReinforcementModel`: counted when placed, no purchase cap | `EnemyUnitLimitModel`: counted at purchase, cap 2 × fleet; live cap at deploy | **No** (open question 3) |
| Reinforcement placement | H, C | request + slots → spawned entity | `ReinforcementService` drag → `DeployReinforcementCommand` → `Deploy` → `IReinforcementPlacement.Spawn` → factories | factories called directly by `EnemyFactionController` | Legality **Yes** (`IReinforcementSpawnRule` shared by `ShipSpawnPoints`, `EnemyStructurePlacementService`, cheats); spawn **No** |
| Save restore | S | `PlayerSave` → queue, reserve, levels | `HumanProductionSaveSource`, `ReinforcementSaveSource` | `AiProductionSaveSource` → `RestorePendingBuild`, `Adopt*` | two owners (expected while queues differ) |
| Super weapon charge | H, AI | type → charging | `SuperWeaponPresenter` → `PurchaseUnitCommand` → `FactionService` (`SuperWeaponUnitRequest`) | `EnemySuperWeaponController.TryPurchase` → `EconomyModel.TrySpend` + own timer + own refund | **No** |

### Rules that exist twice (or diverge)

| # | Rule | Human | AI | Status |
|---|---|---|---|---|
| R1 | Unique unit (hero, dreadnought) once while queued/reserve/alive | `PlayerFactionModel._reservedUniqueUnits` + `FactionService.HandleEntityAdded/Removed` | `EnemyUnitLimitModel.GetPurchaseLimit` (`IsUnique ? 1`) | duplicated; commit `14685b67e` changed both + UI |
| R2 | Structure count ≤ `MaxCount` | `PlayerFactionModel._structureCounts` | `EnemyUnitLimitModel._reservedCounts` | duplicated |
| R3 | Per-type queue limit (10, unique 1) | `PlayerFactionModel.GetQueueLimit` | same static, called from AI | shared function (good), owner wrong (F21) |
| R4 | 7 active pipelines | `PlayerFactionModel.CanQueueUnit` | `_busyPipelines` vs `PlayerFactionModel.MAX_ACTIVE_PIPELINES` | constant shared, logic twice |
| R5 | Production gate (`CanProduce`, `HasHostBase`, upgrades need own base) | `FactionService.TryPurchaseUnit` + `NeedsHostBase` | `EnemyFactionController.Purchase` | duplicated |
| R6 | Completion effects + refund when the base fell | `FactionService.BuildUnit` | `EnemyFactionController.Build`/`ExecuteBuild`; super weapon refund in `EnemySuperWeaponController` ("Same rule as player production") | **3 copies** |
| R7 | Station income provider | `FactionService.Income` | `EnemyFactionController.Income` | same formula (`StationIncome.Get`), two providers, type-checked in `EconomyService` |
| R8 | Cheat force station upgrade | `FactionService.ForceUpgradeStation` | `EnemyFactionController.ForceUpgradeStation` | duplicated |
| R9 | Second station upgrade allowed | `IsBuilt && Level == CurrentLevel` | + `CurrentLevel < main level` | **diverges** (open question 2) |
| R10 | Unlock level | max(main, second) in UI | main level only | **diverges**; human authority unchecked |
| R11 | Second station purchase | `MaxCount` via structure count + `AvailableLevel` in UI | `AdditionalStationsBuilt == 0 && CurrentLevel >= 2` | diverges (Likely same intent; data `AvailableLevel` not checked) |
| R12 | Spend API | `IWallet.TrySpend(UnitRequest)` | units via `IWallet`; super weapons `EconomyModel.TrySpend(float)` | two APIs |

## UI conformance (AGENTS UI MVP)

| Screen | View renders + forwards? | Presenter handles actions? | Model | Problems |
|---|---|---|---|---|
| Economy (`EconomyUi` + controller) | Yes | Yes | reads `IEconomyModelObserver` | presenter takes concrete `EconomyService` |
| Production (`FactionUi` + `FactionUiController`) | **No** (below) | Partly: holds the unlock rule and per-call asset loads | reads `IPlayerFactionModelObserver`, research, second station | view decides card set, visibility, menu, tutorial targets |
| Build queue (`ShipBuildUi` + controller) | Yes | Yes | queue snapshots | name says "Ship"; it shows every purchase kind |
| Reinforcement (`ReinforcementUi` + controller) | Mostly (owns tutorial marks, panel sizing) | Yes | reads `IReinforcementModelObserver` | button prefab comes from `ReinforcementData`; `IReinforcementVisitor` name |
| Heroes (`HeroUi` + controller) | Yes | Yes | none (reads entities) | — |

- No screen here needs a new UI model (user decision C5). Production filter state (category, class) is view-local presentation state → stays in the view.

### `FactionUi` (588 lines): rendering vs decisions

| Lines | Content | Kind | Target |
|---|---|---|---|
| 83–162, 271–376 | build the card set from roster/research/levels via `IUnitRequestFactory`; level/second-level card lifecycle | **decision** (what can be bought) | presenter builds the request list; view instantiates cards |
| 378–394 | `HidesAtLimit`, `IsInProductionMenu` (which menu per request kind + selection + second station) | **decision** | presenter: `IProductionPresenter.IsCardShown(request)` |
| 232–246, 507–571 | availability + sort (`GetUnitSortOrder`, price, unlocked) | mixed | presenter returns shown/unlocked/affordable/queued/at-limit; view renders (already `RenderAvailability`) |
| 516–586 | tutorial targets: first repeatable ship, scout, carrier-first "new ship", research per group, mining | **decision, other actor** (tutorial designer) | `ProductionTutorialMarks` (plain class in `Ui/Hud/Production`, ~70 lines) |
| 396–500 | category/class filters, labels (`HeroStrikecraft → "Hero Strikecraft"`), colors | rendering + formatting | stays in view; label map → `ShipClass` display helper shared with tooltips |
| 137–148, 317–323 | research buff icons | rendering | stays |

- Split by actor is justified: tutorial targets changed with tutorial commits; filters with HUD-layout commits (`dd51e901e`, `8c8f19751`, `2cfad1675`); card rules with production rules (`14685b67e`, `150c8e253`). Expected view after split ≈ 380 lines.
- `FactionUiController` (340): move `UnlockedLevel`/`IsUnitAvailable` to the domain (F6); move `BuildTooltip` (60 lines) + research tooltip calls into `ProductionTooltips` (UI); unit class should come from purchase/unit data instead of `IAssetService.Load<ShipData>` per sort key (FS phase 2 makes this a definition field).
- `FactionUnitUi.SetClassFrame` color table → one `ShipClass` palette beside `HeroCardPalette` (also used by filters).

### Placement: `Ui/Hud/<Feature>` (one recommendation for every screen)

- **Recommend `Ui/Hud/Production`, `Ui/Hud/Economy`, `Ui/Hud/Reinforcement`, `Ui/Hud/Heroes`.**
- Why: (1) the approved one-way rule says `Battle` never names `Ui`; a `Battle/Economy/Ui` folder would need an exception in the dependency test for every feature; (2) these screens depend on `Ui/Base`, tooltip, routing, tutorial anchors, `ICoreGameHudStatus` — all Ui; (3) git: most screen commits are UI-only (filters, tooltips `2a932b5ec`, `95a0dce3d`, layout `4eb7aaaee`, `e00667d7c`).
- Avoid: beside the feature — CCP gain only for rare cross-cutting commits (`150c8e253` second station touched 40+ files anyway).
- Same answer for plan 05's open point: `SpawnAreaOverlay` → `Ui/Hud/Reinforcement`; `ISpawnAreaOverlay` stays owned by `Battle/Economy` (D2) if the authority side still needs it, else moves with the drag placement (F11).

## Contracts

| Contract | Members | Impl | Consumers (prod files) | Verdict |
|---|---|---|---|---|
| `IWallet` | `TrySpend(UnitRequest)`, `Refund(UnitRequest)` | `EconomyService` | `FactionService`, `EnemyFactionController` | K (AI boundary). Route AI super weapons through it (R12) |
| `IEconomyProvider` | `AddMoney`, `AddProvider`, `RemoveProvider`, `RecalculateIncome(IIncomeProvider)` | `EconomyService` | 9: `FactionService`, AI, `TeamIncomeSource`, `PlayerRegistry`, `HumanProductionSaveSource`, `TutorialDirector`, `CheatWorldService` (via registry) | R `IPlayerEconomy`; `RecalculateIncome()` (parameter ignored); `AddProvider → AddIncomeSource` |
| `IIncomeProvider` | `Income` | `EconomyService`, `FactionService`, `EnemyFactionController`, `TeamIncomeSource`; declared but never passed as such: `MiningFacility`, `DefendPlatform` | 7 | R `IIncomeSource`; replace the 2 station providers with one `StationIncomeSource` (F2) |
| `IIncomeRate` | `IncomePerSecond` | `EconomyService` | `EnemyProductionStrategy` (3 uses) | widen → `IIncomeObserver` (+`TotalIncome`, `IncomeBreakdown`); then UI, `EnemyDefenseSnapshotBuilder`, `EnemyEconomyDebugView` stop naming concrete `EconomyService` |
| `IEconomyModelObserver` | `Money`, `OnMoneyChanged` | `EconomyModel` | 14 (UI 3, AI 4, tutorial 5, super weapon, …) | K; own file |
| `IFactionResearchModelObserver` | 7 members | `FactionResearchModel` | 21 (Combat `ResearchCombatModifier`, Health `ResearchHealthData`, Repair, AI, tutorial, tooltips) | K (real feature boundary) |
| `IPlayerFactionModelObserver` | 13 members incl. selection | `PlayerFactionModel` | 19 (14 tutorial conditions) | R `IProductionModelObserver`; drop `SelectionType`, `OnSelectionTypeChanged`, `IsSecondStationSelected` (F7), `IsUniqueReserved` (0 callers) |
| `IFactionLevelObserver` | level + 2 events | 3 impls | 12 (SpaceStation, `HostedFactionLevel`, tutorial, composition) | K |
| `UnitRequest` family | value objects | — | 70 | K; move to `Battle/Economy/Production`; key type changes in FS phase 2 |
| `UnitRequestKey` / `UnitRequestKind` | `(Kind, Key, Tier)` | — | commands, saves, network feedback, reinforcement deploy | K; becomes the one request identity (F12) |
| `IUnitRequestFactory` | 9 ctors | 1 | 14 (Saves 4, Networking 3, AI, commands, UI) | K (boundary); revisit in FS phase 2 |
| `IFactionService` | 5 members | `FactionService` | `HumanProductionCommandHandler`, `CheatPresenter` | K; delete `ChangeSelection`, `CloseSelection` (0 callers) |
| `IReinforcementPool` | `Add` | `ReinforcementService` | `FactionService` (same feature) | D (C6) |
| `IReinforcementService` | `TrySpawnReinforcement` | `ReinforcementService` | `ReinforcementUiController` | moves with drag placement; then in-folder → D |
| `IReinforcementSpawnRule` | 6 members | 1 | 11 incl. AI + cheats | K (the shared rule) |
| `IReinforcementCommandHandler` | `Deploy` | `ReinforcementService` | `PlayerCommandHandlers` (plan 12) | K; impl moves to `ReinforcementDeployment` |
| `IProductionAccess` (plan 10) | `CanProduce`, `HasHostBase`, `ProductionHost`, `TryGetProductionBase` | `HostedProductionAccess`, `SelfProductionAccess` | 16 (Faction, UI, super weapons, audio, AI ×7, saves, squadron launcher) | K (2 impls). Owner: **Economy** (it states who may produce); impls may stay with Structures — plan 10 decides |
| `IEnemyPurchaseProcessor` (plan 16) | 14 members | `EnemyFactionController` | AI | AI-owned; should call shared production rules (Proposal 3) |

### C4 check (plain data where data leaves the battle)

- **Compliant:** `PurchaseUnitCommand` (`PlayerId`, kind, int key, tier), `CancelPurchaseCommand` (`PlayerId`, string id), `DeployReinforcementCommand` (kind, key, `Vector3[]`, yaw), `PlayerEconomyFeedbackMessage` (ints, enums), `PlayerEconomyReplicatedState.Snapshot` (floats + `UnitRequestSave[]` + `ResearchSave[]`), `PlayerSave` economy/production fields.
- **Exception (plan 18):** `UnitRequestSave` holds behaviour (`ToRequest`, `RestoreRequest`) and a legacy faction rule (`FactionType.Rebellion` + `ShipType.QuasarFire` → Empire roster). Same pattern as plan 03 exception 1.
- **Coupling note:** network snapshots reuse the save DTO `UnitRequestSave` (Networking → Saves; plan 17).
- **Constraint for FS phases 2–3:** saves and the wire store `(int)ShipType`, `(int)SquadronType`, `FactionType` values. A definition asset therefore still needs a **stable persisted id** (today's enum value). This contradicts FS "Avoid: string ids + registry" only in wording: ids stay, enums go.

## Findings

| # | Rule | File | Evidence | Fix |
|---|---|---|---|---|
| F1 | D1 (Battle → EnemyAi) | `Services/Economy/EconomyService.cs:5,124,183` | names `EnemyFactionController`; writes `Services.Enemy.EnemyAiTelemetry.RecordEvent(... "economy" ...)` | telemetry → `Platform/Diagnostics` writer (plan 01) or EnemyAi polls `IIncomeObserver`; type check → F2 |
| F2 | S3 (type special case) | `EconomyService.cs:178–185` | breakdown via `provider is TeamIncomeSource` / `provider == this || provider is FactionService or EnemyFactionController` | one `StationIncomeSource : IIncomeSource` (level observer + research + second station) used by human and AI; delete `Income` from `FactionService` and `EnemyFactionController`; breakdown checks own classes only |
| F3 | D1 (Battle data → EnemyAi) | `Entities/Faction/Model/FactionDefinition.cs:9,34` | `FleetJobsData fleetJobs` from `Services.Enemy` inside the faction asset | AI asset keyed by faction (FS phase 3: by `FactionDefinition`), owned by EnemyAi. Actor: AI designer ≠ roster designer. Open question 5 |
| F4 | D1 (Battle → Ui) | `FactionData.cs:1,34`; `StationLevelData.cs:1,15`; `ReinforcementData.cs:26` | `TooltipIconEntry` (Ui type) in purchase data; `SpawnShipUi ReinforcementButton` prefab in battle data | `TooltipIconEntry` → `Core` as `IconEntry` (sprite + key; 4 users); button prefab → `[SerializeField]` on `ReinforcementUi` |
| F5 | C2, model purity | `Entities/Economy/Model/EconomyModel.cs:2–5,29–50` | `[Inject]` picks a ctor; imports `VContainer`, `Entities.Game` (`IGameModelObserver`); `data` parameter unused; 1-arg ctor used only by tests | `EconomyModel(float startingMoney)`; registration passes `BattleDefinition.StartingMoney`. `EconomyData.StartMoneyAmount` then only feeds Editor balance → open question 6 |
| F6 | P6/E3 (rule in UI), D7 | `Entities/Faction/Ui/FactionUiController.cs:155–161`; `Services/Faction/FactionService.cs:191–215`; `Services/PlayerCommands/HumanProductionCommandHandler.cs:34` | Unlock rule "max(main, second station level) ≥ `AvailableLevel`" exists only in the presenter. The authority path never checks `AvailableLevel`; a command for a locked unit is accepted (code read; not reproduced). Research: `ToRequest` prices the **sent** tier while `Complete` applies the next tier — no tier check (Likely; small) | `ProductionModel.IsUnlocked(FactionData)` (needs `SecondStationLevelModel`) + next-tier check in `ProductionService.TryPurchaseUnit`; presenter and tutorial read it |
| F7 | S1 (UI state in domain) | `PlayerFactionModel.cs:16–20,44,63–76`; `FactionService.cs:288–295` | `SelectionType`, `IsSecondStationSelected` written from `ISelectionService`; only reader `FactionUi` | `ProductionUiController` observes `ISelectionService` itself; model and service lose `Services.Selection` |
| F8 | S1 (input state in domain) | `ReinforcementModel.cs:63–64,85–88` | `IsTrySpawning`, `CanDeployPreview`, placement-ended event = drag state; readers `ReinforcementUi`, `OrderCursorService` | move to the drag placement class (F11) with a read interface for the cursor |
| F9 | S4 | `Services/Economy/IIncomeProvider.cs:11` | `RecalculateIncome(IIncomeProvider)` ignores its argument; file holds 2 interfaces | `RecalculateIncome()`; split file |
| F10 | A3 (duplicated rules) | see `Rules that exist twice` | R1–R12; one rule change (`14685b67e` dreadnought limit) edited `PlayerFactionModel`, `FactionService`, `FactionUi`, `EnemyFactionController`, `EnemyUnitLimitModel` | Proposal 3 (shared rules first, one production path later) |
| F11 | S1, D1 (Battle → Ui) | `Services/Reinforcement/ReinforcementService.cs` (454) | 3 actors: human drag input (pointer, camera, input lock, `IUiHitTest`, `IUiCancelRouter`/`IUiCancelHandler`, `TooltipRequests` for hazards, facing); authority deploy (`Deploy`, reserve lookup, capacity events, also runs for remote clients); reserve pool (`Add`) | split: `ReinforcementDeployment` (Battle) + `ReinforcementDragPlacement` (Ui/Hud) |
| F12 | Code Simplicity (one identifier) | `UnitLimitKey.cs`; `PlayerFactionModel.cs:42` `(Type, string)`; `UnitRequestKey.cs`; `UnitRequest.Id` | 4 identities for one purchase; `UnitLimitKey` walks base types although no request has a deeper hierarchy | `UnitRequestKey` (equality on kind + key) for limits, reserve and pipelines; delete `UnitLimitKey` and the tuple. `Id` stays only where strings cross the wire (`CancelPurchaseCommand`) |
| F13 | Fail-fast (AGENTS) | `EconomyService.cs:144–159` | `Debug.LogError` then `Add` anyway / `Remove` anyway | throw `InvalidOperationException` |
| F14 | dead code | — | `SpawnType` (0 users); `IFactionService.ChangeSelection`, `CloseSelection` (0 callers); `IPlayerFactionModelObserver.IsUniqueReserved` (0 callers); `EconomyModel(EconomyData)` (tests only); `IIncomeProvider` on `MiningFacility`/`DefendPlatform` (never passed as one; `TeamIncomeSource` registers) — plan 10; `LargeResearchTiles` path off (`useLargeResearchTiles: 0` in `CoreGameUi.prefab`) — open question 4 | delete after confirmation |
| F15 | one type per file | 8 files | `EconomyModel.cs`, `IIncomeProvider.cs`, `UnitRequest.cs`, `UnitRequestFactory.cs`, `PlayerFactionModel.cs`, `ReinforcementModel.cs`, `FactionService.cs`, `ReinforcementService.cs` | split |
| F16 | F7 main plan (namespace) | 97 files | 13 namespaces, 2 in root `EmpireAtWar` | Proposal: `EmpireAtWar.Battle.Economy`, `EmpireAtWar.Ui.Hud` |
| F17 | AGENTS Entity Components step 2 (by analogy) | `PlayerFactionModel`, `ReinforcementModel`, `FactionResearchModel` | models take ScriptableObjects; `FactionData.Icon` is a `Sprite` | accept until FS phase 2 (definitions); then pass read-only data interfaces |
| F18 | lazy data in model | `ReinforcementModel.cs:35–36,105–154` | `UpdateShipData`/`UpdateSquadronData` cache `FactionData` from requests; `CanSpawnUnit(ShipType)` throws for a type never added | use `request.FactionData.UnitCapacity` (`HasRoomFor` exists); delete both dictionaries and the per-type overloads |
| F19 | S1 | `FactionService` (285) | 5 jobs: purchase, cancel, completion, station income provider, unique tracking via entity events, selection | after F2, F7: purchase/cancel/complete + unique tracking remain (one actor: production rules) |
| F20 | D1 is allowed direction, but owner wrong | `EnemyBuildQueue`, `EnemyUnitLimitModel`, `EnemyFactionController`, `EnemyProductionStrategy` | AI reads rules from the human class (`PlayerFactionModel.GetQueueLimit`, `MAX_ACTIVE_PIPELINES`, `ReinforcementModel.UsesCapacity`) | move to pure `PurchaseLimits` (Proposal 3) |

### Dependency test: violations in scope (`Battle` naming `Ui` / `Platform/Networking` / `EnemyAi`)

1. `EconomyService` → `EnemyFactionController`, `EnemyAiTelemetry` (F1, F2).
2. `FactionDefinition` → `FleetJobsData` (F3).
3. `FactionData`, `StationLevelData` → `TooltipIconEntry` (F4).
4. `ReinforcementData` → `SpawnShipUi` (F4).
5. `ReinforcementService` → `TooltipRequests`, `ITooltipService`, `TooltipContent`, `TooltipAnchor`, `IUiHitTest`, `IUiCancelRouter`, `IUiCancelHandler`; `ISpawnAreaOverlay` once the overlay is Ui (F11).
- Networking: none. All `*Ui`/`*UiController` files move to `Ui/Hud` and stop counting.

### Hard-coded `FactionType.X` / `ShipType.X` / `SquadronType.X` (production code, excl. Tests/Editor)

| File | Rule encoded | Disposition |
|---|---|---|
| `Entities/Faction/Model/FactionDisplayNames.cs:8` | Separatist shown as "Confederation" | FS phase 3: definition display name |
| `Entities/Game/SimulationDraft.cs:8–9`, `SkirmishPreset.cs:34–36`, `MainMenu/Skirmish/SkirmishModel.cs:24–31`, `MainMenu/Survival/SurvivalModel.cs:14–16`, `MainMenu/Tutorial/TutorialSetupModel.cs:23` | default factions on setup screens (Republic vs Separatist) | FS phase 3: first two catalog entries |
| `Entities/Game/TutorialPreset.cs:40–43` | tutorial opponent pairs Republic↔Separatist, Rebellion↔Empire | FS phase 3: definition field `tutorialOpponent` |
| `Services/Audio/MenuFactionSfxService.cs:36` | Empire gets its clip; **every other faction** gets the Rebellion clip | FS phase 3: per-definition selection clip |
| `Services/FleetCommand/FleetCommandService.cs:43–76` | Resolute/HomeOne command; Republic/Rebellion recipients; HomeOne unlimited radius | dead (not registered, main plan); FS flag `fleetCommander` if revived |
| `Services/Repository/BattleAssetPreload.cs:117` | CR70 + Providence preloaded before battle | plan 02; definition flag in FS phase 2 |
| `Services/Saves/BattleSaveValidator.cs:300–408`, `Services/Saves/HangarStockMigration.cs:49–59` | legacy hardpoint, ability-slot and hangar migrations per ship | legitimate save migrations; need the stable ids |
| `Services/Saves/UnitRequestSave.cs:50–55` | legacy Rebellion Quasar Fire → Empire roster | save migration (plan 18) |
| `Entities/EndGameUi/EndGameLossCatalog.cs:52` | legacy Delta-7 name/icon | save migration (plan 19) |
| `Services/ShipAbilities/AutoPowerCombatSnapshot.cs:132` | CR90 (`CorellianCorvette`) profile = minimum meaningful force | tuning asset field (`UnitTypeId`), plan 11 |
| Refuted (property access, not special case) | `HangarComponent:244,272`, `ControlGroupIconPriority:18–19`, `EnemyProductionStrategy:1582,1599`, `FactionUiController:224` | — |

## SRP + Common Closure (C8)

| Group | Recent changes (git) | One group per change? | One actor? |
|---|---|---|---|
| `FactionUi` + `FactionUiController` + widgets | filters `dd51e901e`/`8c8f19751`/`2cfad1675`; tooltips `2a932b5ec`, `95a0dce3d`; dreadnought limit `14685b67e`; queue reject `7abf81dcb` | UI changes stay in the group; rule changes also edit the view (card hiding) | No: HUD design, tutorial, production rules |
| `PlayerFactionModel` + `FactionService` + requests | dreadnought limit, hero squadron limit `d15d88277`, queue limit 10 `458b71634`, second station `150c8e253`, AI round 10 `fc774bb4c` | **No**: `14685b67e`, `150c8e253`, `fc774bb4c` also edited `EnemyFactionController`/`EnemyUnitLimitModel`; `458b71634` edited the presenter | Mostly one (production rules) + UI selection state |
| `EconomyService` + model | AI fleet jobs `fb97a0e64`, AI log `dc4120642`, client income `50a6081a1`, tooltips `95a0dce3d` | No: AI telemetry and breakdown commits | No: economy rules, AI telemetry, UI breakdown, network |
| `ReinforcementService` + placements | facing/pin `35f003b43`, `e9898b04c`, `93a93d867`; clearance `a434704f4`; multiplayer `0fe9910c6` | Facing commits touched only the service (input actor); multiplayer touched deploy | No: input, authority |
| Reinforcement screen | panel adapts `e00667d7c`, tooltips `2a932b5ec`, hero backgrounds `a26dc3696` | Yes | Yes (HUD) |
| `ShipType` | 11 commits in 3 weeks, each "add ship X" | every new ship edits the enum + ~6 other files | Content designer → FS phase 2 |

## Proposal

### 1. Target folders and namespaces

One namespace per feature (same rule as plan 05); sub-folders without sub-namespaces.

| Target folder | Namespace | Types |
|---|---|---|
| `Battle/Economy` | `EmpireAtWar.Battle.Economy` | `EconomyModel`, `IEconomyModelObserver`, `EconomyData`, `EconomyService`, `IWallet`, `IPlayerEconomy`, `IIncomeSource`, `IIncomeObserver`, `TeamIncomeSource`, new `StationIncomeSource`, `MiningPool`, `StationIncome` |
| `Battle/Economy/Production` | same | `UnitRequest` + 9 requests, `UnitRequestKey`, `UnitRequestKind`, `IUnitRequestFactory`, `UnitRequestFactory`, `ProductionModel` (ex `PlayerFactionModel`), `IProductionModelObserver`, `ProductionQueueItem`, `ProductionQueueSnapshot`, `ProductionService` (ex `FactionService`), `IFactionService` (R `IProductionService`), new `PurchaseLimits`, `SecondStationLevelModel`, `IFactionLevelObserver`, `StationLevelData`, `IProductionAccess` (+ 2 impls if plan 10 agrees) |
| `Battle/Economy/Research` | same | `FactionResearchModel`, `IFactionResearchModelObserver`, `ResearchType`, `ResearchStat`, `ResearchEffect`, `ResearchLineData`, `ResearchTierData`, `FactionResearchWrapper` |
| `Battle/Economy/Factions` | same | `FactionCatalog`, `FactionDefinition`, `FactionRoster`, `FactionData`, `FactionDataWrapper`, `SquadronFactionDataWrapper`, `FactionDisplayNames` (until FS phase 3) |
| `Battle/Economy/Reinforcement` | same | `ReinforcementModel`, `IReinforcementModelObserver`, `ReinforcementData`, `ReinforcementDeployment` (new, from service), `IReinforcementPlacement` + 5 impls, `ReinforcementPlacementFactory`, `ReinforcementPreviewFactory`, `UnitSpawnView` (R `ReinforcementPreview`), `IReinforcementSpawnRule`, `ReinforcementSpawnRule`, `IStructureSpawnClearance`, `StructureSpawnClearance` |
| `Battle/Entities/Shared` | per plan 03 | `ShipType` (beside `UnitTypeId`; agree with plan 05) |
| `Battle/Players` | per plan 03 | `FactionType` (beside `PlayerSlot`, which stores it; Menu and Networking read it) |
| `Core` | per plan 01 | `IconEntry` (ex `TooltipIconEntry`) |
| `Ui/Hud/Production` | `EmpireAtWar.Ui.Hud` (plan 19 decides) | `ProductionUi`, `ProductionUiController`, `IProductionPresenter`, `ProductionCardUi`, `ProductionClassFilterButton`, `FactionProductionMenus`, `IFactionProductionMenusProvider`, `ResearchBuffIcon`, `ResearchTooltipContent`, new `ProductionTooltips`, new `ProductionTutorialMarks`, `BuildQueueUi`, `BuildQueueUiController`, `IBuildQueuePresenter`, `IBuildQueueCancelObserver`, `BuildPipelineView`, `PipelineView`, (`LargeResearchTiles` if kept) |
| `Ui/Hud/Economy` | same | `EconomyUi`, `EconomyUiController` |
| `Ui/Hud/Reinforcement` | same | `ReinforcementUi`, `ReinforcementUiController`, `IReinforcementPresenter`, `IReinforcementPanelObserver`, `ReinforcementCardUi` (ex `SpawnShipUi`), `IReinforcementCardHost` (ex `IReinforcementVisitor`), new `ReinforcementDragPlacement`, `ReinforcementFacing`, `IReinforcementDeployInput` + impl (or `Platform/Input`, plan 12), `SpawnAreaOverlay` (plan 05) |
| `Ui/Hud/Heroes` | same | `HeroUi`, `HeroIconUi`, `HeroUiController`, `IHeroPresenter` |
| EnemyAi (plan 16) | per plan 16 | AI fleet-jobs asset reference (F3) |

### 2. Rename map

- `PlayerFactionModel → ProductionModel`; `IPlayerFactionModelObserver → IProductionModelObserver`
- `FactionService → ProductionService`; `IFactionService → IProductionService`
- `IEconomyProvider → IPlayerEconomy` (`AddProvider → AddIncomeSource`, `RemoveProvider → RemoveIncomeSource`, `RecalculateIncome(x) → RecalculateIncome()`); `IIncomeProvider → IIncomeSource`; `IIncomeRate → IIncomeObserver`
- `FactionUi → ProductionUi`; `FactionUiController → ProductionUiController`; `IFactionPresenter → IProductionPresenter`; `FactionUnitUi → ProductionCardUi`; `FactionTypeFilterButton → ProductionClassFilterButton`
- `ShipBuildUi → BuildQueueUi`; `ShipBuildUiController → BuildQueueUiController`; `IShipBuildPresenter → IBuildQueuePresenter`
- `SpawnShipUi → ReinforcementCardUi`; `IReinforcementVisitor → IReinforcementCardHost` (`Handle → Select`; plan 01 proposed `ISpawnShipRowHost` — same idea, name follows the card rename); `ISpawnShipUi` deleted
- `UnitSpawnView → ReinforcementPreview`; `TooltipIconEntry → IconEntry`
- All new names: 0 existing uses (grep, 2026-12-02).

### 3. Splits and merges (actor named)

1. **Shared production rules (actor: game designer, production rules)** — merge justified by C12: `14685b67e`, `150c8e253`, `fc774bb4c` changed human and AI copies together.
   - New pure static `PurchaseLimits`: `GetQueueLimit`, `MAX_ACTIVE_PIPELINES`, `GetPurchaseLimit` (unique/structure), `UsesCapacity`, `IsUnlocked(data, mainLevel, secondLevel)`, `NeedsHostBase`, `CanUpgradeSecondStation`.
   - `ProductionModel`, `ProductionService`, `ProductionUiController`, `EnemyUnitLimitModel`, `EnemyBuildQueue`, `EnemyFactionController`, `EnemyProductionStrategy`, `EnemySuperWeaponController` call it. R9/R10/R11 differences become explicit parameters or are removed after the user answers open question 2.
2. **One station income source** (F2): `StationIncomeSource` replaces `FactionService.Income` and `EnemyFactionController.Income`.
3. **One spend API** (R12): `EnemySuperWeaponController` spends through `IWallet`; `IWallet` gets `TrySpend(int price)`/`Refund(int price)` overloads or the super weapon builds a `SuperWeaponUnitRequest`.
4. **One production path for AI (later, plan 16 + this plan)**: AI queues through `ProductionModel` and subscribes to `UnitCompleted` for its deploy logic (waves, capacity holds, forward spawn stay AI). Blocked by: AI holds finished ships in its queue (`HoldForCapacity`, waves) — needs a "completed, awaiting deploy" reserve like the human `ReinforcementModel`. Size: large; only after step 1 proves the rules equal.
5. **`ReinforcementService` (454)** → `ReinforcementDeployment` (Battle; authority: `Add`, `Deploy`, reserve lookup, capacity/placement events; implements `IReinforcementCommandHandler`) + `ReinforcementDragPlacement` (Ui/Hud; human input: preview lifecycle, facing, pin, hazard tooltip, cancel focus, submit command). Drag state from `ReinforcementModel` moves into the drag class (F8).
6. **`ProductionUi` (588)** → view + `ProductionTutorialMarks` (tutorial actor); card-set and visibility decisions → presenter (`IsCardShown`, availability tuple). Tooltip text → `ProductionTooltips`.
7. **`PlayerFactionModel`** loses selection (F7). No further split: queue, limits and level change for one actor.
8. **`FactionDefinition`** loses `fleetJobs` (F3, AI designer).

### 4. Interfaces (C6)

- Delete: `IReinforcementPool` (1 impl, same feature), `ISpawnShipUi` (1 impl), `IReinforcementService` (after the drag split both sides sit in `Ui/Hud/Reinforcement`), `UnitLimitKey` (struct), members `IFactionService.ChangeSelection`/`CloseSelection`, `IPlayerFactionModelObserver.IsUniqueReserved` + selection members; `IIncomeProvider` declarations on `MiningFacility`/`DefendPlatform` (plan 10).
- Keep (boundary or 2+ impls): `IWallet`, `IPlayerEconomy`, `IIncomeSource`, `IIncomeObserver`, `IEconomyModelObserver`, `IFactionResearchModelObserver`, `IProductionModelObserver`, `IFactionLevelObserver`, `IUnitRequestFactory`, `IProductionService`, `IReinforcementModelObserver`, `IReinforcementSpawnRule`, `IStructureSpawnClearance`, `IReinforcementPlacement`, `IReinforcementDeployInput`, `IProductionAccess`, UI presenter interfaces.
- Add: none besides `IIncomeObserver` (widened `IIncomeRate`).

### 5. Dead code (verified by grep, 0 production callers)

- `Services/Reinforcement/SpawnType.cs`; `IFactionService.ChangeSelection`, `CloseSelection` + impls; `IPlayerFactionModelObserver.IsUniqueReserved`; `EconomyModel(EconomyData)` ctor (test-only).
- Needs user answer: `LargeResearchTiles` + `FactionUnitUi.RenderLargeResearchTile` + `ResearchBuffIcon.UseLargeTile` (~110 lines, flag off in prefab); `EconomyData.StartMoneyAmount` (Editor balance only).

### 6. Order of work, fitted to Faction_Scalability

| Wave | Content | FS dependency |
|---|---|---|
| A — now | dead code (§5); F13 throw; F9; F15 file splits; F5 ctor; F1/F2 `StationIncomeSource` + telemetry out; F7 selection out; F12 one key; namespaces + folder moves (§1) for everything except identity enums | none; FS phase 2 edits the same files → do A before FS 2 starts, or after it ends, not in parallel |
| B — now, behaviour-touching | F6 authority unlock + tier check; Proposal 3.1 `PurchaseLimits`; 3.2; 3.3; F11 reinforcement split; F8; UI splits (3.6); move screens to `Ui/Hud` | none; needs Economy/EnemyAi/Ui test runs + user in-game check |
| C — with FS phase 2 | `UnitRequest<ShipType>`/`<SquadronType>` → definition keys; `FactionData` → unit definition purchase block; `ReinforcementData` unit maps deleted; unit class from definition (removes `ShipData` loads in presenter); `ShipType`/`SquadronType` deleted (until then: moved to Shared, wave A) | FS phase 2 |
| D — with FS phase 3 | `FactionType` deleted from `PlayerSlot`; `FactionDisplayNames`, `StationLevelData.stationIcons`, `ReinforcementData.secondStationWrapper`, `MenuFactionSfxService`, `TutorialPreset`, setup defaults → definition fields; F3 AI fleet jobs keyed by definition | FS phase 3 |
| E — after B and C | Proposal 3.4: AI buys through `ProductionModel` | plan 16 |

### 7. Tests affected (not run)

- `Economy`: `EconomyModelTests`, `EconomyTuningTests`, `FactionServiceStationLossTests`, `FactionUnitAvailabilityTests` (also `BattleInput`; tests the presenter unlock rule → rewrite against domain), `PlayerFactionProductionTests`, `ProductionAccessTests`, `ReinforcementDeployableCountTests`, `ReinforcementFacingTests`, `ReinforcementInteractionTests`, `ReinforcementPreviewRotationTests`, `ReinforcementSpawnRuleTests`, `ShipReinforcementUiPrefabTests`, `UnitSpawnViewTests`.
- `EnemyAi`: `EnemyFactionControllerLifecycleTests`, `EnemyProductionDecisionModelTests`, `EnemyStructurePlacementServiceTests`, `EnemyUnitCommanderTests`, `EnemyUnitLimitModelTests`, `RetiredShipRosterTests`.
- `GameFlow`: `BattleSaveServiceTests`, `BattleVictoryModelTests`, `BattleVictoryServiceTests`, `PlayerSaveTests`, `SurvivalGameplayTests`, `BattleDefinitionTests`.
- `Abilities`: `CheatPresenterTests`, `CheatServiceTests`, `SuperWeaponTests`. `Audio`: `FactionAnnouncementTests`, `FactionAudioDomainEventTests`. `Networking`: `SuperWeaponCooldownReplicationTests`.
- `Ui`: `HeroUiControllerLifecycleTests`, `UiCanvasArchitectureTests`, `StationLevelComponentTests`, `EndGameLossCatalogTests`, `ControlGroupPreviewTests`. `BattleInput`: `PointerOverUiTests`, `SelectionInputTests`.
- `Core`/`Composition`: `PlayerCoreInstallerTests`, `RealEntityCompositionTests`, `SerializedReferenceTests`, `BattleAssetPreloaderTests`. `Balance`: `BalanceInventoryTests`. Others: `WeaponTaxonomyTests`, `CarrierDeploymentTests`, `DefendPlatformTests`, 4 hero squadron tests (`DarthVaderSquadronTests`, `LukeRedSquadronTests`, `QuasarFireHangarTests`, `SeparatistGinivexHeroTests`).
- New tests for B: authority rejects a locked unit and a wrong research tier; `PurchaseLimits` cases built from local inputs (no shipped balance numbers); `StationIncomeSource` equals today's `StationIncome.Get` for human and AI.

## Risks

- **MonoBehaviour renames** (`FactionUi`, `FactionUnitUi`, `FactionTypeFilterButton`, `ShipBuildUi`, `SpawnShipUi`, `UnitSpawnView`) are on prefabs (`CoreGameUi.prefab`, reinforcement card, ~all preview prefabs). Rename file + class + `.meta` only through Unity-aware tooling, or references break.
- **F6 changes behaviour**: any path that today buys above level (cheats, tutorial money floor, network clients) gets rejected. Check `CheatService`, `TutorialDirector` before enabling.
- **R9/R10/R11 divergence may be intended AI policy**; unifying changes AI build order. User decision first.
- **FS phase overlap**: wave A and FS phase 2 touch the same ~40 files (`FactionData`, requests, `ReinforcementData`). Run them sequentially.
- **Saves/network ids**: deleting enums without stable ids breaks old saves (`UnitRequestSave.key`, `UnitSave`, hangar migrations) and the wire format.
- `ReinforcementService` split touches the online deploy path (`DeployReinforcementCommand` host apply) → needs a multiplayer smoke test by the user.

## Open questions

1. UI placement: accept `Ui/Hud/<Feature>` for all feature HUD panels (this plan, plan 05 overlay), or keep them beside the feature?
2. R9/R10/R11: should AI and human share one rule for (a) unlock by max(main, second) station level, (b) second-station upgrades capped at the main level, (c) second station needs level 2?
3. Population: human reserve has no purchase cap; AI may pay for 2 × fleet cap (`RESERVE_FLEETS = 1`). Intended difference or same rule?
4. `LargeResearchTiles` ("Temporary research layout", off in prefab): delete or make default?
5. `FactionDefinition.fleetJobs`: move AI tuning into an EnemyAi asset keyed by faction (F3), or accept the edge as data-only?
6. `EconomyData.StartMoneyAmount`: delete (battle definitions own starting money) or keep for Editor balance tooling?
7. FS phases 2–3: confirm each definition keeps a stable persisted id equal to today's enum value (saves, network).
8. Names: `ProductionModel`/`ProductionService`/`ProductionUi` — acceptable, or keep "Faction"?

## todo answers

- `Entities/Faction/Model/ShipType.cs:3` — `//todo: not scalable - refactor`
  - **Agree.** 81 values across 4 factions; 11 "add ship" commits since 2026-11-15; each edits the enum plus ~6 files (FS problem list).
  - **Answer:** [[TODOs/Refactoring/Faction_Scalability]] phase 2 replaces it with `ShipDefinition` assets. This review only moves `ShipType` to `Battle/Entities/Shared` (wave A, agrees with plan 05) and adds one requirement to phase 2: keep a stable numeric id per definition (persisted in saves and commands).
  - FS note is stale: its problem list says `ShipType (21)`; the Resolute/Republic aura it names lives in dead `FleetCommandService` (now also HomeOne/Rebellion).
- No other `todo` / `todo:review` in scope (`grep -niE "todo"` over the 7 folders + `Services/Station`, 2026-12-02).

## Not verified

- Reference counts are whole-word grep file counts (comments included); Serena not used.
- F6 authority gap: from code reading; not reproduced with a crafted command.
- F6 research tier mismatch: Likely; depends on data `MaxCount` for research lines.
- R11 human second-station `AvailableLevel` value in data not checked.
- Whether `IAssetService.Load<ShipData>` in `FactionUiController.GetUnitClass` is cached (perf impact).
- Diagram (procedure step 8) not generated: needs the Unity Editor.
- Plan 10 side of `IProductionAccess` not read (plan 10 not finished).
