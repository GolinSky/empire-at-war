---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 11 Abilities, Super Weapons, Cheats — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only (2026-12-02); follows `Phase 4 — review procedure`, `User decisions`, `Decisions after batch 1/2`. Builds on [[TODOs/Refactoring/Clean_Architecture_Review/03_Entity_Core - Facade Audit]], [[TODOs/Refactoring/Clean_Architecture_Review/05_Ship]], [[TODOs/Refactoring/Clean_Architecture_Review/07_Combat]], [[TODOs/Refactoring/Clean_Architecture_Review/04_Game_Flow]]. Contracts reference: [[Architecture/Ship_Ability_Readiness_Targeting_And_Lifecycle]].

## Scope

- `Services/ShipAbilities` (91 files), `Entities/SuperWeapon`, `Services/SuperWeapons`, `Entities/Cheats`, `Services/Cheats`.
- Measured: **123 files / 7,236 lines**, all read in full.

## First-pass leads (verdicts)

- **Changed** — "265 references to Entity Core". Abilities use 21 facades; the heavy ones are `IShipAbilityFacade` (68 files incl. declarers), `IEntityTransformFacade`, `ICombatModifiersFacade`, `IUnitOrderObserverFacade`, `IHealthFacade`. Per-ability list → `Ability table`.
- **Confirmed** — cycle `Services/ShipAbilities ↔ Entities/Ship`: only through `ShipAbilitySlot`, `ShipAbilityState`, `ICompositeBeamFacade` (agree with plan 05; moving them breaks it).
- **Confirmed** — strategy shape is good: one `ShipAbilitySettings` subclass per ability creates its `IShipAbility`; 9 optional interfaces carry rules (readiness, target rule, priority, auto use…).
- **Changed** — "`ShipAbilityId` switches (2 files)": no `switch` on `ShipAbilityId`. Real id special cases: `ShipOrderRunner` (Cloak ×5, Interdict ×1), `AudioDialogShipComponent` (HarmonicBomb), installers (Cloak, Interdict, CompositeBeam, Xyston, beacons, LockSFoils — AGENTS-prescribed gating), save migration (`AbilitySlotSave`, `BattleSaveValidator` — data migration, fine). Concrete-type checks: `ShipAbilityService.Start` on `ConcentrateFireAbility`, `ShipAbilityDefinition.CanPlayerCancel` on `GravityWellSettings`.
- **Confirmed** — `ShipAbilityTooltipContent` knows 8 settings types (radius, superlaser table, windup, disable).
- **Confirmed, out of scope** — `HarmonicBombView`, `IonPulseView`, `GravityWellView`, `IonStunView` live in `Components/ViewComponents` (plan 07 assigns them here; agree).
- **Confirmed** — `SuperWeaponPresenter` 462 lines, 26 ctor params; `SuperWeaponFireService` 341.
- **Confirmed + worse** — cheats are not dev-only: `EconomyModule.ConfigureLocalPlayer` registers `CheatView`/`CheatPresenter`/`CheatService` for every local human in every build (no `#if`); Ctrl+Shift+F12 opens it in release.
- **Confirmed** — `AutoPowerTelemetry` writes CSV files in **every build** (doc comment says so), not only development.

## Inventory

Full table: [[TODOs/Refactoring/Clean_Architecture_Review/11_Abilities - Inventory]].

- Framework 38 types, abilities 52 files (24 settings classes ↔ 28 catalog ids), super weapons 22, cheats 10.
- Rings: domain-like pure C# (`SuperWeaponModel`, `AutoPowerMonitor`, `AutoPowerSituation`, `AbilityTargetClaims`, `IonPulseModel`); application services (`ShipAbilityService`, `AutoPowerDecider`, `AbilityTargetCoordinator`, `SuperWeaponFireService`); presentation (`SuperWeaponPresenter`, views, `CheatView`); infrastructure (`AutoPowerTelemetry`).

## Flows

### Button press → effect (player)

1. `ShipAbilityButtonUi` → `ShipUi` → `IShipUiPresenter.PressAbility(id)` → `ShipUiController` → `ShipAbilityService.Press(selection, id)`.
2. `Press` raises `ManualAction` (→ `PlayerAutoPowerService` holds the ship 2 s). Own cancel → request cancel. No target → `CanActivateNow` → request.
3. Targeted → pending state (`IsWaitingForTarget`, `TargetingChanged`) → `PlayerOrderInputHandler` → `IShipAbilityTargeting.SubmitTarget` → `IsValidTarget` (fog, hostile, rule, range or cast facade).
4. Request → `IPlayerCommandSink.Submit(ShipAbilityCommand)` (plain: ids + enum) → host `AuthorityCommandSink:104` → `IShipAbilityCommandHandler.Execute`.
5. `Execute`: in range → `Activate`; out of range → `IShipAbilityCastFacade.CastAbility` → `ShipOrderRunner` `UseAbility` order → `AbilityApproachState` → arrival → `ShipAbilityService.TryActivate`.
6. `Start`: `ShipAbilityFactory.Create` → `settings.CreateAbility(ShipAbilityDependencies)` → `ability.Start(caster, definition, target)` → `slot.Activate` → `StateChanged`, `Activated`.
7. Host → `HostCombatEventSender` → `ShipAbilityEventMessage` / `ShipAbilityFireMessage` → client `ClientCombatEventReceiver` → `ActivateReplica` / `FireReplica`.
8. `ShipAbilityService.Tick` → `Advance`: death / ion / hazard interruption → completion → duration → `Recover` → `Ready`.

### AI decision → effect

