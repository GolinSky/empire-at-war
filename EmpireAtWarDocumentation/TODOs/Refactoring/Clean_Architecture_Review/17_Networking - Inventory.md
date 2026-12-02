---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 17 Networking — Inventory

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/17_Networking]]. Source read 2026-12-02 (all 149 files). Consumers = production files outside `Services/Networking` naming the type (whole-word grep; doc `cref`s included), Tests = test files.

- Role: **H** host only, **C** client only, **B** registered for every battle (offline too), **P** project lifetime (menu + battle).
- Verdict: K keep, R rename, M move, S split, D delete. Target folders → main note `Proposal`.

## Root — tick replication (entity spawn, motion, health)

| Type | Kind | Lines | Role | Purpose | Outside (prod / tests) | Verdict |
|---|---|---|---|---|---|---|
| `NetworkTickService` | class `ITickable` | 109 | H | runs `HostTickReplicator`, sends spawns/despawns (reliable), keyframes (unreliable), health JSON every 0.25 s, `EntityDiedMessage` | Composition 1 / 1 | M `Replication` |
| `HostTickReplicator` | class | 220 | H | net index per entity, pending spawns, despawns, keyframe sampling, AI handover | 0 / 1 | M `Replication`; replay risk (main note RS4) |
| `HostTickOutput` | class | 20 | H | one frame's messages | 0 / 1 | M |
| `DeadReckoningSender` | class | 54 | H | keyframe only on drift or refresh | 0 / 1 | M |
| `NetworkTickClock` | class | 25 | H | fixed 20 Hz tick | 0 / 1 | M |
| `NetworkTickSettings` | static consts | 24 | B | tick, chunk, thresholds | 0 / 1 | M; stale "Phase 3/Phase 0" comment |
| `NetIndexMap` | class | 52 | H+C | `long` id ↔ `ushort` index | 0 / 1 | M |
| `KeyframeChunker` | static | 37 | H | MTU chunks | 0 / 1 | M; D list-returning `Split` overload (tests only) |
| `EntityKeyframe` | struct | 18 | H+C | 14 B quantized motion | 0 / 1 | M |
| `EntityKeyframeCodec` | static | 38 | H+C | encode/decode | 0 / 1 | M |
| `EntityMotion` | readonly struct | 67 | H+C | dead-reckoning model | 0 / 2 | M |
| `ClientReplicaBuffer` | class | 116 | C | timeline (Mirror `SnapshotInterpolation`), tracks | Composition 1 / 2 | M |
| `ClientKeyframeTrack` | class | 63 | C | per-entity keyframe ring | 0 / 1 | M |
| `TickTimelineSnapshot` | struct (Mirror `Snapshot`) | 17 | C | timeline entry | 0 / 0 | M |
| `ClientReplicationReceiver` | class `ILateTickable` | 103 | C | spawn/despawn/keyframe/health/death/match state; **writes `Time.timeScale`** | Composition 1, Squadron cref 1 / 2 | M; S time scale out (F8) |
| `ReplicaEntitySpawner` | class | 93 | C | spawn from save JSON via `PlayerFactoryLookup`; apply health | Composition 1 / 0 | M; merge restore switch with Saves (plan 10) |

## Root — event relays (host sender → message → client receiver)

