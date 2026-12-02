---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 17 Networking — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only: no source edits, no tests run, no Unity Editor. All 149 files read (`OnlineMatchService` completely). Counts are whole-word grep unless marked; no diagram (needs the Editor).

## Scope

- `Services/Networking` (root, `Messages`, `States`, `Online`, `Diagnostics`).
- 149 files / 8,181 lines. Inventory: [[TODOs/Refactoring/Clean_Architecture_Review/17_Networking - Inventory]].

## First-pass leads (verdicts)

| Lead | Verdict | Evidence |
|---|---|---|
| Mirror contained, 1 leak `ShipDestroyFlow` | **Confirmed** | Outside `Services/Networking` only `Entities/ShipUi/ShipDestroyFlow.cs:10,61,119,193` uses `Mirror` (`NetworkClient.OnDisconnectedEvent`, `isConnected`). `Steamworks` also contained (8 files, all in scope) |
| Near-plugin: inbound only from Composition + Menu | **Changed** | Inbound = Composition 14 files, Menu 9, Ui 4 (`Loading`, `PerformanceOverlay`, `Popups`, `Cheats`), Platform 1 (`SceneService`), **Battle 2**: `BattleStartupSequence` (`IBattleStartGate`), `PlayerDisplayNames` (concrete `OnlineMatchService`) |
| Check outbound refs (EntityCore 145, Composition 70…) | **Changed** | Outbound is the allowed direction (Platform → Battle) except 1: `OnlineMatchService` → `Entities.MainMenu.Skirmish` (`SkirmishModel`, `SkirmishLobbySnapshot`, `SkirmishLobbySeat`) = Platform → Ui/Menu (F3). Top usings: `Models.Players` 35, `BaseEntity` 23, `EntityFacades` 19, `Services.Saves` 13 |
| `Services/Networking ↔ Services/VContainer` both ways | **Changed** | Networking → VContainer only `AbandonedPlayerTakeover` (`PlayerScopeBootstrap`) + `Lifecycle` namespace (moves to `Core`, plan 01) + 1 `[Inject]` on the overlay MB (allowed, C2) |
| Replica facades in `BaseEntity` → propose owner | **Confirmed** | Agree with plan 03 owners (Combat, Navigation, Orders, Health). Messages carry ids; facades take `IEntity` inside the battle → C4 ok |
| `OnlineMatchService` 1,024 lines; `SteamPlatform` 429 | **Confirmed** | 1,023 / 428. Split → `Proposal`. Steam is one concrete class, not behind an interface; `CSteamID` leaks to Menu via `SteamFriend`, `SteamLobbyListing` |
| Menu uses concrete `OnlineMatchService`, `OnlineError`, `LobbyMode` | **Confirmed** | + `OnlineRole`, `LobbyMember`, `OnlineLobby.HOST_CONNECTION_ID`, wire type `LobbySlotEditMessage`, `online.Steam.*` (22 calls in 6 Menu files) |
| `*ReplicatedState` use JSON; 33 messages; 12 senders / 11 receivers | **Confirmed** | 33 messages (23 + 10 lobby). Senders 14 `Host*` classes, receivers 11 `Client*`. JSON via `JsonUtility` in 14 files, all in scope |
| Known replay risks | **Confirmed + 2 new** | `Runtime state safety` |

## Model and flows

### Authority

- Host = authority: combat, damage, AI, navigation, economy, production, capture, ids (`UniqueIdGenerator:41` throws on clients), squadron launches.
- Client = renderer + command sender: spawns host entities, interpolates motion, applies health/orders/targets, plays abilities and super weapons for effects, sends every command to the host.
- `IMatchSession` (`Entities/Players`, Battle-owned): `IsOnline`, `IsAuthority`, `LocalPlayerId`. Impls `OfflineSession`, `OnlineSession`. Created by `OnlineMatchService.CreateSession(offline)` from `SkirmishMode`/`SurvivalMode`.
- Role switch happens once in composition: `NetworkBattleRegistrations.Register` → offline / host / client service set.

### Online battle start

1. Menu → `OnlineMatchService.HostLobby` / `JoinByIp` / Steam `Join` → `OnlineNetworkManager` (KCP or Fizzy, Multiplex for Steam lobbies).
2. Client `LobbyHelloMessage` (version = `Application.version`, `LOBBY_PROTOCOL_VERSION = 4`) → host `OnHello` → `OnlineLobby.Add` → `BroadcastLobby` (host reseats Skirmish rows through `SkirmishModel`) → `LobbyStateMessage`.
3. Host `StartSkirmish` / `TryStartSurvival` → `BattleStartMessage` per client (setup JSON `BattleSetupSave`, slot, match id, credential) → `IGameCommand.StartBattle`.
4. Client `OnBattleStart` → `ReconnectSessionStore.Save` → `IGameCommand.StartBattle(Rebuild())`.
5. Battle scene → `BattleStartupSequence` → `IBattleStartGate.WaitAsync`:
   - Client: `BattleLoadedMessage` → waits `HasBegun`.
   - Host: waits all loaded (60 s) → per client baseline (record, spawns, reveals, states, weapon targets, abilities, routes, orders, match state) → `BattleBeginMessage` → `MarkBegun`.
6. Client `BattleBeginMessage` → `MarkBegun` → `BattleSynchronizedMessage` → host completes the reconnect reservation.

### Per-frame replication (host)

- `NetworkTickService.Tick` → `HostTickReplicator.Advance` → despawns, spawns (reliable) → `SpawnsSent` event → event senders flush (`HostCombatEventSender`, `HostWeaponTargetSender`, `HostShipRouteSender`, `HostUnitOrderSender`, `HostVisionRevealSender`) → keyframe chunks (unreliable, 20 Hz, dead reckoning) → changed health JSON every 0.25 s + `EntityDiedMessage`.
- Own `ITickable`s: `HostReplicatedStateSender` (0.5 s, JSON diff per key), `HostFocusFireSender`, `HostTacticalMarkerSender`, `HostMatchStateSender`.
- Ordering: `NetworkEventSequence` drops queued events older than a client's baseline.
- Client: `ClientReplicationReceiver.LateTick` → `ClientReplicaBuffer.Update` (Mirror `SnapshotInterpolation`, 150 ms) → `IEntityTransformFacade.Transform.SetPositionAndRotation`. Spawns → `ReplicaEntitySpawner` → `PlayerFactoryLookup.SpawnRestored*` (same path as save load).