1. `EnemyShipAbilityController.Tick` (host) every `DecisionInterval` (+ stagger) → collect own casters → `AutoPowerDecider.Capture` (`AutoPowerCombatSnapshot.CaptureIfStale`, one grid for all owners).
2. 4 casters per frame → `AutoPowerDecider.Check`: stop rules → busy check → auto-use rules (`ShipAbilityAutoUse`) → `AutoPowerCombatSnapshot.Assess` → role by `AutoPowerSituation.Priority` → 2-check confirmation (urgent shields skip) → `AbilityTargetCoordinator.FindTarget` (claims, ordered target, priority).
3. `_activate` = `ShipAbilityService.TryActivate` (AI) or `TryRequestActivation` (player auto power → command sink) → same `Start` path as step 6 above.
4. Every exit → `AutoPowerTelemetry.Record` (file IO).

## Ability table

Column "Only facades + `CombatModifiers`?" = AGENTS step 6. "Edits outside own files" = what adding a similar ability forces today (S2).

| Ability (ids) | Class → Settings | Uses | Step 6? | Id / type special cases elsewhere | Edits outside own files |
|---|---|---|---|---|---|
| Boost Shields / Engines / Invulnerability (3, 4, 30, 2) | `StatModifierAbility` ← `BoostShieldPower`/`BoostEnginePower`/`InvulnerabilitySettings` | `caster.Modifiers.Add` | yes | save migration only | none |
| Boost Weapon Power (5) | `BoostWeaponPowerAbility` | `Modifiers.Add`, `SetWeaponPowerTiming` | yes | `ShipInstaller` beacons | `CombatModifiers` timing API (exists) |
| Power to Main Batteries (24) | `PowerToMainBatteriesAbility` | `SetMainBatteries`, `Add` | yes | `ShipInstaller` beacons | `CombatModifiers.SetMainBatteries` + weapon reader |
| Full Salvo (19, 35) | `FullSalvoAbility` | `SetFullSalvo` | yes | save migration | `CombatModifiers` + weapon reader |
| Assault (6) | `AssaultAbility` | `Modifiers.Add`, `IAttackFacade`, `IUnitOrderObserverFacade` | yes | — | none; issues orders on replicas too (F4) |
| Concentrate Fire (7) | `ConcentrateFireAbility` | `SetFocusFire`, allies' `IShipAbilityFacade.Modifiers`, `IAttackFacade`, locator | yes | **`ShipAbilityService.Start` type check** | `CombatModifiers.SetFocusFire` |
| Cloak (11) | `CloakAbility` | `SetCloaked` | yes | **`ShipOrderRunner` ×5 `TryCancel(Cloak)`**, `ShipInstaller` cloak visuals | runner + installer |
| Interdict (57) | `GravityWellAbility` + `GravityWellEffects` | `AddMovementAnchor`, `IGravityWellEmitterFacade`, `IBattleAreaWriter`, `IEntitySelectionObserverFacade`, `IReinforcementZoneSource` | yes | **`ShipOrderRunner.Retreat` `TryCancel(Interdict)`**, **`CanPlayerCancel` `is GravityWellSettings`**, installer emitter | runner, definition, installer, `SkirmishScope` (effects) |
| Sensor Jamming (39) | `SensorJammingAbility` | hostile `ICombatModifiersFacade` → `Add/RemoveSensorJamming` | yes | tooltip radius | **`CombatModifiers` const `SENSOR_JAMMING_ACCURACY_MULTIPLIER`** |
| Fighter Coordination (52) | `FighterCoordinationAbility` | allied squadrons' `ICombatModifiersFacade`, `IUnitTypeFacade` | yes | tooltip radius | **`CombatModifiers` consts ×2** |
| Ion Pulse (8) | `IonPulseAbility` + `IonPulseModel` | `IAbilityFacingFacade`, hostile `ICombatModifiersFacade`, `Object.Instantiate(IonPulseView)` | yes (+ VFX) | tooltip disable row | `CombatModifiers.AddIonPulseDisable`; `IFiringShipAbility` replication (generic) |
| Ion Shot (9) | `IonShotAbility` | `ShotEffect` instantiate, target `ICombatModifiersFacade`, vision reveal | yes | tooltip disable row | none |
| Tractor Beam (22) | `TractorBeamAbility` | target `ICombatModifiersFacade`, `BeamShot` | yes | save migration | none |
| Proton / Laser / Executor beam (1, 10, 33) | `ProtonBeamAbility : SustainedBeamAbility` | `IHealthFacade`, `ImpactEffectPresenter`, `WeaponsData`, vision | yes | — | none |
| Composite Beam (25) | `CompositeBeamAbility : SustainedBeamAbility` | + `ICompositeBeamFacade` | yes | installer facade gate | installer |
| Xyston Superlaser (58) | `SuperlaserAbility : SustainedBeamAbility` | + `ICompositeBeamFacade` | yes | installer gate, **tooltip table**, **`UnitCombatProfileCatalog` multiplier copy**, `DamageType` comment | tooltip, AI catalog |
| Lucky Shot (56) | `LuckyShotAbility` | `IAttackFacade`, `IHealthFacade`, `ShotEffect` | yes | tooltip windup | tooltip |
| Seismic Charge (54) | `HarmonicBombAbility` → `HarmonicBombService` + `HarmonicBombEffects` | `ISquadronMembersFacade`, `IHealthFacade`, `IWorldSfxService` | yes | **`AudioDialogShipComponent` interrupt flag**, tooltip radius, `SimulationResetService` | audio comp, tooltip, `SkirmishScope`, reset service |
| Fighter Reinforcements (50), Rapid Deployment (51) | `FighterReinforcementsAbility`, `RapidDeploymentAbility` | `IHangarCommand` | yes | — | none |
| Replenish Wingmen (55) | `ReplenishWingmenAbility` | `IReplenishWingmenFacade` | yes | — | none |
| Lock S-Foils (18) | `LockSFoilsAbility` | `ISFoilsFacade.Model` (**writes a model through a facade**) | partly | `SquadronInstaller` gate | installer |