| Type | Kind | Lines | Role | Purpose | Outside | Verdict |
|---|---|---|---|---|---|---|
| `HostCombatEventSender` | class | 170 | H | order feedback (issuer only), attack targets, ability start/cancel/fire/state | Composition 1 / 0 | M `Events`; R `HostAbilityAndOrderSender`? (open) |
| `ClientCombatEventReceiver` | class | 121 | C | applies the above; skips ships by `IShipRouteReplicaFacade` presence | Composition 1, Squadron cref / 1 | M |
| `HostWeaponTargetSender` | class | 88 | H | weapon target changes + baseline | Composition 1 / 0 | M |
| `WeaponTargetRecord` | class | 89 | H | per-shooter base/main target record | 0 / 0 | M |
| `HostUnitOrderSender` | class | 102 | H | current order per unit when changed | Composition 1 / 1 | M; replay risk RS5 |
| `ClientUnitOrderReceiver` | class | 34 | C | `IUnitOrderReplicaFacade.ApplyReplicaOrder` | Composition 1 / 0 | M |
| `HostShipRouteSender` | class | 104 | H | newest route per ship to owner | Composition 1 / 0 | M; replay risk RS1 |
| `ClientShipRouteReceiver` | class | 31 | C | `ShowReplicaRoute` | Composition 1 / 0 | M |
| `HostVisionRevealSender` | class | 76 | H | firing reveals + baseline | Composition 1 / 2 | M; replay risk RS2 |
| `ClientVisionRevealReceiver` | class | 40 | C | `VisionService.SetReplicaReveal` | Composition 1 / 1 | M |
| `HostFocusFireSender` | class `ITickable` | 80 | H | team focus-fire counts; own baseline via `_loaded` | Composition 1 / 0 | M; replay risk RS3 |
| `ClientFocusFireReceiver` | class | 39 | C | → `ReplicatedFocusFireCounts` | Composition 1 / 0 | M |
| `ReplicatedFocusFireCounts` | class `IFocusFireCounts` | 29 | C | client impl of Orders' port | Composition 1 / 1 | K (correct D2) |
| `HostTacticalMarkerSender` | class `ITickable` | 97 | H | allied markers; own baseline via `_loaded` | Composition 1 / 0 | M |
| `ClientTacticalMarkerReceiver` | class | 36 | C | `ApplyMirror`/`RemoveMirror` | Composition 1 / 0 | M |
| `HostTacticalMarkerReplySender` | class | 35 | H | replies to team | Composition 1 / 0 | M |
| `ClientTacticalMarkerReplyReceiver` | class | 30 | C | replies | Composition 1 / 0 | M |
| `HostMatchStateSender` | class `ITickable` | 32 | H | reads `Time.timeScale`, sends on change | Composition 1 / 0 | M; read from time entry point |
| `HostBattleRecordSender` | class | 23 | H | clock + losses baseline | Composition 1 / 0 | M |
| `ClientBattleRecordReceiver` | class | 27 | C | applies record | Composition 1 / 0 | M |
| `BattleRecordSnapshot` | `[Serializable]` class | 43 | H+C | JSON of `BattleClock` + `BattleLossTracker` | 0 / 0 | M |
| `HostPlayerEconomyFeedback` | class | 98 | H (human scope) | purchase/research/deploy announcements to owner | Composition 1 / 0 | M |
| `ClientPlayerEconomyFeedback` | class | 59 | C (local human scope) | → `FactionAnnouncementService.AnnounceReplicated`, `EconomyNotifier.ShowReplicated` | Composition 1 / 1 | M |
| `SuperWeaponReplication` | class | 56 | B (idle offline) | host relays fire; client fires same salvo | Composition 1 / 0 | M |
| `HostBroadcast` | static | 31 | H | to loaded clients / to team | 0 / 1 | M |
| `NetworkEventSequence` | class | 18 | H | baseline vs queued event order | 0 / 1 | M |

## Root — commands, start gate, session glue