### Client command → host

`IPlayerCommandSink.Submit(XCommand)` → client `NetworkCommandSink` → `PlayerCommandMessage { Kind, one command }` (custom `PlayerCommandSerialization`) → host `HostCommandReceiver` (issuer == connection's slot) → `AuthorityCommandSink` (receivers owned by issuer, target exists) → handlers (`PlayerCommandHandlers`: production, super weapons, reinforcements, abilities, markers, site construction).

### Reconnect / takeover

- Client loss → host `OnServerDisconnect` → `ReconnectReservations.MarkDisconnected` (300 s).
- Rejoin: `LobbyHelloMessage` with match id + credential + transport-verified Steam id → `OnlineLobby.TryRebind` → `BattleStartMessage` (remaining seconds) → normal load + baseline.
- Expiry → `PlayerAbandoned` → `AbandonedPlayerTakeover`: capture player like a save → `PlayerScopeBootstrap.ReplaceWithAi` → restore same ids under `NetworkTickService.BeginHandover/EndHandover` (clients keep their copies).

## Dependency direction

### Non-networking code naming networking types

| File | Type named | Layer today → target | Owner of the contract |
|---|---|---|---|
| `Entities/CoreGame/BattleStartupSequence.cs:8,35` | `IBattleStartGate` | Battle | **Battle/Flow** owns `IBattleStartGate` + `ImmediateBattleStartGate` (agree plan 04 F9) |
| `Services/Player/PlayerDisplayNames.cs:3,10` | concrete `OnlineMatchService` (`Members`) | Battle (used by `CaptureSite`, `CaptureSitesSystem`, `CaptureSiteTooltipSource`, `ThreatNotifier` + 3 UI) | **Battle/Players** owns `IOnlinePlayerNames { bool TryGetName(PlayerId, out string) }`; `OnlineMatchService` implements |
| `Entities/ShipUi/ShipDestroyFlow.cs:10,61,119,193` | Mirror `NetworkClient` | Ui | **Battle/Players** owns `IMatchConnection { bool IsConnected; event Action Lost; }`; offline impl always connected, client impl in Networking |
| `Entities/MainMenu/Online/*` (6), `ServerBrowser` (1) | `OnlineMatchService`, `SteamPlatform`, `OnlineError`, `LobbyMode`, `OnlineRole`, `LobbyMember`, `OnlineLobby`, `LobbySlotEditMessage`, `SteamLobbyListing`, `SteamFriend` | Ui/Menu → Platform (allowed) | Platform. Fix only the wire leak: `SendSlotEdit(int,int,int)` + event `SlotEditRequested(int, LobbySlotEdit)` plain struct |
| `Entities/Popups/SteamInvitePopupUiController.cs` | `SteamPlatform` | Ui → Platform | allowed |
| `Entities/Loading/LoadingUiController.cs`, `Services/SceneService/SceneService.cs` | `OnlineRecoveryProgress` | Ui / Platform → Platform | allowed |
| `Entities/PerformanceOverlay/PerformanceOverlayUiController.cs` | `IPingSource` | Ui → Platform | allowed |
| `Entities/Cheats/Ui/NetworkStatusCheatPresenter.cs` | `NetworkStatusModel` | Diagnostics | allowed once cheats sit in `Platform/Diagnostics` (plan 11) |
| `Services/VContainer/**` (14 files) | registrations, `OnlineMatchService`, `OnlineRole`, all `*ReplicatedState` | Composition | allowed |

- Battle code naming `Platform/Networking` after the fix: **0** (dependency-test seed list: 3 entries above).
- Battle-owned contracts networking already implements (correct D2): `IMatchSession`, `IOnlineLocalSlot`, `IPlayerCommandSink`, `IFocusFireCounts`, `ISquadronLaunchSlots`, `IAttackDataFactory`, `IGameCommand`, 4 replica facades, 3 save facades.

### Networking naming outward (allowed Platform → Battle, listed for cost)

- Concrete battle services: `ShipAbilityService` (3), `UnitOrderService` (2), `VisionService` (2), `FactionService`, `EconomyService`, `ReinforcementService`, `SuperWeaponFireService`, `TacticalMarkerRegistry`, `TacticalMarkerReplies`, `BattleLossTracker`, `BattleClock`, `SkirmishStateModel`, `PlayerScopeBootstrap`, `PlayerFactoryLookup`, `CaptureSitesSystem`, `ReinforcementZonesSystem`, `SurvivalModel`, `BattleVictoryModel`, `EnemyFactionModel`.
- Battle services expose network-only methods for this: `ApplyReplicatedIncome`, `FollowHost` (×4), `AnnounceReplicated`, `ShowReplicated`, `PublishReplicaFeedback`, `ActivateReplica`, `FireReplica`, `CancelReplica`, `RestoreReplicaState`, `SetReplicaReveal`, `ApplyMirror`, `RemoveMirror`, `RestoreObservedBases`, `ReplayHostChange`. These are Battle-owned replica APIs → fine by direction; they are the C8 cost (below).
- **Wrong direction (1):** `OnlineMatchService.SynchronizeSkirmishSetup:945–957` builds `SkirmishModel` (Menu) to seat members. Fix: Lobby owns `ILobbySeating { string Seat(string setupJson, IReadOnlyList<LobbySeat>) }`; Menu's `SkirmishLobbySeating` implements it (D2).

## Host/replica branches

Battle code branching on role: 26 files outside Menu (grep `.IsAuthority`, `.IsOnline`, `_followsHost`, `IsReplica`, `NetworkClient`). Grouped by rule:

| Rule | Places (file:line) | Forms | One contract |
|---|---|---|---|
| R1 Clients deal no damage / heal | `HealthFacade.cs:25`; `ClientAttackDataFactory` + `ReplicaHealthFacade`; `RepairService.cs:82`; `FieldRepairService.cs:85` | 2 for damage (redundant) | **Keep `HealthFacade` check, delete the no-op facade** (below) |
| R2 Clients pick no targets, issue no orders, steer nothing | `WeaponComponent.cs:159,322,329,668` (`_followsHost`); `ShipNavigationService.cs:168`; `Squadron.cs:175` (`_isReplica`); `LuckyShotAbility.cs:67,81,97,102`; `IonPulseAbility.cs:69,94,151`; `IonShotAbility.cs:55`; `SustainedBeamAbility.cs:65,86`; `ShipAbilitySlot.IsReplicaState` + `ShipAbilityService.cs:411`; Assault: none (plan 11 F4); `ClientCombatEventReceiver.cs:68–69` (skips ships by `IShipRouteReplicaFacade` presence) | 5 (flag, session read, slot flag, missing, facade-presence test) | Abilities: `ShipAbilityStart.IsReplica` (plan 11 F2). Weapons/navigation/squadron keep their one flag each (component's own rule). Replace the facade-presence test with an explicit capability (`IUnitOrderReplicaFacade.FollowsHostOrders`) |
| R3 Clients do not simulate a system whose state is replicated | `EconomyService.cs:41–104`, `FactionService.cs:53,278`, `CaptureSitesSystem.cs:64,195,232`, `ReinforcementZonesSystem.cs:43,140,170` via `ReplicatedState.FollowHost()`; `SurvivalMode.cs:42` (director not ticked on clients) | 2 | Already one contract (`FollowHost`). Survival: give `SurvivalWaveDirector` `FollowHost` via `SurvivalReplicatedState` and drop the composition branch |
| R4 Clients create no entities / launch nothing | `UniqueIdGenerator.cs:41`; `BattleStartupSequence.cs:77,85`; `HangarComponent.cs:198,202` **and** `ClosedSquadronLaunchSlots` (`:124,213` rely on it); `PlayerScopeBootstrap.cs:61,67,80` | 2 for launches | Hangar: drop `!_session.IsAuthority` at `:202` (closed slots already refuse); keep `:198` (UI may request on clients) |
| R5 Online = one shared clock, no save | `SkirmishOrchestrator.cs:111`; `CoreGameUiController.cs:122`; `PauseMenuRouteUiController.cs:70,72,175,177`; `BattleAutosave.cs:25`; `SurvivalHudUiController.cs:27`; `ClientReplicationReceiver.cs:57` | 6 reads of `IsOnline`/`IsAuthority` | Plan 04 capability flags: `CanSave`, `CanPauseFromMenu`, `CanChangeSpeed`, `CanRestart` derived once from session + mode |
| R6 Markers: host decides, clients mirror | `TacticalMarkerRegistry.cs:54,66,115,139,171`; `TacticalMarkerReplies.cs:21,28,35`; `AllyAiMarker*` | 1 (consistent) | keep |
| R7 Connection state in UI | `ShipDestroyFlow.cs:48,60,118,172,193` | Mirror direct | `IMatchConnection` (above) |

### Plan 08 F12 settled: keep `HealthFacade`'s authority check

- All damage reaches health through `IHealthFacade.ApplyDamage` (9 callers: `AttackData:108`, `CheatService:198`, `EnemyUnitCommander:640`, `HarmonicBombService:183`, `LuckyShotAbility:103`, `SustainedBeamAbility:84`, `SuperWeaponFireService:283`, weapon path via `AttackData`). `IHealthFacade` has 2 impls: `HealthFacade`, `ReplicaHealthFacade`.
- `ReplicaHealthFacade` covers only the weapon path (`ClientAttackDataFactory`). Abilities, super weapons (`SuperWeaponReplication` fires on clients) and cheats rely on `HealthFacade:25` already. → The no-op facade is redundant; the check is the single choke point.
- Recommendation: delete `ReplicaHealthFacade`, `ClientAttackDataFactory`; register `AttackDataFactory` for all roles. `IAttackDataFactory` drops to 1 impl → C6 removal candidate (plan 07 decides).
- Risk: none in behaviour (Likely). `Damaged` event also stays silent on clients (`HealthFacade` returns before it). Verify with `Combat`, `Health`, `Networking` categories.

### Plan 15 question answered: radar runs on clients

- `RadarScanService` registered unconditionally (`SkirmishServiceRegistrations.cs:99`); `Components/Radar`, `Services/Radar` contain no `IMatchSession` check (grep). → **Confirmed: radar scans on clients.**
- Effect: `ItemAdded` → entity → `WeaponComponent.AddTarget` → ignored (`_followsHost`, `:329`); ship alarm audio still plays locally. States read radar but `ShipNavigationService:168` stops replica steering.
- Cost only (CPU on clients). Whether to stop it is a design question (alarm audio depends on it).

### Host vs replica implementations (S3)

| Contract (owner) | Host / offline | Client | Caller unaware? |
|---|---|---|---|
| `IPlayerCommandSink` (Orders) | `AuthorityCommandSink` | `NetworkCommandSink` | yes |
| `IBattleStartGate` (→ Flow) | `ImmediateBattleStartGate`, `HostBattleStartGate` | `ClientBattleStartGate` | yes |
| `IFocusFireCounts` (Orders) | `LocalFocusFireCounts` | `ReplicatedFocusFireCounts` | yes |
| `ISquadronLaunchSlots` (Squadrons) | `SquadronLaunchSlots` | `ClosedSquadronLaunchSlots` | no: `HangarComponent:202` also checks |
| `IAttackDataFactory` (Combat) | `AttackDataFactory` | `ClientAttackDataFactory` | yes, but redundant (F12) |
| `IHealthFacade` (Health) | `HealthFacade` | `ReplicaHealthFacade` (only inside client attack data) | no: `HealthFacade` branches itself |
| `IGameCommand` (Flow) | `GameController`; host: `OnlineHostGameCommand` | `GameController` | yes |
| `FollowHost()` on 4 services | simulate | follow replicated state | yes (mode flag inside service) |

- No `if steam` in battle code. Menu reads `online.Steam.IsInitialized` / `IsSteamLobby` 8× to show Steam-only features (invites, avatars, browser): feature availability, not an S3 vendor special case.

## Messages

- 33 `NetworkMessage` structs. No live object reference (no `IEntity`, model, component). Ids are `long`, per-tick entities `ushort` net index.
- **C4 exceptions (behaviour in a message):**
  - `OrderFeedbackMessage(UnitOrder)` ctor (`Messages/OrderFeedbackMessage.cs:21–31`) maps a live `UnitOrder` (`order.Target.Id`). → mapping into `HostCombatEventSender`.
  - `ShipAbilityEventMessage.Capture(ShipAbilitySlot)` (`:19–27`) reads a live slot. → into `HostCombatEventSender`.
  - `ShipAbilityFireMessage.Fire` property builds `ShipAbilityFire` (convenience; accept).
- Opaque JSON payloads (plain but untyped): `EntitySpawnMessage.Payload` (`UnitSave`/`StructureSave`), `EntityHealthMessage.HealthJson` (`UnitHealthSave`), `BattleRecordMessage.Json`, `ReplicatedStateMessage.Json`, `BattleStartMessage.SetupJson` (`BattleSetupSave`), `LobbyStateMessage.SetupJson` (`SkirmishLobbySnapshot`).
- Odd field owners: `PlayerEconomyFeedbackMessage.Kind` is `FactionFeedbackKind` from `Services.Audio`; `OrderFeedbackMessage.Action` is `UnitActionId` from `Entities.UnitActions` (UI namespace). Move with plans 12/21.

### Why JSON for `*ReplicatedState`

- One generic pipe: `Key` + JSON diff (`HostReplicatedStateSender:38–40` skips unchanged JSON) needs no per-state message type or Mirror writer.
- Snapshots reuse save DTOs (`CaptureSiteSave`, `ReinforcementZoneSave`, `UnitRequestSave`, `ResearchSave`, `SuperWeaponSave`) → one format for save and wire (plan 13 coupling note).
- Format knowledge: `JsonUtility` in 14 networking files (8 states, `BattleRecordSnapshot`, `HostTickReplicator:204,214`, `NetworkTickService:97`, `ClientReplicationReceiver:98`, `ReplicaEntitySpawner:33,36`, `OnlineMatchService:566,837,951,956`). Contained in Platform, but every state class repeats `ToJson`/`FromJson`. → generic base `ReplicatedState<TSnapshot>` serializes once.

### Enum / namespace stability

- Mirror weaver writes an enum as its underlying type (Context7, Mirror docs). Custom `PlayerCommandSerialization` casts: `UnitActionId`, `MovePace`, `UnitRequestKind`, `TacticalMarkerType` → `byte`; `SiteFacilityType`, `SuperWeaponType`, `ShipAbilityId` → `int`. `JsonUtility` writes enums as ints.
- Wire enums: `AttackType`, `HardPointType`, `UnitOrderType`, `ShipAbilityId`, `ShipAbilityState`, `SuperWeaponType`, `UnitActionId`, `MovePace`, `UnitRequestKind`, `SiteFacilityType`, `FactionFeedbackKind`, `TacticalMarkerType/State/ReplyStatus`, `OnlineError`, `LobbyMode`, `EntitySpawnKind`, `PlayerCommandKind`. JSON enums: everything in `UnitSave`, `StructureSave` (`StructureKind`, `ShipType`, `SquadronType`, `MiningFacilityType`, `DefendPlatformType`), `BattleSetupSave` (`FactionType`, `GameMode`, `MapSize`…), `SurvivalPhase`, `CaptureSiteState`.
- Namespace move of an enum: wire unaffected (ints). Member reorder/insert: breaks wire **and** saves silently.
- Namespace move of a message struct: Mirror message id = hash of the type's full name (Likely, from memory; not checked in Mirror source). Both peers must run the same build anyway.
- Protocol check: `OnHello` rejects unless `Application.version` and `LOBBY_PROTOCOL_VERSION` (4) match; Steam lobbies filter by version. **Gap:** local builds all report `0.1.0` (Jenkins stamps the patch only) → two local builds from different commits pass the check.
- **Safety rule for the refactor:** (1) moving/renaming enums and `[Serializable]` DTO *types* is safe; (2) never reorder, insert or delete enum members on the wire/save lists above — append only, or pin explicit values; (3) never rename a `[Serializable]` DTO *field* without `[FormerlySerializedAs]`-equivalent migration (`JsonUtility` drops unknown fields silently); (4) keep `ReplicatedState.Key` strings unchanged; (5) bump `LOBBY_PROTOCOL_VERSION` with any wire change; (6) two-PC tests use builds from the same commit.

## Contracts

### Exposed

| Contract | Consumers | Note |
|---|---|---|
| `OnlineMatchService` (concrete) | Composition 6, Menu 5, `PlayerDisplayNames` | Menu-facing API ≈ 45 public members; split behind it |
| `IOnlineLocalSlot` (Players) | `MusicService` | correct D2 |
| `INetworkPlayerDirectory` | 4 senders, `HostCommandReceiver` | 1 impl; others call `OnlineMatchService.TryGetPlayer` directly → delete (C6) |
| `IBattleStartGate` | `BattleStartupSequence` | move to Flow |
| `IPingSource`, `NetworkStatusModel` | PerformanceOverlay, Cheats | Platform → Ui allowed |
| `OnlineRecoveryProgress` | `SceneService`, `LoadingUiController` | breaks the `SceneService → OnlineMatchService` cycle (documented) |

### Consumed (followed into code)

- `IMatchSession` — every client branch; contract fine (Battle/Players).
- Replica facades — `IWeaponTargetReplicaFacade` (4), `IShipRouteReplicaFacade` (3 + used as "is ship" test), `IUnitOrderReplicaFacade` (2), `IReplicaDeathFacade` (1): agree plan 03 owners + renames.
- Save facades — `IUnitSaveFacade`, `IStructureSaveFacade` (`Capture`, `CaptureHealth`, `RestoreHealth`, `ApplyReplicaHealth`), `IConstructionFacade`: shared with Saves (A4 keep). Structure restore switch duplicated in `ReplicaEntitySpawner:63–91` and `UnitSaveService` (plan 10) → agree on one `StructureRestore` in Structures.
- `IPlayerCommandSink` + `AuthorityCommandSink` — see `Possible defects` for what the host does not validate.
- `PlayerFactoryLookup` (concrete) — replica spawns; plan 02/04 keep.
- `BattleLossTracker.MergeHostLosses`, `BattleClock.Restore` — rejoin record.

## Findings

| # | Rule | File | Evidence |
|---|---|---|---|
| F1 | S1, C2 (CCP), size | `Online/OnlineMatchService.cs` | 1,023 lines, 8 actors (member map below); 10 test files; every lobby, reconnect or Steam change edits it |
| F2 | D2 inverted wrong | `IBattleStartGate.cs`, `ImmediateBattleStartGate.cs` | policy consumes a port the detail declares (plan 04 F9) |
| F3 | D1 (Platform → Ui) | `OnlineMatchService.cs:9,945–957` | host seating runs Menu's `SkirmishModel` |
| F4 | D1 (Battle → Platform) | `Services/Player/PlayerDisplayNames.cs:10` | battle text names concrete `OnlineMatchService`; 4 battle consumers → disagree with plan 03 "move to Ui/Hud" |
| F5 | X3, D1 (vendor in Ui) | `Entities/ShipUi/ShipDestroyFlow.cs:10,61,119,193` | Mirror `NetworkClient` in UI |
| F6 | A3 duplicated rule | `HealthFacade.cs:25` + `ReplicaHealthFacade` + `ClientAttackDataFactory` | "clients deal no damage" twice; check covers all 9 paths |
| F7 | A3 duplicated rule | `HangarComponent.cs:202` + `ClosedSquadronLaunchSlots` | "clients never launch" twice |
| F8 | single time writer | `ClientReplicationReceiver.cs:57`, `HostLeftBattleExit.cs:26`; reader `HostMatchStateSender.cs:24,30` | 2 of the 4 `Time.timeScale` writers |
| F9 | S3 (type test by capability) | `ClientCombatEventReceiver.cs:68–69` | "is it a ship?" = `TryGetFacade(out IShipRouteReplicaFacade _)` |
| F10 | C4 behaviour in DTO | `OrderFeedbackMessage.cs:21`, `ShipAbilityEventMessage.cs:19` | mapping from live objects |
| F11 | D5, S4 vendor leak | `SteamFriend.cs:7`, `SteamLobbyListing.cs:8` | public `CSteamID` fields reach Menu; `OnlineMatchService.Steam` exposes the whole vendor class |
| F12 | C6 | `INetworkPlayerDirectory.cs` | 1 impl; half the senders bypass it |
| F13 | C2 (CCP) two baseline mechanisms | `HostFocusFireSender.cs:45–69`, `HostTacticalMarkerSender.cs:44–58` | own `_loaded` set in `Tick`, outside `HostBattleStartGate.Begin`; 9 other senders use the gate |
| F14 | C2 (CCP) feature state in Platform | `States/*.cs` (8) | each state is feature snapshot code with no Mirror; a feature change edits `Networking/States` |
| F15 | X1 IO in release | `Diagnostics/NetworkStatsCollector.cs:97`, `NetworkStatsFiles` | CSV every second on every online machine in release (no `#if`); `NetworkDebugStatsMessage` 1 Hz in release |
| F16 | wrong folder | `Diagnostics/ShotPoolStats.cs`, `ShotPoolSample.cs` | combat pool stats; not networking |
| F17 | naming | `NetworkStatusOverlayView`, `OnlineHostGameCommand` | non-UI `View`; `IGameCommand → IGameFlow` approved |
| F18 | dead code | `KeyframeChunker.cs:15–20` | list-returning `Split` used by tests only |
| F19 | stale docs | `PlayerScopeBootstrap.cs:75` cref `AiTakeoverService` (class is `AbandonedPlayerTakeover`); [[Architecture/Multiplayer_Reconnect]] says `RECONNECT_PROTOCOL = 1`, code `LOBBY_PROTOCOL_VERSION = 4`; `NetworkTickSettings` "Phase 3/Phase 0", `INetworkPlayerDirectory` "Phase 2" | not edited |
| F20 | C7 | 20 test files naming networking use `BindingFlags.NonPublic` (list in `Proposal`) | convert when touched |

### `OnlineMatchService` member map (actor → lines)

| Group | Lines | Actor |
|---|---|---|
| State, events, properties | 26–127 | — |
| Startup + Steam wiring (`Initialize`, `RetrySteam`, `StartSteam`) | 129–166 | platform vendor |
| Frame work (`Tick`: delayed kicks/stops, connect timeout, recovery countdown text) | 168–206 | transport + recovery UX |
| Reservation expiry → `PlayerAbandoned` | 208–223 | reconnect (host) |
| Transport object (`LateDispose`, `EnterOnline`, `ApplySteamTransport`) | 225–273 | transport |
| Host/join lobby (`HostLobby`, `SwitchLobbyMode`, `JoinListedLobby`, `JoinByIp`, `StartClient`) | 279–348 | lobby players |
| Client recovery (`Reconnect`, `DismissRecovery`, `SuspendBattle`, `CancelReconnect`, `ReturnToRecovery`, `StopClientWithoutLeave`, `ClearRecovery`, `MarkMatchEnded`) | 350–414, 468–485 | reconnect (client) |
| Leave/close | 416–466 | lobby players |
| Lobby actions (`SetReady`, `SendSlotEdit`, `PublishSetup`, `Kick`, `ClearError`, `LocalAddresses`) | 487–535 | lobby players |
| Match start/restart, `CreateSession`, load handshake (`NotifyLocalLoaded`, `MarkBegun`, `IsBattleLoaded`, `TryGetPlayer`, `TryGetLocalSlot`) | 517–523, 541–646 | battle start |
| Server handlers (`OnHello` + rejoin auth, `OnReady`, `OnSlotEdit`, `OnClientLoaded`, `OnServerDisconnect`, `OnClientLeave`, `OnClientSynchronized`) | 648–677, 713–808 | lobby + reconnect (host) |
| Client handlers (`RegisterClientHandlers`, `SendHello`, `OnLobbyState`, `OnBattleStart` + record save, `OnClientDisconnect`, `DisconnectClient`) | 679–711, 810–869 | lobby + reconnect (client) |
| Steam join callbacks (`JoinSteamHost`, `BeginSteamJoin`, `OnSteamFailed`) | 871–918 | platform vendor |
| Helpers (`VerifiedSteamId`, `BattleStartFor`, `Reject`, `SynchronizeSkirmishSetup`, `BroadcastLobby`, `BeginBattleLoad`, `ResetMatch`, `NotifyChanged`, `Fail`) | 920–1021 | mixed |

### SRP + Common Closure (C8)

| Group | Recent commits | One change stays in the group? | Actors |
|---|---|---|---|
| Event relay for a battle feature (sender + message + receiver + replica impl + registration) | `12c789661` focus fire counts: 31 files (5 networking types + `IFocusFireCounts` + 2 impls + `NetworkBattleRegistrations` + `SkirmishScope` + UI); `2066d6b48` Ion Pulse fire: 13 files (message, sender, receiver, `IFiringShipAbility`, `ShipAbilityFire`, `ShipAbilityService`, ability); `4851003e6` squadron follow: 16 files, 7 networking | **No**: a new replicated event costs 4–6 files in Networking + feature + composition | feature designer, network |
| Snapshot state (`ReplicatedState` subclass) | `95a0dce3d` economy tooltips: 1 networking file | Yes: 1 state file + 1 registration + feature `FollowHost` | feature |
| Spawn payload | `603903d33` platform heading: `StructureSave`, `StructureSaveFacade`, factory, lookup, `ReplicaEntitySpawner`, `UnitSaveService` | Partly: save + network restore duplicated (plan 10) | save, network |
| Diagnostics | `dff5d8082` 35 net files; `36298a567` 16; `8d9fd5174` 15 | Yes (stays in `Diagnostics`) | developer |
| `OnlineMatchService` | lobby, reconnect, Steam fixes (Architecture notes) | No: 8 actors in one file | lobby UX, reconnect, vendor, battle start |

- **Cost today** of "battle feature gains replicated event state": message struct, `Host*Sender` (+ baseline), `Client*Receiver`, client implementation of a feature interface or a `*Replica` method on the feature, `NetworkBattleRegistrations` (host + client branches), often `HostBattleStartGate.Begin` (baseline order) → 5–7 files in 3 folders.
- **Cheapest existing path:** `ReplicatedState` = 1 class + 1 registration line + optional `FollowHost`. Prefer it for anything that is state, not a one-shot event.

## Proposal

### Target folders

| Folder | Namespace | Types |
|---|---|---|
| `Platform/Networking/` | `EmpireAtWar.Platform.Networking` | `OnlineMatchService` (menu facade), `OnlineRole`, `OnlineError`, `NetworkTickSettings`, `HostBroadcast`, `OnlineBattleLifetime`, `HostLeftBattleExit`, `OnlineHostGameFlow` |
| `…/Transport` | `.Transport` | `OnlineNetworkManager`, new `OnlineTransport` |
| `…/Steam` | `.Steam` | `SteamPlatform`, `SteamFriend`, `SteamLobbyListing`, `SteamTestIsolation` |
| `…/Lobby` | `.Lobby` | `OnlineLobby`, `LobbyMember`, `LobbyMode`, `OnlineLineup`, new `LobbyHost`, `LobbyClient`, `ILobbySeating`, `Online/Messages` → `Lobby/Messages` |
| `…/Reconnect` | `.Reconnect` | `ReconnectReservations`, `ReconnectSessionRecord`, `ReconnectSessionStore`, `ReconnectTransport`, `OnlineRecoveryProgress`, new `ReconnectHost`, `ReconnectClient`, `AbandonedPlayerTakeover` |
| `…/Replication` | `.Replication` | `NetworkTickService`, `HostTickReplicator`, `HostTickOutput`, `DeadReckoningSender`, `NetworkTickClock`, `NetIndexMap`, `KeyframeChunker`, `EntityKeyframe`, `EntityKeyframeCodec`, `EntityMotion`, `ClientReplicaBuffer`, `ClientKeyframeTrack`, `TickTimelineSnapshot`, `ClientReplicationReceiver`, `ReplicaEntitySpawner`, `HostReplicatedStateSender`, `ClientReplicatedStateReceiver`, `HostBattleStartGate`, `ClientBattleStartGate` |
| `…/Events` | `.Events` | all other `Host*Sender` / `Client*Receiver`, `NetworkEventSequence`, `WeaponTargetRecord`, `BattleRecordSnapshot`, `ReplicatedFocusFireCounts`, `SuperWeaponReplication`, `ClosedSquadronLaunchSlots` |
| `…/Commands` | `.Commands` | `NetworkCommandSink`, `HostCommandReceiver` |
| `…/Messages` | `.Messages` | 23 battle messages, `PlayerCommandSerialization` |
| `…/Diagnostics` | `.Diagnostics` | 24 diagnostics files (Mirror/Steam-specific → stay under Networking, not `Platform/Diagnostics`) |
| `Platform/Diagnostics` | `EmpireAtWar.Platform.Diagnostics` | `ShotPoolStats`, `ShotPoolSample` |
| `Battle/Flow` | `EmpireAtWar.Battle.Flow` | `IBattleStartGate`, `ImmediateBattleStartGate`; `SurvivalReplicatedState`, `BattleVictoryReplicatedState` |
| `Battle/Entities/Shared/Replication` | `EmpireAtWar.Battle.Replication` | `ReplicatedState<TSnapshot>` (absorbs `IReplicatedState`), `ReplicatedStateRegistry` |
| `Battle/Economy` | feature ns | `PlayerEconomyReplicatedState`, `PlayerReserveReplicatedState`, `StationLevelReplicatedState`, `StationLevelSnapshot` |
| `Battle/Map` | feature ns | `CaptureSitesReplicatedState`, `ReinforcementZonesReplicatedState` |
| `Battle/EnemyAi` | feature ns | `AiStationLevelReplicatedState` |
| `Battle/Players` | `EmpireAtWar.Battle.Players` | new `IOnlinePlayerNames`, new `IMatchConnection` (+ `OfflineMatchConnection`); `PlayerDisplayNames` stays here (not Ui) |

- Why states move to features: they hold no Mirror and no transport; they change when the feature changes (F14). Networking keeps only the generic sender/receiver. Avoid: putting JSON in each feature — `ReplicatedState<TSnapshot>` owns `JsonUtility` once.

### Rename map

- `OnlineHostGameCommand → OnlineHostGameFlow` (with `IGameCommand → IGameFlow`).
- `NetworkStatusOverlayView → NetworkStatusOverlay`.
- `ReplicatedState → ReplicatedState<TSnapshot>`; `IReplicatedState` → folded.
- `IReplicaDeathFacade → IDeathReplicaFacade`, `HealthReplicaDeathFacade → DeathReplicaFacade` (plan 03, agree).
- `SteamFriend.Id`, `SteamLobbyListing.Id`: `CSteamID → ulong`.
- `LobbySlotEditMessage` stays a wire type; Menu gets plain `LobbySlotEdit`.

### Splits (`OnlineMatchService`, by actor)

| New class | Actor | Takes | ≈ lines |
|---|---|---|---|
| `OnlineTransport` | transport | `EnterOnline`, transports, `StartHost/Client`, delayed stops, `ApplySteamTransport`, connect timeout | 120 |
| `LobbyHost` | lobby players (host) | server lobby handlers, `Kick`, ready, slot edits, `BroadcastLobby`, seating via `ILobbySeating` | 180 |
| `LobbyClient` | lobby players (client) | `JoinByIp`, Steam join callbacks, hello, lobby state, rejected | 150 |
| `OnlineBattleLauncher` | battle start | `StartSkirmish`, `TryStartSurvival`, `RestartMatch`, `BattleStartFor`, load handshake, `CreateSession` | 130 |
| `ReconnectHost` | reconnect (host) | reservations, revoked credentials, rebind in `OnHello`, expiry → `PlayerAbandoned` | 120 |
| `ReconnectClient` | reconnect (client) | record store, `Reconnect`/`Suspend`/`Cancel`/`Dismiss`, countdown status | 150 |
| `OnlineMatchService` | menu facade | state + `Changed` + forwarding the menu API | 150 |

- Interfaces: none new inside Networking (C6). Menu keeps the concrete facade.

### Interfaces: move / add / delete

- Move: `IBattleStartGate` → Flow. `IReplicatedState` → folded into Battle-owned base.
- Add (Battle-owned, 2+ impls or boundary): `IOnlinePlayerNames` (Players), `IMatchConnection` (Players, offline + client impls), `ILobbySeating` (Lobby; Menu implements).
- Delete: `INetworkPlayerDirectory` (1 impl; convert 2 test fakes), `ReplicaHealthFacade`, `ClientAttackDataFactory`.
- Keep: `INetworkRoleStats` (2 impls), `IPingSource` (Ui boundary).

### Dead code (0 production callers)

- `KeyframeChunker.Split(IReadOnlyList<EntityKeyframe>)` → tests only (`NetworkTickReplicationTests:110`).
- `ReplicaHealthFacade`, `ClientAttackDataFactory` → redundant after F12 (not dead today).

### Tests affected (do not run here)

- `Networking` (18 fixtures): `NetworkTickReplicationTests`, `HostVisionRevealSenderTests`, `VisionRevealReplicationTests`, `TacticalMarkerNetworkingTests`, `ReplicatedFocusFireCountsTests`, `SuperWeaponCooldownReplicationTests`, `ReconnectOrderBaselineTests`, `ReconnectSessionStoreTests`, `OnlineLobbyModeTests`, `OnlineMatchRecoveryTests`, `OnlineReconnectTests`, `OnlineRecoveryUiTests`, `ServerBrowserRecoveryTests`, `SteamPlatformLifecycleTests`, `SteamTestIsolationGuard`, `NetworkDiagnosticsTests`, `MatchSessionTests`, `PlayerCommandSinkTests`.
- Others naming scope types: `BattleVictoryModelTests`, `OnlineBattleLifetimeTests` (GameFlow); `CaptureSiteTests`, `ReinforcementZonesSystemTests` (Capture); `EconomyTuningTests`, `FactionAnnouncementTests`; `HangarModelTests`; `ShipAbilityServiceTests`; `UnitOrderServiceTests`; `LoadingUiIsolationTests`, `PopupServiceTests` (Ui); `RealEntityCompositionTests` (Composition).
- Reflection (`BindingFlags.NonPublic`, break on private renames, C7): 20 of the above, incl. `OnlineMatchRecoveryTests`, `OnlineLobbyModeTests`, `NetworkTickReplicationTests`, `ReconnectOrderBaselineTests`, `SteamPlatformLifecycleTests`, `HostVisionRevealSenderTests`, `VisionRevealReplicationTests`, `TacticalMarkerNetworkingTests`.
- Categories: `Networking`, `GameFlow`, `Capture`, `Economy`, `Squadrons`, `Abilities`, `BattleInput`, `Ui`, `Combat`, `Health`, `Composition`.

## Runtime state safety

| # | Site | Pattern | Structural fix? |
|---|---|---|---|
| RS1 | `HostShipRouteSender.Flush:88–101` | `_pending.Clear()` after the send loop → a throwing `Send` replays every frame | Yes: route state is "latest per ship" → make routes a pull at flush (read `Route.Route` for dirty ids, clear dirty set first) |
| RS2 | `HostVisionRevealSender.Flush:65–74` | same | Yes: clear first; reveal is idempotent state (latest `Active` per key) |
| RS3 | `HostFocusFireSender.Tick:45–69` | `_dirty.Clear()` after loop | Yes: same; counts are recomputed, so clearing first loses nothing |
| RS4 (new) | `HostTickReplicator.Advance:50–58` | `_pendingSpawns.Clear()` after the spawn loop; a throwing `unit.Capture()`/`JsonUtility` (`CreateSpawn:201–215`) replays every frame and also stops despawns and keyframes for all entities for the rest of the match | Not by `finally` (one-shot spawn would be lost). Fail per entity: build spawns into the output first, remove each pending entity as it succeeds |
| RS5 (new) | `HostUnitOrderSender.Flush:84–96` | `_sent[entityId]` updated after `ToClients`; a throwing send repeats for that entity every frame | Yes: update `_sent` before sending (state, not event) |
| ok | `HostCombatEventSender.Flush`, `HostWeaponTargetSender.Flush` | `Dequeue` before `Send` | — |
| ok | `HostReplicatedStateSender.Tick:38–40` | records JSON before send | — |

- Common cause: senders mix "latest state" and "event queue". Structural fix for RS1–RS3, RS5: treat them as state (dirty set + read live value) and clear before sending; only true events (`HostCombatEventSender`) need a queue.

## `Time.timeScale` writers in scope

| Writer | Needs from the one time entry point |
|---|---|
| `ClientReplicationReceiver.cs:57` (every `LateTick` while `Running`/`Paused`) | `ApplyHostScale(float)`: follow the host's pause/speed; entry point decides display state (fixes plan 04 F8 label mismatch) |
| `HostLeftBattleExit.cs:26` | `ResetForExit()` before `ExitGame` (project lifetime: entry point must exist outside the battle scope, or `ExitGame` resets) |
| reader `HostMatchStateSender.cs:24,30` | `float CurrentScale` + `event Changed` instead of polling `Time.timeScale` |

## Risks

- Wire compatibility: see the safety rule. Local builds share `0.1.0` → version check cannot catch a mismatch between two dev builds.
- Moving `*ReplicatedState` changes no key or JSON → wire-safe; registration lines move with them (`SkirmishMode`, `SurvivalMode`, `EconomyModule`, `CaptureSitesModule`, `MapRegistrations`, player scopes).
- `OnlineMatchService` split touches 10 test files, 8 using reflection → rewrite tests against the facade API first.
- Deleting `ReplicaHealthFacade`: behaviour same (Likely); needs a two-PC check by the user (damage numbers, death timing).
- Hangar `:202` cleanup: online launch behaviour; two-PC check.
- Everything online needs the user's two-PC acceptance; agents cannot run it.

## Open questions

1. Release diagnostics: keep the 1 Hz network CSV and `NetworkDebugStatsMessage` in release builds (field reports) or dev-only?
2. `*ReplicatedState` into feature folders (recommended) or keep in `Platform/Networking/States`?
3. Stop radar scanning on clients (CPU) — alarm audio would then need a replicated event?
4. Steam: keep `SteamPlatform` concrete (one vendor, C6) or add an interface now for a second store?
5. Host-side validation gaps (below): fix as bugs before or during the refactor?

## todo answers

- `grep -i todo` in `Services/Networking`: **0** matches. No working-tree changes in scope.

## Possible defects (code reading only; not reproduced)

| # | Where | What |
|---|---|---|
| D1 | `AuthorityCommandSink.cs:50–55` → `UnitOrderService.IssueCappedAttack:125` | Attack target relation not checked on the host: a crafted command can order attacks on own/allied units (UI prevents it locally). Weapons may still refuse (not traced) |
| D2 | `AuthorityCommandSink.cs:50` → `AttackDataFactory.ConstructHardPointData:24–28` | `TargetHardPointId` not range-checked; out of range → exception. Inside the handler Mirror disconnects the sender (`exceptionsDisconnect` default true); if thrown later in a state `Tick`, it hits the host loop (not traced) |
| D3 | `AuthorityCommandSink.cs:44–60` | `Point`/`Waypoints` not checked for NaN/∞ or count; markers check `IsFinite` (`TacticalMarkerRegistry:66`), orders do not |
| D4 | `HumanProductionCommandHandler.cs:35` | client-chosen `Tier` and unlock level not checked by the host (`FactionService` has no level/tier check) — confirms plan 13 F6 |
| D5 | `HostCommandReceiver.cs:30` | no rate limit on client commands |
| D6 | `OnlineMatchService.cs:502–504` | `Kick` returns when the member has no live connection → host cannot kick a disconnected player in the 300 s grace |
| D7 | `SurvivalMode.cs:42` + `SurvivalOutcomeRule:24` + `SurvivalReplicatedState` | client defeat comes from the local rule on replicated units **and** the host phase snapshot (plan 04 F16: client path confirmed = `SurvivalOutcomeRule`); double source, order not verified |
| D8 | design | all entities are spawned on every client regardless of fog (`HostBroadcast.ToClients`) → fog is client-side only (map-hack possible); accept or note |

- Cheats bypass `IPlayerCommandSink` (plan 11): online host can cheat; client cheat calls change only its local replica until the next snapshot (Likely, not traced).

## Not verified

- Mirror message id derives from the type's full name (memory, not Mirror source).
- Whether `IssueHardPointAttack` throws synchronously (D2) and whether weapons refuse friendly targets (D1).
- Assault ability on clients (plan 11 F4): probable local attack order that the host's next `UnitOrderStateMessage` overrides; visible effect not checked.
- Runtime behaviour of every proposal; no tests run, no Play Mode, no two-PC session.
- No diagram (needs the Unity Editor).