- Verdict: **no ability reaches weapon or component internals**. All go through facades or `CombatModifiers` (plan 07 agrees). Exceptions: Lock S-Foils writes `SFoilsModel` via a facade property; beam/shot abilities instantiate Combat shot prefabs directly (accepted: same as weapons).
- Fixed edit sites for **every** new ability: `ShipAbilityId` (enum value), `ShipAbilityCatalog.asset` entry, `ShipSfxData` audio profile (data), ship/squadron data `Abilities` list. Optional by kind: `CombatModifiers` mutator (new effect kind), `ShipAbilityTooltipContent` (new stat row), installer (entity part), `SkirmishScope` (shared effect service), `SimulationResetService` (pooled state).

## Contracts

### Exposed

| Contract | Consumers (prod) | Both-side check | Verdict |
|---|---|---|---|
| `IShipAbilityFacade` | 68 files: Abilities 52, Ship 5, Squadron 2, Networking 3, Tutorial 3, ShipUi 1, Saves 1, Audio 1, Enemy 2 | fat: `Slots`, `Modifiers` (dup of `ICombatModifiersFacade`), `WorldPosition`, `Entity` (resolves via locator, throws after removal), `EntityId`, `Health` (dup of `IEntity.HealthModel`), `RadarRange`, `PicksStrikecraft` | S (F5) |
| `IShipAbilityCastFacade` | `ShipAbilityService` | impls `ShipOrderFacade`, `SquadronOrderFacade` | R `IAbilityCastFacade` (plan 03) |
| `IShipAutoPowerFacade` | Abilities 4, ShipUi, Enemy, Saves, Tutorial | impl `ShipAutoPowerFacade` (Ship folder) | K; impl M → Abilities |
| `IAbilityFacingFacade` | `IonPulseAbility`, BattleService | impl `ShipOrderFacade` | K, M → Abilities |
| `ICompositeBeamFacade` | 2 abilities | impl in Ship | M → Abilities (plan 05) |
| `IShipAbilityTargeting` | 9 (Orders, Input, UnitActions, CinematicCamera, SuperWeapon, Tutorial, UnitOrderFeedback) | 1 impl | K (feature boundary) |
| concrete `ShipAbilityService` | 14 outside: Ship runner, Squadron, ShipUi, Networking 3, Saves, Tutorial 2, Enemy, Audio, Notifications, BattleService | Ui/Networking naming Battle is allowed direction | K; picker split narrows UI callers (F1) |
| `ShipAbilitySlot` (+ `ShipAbilityState`) | ShipUi 7, Networking 3, Saves, Tutorial, Audio, Ship, Squadron | `internal` setters driven by the service | K, M → Abilities |
| `ShipAbilityDefinition`/`Settings` (SerializeReference) | Tooltip, Enemy (`UnitCombatProfileCatalog`) | tooltip + AI read concrete settings | F9 |
| `ISuperWeaponFireService` | PlayerCommands, Enemy, presenter | ok | K |
| `SuperWeaponModel` / `ISuperWeaponModelObserver` | Saves 2, Networking, PlayerCommands, Tutorial 2, Notifications, Cheats | carries `IsCooldownDisabled` cheat flag | F16 |
| `ISuperWeaponOrigin(Registry)` | `Entities/Planet` | D2-correct plugin | K |

### Consumed (followed into code)

| Contract | Owner | Use | Note |
|---|---|---|---|
| `CombatModifiers` (concrete, 13 named effect mutators) | Combat (plan 07) | every buff/debuff | AGENTS step 6; ability tuning consts inside it (F7) |
| `IPlayerCommandSink`, `ShipAbilityCommand`, `IShipAbilityCommandHandler`, `PlayerCommandHandlers` | Orders (PlayerCommands) | request path | handler iface owned by PlayerCommands (D2-correct); service self-registers in its ctor (`RegisterAbilities(this)`) |
| `ForceComposition`, `ForceCompositionBuilder`, `UnitCombatProfileCatalog`, `UnitCombatProfile`, `CombatMatchup` | **EnemyAi** | `AutoPowerCombatSnapshot.Assess` force rating | Battle → EnemyAi (F6) |
| `ImpactEffectPresenter`, `WeaponsData`, `ShotEffect`, `BeamShot`, `BoltFlightBatch` | Combat | beams, shots, salvos | K (plan 07 renames presenter `ImpactEffects`) |
| `IVisionService`, `IMatchSession`, `IPlayerRelations`, `IEntityLocator` | Vision, Players, Shared | rules + authority | K |
| `IBattleAreaWriter`, `IReinforcementZoneSource`, `ReinforcementZone` | SpawnBlocking, Map | Interdict | K |
| `IShipSfxService`, `IWorldSfxService`, `IAudioService`, `ShipSfxData`, `ShipSfxSources` | Platform/Audio | bombs, salvos | `SuperWeaponFireService` owns an `AudioSource` and plays directly (plan 21 user rule: service decides) |
| `IConfirmPopupService`, `IInputLock` | Ui, Input | `OrbitalConstructionCancellation` | Battle-placed class names Ui (F14) |
| `ISettingsService`, `SkirmishStateModel` | Platform/Settings, Flow | `PlayerAutoPowerService` gate | K |

### C4 check (plain data where data leaves the battle)