| Type | Kind | Lines | Role | Purpose | Outside | Verdict |
|---|---|---|---|---|---|---|
| `NetworkCommandSink` | class `IPlayerCommandSink` | 50 | C | every command → host | Composition 1 / 0 | M `Commands` |
| `HostCommandReceiver` | class | 73 | H | issuer == connection slot, then `AuthorityCommandSink` | Composition 1 / 2 | M |
| `INetworkPlayerDirectory` | interface | 10 | H | connection → slot; 1 impl (`OnlineMatchService`) | 0 / 2 | D candidate (C6; half the senders call `OnlineMatchService.TryGetPlayer` directly) |
| `IBattleStartGate` | interface | 11 | B | last startup step | `BattleStartupSequence` / 0 | M → `Battle/Flow` (plan 04) |
| `ImmediateBattleStartGate` | class | 14 | offline | next frame | Composition 1 / 0 | M → `Battle/Flow` |
| `HostBattleStartGate` | class | 86 | H | wait all loaded (60 s), send 9 baselines + begin | Composition 1 / 0 | K in Networking |
| `ClientBattleStartGate` | class | 23 | C | report loaded, wait begin | Composition 1 / 0 | K |
| `OnlineBattleLifetime` | class | 39 | H+C | scene exit → `Leave`/`SuspendBattle`; `Ended` → `MarkMatchEnded` | Composition 1 / 1 | K |
| `OnlineHostGameCommand` | class `IGameCommand` | 29 | H | restart = `RestartMatch` | Composition 1 / 0 | R `OnlineHostGameFlow` (with `IGameFlow`) |
| `HostLeftBattleExit` | class | 30 | P (client use) | host left → `timeScale = 1`, `ExitGame` | Composition 1 / 0 | K; time via entry point |
| `AbandonedPlayerTakeover` | class | 164 | H | capture → AI scope → restore same ids | Composition 1 / 0 | K; concrete `PlayerScopeBootstrap` (plan 02) |
| `ClosedSquadronLaunchSlots` | class `ISquadronLaunchSlots` | 12 | C | clients never launch | Composition 1 / 1 | K (rule duplicated in `HangarComponent:202`) |
| `ClientAttackDataFactory` | class `IAttackDataFactory` | 19 | C | attack data with `ReplicaHealthFacade` | Composition 1 / 0 | **D** (F12 settled) |
| `ReplicaHealthFacade` | class `IHealthFacade` | 15 | C | no-op damage | 0 / 0 | **D** |

## Root — replicated state framework + `States/`

| Type | Kind | Lines | Role | Purpose | Outside | Verdict |
|---|---|---|---|---|---|---|
| `IReplicatedState` | interface | 21 | B | `Key`, `Audience`, `Capture`, `Apply` | 0 / 0 | fold into base (1 base, all states derive) |
| `ReplicatedState` | abstract class | 39 | B | register; client → `FollowHost()` | 0 / 0 | M Battle-owned contract; generic `<TSnapshot>` owns JSON |
| `ReplicatedStateRegistry` | class | 31 | B | key → state; pending until registered | Composition 1 / 3 | M with base |
| `HostReplicatedStateSender` | class `ITickable` | 66 | H | every 0.5 s send changed JSON to audience | Composition 1 / 0 | K Networking |
| `ClientReplicatedStateReceiver` | class | 23 | C | → registry | Composition 1 / 0 | K |
| `PlayerEconomyReplicatedState` | `ReplicatedState` | 101 | B (human scope) | money, income, queue, research → owner | Composition 1 / 1 | M → `Battle/Economy` |
| `PlayerReserveReplicatedState` | `ReplicatedState` | 97 | B (human scope) | reserve, capacity, super weapons → owner | Composition 1 / 1 | M → `Battle/Economy` |
| `StationLevelReplicatedState` | `ReplicatedState` | 50 | B (human scope) | station levels → all | Composition 1 / 0 | M → `Battle/Economy` |
| `AiStationLevelReplicatedState` | `ReplicatedState` | 35 | H (AI scope) | same key as human state | Composition 1 / 0 | M → `Battle/EnemyAi` (names `EnemyFactionModel`) |
| `StationLevelSnapshot` | `[Serializable]` | 11 | B | shared snapshot | 0 / 0 | M with the two |
| `CaptureSitesReplicatedState` | `ReplicatedState` | 65 | B | sites in layout order | Composition 1 / 1 | M → `Battle/Map` |
| `ReinforcementZonesReplicatedState` | `ReplicatedState` | 45 | B | relays | Composition 1 / 1 | M → `Battle/Map` |
| `SurvivalReplicatedState` | `ReplicatedState` | 50 | B (Survival) | wave, phase, countdown | Composition 1 / 0 | M → `Battle/Flow/Survival` |
| `BattleVictoryReplicatedState` | `ReplicatedState` | 45 | B (Skirmish) | observed bases | Composition 1 / 1 | M → `Battle/Flow` |

## `Messages/` (23) + `Online/Messages/` (10)