- Compliant: `ShipAbilityCommand` (ids, enum, bools), `ShipAbilityEventMessage`, `ShipAbilityFireMessage` (`Vector3`, floats), `SuperWeaponFiredMessage`, `FireSuperWeaponCommand`, `AbilitySlotSave` (id, state, float). Mappers `Capture(slot)` / `From(slot)` sit beside the format (accepted as in plan 04).
- **Exception (confirms plan 03 exc. 2):** `SuperWeaponSalvoSave.Restore(IEntityLocator, SuperWeaponData)` resolves `IEntity` and creates a `GameObject`; `SuperWeaponStunSave.Restore(IEntityLocator)` resolves `IEntity` + `ICombatModifiersFacade`. Fields are plain; behaviour is in the DTO. Fix: move both `Restore` bodies into `SuperWeaponCombatSaveSource` (the mapper already owns `Capture`), or into `SuperWeaponFireService.RestoreSalvo(type, targetId, …)` taking plain values.
- Telemetry: `AutoPowerTelemetry.Record` takes live `IEntity`/facades but writes strings → only strings leave; compliant for data, wrong place for IO (F8).

## Findings

| # | Rule | File / evidence | Finding | Fix |
|---|---|---|---|---|
| F1 | S1, C8, AGENTS 200-line | `Services/ShipAbilities/ShipAbilityService.cs` (500) | 3 actors: local player pick (`Press`, `SubmitTarget`, `PruneTargeting`, pending state, 5 UI events — commit `ef0a9bb4e` targeting input lock), authority runner (`Execute`, `Advance`, cancel), network replica (`ActivateReplica`, `RestoreReplicaState`, `StopForRebuild`, `FireReplica` — `2066d6b48`) | Extract `ShipAbilityTargetPicker : IShipAbilityTargeting` (~130 lines, actor: player input/UI). Service keeps runner + replica (same `_running` state, A3). Picker calls `ShipAbilityService.CanTarget`/readiness |
| F2 | S3 | `ShipAbilityService.cs:377` `if (ability is ConcentrateFireAbility concentrateFire)` | concrete-type special case to pass `automatic`/`issueOrders` | Pass a start context to all abilities: `IShipAbility.Start(caster, definition, target, ShipAbilityStart start)` with `{ Automatic, IsReplica }` (24 impls, mechanical) — also fixes F4 |
| F3 | S3, S2 | `ShipAbilityDefinition.cs:40` `settings is GravityWellSettings`; `ShipOrderRunner.cs:227,241,392,408,426` `TryCancel(Cloak)`, `:434` `TryCancel(Interdict)` | game rules "end on attack orders" / "end on retreat" keyed on ids | Settings declare it: `virtual bool OwnerMayCancel`, `virtual AbilityEndRule EndsOn` (`AttackOrder`, `Retreat`); runner calls `abilities.EndOnOrder(caster, UnitOrderType)` once per order method |
| F4 | A3 (one rule, 3 forms) | `AssaultAbility.Start` (always issues `Attack`), `LuckyShotAbility.Start` (`_session.IsAuthority`), `ConcentrateFire` (`issueOrders: !replica`) | "replicas never issue orders" written 3 ways; Assault issues on replicas (Likely, not verified at runtime) | `ShipAbilityStart.IsReplica` (F2) |
| F5 | S4, C11 decision | `Entities/BaseEntity/EntityFacades/IShipAbilityFacade.cs` | fat facade; `Modifiers`, `Health` duplicate `ICombatModifiersFacade`/`IEntity.HealthModel`; `Entity` returns own entity via locator (throws after removal → workaround comment in `EnemyShipAbilityController:29`) | Split (Proposal, Interfaces) |
| F6 | D1 (Battle → EnemyAi) | `AutoPowerCombatSnapshot.cs:4,11,24–31` | auto power (player feature) rates forces with EnemyAi types | Move force rating (`UnitCombatProfile`, `UnitCombatProfileCatalog`, `ForceComposition`, `ForceCompositionBuilder`, `CombatMatchup`) to `Battle/Combat/Rating` — it is a combat rule both sides use (coordinate plan 16) |
| F7 | S2, CCP (confirms plan 07 F10) | `CombatModifiers.cs:16–18` | Fighter Coordination ×2, Sensor Jamming ×1 tuning are consts in Combat; their settings classes hold none | Pass multipliers from `FighterCoordinationSettings`/`SensorJammingSettings` (`AddFighterCoordination(speed, accuracy)`). Fleet Command ×6 is not an ability (`FleetCommandService`) → plan 07 |
| F8 | D5, X1, main F9 | `AutoPowerTelemetry.cs` | static file writer, scene hooks, runs in release ("Every build") | Move to `Platform/Diagnostics/Telemetry`; gate `#if UNITY_EDITOR \|\| DEVELOPMENT_BUILD` or a settings flag (open question 3) |
| F9 | A4 true duplication, S2 | `Services/Enemy/UnitCombatProfileCatalog.cs:112–128` `SuperlaserMultiplier` vs `SuperlaserSettings.GetDamageMultiplier`; `Entities/Tooltip/ShipAbilityTooltipContent.cs:44–67` | AI and tooltip switch on concrete settings; superlaser class table copied | Settings expose data through optional interfaces: `IShipAbilityEffectRadius`, `IShipAbilityTooltipStats { AddStats(List<TooltipStat>) }` (plain strings/values, no UI types), `IShipAbilityDamageRate` for AI. AI calls `GetDamageMultiplier(ShipClass)` overload |
| F10 | S1, AGENTS UI MVP naming | `Entities/SuperWeapon/Controller/SuperWeaponPresenter.cs` | 462 lines, 26 ctor params, actors: HUD rows (UI), purchase blocker rule (economy, duplicated `FactionUiController:157` level rule), tooltip text (UI copy), announcements (audio) | R `SuperWeaponUiController`; extract `SuperWeaponTooltipContent` (static, like `ShipAbilityTooltipContent`) and move `HandleFired`/announcements to an audio notifier beside `SuperWeaponNotifier`; effective station level → `PlayerFactionModel` (plan 13) |
| F11 | S3 | `SuperWeaponFireService.cs:238` `salvo.Type != SuperWeaponType.IonCannon`; presenter `BuildTooltip` switch on type | weapon-specific rules in code | `SuperWeaponProfile.PlaysOrbitalHit` (bool) + `DisplayName`/`EffectText` in data |
| F12 | S5 / service locator | `ShipAbilityDependencies` (10 deps incl. concrete `HarmonicBombService`, `GravityWellEffects`) | every new shared effect service edits this bag | Accept (strategies created from SerializeReference data cannot use the container). Record as known exception |
| F13 | AGENTS no silent null | `GravityWellSettings.cs:163,177` `Zones != null`, `Vision != null`; `UnitCombatProfileCatalog:109` `_abilities == null`; `SuperWeaponPresenter` `_economy != null` ×4 (injected `null` by `SuperWeaponsModule:47`) | optional deps masked by null checks | Deps are always registered in battle → drop checks; presenter: separate `bool canPurchase` from feature flag instead of null economy |
| F14 | D1 (Battle → Ui) | `Services/SuperWeapons/OrbitalConstructionCancellation.cs` | confirm popup + input lock flow in a Battle service folder | M `Ui/Hud/SuperWeapons`; only caller besides presenter is `Entities/Faction` UI |
| F15 | release safety, X5 | `EconomyModule.cs:52–58`, `HumanPlayerScope:64` | cheat panel + services registered for every local human, every build; Ctrl+Shift+F12 opens it in release; cheats mutate `EconomyModel`, `ReinforcementModel`, factories directly, **bypassing `IPlayerCommandSink`** → host can cheat online; client edits only local state (Likely desync, not verified) | Register under `#if UNITY_EDITOR \|\| DEVELOPMENT_BUILD` (as `EnemyEconomyDebugView` already is, same module line 80) and refuse in online matches |
| F16 | production carries cheat state | `CheatPresenter.cs:19,79` `SUPER_WEAPON_COOLDOWN_DISABLED_BY_DEFAULT = true`; `SuperWeaponModel.IsCooldownDisabled` | with F15, **every battle starts with the 120 s orbital cooldown off for the local human** (commit `9cc7d6515`, 2026-11-29, "on at battle start") | Default `false` or dev-only (open question 1). Cheat-only members on production types: `SuperWeaponModel.SetCooldownDisabled`, `IFactionService.ForceUpgradeStation`, `IEnemyStationCheat` on `EnemyFactionController` + `IPlayerRegistry.Register/GetAiStationCheat` |
| F17 | AGENTS UI MVP | `SuperWeaponsView` raises events the presenter subscribes to; `CheatView` same | AGENTS: view forwards input to `IXPresenter` | Accept for now (C5: structure fine); rename only (Proposal) |
| F18 | X9, main F7 | namespaces `EmpireAtWar.Entities.SuperWeapons(.Ui/.Controller)`, `EmpireAtWar.Presenters.Cheats`, `EmpireAtWar.Views.Cheats`, `EmpireAtWar.Utils` (`DebugRangeCircle*` in `Services/Cheats`), `HarmonicBombService` ns `Services.ShipAbilities` in `Abilities/HarmonicBomb` | namespace ≠ folder | follow Proposal |
| F19 | C2 decision | unused `using VContainer;` in `SuperWeaponFireService`, `CheatPresenter`, `SuperWeaponPresenter`; `[Inject]` ctor pick in `ShipAbilityService:58` (plan 02) | pure C# imports container | delete usings; ctor pick → registration lambda (plan 02) |
| F20 | dead code | `AutoPowerCombatSnapshot.Decide` (Serena: only `RealEntityCompositionTests:675`) | test-only API | D; test calls `Assess(...).Power` |
| F21 | one type per file | `CheatService.cs` (`ICheatService`) | — | split |
| F22 | smell | `IonPulseAbility.Disable` `AddShieldSuppression(0f); RemoveShieldSuppression();` | side-effect pair to reset regen delay; reader cannot tell intent | `CombatModifiers.ResetShieldRegenDelay()` (plan 07) — verify intent first |
| F23 | A3? (open) | ion disable has 2 mechanisms: `AddIonPulseDisable` counter (Ion Pulse/Shot) vs `SetIonDisabled(bool)` (super weapons) | two overlapping stuns may clear each other (`SetIonDisabled(false)` while a pulse stun runs) — Likely, not verified | check in plan 07; one counter API |

- `Time.timeScale` writers in scope: **none**.
- Dependency test seeds (Battle must not name Ui / Networking / EnemyAi): F6 (EnemyAi), F14 (Ui). `NetworkStatusCheatPresenter → Services.Networking.Diagnostics` is fine once cheats sit in `Platform/Diagnostics`.

## SRP + Common Closure (C8)

| Group | Recent changes (git) | One group per change? | Actors | Verdict |
|---|---|---|---|---|
| `ShipAbilityService` | `c691c6745` target coordinator, `00289bca2` ordered auto-cast, `ef0a9bb4e` targeting input lock, `2066d6b48` Ion Pulse replica fire, `2ea42bf2c` Interdict | No: input-lock change and replica change hit the same file | 3 (F1) | S |
| Auto power (`AutoPower*`, `AbilityTarget*`, `PlayerAutoPowerService`) | `286993b0c`, `15e7b9115`, `c691c6745`, `6c7c0b735`, `7b22a72e0` | Yes, plus `EnemyShipAbilityController` | one (automatic ability behaviour; AI and player share it by design) | K, own sub-folder |
| Per-ability folders | `446940179` beams vs squadrons, `319681b12`/`1f7a80851` seismic, `578f1b9ec` superlaser | Mostly; superlaser also hit `UnitCombatProfileCatalog`, tooltip; seismic hit `SimulationResetService`, `DamageType` | one each (ability design) | K; F9 removes 2 outside edits |
| Super weapons (model, fire, presenter, views) | `4cea2d2ea` research tiers, `76106445d` cancellation, `9cc7d6515` cheat toggle, `7e1a736da` orbital VFX, `1940d5dd8` telemetry | No: presenter changes for economy, UI, audio; model changed for a cheat | 3–4 | split UI out (F10, F14), cheat flag out (F16) |
| Cheats | `ca29787a1`, `4090fe91a`, `dff5d8082`, `64e707cdd`, `91dc7da50` | Yes (view + presenter + service each time) | one (developer/tester) | K together, dev-only |