All are `struct : NetworkMessage` except `EntitySpawnKind`, `PlayerCommandKind` (enums) and `PlayerCommandSerialization` (static Mirror reader/writer, 178 lines). Consumers outside: 0 except `LobbySlotEditMessage` (Menu 1) and a `cref` to `UnitOrderStateMessage` (ShipAbilities). C4 check → main note `Messages`.

| Message | Dir | Fields (non-primitive) | C4 |
|---|---|---|---|
| `AttackTargetMessage` | H→C | `long[]` | ✓ |
| `BattleRecordMessage` | H→C | JSON | ✓ opaque |
| `EntityDespawnMessage`, `EntityDiedMessage` | H→C | — | ✓ |
| `EntityHealthMessage` | H→C | JSON `UnitHealthSave` | ✓ opaque |
| `EntityKeyframesMessage` | H→C unreliable | `EntityKeyframe[]` | ✓ |
| `EntitySpawnMessage` | H→C | `EntitySpawnKind`, JSON `UnitSave`/`StructureSave` | ✓ opaque |
| `FocusFireCountMessage`, `MatchStateMessage`, `NetworkDebugStatsMessage` | H→C | — | ✓ |
| `OrderFeedbackMessage` | H→issuer | `UnitActionId`, `PlayerId`, `Vector3[]` | ✗ ctor maps live `UnitOrder` (behaviour) |
| `PlayerCommandMessage` + `PlayerCommandKind` | C→H | 9 command structs (PlayerCommands) | ✓ (custom serializer) |
| `PlayerEconomyFeedbackMessage` | H→owner | `FactionFeedbackKind` (Services/Audio), `UnitRequestKind` | ✓ |
| `ReplicatedStateMessage` | H→C | `string Key`, JSON | ✓ opaque |
| `ShipAbilityEventMessage` | H→C | `ShipAbilityId`, `ShipAbilityState` | ✗ static `Capture(ShipAbilitySlot)` reads live slot |
| `ShipAbilityFireMessage` | H→C | `Vector3` ×2 | ~ `Fire` property builds `ShipAbilityFire` |
| `ShipRouteMessage` | H→owner | `Vector3[]` | ✓ |
| `SuperWeaponFiredMessage` | H→C | `PlayerId`, `SuperWeaponType` | ✓ |
| `TacticalMarkerMessage`, `TacticalMarkerReplyMessage` | H→team | marker enums | ✓ |
| `UnitOrderStateMessage` | H→C | `UnitOrderType` | ✓ |
| `VisionRevealMessage` | H→C | `PlayerId` | ✓ |
| `WeaponTargetMessage` | H→C | `AttackType`, `HardPointType` | ✓ |
| `LobbyHelloMessage` | C→H | strings, `ulong` | ✓ |
| `LobbyStateMessage` | H→C | `LobbyMember[]`, `LobbyMode`, JSON | ✓ |
| `LobbyRejectedMessage` | H→C | `OnlineError` | ✓ |
| `LobbyReadyMessage`, `LobbySlotEditMessage`, `LobbyLeaveMessage` | C→H | ints | ✓ |
| `BattleStartMessage` | H→C | JSON `BattleSetupSave`, credential | ✓ (private credential) |
| `BattleLoadedMessage`, `BattleBeginMessage`, `BattleSynchronizedMessage` | both | empty | ✓ |

## `Online/` — lobby, reconnect, Steam