## Proposal

### Target folders and namespaces

| Target folder | Namespace | Types |
|---|---|---|
| `Battle/Abilities` | `EmpireAtWar.Battle.Abilities` | `IShipAbility` + 9 optional ifaces, `IStoppable/Completable/Advancing/Firing/ReplicaPersistentShipAbility`, `ShipAbilityStart` *(new)*, `ShipAbilityDefinition`, `ShipAbilitySettings`, `ShipAbilityCatalog`, `ShipAbilityId`, `ShipAbilitySlot`, `ShipAbilityState`, `ShipAbilityService`, `ShipAbilityTargetPicker` *(new)*, `IShipAbilityTargeting`, `ShipAbilityRange`, `ShipAbilityFire`, `ShipAbilityDependencies`, `IShipAbilityFactory`, `ShipAbilityFactory`, `AbilityTargetSharing`; facades `IAbilitySlotsFacade` *(new)*, `IAbilityCasterFacade`, `IAbilityCastFacade`, `IAbilityFacingFacade`, `IShipAutoPowerFacade`, `ICompositeBeamFacade`, `IGravityWellEmitterFacade`; impl `ShipAutoPowerFacade` (plan 05) |
| `Battle/Abilities/AutoPower` | same | `AutoPowerDecider`, `AutoPowerMonitor`, `AutoPowerCombatSnapshot`, `AutoPowerSituation`, `AutoPowerRole`, `AutoPowerReason`, `AutoPowerShieldLoss`, `AutoPowerTuning`, `PlayerAutoPowerService`, `AbilityTargetCoordinator`, `AbilityTargetClaims`, `ShipAbilityAutoUse` |
| `Battle/Abilities/Effects/<Ability>/` | same (no sub-namespace) | today's 24 ability folders unchanged + `StatModifierAbility`, `SustainedBeamAbility`; VFX from plan 07: `GravityWellEmitter`, `GravityWellView`, `HarmonicBombView`, `IonPulseView`, `IIonPulseView`, `IonStunView` |
| `Battle/Abilities/SuperWeapons` | same | `SuperWeaponType`, `SuperWeaponState`, `SuperWeaponModel`, `ISuperWeaponModelObserver`, `SuperWeaponTargetingModel`, `SuperWeaponData`, `SuperWeaponProfile`, `SuperWeaponCatalog`, `ISuperWeaponFireService`, `SuperWeaponFireService`, `SuperWeaponSalvo`, `SuperWeaponStun`, `SuperWeaponCooldownService`, `ISuperWeaponOrigin`, `ISuperWeaponOriginRegistry`, `SuperWeaponOriginRegistry` |
| `Battle/Combat/Rating` (plan 07/16) | `EmpireAtWar.Battle.Combat` | `UnitCombatProfile`, `UnitCombatProfileCatalog`, `ForceComposition`, `ForceCompositionBuilder`, `CombatMatchup` (F6) |
| `Ui/Hud/SuperWeapons` | `EmpireAtWar.Ui.Hud` | `SuperWeaponUiController`, `SuperWeaponsUi`, `ISuperWeaponsUi`, `ISuperWeaponsUiProvider`, `SuperWeaponButton`, `SuperWeaponTooltipContent` *(new)*, `OrbitalConstructionCancellation` |
| `Ui/Hud` (plan 19) | per plan 19 | `ShipAbilityTooltipContent` (stays where tooltips live; stops naming settings types, F9) |
| `Platform/Diagnostics/Telemetry` | `EmpireAtWar.Platform.Diagnostics` | `AutoPowerTelemetry` (plan 07 F7 shared path helper) |
| `Platform/Diagnostics/Cheats` (dev-only registration) | same | `CheatsUi`, `ICheatsUi`, `CheatsUiController`, `NetworkStatusCheatUiController`, `ICheatService`, `CheatService`, `CheatWorldService`; `HintCheatPresenter` (plan 20) joins here |
| `Platform/Diagnostics/RangeDebug` (always compiled) | same | `RangeDebugModel`, `IRangeDebugObserver`, `DebugRangeCircle`, `DebugRangeCircleFactory` — `WeaponComponent`/`RadarComponent` inject them, so they cannot be `#if`-stripped without editing Combat/Vision |
| `Platform/Saves` (plan 18) | per plan 18 | `SuperWeaponSalvoSave`, `SuperWeaponStunSave` without `Restore` |

- Home question from the brief: super weapons go to `Battle/Abilities/SuperWeapons` (game rules, model, fire); only the screen goes to `Ui/Hud`.
- Answer for cheats: own feature `Platform/Diagnostics/Cheats`; registrations wrapped in `#if UNITY_EDITOR || DEVELOPMENT_BUILD` inside `EconomyModule.ConfigureLocalPlayer`. Code may still compile in release (no asmdef, C9); the registration gate is enough and matches `EnemyEconomyDebugView`.

### Rename map

| Old | New | Required? |
|---|---|---|
| ns `EmpireAtWar.Services.ShipAbilities(.Abilities)`, `EmpireAtWar.Entities.Ship.Abilities` (slot/state/facades), `EmpireAtWar.Entities.SuperWeapons`, `EmpireAtWar.Services.SuperWeapons` | `EmpireAtWar.Battle.Abilities` | yes, with the move; **24 settings classes need `[MovedFrom]`** (risk 1) |
| `IShipAbilityFacade` | `IAbilityCasterFacade` (+ new `IAbilitySlotsFacade`) | yes (plan 03) |
| `IShipAbilityCastFacade` | `IAbilityCastFacade` | yes (plan 03) |
| `SuperWeaponPresenter` | `SuperWeaponUiController` | yes (AGENTS) |
| `SuperWeaponsView`, `ISuperWeaponsView`, `ISuperWeaponsViewProvider` | `SuperWeaponsUi`, `ISuperWeaponsUi`, `ISuperWeaponsUiProvider` | yes (AGENTS `XUi`) |
| `CheatView`, `ICheatView`, `CheatPresenter`, `NetworkStatusCheatPresenter` | `CheatsUi`, `ICheatsUi`, `CheatsUiController`, `NetworkStatusCheatUiController` | yes (AGENTS: no View/Presenter names) |
| `IonPulseModel` | `IonPulseWave` | optional (not a `Model`) |
| VFX `*View` (plan 07 rule) | `GravityWellRingVfx`, `HarmonicBombVfx`, `IonPulseVfx`, `IonStunFieldVfx` | optional (plan 07 open question 3) |
| `HarmonicBombService` | keep (a battle service) | — |
| new names `ShipAbilityTargetPicker`, `ShipAbilityStart`, `IAbilitySlotsFacade`, `SuperWeaponTooltipContent`, `CheatsUiController` | Grep 2026-12-02 → 0 existing uses | — |

### Splits and merges (actor named)

1. `ShipAbilityService` (F1): player input/UI actor → `ShipAbilityTargetPicker` (pending casters, `Press`, `SubmitTarget`, `CancelTargeting`, `PruneTargeting`, 5 UI events, `ManualAction`). Runner, authority, replica stay (one state list). Target ≈ 330 + 130 lines.
2. `SuperWeaponPresenter` (F10): UI copy → `SuperWeaponTooltipContent`; audio announcements → notifier (plan 21 decides `Platform/Audio` vs notifications); purchase level rule → `PlayerFactionModel` (plan 13). Target ≈ 300 lines.
3. Save restore (C4): `SuperWeaponSalvoSave`/`SuperWeaponStunSave.Restore` → `SuperWeaponCombatSaveSource`.
4. No merge of `AutoPowerDecider` paths: player and AI already share one decider (good, A3).

### Interfaces (C6)

- **`IShipAbilityFacade` split (S4), fewest caller changes:**
  - `IAbilitySlotsFacade { Slots; EntityId }` — read side. Callers outside Abilities that use only `Slots`/`EntityId`: `AudioDialogShipComponent`, `Ship`, `Squadron`, `ShipUiController` (also `WorldPosition`, `Entity` → keeps caster), `HostCombatEventSender`, `HostShipSpeedStats`, `UnitSaveService`, 3 Tutorial files, `ShipAutoPowerFacade` → ~11 files change one type name.
  - `IAbilityCasterFacade : IAbilitySlotsFacade { WorldPosition, Entity, RadarRange, PicksStrikecraft, Modifiers, Health }` — used inside Abilities (52 files) + `ShipOrderRunner`, `ShipOrderTelemetry`, `ShipUiController`, `EnemyShipAbilityController`, `ClientCombatEventReceiver` → rename only.
  - Optional later step: drop `Modifiers`/`Health` from the caster (→ `ICombatModifiersFacade`, `IEntity.HealthModel`): ~25 ability files; low value inside one feature, so not in wave 1.
  - Agrees with plan 03 rename `IAbilityCasterFacade`; adds the slots read side plan 03 did not specify.
- Add: `ShipAbilityStart` struct (F2/F4); `IShipAbilityTooltipStats`, `IShipAbilityEffectRadius` (F9) on settings.
- Delete: `AutoPowerCombatSnapshot.Decide`; `IModelObserver` base on `ISuperWeaponModelObserver` (batch-1 decision); cheat members on production types once cheats move (`SuperWeaponModel.SetCooldownDisabled` → keep only if dev cheat stays; `IEnemyStationCheat` → `CheatWorldService` calls `IFactionService`-like upgrade through `IPlayerRegistry` — plan 16 owns `EnemyFactionController`).
- Keep: all 9 optional ability interfaces (strategy extension points, used by the framework); `IShipAbilityFactory` (6 test fakes); `ISuperWeaponFireService`, `ISuperWeaponOrigin*`, `IShipAbilityTargeting` (feature boundaries); `ICheatsUi` (3 controllers); `ICheatService` (1 impl, 1 test fake — C6 candidate, low value).

### Dead code (verified)

- `AutoPowerCombatSnapshot.Decide` — Serena: 0 prod callers, 1 test.
- No other 0-caller type: every settings class is referenced by `ShipAbilityCatalog.asset` (24 SerializeReference types, checked in the asset).

### Order of work (for synthesis)

1. Release safety first (no structure change): F16 default off, F15 dev-only registration, F8 telemetry gate. Needs user decision (open questions 1–3).
2. Pure moves + namespaces (with `[MovedFrom]` on settings), slot/state/beam facade from Ship (breaks plan 05 cycle), UI renames.
3. Behaviour-neutral: F1 picker split, F5 facade split, F10 extractions, C4 restore move, F14 move, F19/F20/F21.
4. Contract changes: F2/F4 start context, F3 end rules, F9 settings data, F6 force rating move (with plan 16), F7 tuning into settings, F11 profile flags.

### Tests affected (list only, not run)