| Type | Kind | Lines | Role | Purpose | Outside (prod / tests) | Verdict |
|---|---|---|---|---|---|---|
| `OnlineMatchService` | class | 1,023 | P | everything online (main note `OnlineMatchService`) | Composition 6, Menu 5, `PlayerDisplayNames` / 10 | S |
| `OnlineLobby` | class | 171 | P (host) | members, ready, credentials, seating, rebind | Menu 2 (`HOST_CONNECTION_ID`) / 3 | M `Lobby` |
| `LobbyMember` | struct | 14 | P | wire + UI row | Menu 1 / 2 | M |
| `LobbyMode` | enum | 10 | P | Skirmish/Survival | Menu 4 / 2 | M |
| `OnlineRole` | enum | 9 | P | None/Host/Client | Composition 2, Menu 4 / 5 | M |
| `OnlineError` | enum | 23 | P | error line | Menu 5 / 4 | M |
| `OnlineLineup` | static | 51 | P (host) | Survival co-op fitting | 0 / 1 | M `Lobby` |
| `OnlineNetworkManager` | `NetworkManager` MB | 38 | P | lifecycle events | 0 / 3 | M `Transport` |
| `OnlineRecoveryProgress` | class | 20 | P | recovery text for loading | Composition, Loading, SceneService / 10 | M `Reconnect` |
| `ReconnectReservations` | class | 56 | P (host) | 300 s grace, 180 s load | 0 / 2 | M `Reconnect` |
| `ReconnectSessionRecord` | class | 15 | P (client) | recovery record | 0 / 4 | M |
| `ReconnectSessionStore` | class | 121 | P (client) | binary file IO, atomic replace | 0 / 4 | M (IO stays in Platform: OK) |
| `ReconnectTransport` | enum | 8 | P | Kcp/Steam | 0 / 4 | M |
| `SteamPlatform` | class | 428 | P | Steamworks: init, lobbies, invites, presence, avatars | Composition, Popups, Menu 2 / 11 | K concrete (one vendor); M `Steam` |
| `SteamFriend` | readonly struct | 16 | P | `CSteamID` + name | Menu 1 / 0 | R field `ulong` (no `CSteamID` outside) |
| `SteamLobbyListing` | readonly struct | 23 | P | `CSteamID` + row | Menu 1 / 0 | same |
| `SteamTestIsolation` | static | 27 | Editor | keep Steam off in tests | Composition 1 / 2 | K |

## `Diagnostics/` (26 files, 1,706 lines) — all ship in release (no `#if`)

| Type | Kind | Lines | Role | Purpose | Outside | Verdict |
|---|---|---|---|---|---|---|
| `NetworkStatsCollector` | class `ITickable` | 211 | H+C | 1 Hz CSV (`BattleTelemetry/*_net/pools/links/speed.csv`) + overlay lines | Composition 1 | K; names Combat `ShotPoolPrewarmer`, `AttackSequenceDiagnostics` |
| `NetworkStatusModel` | class | 24 | B | overlay visible + lines | Composition, Cheats | K |
| `NetworkStatusOverlayView` | MB (IMGUI) | 51 | H+C | overlay | Composition 1 | R `NetworkStatusOverlay` (no `View`) |
| `INetworkRoleStats` | interface | 16 | H+C | 2 impls | Composition 1 | K |
| `HostNetworkStats` | class | 76 | H | tick rate, links; sends `NetworkDebugStatsMessage` | Composition 1 | K |
| `ClientNetworkStats` | class | 140 | C | timeline, corrections, drift | Composition 1 | K |
| `IPingSource` / `NetworkPingSource` | interface / class | 12 / 49 | B | ping for HUD | PerformanceOverlay / Composition | K (Ui boundary) |
| `ClientReplicaStats`, `ClientShipSpeedRatio`, `HostShipSpeedStats`, `SquadronDriftStats` | classes | 83, 52, 68, 33 | — | stat helpers | 0 | K |
| `SlowShipCause`, `SlowShipClassifier`, `SlowShipSample` | enum / static / struct | 18, 27, 29 | H | slow ship CSV | 0 | K |
| `NetworkStatsFiles`, `NetworkStatsCsvWriter`, `NetworkStatsRow`, `NetworkStatsWindow` | classes / struct | 184, 54, 47, 17 | — | CSV IO | 0 | K |
| `NetworkTrafficCounter`, `MessageTraffic` | classes | 71, 34 | — | Mirror diagnostics hooks | 0 | K |
| `NetworkLinkProbe`, `NetworkLinkSample`, `SteamLinkAggregate` | static / struct / class | 36, 22, 84 | — | Steam link status (Steamworks types) | 0 | K (vendor) |
| `ShotPoolStats`, `ShotPoolSample` | class / struct | 73, 28 | — | combat pool stats in network CSV | 0 | M → `Platform/Diagnostics` (not networking) |