- `Abilities` (Tests/Editor/Abilities, 20 fixtures): `AbilityTargetClaimsTests`, `AbilityTargetCoordinatorTests`, `AutoPowerRulesTests`, `BeamColorDataTests`, `CheatPresenterTests` (default cooldown assertion changes with F16), `CheatServiceTests`, `HarmonicBombTests`, `IonPulseTargetPriorityTests`, `PowerToMainBatteriesTests`, `ShieldAbilityMigrationTests`, `ShipAbilityAudioTransitionTests`, `ShipAbilityCatalogTests`, `ShipAbilityFactoryTests`, `ShipAbilityPerformanceTests`, `ShipAbilityServiceTests` (picker split), `ShipAbilitySubsystemAvailabilityTests`, `ShipAbilitySymmetryTests`, `SuperWeaponTests`, `SuperlaserTargetRuleTests`, `TractorBeamSettingsTests`.
- Others: `EnemyShipAbilityControllerTests` (EnemyAi), `FighterCoordinationModifierTests` (Combat/Squadrons, F7), `PlayerSaveTests`, `RaiderCorvetteTests` (Ships), `RealEntityCompositionTests` (Composition, `Decide`), `ShipPursuitTests` (Navigation), `SuperWeaponAudioTests` (Audio), `SuperWeaponCooldownReplicationTests` (Networking); plus `IShipAbilityFacade` fakes listed in the facade audit (`ShipAbilityServiceTests`, `ShipAbilitySymmetryTests`, `EnemyUnitCommanderTests`).
- `SerializedReferenceTests` (Core) for moved MonoBehaviours (`SuperWeaponsView`, `SuperWeaponButton`, `CheatView` is runtime-added, no prefab).
- Categories: `Abilities`, `EnemyAi`, `Combat`, `Squadrons`, `Ships`, `Navigation`, `Audio`, `Networking`, `GameFlow`, `Ui`, `Composition`, `Core`.

## Risks

1. **`[SerializeReference]` stores namespace.** `ShipAbilityCatalog.asset` has `type: {class: …Settings, ns: EmpireAtWar.Services.ShipAbilities.Abilities}` for 24 classes (also `ProtonBeamView.prefab` names the namespace). A namespace change without `[UnityEngine.Scripting.APIUpdating.MovedFrom(true, "EmpireAtWar.Services.ShipAbilities.Abilities")]` silently nulls every ability → every slot throws (`settings` required). Same check for `SuperWeaponProfile`/`AutoPowerTuning` (`[Serializable]` fields, not SerializeReference — safe).
2. F16/F15 change gameplay: turning the cooldown default off makes orbitals fire every 120 s again; user acceptance needed.
3. F2 touches all 24 abilities' `Start` signature; replica behaviour of Assault changes (stops issuing local orders on clients) — needs an online check by the user.
4. F3 moves cancel rules from the runner into settings; Cloak must still end on Attack, Attack-move, Guard, Hunt and AttackHardPoint (5 call sites) — keep a test per order.
5. `IShipAbilityFacade` rename/split touches 68 prod files + test fakes; do it in one mechanical commit per step.
6. MonoBehaviour moves (`SuperWeaponsView`, `SuperWeaponButton`, VFX views) via Unity-aware tooling only.

## Open questions

1. Super weapon cooldown is off at every battle start (`CheatPresenter`, commit `9cc7d6515`). Intended for playtests only, or a real game rule? Recommend default off + dev-only panel.
2. Cheat panel in release builds and online matches: remove from release (recommend) or keep and refuse online?
3. `AutoPowerTelemetry` writes CSV in release on purpose ("every build")? Keep for player bug reports behind a setting, or dev builds only?
4. Force-rating types (`UnitCombatProfile*`, `ForceComposition*`, `CombatMatchup`) → `Battle/Combat/Rating` (shared by auto power and AI), or keep in EnemyAi and record a dependency-test exception?
5. `IShipAbilityFacade`: do the slots/caster split only (11 files), or also drop the duplicate `Modifiers`/`Health` members (~25 more files)?
6. Ability end rules (F3): settings flags (`EndsOn`) as proposed, or keep explicit runner calls but keyed by a settings flag instead of ids?
7. Tooltip stats from settings (F9): settings producing tooltip rows puts UI wording into Battle data. Alternative: keep the switch in `ShipAbilityTooltipContent` (Ui may name Battle) and fix only the AI copy. Which?

## todo answers

- No `// todo`, `todo:review`, `FIXME`, `HACK` in the 123 files (`grep -ni "todo"`, 2026-12-02). Nothing to answer.

## Contradictions with earlier plans

- Plan 03 calls `IShipAbilityFacade` callers "ShipAbilities 49, … (65)"; measured 68 incl. declaring/impl files. Split proposal here adds `IAbilitySlotsFacade`, which plan 03 did not name.
- Plan 05 moves `ShipAutoPowerFacade` to Abilities — agree; it also keeps `ShipAbilityFacade` beside the Ship entity — agree (impl per entity kind, like `SquadronAbilityFacade`).
- Plan 07 says "abilities never touch weapon internals" — confirmed. Plan 07 F10 lists 9 ability constants in `CombatModifiers`; only 3 belong to abilities (Fighter Coordination ×2, Sensor Jamming ×1); Fleet Command ×6 belongs to `FleetCommandService`.
- Main plan open point (feature HUD placement): this review puts the super weapon screen in `Ui/Hud`, the model in Battle.
- Plan 04 `IBattleResettable`: `ShipAbilityService.Clear` and `HarmonicBombService.Clear` already exist → both implement it (2 of the 15).

## Not verified

- Runtime effects of F4 (Assault on replicas), F15 online cheat desync, F23 ion-disable interaction: code reading only.
- Reference counts: whole-word Grep over files; Serena used only for `AutoPowerCombatSnapshot.Decide`. `IShipAbilityFacade` member grouping counts `.Slots`/`.Modifiers`… text matches, which include other objects with the same member names.
- `ProtonBeamView.prefab` namespace reference: found by text search, not opened.
- Diagram (procedure step 8) not generated: needs the Unity Editor.
- No tests run (analysis only).
