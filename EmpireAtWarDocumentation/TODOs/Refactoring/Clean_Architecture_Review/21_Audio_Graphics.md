---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 21 Audio and Graphics — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only (2026-12-02): source read, git history, whole-word grep. No source edit, no test run, no Play Mode, no Serena, no diagram (needs the Editor).

## Scope

- `Services/Audio` (42 files, 2,394 lines), `Services/Graphics` (9 files, 822 lines).
- Read from both sides: `Components/Ship/Audio/*` (7 files, 379 lines), audio members of `Squadron`, `Ship`, `ShipInstaller`, `SquadronInstaller`, `IHealthAudioEvents`, `UiSfxMute`, `RandomAudioClips`, `AudioSettingsData`, every other `AudioSource`/`IShipSfxService`/`SfxProfile` user (`SuperWeaponFireService`, `HarmonicBombEffects`, `HarmonicBombView`, `WorldMarkerController`, `CaptureSiteAnnouncer`, `SuperWeaponPresenter`, `FactionUiController`, `CaptureSiteBuildUiController`, `ClientPlayerEconomyFeedback`, settings UI).

## First-pass leads (verdicts)

| Lead | Verdict | Evidence |
|---|---|---|
| Audio/Graphics are details (X2/X3); battle raises events, audio decides | **Confirmed as target**, partly true today | weapons already work this way (`TryPlayWeaponShot(handle, WeaponProfile, …)` resolves the sound inside the service); other cues are resolved by unit code |
| No audio MVP; SFX service decides; no budget helpers | **Keep** | no MVP types in scope; budgets live inside `ShipSfxService.FindSlot/ApplyMix` |
| `Services/Audio ↔ Services/VContainer` 34/23 | **Changed** | real edges: lifecycle interfaces (`EmpireAtWar.Lifecycle`, moves to `Core` per plan 02) in 11 of 42 audio files; registrations in `ProjectScope`, `SkirmishScope`, `SkirmishServiceRegistrations`, `MainMenuScope`, `HumanPlayerScope`. `Services/Audio` uses no VContainer type; `using VContainer` is unused in `ShipSfxService`, `MusicService`, `AudioSettingsApplier` |
| Unit code knows audio data types | **Confirmed** | `AudioShipComponent` (`ShipSfxData`, `ShipUnitAudioProfile`, `ShipAbilityAudioProfile`, `ShipSfxHandle`), `AudioDialogShipComponent` (`ShipSfxData`, `ShipVoiceSet`), `Squadron.cs:65,91–94,157–182` (`IShipSfxService`, `ShipSfxData`, `ShipSfxHandle`, `ShipUnitAudioProfile`, `SfxProfile`). Plus 3 not in the lead: `HarmonicBombView.detonation : SfxProfile`, `SuperWeaponFireService` (`ShipSfxData`, `ShipSfxSources`, own `AudioSource`), `WorldMarkerController` (own `AudioSource`, `AudioMixer`) |
| `ShipSfxService` 412, `FactionAnnouncementService` 335 | **Confirmed** (411 / 335) | split proposals below |
| Audio keyed by `FactionType` | **Confirmed + 1 more** | `MusicAudioData.battleMusicData`, `ShipSfxData.voices`, `InterfaceSfxData.factionAnnouncers`, **code** ternary `MenuFactionSfxService.cs:36` (non-Empire → Rebellion clip) |
| `GraphicsUpscalerSupport` static holder read by settings UI | **Confirmed** | readers `SettingsDraftEditor:56–57`, `SettingsRouteUiController:61,75`; writer `GraphicsSettingsApplier.Tick:42` |
| `GraphicsSettingsApplier` reads/writes prefs | **Refuted** | no `PlayerPrefs`/file IO. `JsonUtility.FromJsonOverwrite` (`:106,108,111`) patches private URP fields (`m_OpaqueDownsampling`, `m_IUpscalerName`) on the runtime pipeline clone. Persistence is `SettingsService` (plan 18). Plan 18 note line 27 repeats the wrong claim |
| `ShipAmbienceService.ApplyChanges` replay risk | **Changed** | see `Replay risk` — the failure is a list desync, not a per-frame replay |

## Inventory

Verdicts: K keep, R rename, M move, S split, D delete. Target folder in `Proposal`.

### Platform/Audio — battle SFX

| Type | Kind | Lines | Purpose | Consumers (prod) | Verdict |
|---|---|---|---|---|---|
| `ShipSfxService` | service, `ITickable`, `ILateTickable` | 411 | pooled positional SFX + unit voice channel + mix + ducking + pause | via `IShipSfxService` 3, `IWorldSfxService` 1 | S (voice channel), add cue API |
| `IShipSfxService` | iface | 24 | play API for units | `AudioShipComponent`, `AudioDialogShipComponent`, `Squadron` | K (boundary), reshape |
| `IWorldSfxService` | iface | 11 | owner-based one-shot | `HarmonicBombEffects` | K |
| `ShipSfxData` | `Data` SO | 132 | sound catalog: weapons, units, abilities, voices, mix tuning | 10 prod files | K; stop exposing to unit code |
| `SfxProfile` | serializable | 32 | clip(s), volume, priority, cooldown, max instances, loop, local | 12 prod files | K |
| `ShipUnitAudioProfile` | serializable | 28 | engine, explosion, alarm, ready clip per unit | `AudioShipComponent`, `Squadron` | K, audio-internal |
| `ShipAbilityAudioProfile` | serializable | 23 | start/execution/end/restore per `ShipAbilityId` | `AudioShipComponent` | K, audio-internal |
| `WeaponAudioProfile`, `WeaponFamilyAudioProfile` | serializable | 17, 17 | per weapon / family sound | `ShipSfxData` | K |
| `ShipVoiceSet` | serializable | 22 | selection/move/attack/alarm/damage clips | `AudioDialogShipComponent` | K, audio-internal; `Damage` dead |
| `ShipSfxHandle` | plain | 25 | per-unit token: id, owner, destroyed, cloaked | installers 2, `AudioShipComponent`, `Squadron` | K; add unit type + cue timers |
| `ShipSfxSources` | Mono | 13 | prefab with 48 SFX sources + voice source | 4 services + `SuperWeaponFireService` | K |
| `ShipAmbienceService` | service + 2 Burst jobs | 193 + 26 + 20 | distance-faded fleet hum loop | composition only | K; fix desync |
| `ShipAmbienceData` | `Data` | 23 | loops, radii, fade | ambience | K |

### Platform/Audio — interface, announcer, UI, music, settings

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `InterfaceSfxService` | service | 101 | reject click, ability-cancel click, announcer source with priority, station-upgrade chain | UI 3, audio 3 | K; announcer part → voice channel (optional) |
| `IInterfaceSfxService` | iface | 14 | same | 6 prod + 4 test files | K |
| `InterfaceSfxData` | `Data` | 56 | super weapon cues, faction announcer sets, menu faction clips | 7 | K; `AbilityActivated` dead |
| `FactionAnnouncementService` | service, player scope | 335 | local faction announcer: economy + battlefield events | composition, `ClientPlayerEconomyFeedback` (concrete) | S |
| `IFactionAnnouncer` | iface | 12 | per-clip cooldown gate + clips | `CaptureSiteAnnouncer` | K |
| `FactionAnnouncerSet` | serializable | 54 | 21 announcer clips | announcers | K; `MiningLost` dead |
| `AnnouncementPriority` | enum | 10 | Defeat < Warning < Notification < Progress | 5 | K |
| `AnnouncementCooldowns` | static consts | 10 | 1.5 / 8 / 8 s | 2 | K |
| `FactionFeedbackKind` | enum | 14 | economy feedback kinds | Networking 3 (message field), notifications, announcer | M → Battle/Economy (`EconomyFeedbackKind`) |
| `AbilityTargetingSfx` | listener | 52 | local caster reject/cancel clicks | composition | K |
| `SelectionSfx` | listener | 71 | selection-change cue | composition | K |
| `UiSfxService` + `IUiSfxService` | service + iface | 58 + 8 | click/select one-shot, one per frame | `SelectionSfx`, `UiClickListener` (both audio) | K service; iface C6 D-candidate |
| `UiClickListener` | listener | 113 | hooks uGUI button clicks globally | composition | K |
| `UiSfxData`, `UiSelectSfx` | `Data`, enum | 35, 10 | UI cue clips | UI SFX | K |
| `MenuFactionSfxService` + iface | service | 46 + 9 | menu faction pick clip | 4 menu routes | K; per-faction data (FS phase 3) |
| `MusicService` + `IMusicService` | service + iface | 168 + 9 | scene/faction playlist, Addressables stream, fade, duck | `ShipSfxService` only | K; iface C6 D-candidate; base `Service` D |
| `MusicAudioData`, `MusicData` | `Data`, dict | 26, 11 | menu list + per-faction battle lists | music | K; namespace `EmpireAtWar.Models.Audio` → fix |
| `AudioService` + `IAudioService` | wrapper + iface | 26 + 20 | forwards `AudioSource` calls; `AudioListener.pause` | 7 prod + 4 test fakes | K (test seam); drop `Service`/`IService` |
| `AudioSettingsApplier` + `IAudioSettingsPreview` | applier + iface | 99 + 10 | mixer volumes, unfocused mute, live preview | settings | K |

### Unit-side audio (plan 05 scope, judged here as the other side)

| Type | Lines | Notes |
|---|---|---|
| `AudioShipComponent` | 164 | engine speed, ability transitions, shield transitions, alarm, hardpoint lost, hyperspace; holds 4 refusal rules |
| `AudioDialogShipComponent` | 81 | unit voice lines for the local owner; serialized `voicedAbility` + `abilityVoice` clip; `HarmonicBomb` special case `:67` |
| `ShipShieldAudioState` | 43 | hysteresis **and** cooldown |
| `ShipEngineAudioState` | 33 | smoothing + 1.5 s surge interval |
| `IAudioShipComponent`, `IAudioDialogShipComponent`, `IShipEngineAudioObserver` | 32, 16, 10 | `IShipEngineAudioObserver` implemented by `ShipMoveModel` (Movement → Audio name) |

### Platform/Graphics

| Type | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|
| `DisplaySettingsApplier` + `IDisplayOptions` | 233 + 24 | monitor, window mode, resolution, Hz, cursor confinement | `SettingsService` (`is IDisplayOptions` ×4), `SettingsDisplayEditor`, `SettingsDraftEditor` | K |
| `GraphicsSettingsApplier` + `IGraphicsOptions` | 150 + 12 | quality level, VSync, frame cap, runtime URP clone, render scale, upscaler, nebula toggle, DLSS skip recovery | `SettingsDraftEditor` | K; absorb upscaler support |
| `GraphicsUpscalerSupport` | 70 | static: available upscalers, DLSS probe cache, `DlssDisabled` event, labels | settings UI 2, applier | D as static → instance (see Graphics) |
| `Fsr3Upscaler`, `Fsr3CameraHistory`, `Fsr3UpscalerOptions` | 155, 78, 14 | URP `AbstractUpscaler` plugin for FSR 3.1 | URP registry | M → `Platform/Graphics/Upscalers` |
| `DlssExecutionProbe` | 86 | one-pixel DLSS sanity render | `GraphicsUpscalerSupport` | M → `Upscalers` |

## Audio flows

- **Music:** `MusicService` (project scope) → `ISceneService.OnSceneActivation` → `MusicAudioData.GetMusicList(scene, faction)`; battle faction = local slot (`IOnlineLocalSlot`) / first human / simulation slot 0 → random track → `AssetReferenceT<AudioClip>.LoadAssetAsync` (`:105`) → `Tick` fades in/out (1 s), advances on end, releases the track (`:127`). Ducking: `SetVoiceDucking` → gain 0.2, applied in `Tick`.
- **Ship SFX:** unit code → `IShipSfxService.Try*` → `Request` (`:133`) admits or refuses → slot in a 48-source pool (`ShipSfxSources`) → `Tick` (order `SHIP_SFX_TICK` 1000) follows emitters, recomputes camera gain/pan, expires leases → `LateTick` (1000) stops voice during announcements, `ApplyMix` (3 power budgets: cues 1.0, engines 1.0, weapons 0.5; instant drop, smooth recovery 0.05 s).
  - One-shots: ability start/end/restore, shields up/down, alarm, hardpoint lost, hyperspace, acceleration, squadron move, squadron explosion (`ReleaseShip`).
  - Loops (0.12 s lease, renewed every tick by the caller): engines (`TryHoldEngine`, own cap 6), ability execution (`TryHoldLoop`), weapon loops for fast salvos (`:127`).
  - Weapon shots: `IWeaponFireEvents.ShotEmitted` → `Ship`/`Squadron` → service resolves `WeaponType`/`WeaponFamily` → profile.
  - Shield impacts: `HealthComponent : IHealthAudioEvents.ShieldImpacted` → `Ship` → component → service (skips per-ship cap and throttle).
- **Voices/dialog:** `AudioDialogShipComponent` (registered only for local-owner units, `ShipInstaller:84`, `SquadronInstaller:75`) → `TryPlayVoice` / `TryPlayAlarmVoice` → one voice source; 2 s voice cooldown; refused while announcing.
- **Ambience:** `ShipAmbienceService` tracks every unit-type entity; 1 Hz audible mask (friendly, or visible + not cloaked + alive); Burst job finds nearest audible unit to camera focus every 0.25 s → one looping hum, gain by distance (50–300) × zoom.
- **Interface/announcer:** `InterfaceSfxService` (battle) owns a UI source and an announcer source (on the Voice mixer group). Priority: Defeat 1 … Progress 4; `Progress` never interrupts. Station upgrade queues "new construction" after the first line.
  - Faction announcements: `FactionAnnouncementService` (human player scope) subscribes to `FactionService`, `ReinforcementService`, `ReinforcementModel`, entity locator (unit loss, station level, structure damage, enemy fleet visibility), battle result. Online client: `ClientPlayerEconomyFeedback` → `AnnounceReplicated`.
  - Capture sites: `CaptureSiteAnnouncer` → `IFactionAnnouncer`.
  - Super weapons: `SuperWeaponPresenter` → `IInterfaceSfxService.PlayAnnouncement` + `InterfaceSfxData` clips.
- **UI SFX:** `UiClickListener` (project scope) hooks `Button.onClick` of the clicked button for one frame → `UiSfxService.RequestClick`; `SelectionSfx` → `RequestSelect`; `UiSfxService.LateTick` plays one cue per frame (selection wins). Menu faction pick: `MenuFactionSfxService`.
- **Bypasses (no service decision):** `SuperWeaponFireService.FireShot:205–206` (own `AudioSource`, every orbital shot, no camera/fog/budget), `WorldMarkerController.Added:64` (own source, marker ping), `MarkerRadialUi.prefab` has an `AudioSource`.
- **Mixer/volume:** `AudioMixer` (project instance) groups Master → Music, Voice, Sfx → Ducked. `AudioSettingsApplier` writes `Master/Music/Voice/SfxVolume` = authored dB + 20·log10(gain), from first `Tick` (mixer writes need `Start`); unfocused mute on Master. `SfxDuckVolume` owned by `ShipSfxService.ApplyMix:323`.
- **Pause:** `ShipSfxService.Tick:254–255` sets `AudioListener.pause = timeScale == 0` every frame; music, voice, interface, UI, menu sources set `ignoreListenerPause = true`; ambience pauses its own source.
- **Lifecycle orders:** `SHIP_SFX_TICK` (1000) = run after every entity `Tick` that renews loop leases and pushes positions; `SHIP_SFX_LATE_TICK` (1000) = after `COMBAT_LATE_TICK` (shots of this frame) before `NAVIGATION_LATE_TICK`; `SHIP_SFX_DISPOSE` (-1000) = dispose last so dying units can still call `ReleaseShip`; `INTERFACE_SFX_INITIALIZE` (-301) = sources exist before player scopes (-300) subscribe announcers. Plan 02's "flush sound requests" wording is loose: requests start at once; `Tick` updates the live slots.

## Play/refuse rules

One table for every rule in the audio path. Owner column = where it lives today.

| # | Rule | Where | Inputs | Owner |
|---|---|---|---|---|
| 1 | No sound after dispose | `ShipSfxService.cs:87,104,137,…` | service state | service |
| 2 | Destroyed unit plays nothing except its explosion | `ShipSfxService.cs:137` | handle `IsDestroyed` | service |
| 3 | `LocalFeedback` profile only for local owner | `:138` | owner, local player | service |
| 4 | Camera/vision gain: behind camera, hostile cloaked, hostile not visible → 0; edge, offscreen margin, zoom | `:347–365` | camera, vision, locator, cloaked | service |
| 5 | Inaudible loop is not renewed | `:151` | gain × scale | service |
| 6 | Paused → no new starts; weapon shots refused | `:124,157` | `Time.timeScale` | service |
| 7 | Per-profile global cooldown (`SfxProfile.cooldown`) | `:158,180` | per profile | service |
| 8 | Start throttle: `startsPerWindow` per `startWindow` for ship cues below priority 60 and all weapons | `:159–162,181` | global queue | service |
| 9 | Caps: per-ship voices (not engines), per-profile `maxInstances`, engine cap; priority steal, silent voice first | `:186–221` | slots | service |
| 10 | Weapon loop vs one-shot by salvo size and interval | `:127` | weapon, time scale | service |
| 11 | Voice: refused while announcing, while voice plays, during 2 s cooldown unless `interruptChatter` | `:240–242` | voice source, interface | service |
| 12 | Announcement stops unit voice | `:282`, `InterfaceSfxService.cs:74` | announcer | service ×2 |
| 13 | **Alarm cooldown** (random `alarmDelay`, set on success) | `AudioShipComponent.cs:124–126` | per ship, `Time.time` | **component** |
| 14 | **Hardpoint-lost 1 s cooldown** (literal, set on success) | `AudioShipComponent.cs:148–150` | per ship, `Time.time` | **component** |
| 15 | **Restore cue only for local owner** | `AudioShipComponent.cs:110` | handle owner, local player | **component** |
| 16 | **Shield up/down cooldown** `shieldCueCooldown` (4 s), set on transition even if the service refuses | `ShipShieldAudioState.cs:29–31,36–38` | per ship per direction | **component state** |
| 17 | Shield hysteresis (up at ≥ `shieldUpThreshold`) | `ShipShieldAudioState.cs:26,33` | health | component (detection, not refusal) |
| 18 | No shield cue on the killing hit | `AudioShipComponent.cs:134` | health | component |
| 19 | Engine surge at most every 1.5 s | `ShipEngineAudioState.cs:8,26` | per ship | component state |
| 20 | Ability cue choice: profile clip, else generic activated/canceled only from Ready/Active | `AudioShipComponent.cs:98–108` | ability state | component (sound design) |
| 21 | Paused/zero-dt → no engine/loop updates | `AudioShipComponent.cs:71` | `Time.deltaTime` | component |
| 22 | Voice lines only while selected | `AudioDialogShipComponent.cs:45,50,55` | selection | component |
| 23 | HarmonicBomb ability voice interrupts chatter | `AudioDialogShipComponent.cs:67` | `ShipAbilityId` | component (id special case) |
| 24 | Dialog component exists only for local-owner units | `ShipInstaller.cs:84`, `SquadronInstaller.cs:75` | owner | composition |
| 25 | Squadron engine only while not arrived and moving | `Squadron.cs:302–307` | flight | entity |
| 26 | Squadron explosion only if destroyed and `playDestructionSound` | `Squadron.cs:909–910` | release reason | entity |
| 27 | Announcer per-clip cooldown; nothing after battle end | `FactionAnnouncementService.cs:119–121` | per clip | announcer service |
| 28 | Announcer priority: `Progress` never interrupts; equal/lower waits; Defeat blocks `PlayAnnouncement` | `InterfaceSfxService.cs:60,66` | playing priority | interface service |
| 29 | Reject click 0.15 s cooldown | `InterfaceSfxService.cs:51` | global | interface service |
| 30 | Unit-loss line only if the unit was on camera in the last 5 s; 8 s cooldown | `FactionAnnouncementService.cs:111–115,231` | per entity | announcer |
| 31 | Structure under attack 20 s per structure | `:251–253` | per entity | announcer |
| 32 | Enemy fleet line after 20 s with no visible enemy | `:271–276` | visible set | announcer |
| 33 | Cap reached once until capacity drops; 3 s | `:181–196` | capacity | announcer |
| 34 | Station upgrade: own ⇒ upgrade line; hostile ⇒ enemy line; production host owner ⇒ own line | `:241–242` | owner, production host | announcer |
| 35 | No defeat line in simulation | `:287` | game mode | announcer |
| 36 | Mining captured own cooldown (random clip defeats per-clip cooldown); local only | `CaptureSiteAnnouncer` `HandleCaptured` | local, own timer | **caller (Battle/Map)** |
| 37 | Local caster only for targeting reject/cancel | `AbilityTargetingSfx.cs:31,36` | local | audio listener |
| 38 | Selection cue only on real change; skip pruning, terrain | `SelectionSfx.cs:41,55,60` | selection subject | audio listener |
| 39 | One UI cue per frame; selection beats click | `UiSfxService.cs:42–48` | pending flags | UI SFX service |
| 40 | Buttons with `UiSfxMute` are silent | `UiClickListener.cs:81–82` | marker component | UI listener |
| 41 | Ambience audible mask: friendly or visible, not cloaked, alive | `ShipAmbienceService.cs:154–157` | vision, cloak | ambience |
| 42 | Orbital shots always play, no rule | `SuperWeaponFireService.cs:206` | — | **caller (Battle/Abilities)** |
| 43 | Marker ping only friendly and fresh (≤ `FRESH_MARKER_SECONDS`) | `WorldMarkerController.cs:57,63–64` | marker | **caller (Battle/Orders)** |

### Recommendation: move rules 13–16 into `ShipSfxService` (smallest change)

- **Do it.** The voice alarm already made this move: `AudioDialogShipComponent` kept `_alarmReadyAt` until `859bf2dc6`; the service now owns `CanPlayVoice`. Rules 13–16 are the same kind (time throttles per unit cue).
- State the service holds: 4 floats per unit — `AlarmReadyAt`, `HardPointReadyAt`, `ShieldDownReadyAt`, `ShieldUpReadyAt`.
  - Store them as `internal` fields on `ShipSfxHandle` (audio-owned per-unit token, one per entity scope). No dictionary, no lookup, no leak.
  - Cleanup: `ReleaseShip` resets the 4 fields. Both release paths already call it (`AudioShipComponent.Release:159`, `Squadron.Release:909`), so a reused pooled view starts clean. Same as today: `ShipShieldAudioState.Reset` + component fields reset per view.
- API: one cue enum instead of profiles.
  - `bool TryPlayCue(ShipSfxHandle ship, ShipCue cue, Vector3 position)`; `ShipCue { Acceleration, Alarm, HardPointLost, ShieldsDown, ShieldsUp, Hyperspace, Move }`.
  - `void PlayAbilityTransition(ShipSfxHandle ship, ShipAbilityId id, ShipAbilityState previous, ShipAbilityState state, Vector3 position)` → rule 15 and rule 20 move together (sound design + local-owner filter).
  - `bool TryHoldEngine(ShipSfxHandle ship, Vector3 position, float volumeScale, float pitch)`; `bool TryHoldAbilityLoop(ShipSfxHandle ship, ShipAbilityId id, Vector3 position)`; `void ReleaseShip(ShipSfxHandle ship, bool destroyed, Vector3 position)`.
  - The service resolves profiles from `ShipSfxData` by the handle's `UnitTypeId` (new ctor arg; `ShipType`/`SquadronType` are already registered in both entity scopes).
- Component keeps: transition detection (`ShipShieldAudioState` without the cooldown, `ShipEngineAudioState`, ability state diff), event routing, the killing-hit skip (18). No budget helper class, no MVP.
- Callers that change: `AudioShipComponent`, `AudioDialogShipComponent` (voice set from handle faction), `Squadron` (engine, move, release; `_unitAudio`, `_moveSound`, `ShipSfxData` deps go), `ShipInstaller`, `SquadronInstaller` (handle ctor).
- Behaviour identical except:
  - **Clock.** Component cooldowns use `Time.time` (scaled); the service clock `_time` adds unscaled delta while unpaused (`:293`). At Fast speed (`FAST_TIME_SCALE = 4`) a moved cooldown lasts 4× more game time. Identical only if the service reads `Time.time` for these 4 timers. User decides (open question 1).
  - **Shield cooldown start.** Today it starts on the transition even when the service refuses (budget). Keep that order to stay identical.
- Optional, same direction: rule 23 → data (`ShipAbilityAudioProfile.InterruptsChatter`); rule 36 → `IFactionAnnouncer.Announce` with a per-key cooldown (random clips); rules 42–43 → through `IWorldSfxService`/`IUiSfxService` (changes behaviour: orbital shots become camera/fog-attenuated — open question 3).
- Keep outside the service: rule 22 (selected unit speaks) and rule 24 (dialog for local owner) — they choose the speaker, not the mixer's room. Moving 22 needs selection state in audio. Open question 2.

## Contract direction

### Battle/UI types that name audio types

| File | Audio types named | Allowed after proposal? |
|---|---|---|
| `Components/Ship/Audio/AudioShipComponent` | `IShipSfxService`, `ShipSfxData`, `ShipSfxHandle`, `ShipUnitAudioProfile`, `ShipAbilityAudioProfile` | only `IShipSfxService`, `ShipSfxHandle`, `ShipCue` |
| `Components/Ship/Audio/AudioDialogShipComponent` | `IShipSfxService`, `ShipSfxData`, `ShipVoiceSet`; serialized `AudioClip abilityVoice` | `IShipSfxService`, handle; clip → catalog (asset move) |
| `Entities/Squadron/Squadron` | `IShipSfxService`, `ShipSfxData`, `ShipSfxHandle`, `ShipUnitAudioProfile`, `SfxProfile` | `IShipSfxService`, handle, `ShipCue` |
| `Entities/Ship/ShipInstaller`, `SquadronInstaller` | `ShipSfxHandle` | yes (composition) |
| `Entities/BaseEntity/EntityBindings` | `AudioShipComponent`, `AudioDialogShipComponent` | yes (battle-side components) |
| `ShipMoveModel` | implements `IShipEngineAudioObserver` | rename `IShipMoveModelObserver`, move to Movement (plan 05) |
| `HealthComponent` | implements `IHealthAudioEvents` (Health-owned) | yes; optional rename `IHealthFeedbackEvents` |
| `HarmonicBombEffects`, `HarmonicBombView` | `IWorldSfxService`, `SfxProfile` (serialized on view prefab) | iface yes; profile → catalog keyed by effect id (optional) |
| `SuperWeaponFireService` | `IAudioService`, `ShipSfxData`, `ShipSfxSources`, `SfxProfile`, `AudioSource` | no → `IWorldSfxService` |
| `WorldMarkerController` | `IAudioService`, `AudioMixer`, `AudioSource` | no → `IUiSfxService` |
| `CaptureSiteAnnouncer` | `IFactionAnnouncer`, `FactionAnnouncerSet`, `AnnouncementPriority`, `AnnouncementCooldowns` | yes (announcer surface) |
| `SuperWeaponPresenter`, `FactionUiController`, `CaptureSiteBuildUiController` (UI) | `IInterfaceSfxService`, `InterfaceSfxData` | UI → Platform allowed |
| `EconomyNotifier`, Networking 3 files | `FactionFeedbackKind` | move enum to Economy |
| `ClientPlayerEconomyFeedback` | concrete `FactionAnnouncementService` | Platform → Platform; narrow to the economy announcer after split |
| Menu routes ×4, `SettingsDraftEditor` | `IMenuFactionSfxService`, `IAudioSettingsPreview` | yes |

- **Allowed Battle surface (dependency test whitelist):** `IShipSfxService`, `IWorldSfxService`, `ShipSfxHandle` (opaque token), `ShipCue`, `IFactionAnnouncer` + `FactionAnnouncerSet` + `AnnouncementPriority` + `AnnouncementCooldowns`, `IInterfaceSfxService`. Not allowed: `ShipSfxData`, `SfxProfile`, `ShipUnitAudioProfile`, `ShipVoiceSet`, `ShipAbilityAudioProfile`, `IAudioService`, `AudioSource`, `AudioMixer`.
- Strict D2 alternative: move these interfaces + enums to `Battle/Entities/Shared/Audio`. Not recommended: more moves, same dependency effect; the whitelist is enough (C9 decision).

### Audio types that name Battle types (allowed direction: detail → policy, P3)

- `ShipSfxService`: `IEntityLocator`, `IEntity`, `ILocalPlayer`, `PlayerId`, `IVisionService`, `ICameraService`, `CameraData`, `WeaponProfile`.
- `ShipSfxHandle`: `IHealthModelObserver`, `CombatModifiers`. `ShipSfxData`: `WeaponType`, `WeaponFamily`, `FactionType`, `ShipType`, `SquadronType`, `UnitTypeId`, `ShipAbilityId`.
- `FactionAnnouncementService`: 13 deps incl. concrete `FactionService`, `PlayerFactionModel`, `FactionRoster`, `ReinforcementService`, `ReinforcementModel`; 6 facades; `UnitRequest` subclasses; `BattleResult`, `GameMode`.
- `ShipAmbienceService`: locator, 3 facades, vision, camera. `AbilityTargetingSfx`: concrete `ShipAbilityService`. `SelectionSfx`: `ISelectionService`. `MusicService`: `IGameModelObserver`, `MatchRules`, `IOnlineLocalSlot`. `InterfaceSfxData`: `SuperWeaponType`.
- Fine by direction. Smells: `FactionAnnouncementService.HasNewConstruction:165–173` re-derives an economy rule (unlocks at level) from `FactionRoster`; vision+cloak audibility rule is a copy (plan 15 F6) in `ShipSfxService:351–354` and `ShipAmbienceService:154–157`.

### Where audio profiles live

- Keep **audio catalogs keyed by battle ids** (`ShipSfxData` by `ShipType`/`SquadronType`/`WeaponType`/`ShipAbilityId`/faction). Why: one asset for the sound designer; unit data stays sound-free; `ShipSfxDataCoverageTests` checks completeness. Avoid: profiles on unit data assets (Battle would name audio types again).
- Git confirms closure: 7 unit/weapon/squadron commits (`41e284238`, `09b9685d1`, `b6ac97dc5`, `893a3e5c3`, …) touch only `ShipSfxData.asset`. Leaks: `8bdb13ae6` (Falcon hero) and `428935d8f` (harmonic bomb) edited `AudioDialogShipComponent` code; `150c8e253` (second station) edited `FactionAnnouncementService`.
- **Faction_Scalability:** new faction today = entries in `InterfaceSfxData.factionAnnouncers`, `ShipSfxData.voices`, `MusicAudioData.battleMusicData` + **code edit** in `MenuFactionSfxService:36` and a new field in `InterfaceSfxData` (`empireSelected`/`rebellionSelected`). Target (FS phase 3): the 3 catalogs keyed by the faction definition's stable id; menu selection clip becomes a per-faction entry → new faction = 0 code edits, 3 catalog entries; add a coverage test over all definitions.
- New unit = `ShipSfxData.ships` (+ `shipVoices` optional). New ability = `ShipSfxData.abilities` entry (**required**: `GetAbility` throws, `ShipSfxData.cs:129`). New weapon = family or override entry (throws if neither, `:102`).

## Replay risk: `ShipAmbienceService.ApplyChanges`

- `:124` adds the entity to `_units`, then `:125` evaluates `GetFacade<IEntityTransformFacade>()`. If that throws: `_units` has one more item than `_transforms`; `_changes.Clear()` (`:134`) is skipped.
- Next tick: the same entity now has `index ≥ 0` → skipped; the rest apply and `_changes` clears. So it does **not** replay every frame (the rule note says it does).
- Lasting damage (likely, code read only): `RefreshMask:153` reads `_transforms[i]` for `i = _units.Count - 1` → out of range every tick (`_nextMask` never advances, `:160` not reached) → `Schedule` never runs → ambience frozen for the match; later `RemoveAtSwapBack(index)` removes the wrong transform.
- Structural fix in scope, no swallowing: resolve the transform in `Add(IEntity)` (`:77–80`, at event time) and store it in `_changes` (`Dictionary<IEntity, Transform>`, `null` = remove). `ApplyChanges` then contains no throwing call, and a missing facade fails at the `EntityAdded` raiser with the entity named. Update [[Rules/RUNTIME_STATE_SAFETY]] wording in the implementing wave.

## Addressables in `MusicService`

- `MusicService` is the only production class that streams and releases a clip per use (`LoadAssetAsync :105`, `ReleaseAsset :127`). `IAssetService` offers only cached synchronous `Load`/`LoadComponent`/`LoadPrefab` by key.
- Recommendation: leave it, record it in the dependency-test exception list (plan 02 already lists it). Why: both sit in `Platform`; a gateway method with one caller is a boundary nobody needs (B8, C6). Promote to `IAssetService.LoadAsync(AssetReference)` + release when a second streaming consumer appears.

## Radar-driven alarm on network clients (plans 15, 17)

- Ship: `RadarComponent.Enemies.ItemAdded` → `Ship.HandleEnemyAdded:288–305` → `AudioShipComponent.HandleEnemyDetected` (alarm SFX, every ship, audible if friendly or visible) + `AudioDialogShipComponent.HandleEnemyDetected` (alarm voice, local selected unit).
- Squadron: radar `ItemAdded` → dialog alarm voice only (`Squadron.cs:625`).
- On clients the weapon side ignores the contact (plan 17); the two alarm cues are the only client-side effect of the scan.
- If clients stop scanning, audio needs one event per unit: "a new hostile contact entered my radar". Smallest shape: radar facade/component raises `ContactAdded` whether the contact came from a local scan or from replication; audio does not need the list. Replicating it costs one message per new contact per unit (host). Alternative without network: derive from client fog (`IFogVisibilityFacade.VisibilityChanged`) — differs from radar range, so the cue would change. Decision belongs to plans 15/17.

## Graphics

- Owns: display (monitor, mode, size, Hz, cursor confinement), quality preset, VSync, frame cap, runtime URP clone, render scale, upscaler choice and URP upscaler plugins (FSR 3.1, DLSS probe), nebula toggle (writes `MatchNebula.NebulaEnabled`, `GraphicsSettingsApplier:128`).
- `GraphicsUpscalerSupport` (static):
  - Readers: `SettingsDraftEditor:56` (`Available`), `:57` (`Label`), `GraphicsSettingsApplier:94` (`Available`). Writer: `GraphicsSettingsApplier.Tick:42` → `DisableDlss` → static `DlssDisabled` → `SettingsRouteUiController:61,75`.
  - Simplest non-static shape: fold into `IGraphicsOptions` (already the settings UI's port, impl `GraphicsSettingsApplier`, project-scope singleton → same session lifetime as the static cache):
    - `IReadOnlyList<GraphicsUpscaler> Upscalers { get; }`, `event Action UpscalersChanged`.
    - DLSS session flag → instance field of `GraphicsSettingsApplier`; probe code (`SupportsDlss`, `Fsr3Upscaler.IsSupported`) stays in `Graphics/Upscalers`.
    - `Label` is display copy → settings UI (plan 20).
- `MatchNebula.NebulaEnabled` is a second static holder; `MatchNebula` is not injected (no `[Inject]`). Keep the static until plan 14 gives the environment an injected setting; record it in the static-holder list.
- Persistence split: `GraphicsSettingsApplier` and `AudioSettingsApplier` only apply; `SettingsService` + repository persist (plan 18). `Apply` mutates the incoming data: `graphics.Upscaler = Bilinear` (`:95–96`) when unsupported — sanitizing belongs to settings (plan 18).
- Rendering-feature parts (not a settings service): `Fsr3Upscaler`, `Fsr3CameraHistory`, `Fsr3UpscalerOptions`, `DlssExecutionProbe` → `Platform/Graphics/Upscalers`. Runtime pipeline cloning stays in the applier ([[Rules/DISPLAY_SETTINGS]] Edge Cases).
- `SettingsService` branches on `applier is IDisplayOptions` 4× (S3 special case) → plan 18.
- Stale note: [[Rules/BATTLE_PERFORMANCE_GUIDELINES]] line 68 says "DLSS/FSR 2 remain unshipped"; code ships FSR 3.1 (`dd04e2e77`) and gated DLSS (`7df3fb0c1`, `9ee067d30`). Not edited.

## Time use (decision: one time entry point)

- Audio reads `Time.timeScale` 5× (`ShipSfxService:124,126,157,254`, `ShipAmbienceService:86`), `Time.unscaledTime`/`unscaledDeltaTime` (fades, voice, announcer, music), `Time.frameCount` (`:291`, `SelectionSfx`), `Time.time`/`deltaTime` (`AudioShipComponent`). Audio writes no time scale. It writes `AudioListener.pause` every battle frame (`ShipSfxService.Tick:255`).
- Needs from the time entry point: `bool IsPaused`, `float Scale` (weapon loop interval), `event Action<bool> PauseChanged`. Then `AudioService` sets `AudioListener.pause` once per change; `ShipAmbienceService` pauses on the event; `ShipSfxService` stops polling. Fades keep unscaled time (they must run while paused).

## Contracts

| Contract | Impl | Consumers (prod / tests) | Verdict |
|---|---|---|---|
| `IShipSfxService` | `ShipSfxService` | 3 / 1 fake | K boundary; cue API |
| `IWorldSfxService` | `ShipSfxService` | 1 / 1 | K boundary |
| `IInterfaceSfxService` | `InterfaceSfxService` | 6 / 4 | K |
| `IFactionAnnouncer` | `FactionAnnouncementService` | 1 (`CaptureSiteAnnouncer`) | K |
| `IMenuFactionSfxService` | `MenuFactionSfxService` | 4 menu routes / 1 | K |
| `IAudioSettingsPreview` | `AudioSettingsApplier` | `SettingsDraftEditor` / 1 | K |
| `IUiSfxService` | `UiSfxService` | `SelectionSfx`, `UiClickListener` (same module) / 0 | C6 D-candidate; K if UI marker pings route to it |
| `IMusicService` | `MusicService` | `ShipSfxService` / 0 | C6 D-candidate (inject concrete) |
| `IAudioService` | `AudioService` | 7 / 4 fakes | K test seam; drop `IService`; `InterfaceSfxService` bypasses it (`:53,56,78`) |
| `IHealthAudioEvents` | `HealthComponent` | `Ship` | K (plan 08) |
| `IShipEngineAudioObserver` | `ShipMoveModel` | `AudioShipComponent` | R + M (plan 05) |
| `IAudioShipComponent` | `AudioShipComponent` | `Ship` | AGENTS `IXComponent` vs C6 (plan 05 Q6) |
| `IAudioDialogShipComponent` | `AudioDialogShipComponent` | `Ship`, `Squadron` / 1 | K |
| `IDisplayOptions` | `DisplaySettingsApplier` | 3 / 2 fakes | K |
| `IGraphicsOptions` | `GraphicsSettingsApplier` | 1 / 1 fake | K; absorb upscaler list |

## Findings

| # | Rule | File | Evidence |
|---|---|---|---|
| F1 | user rule (service decides), S1 | `Components/Ship/Audio/AudioShipComponent.cs:110,124,148`; `ShipShieldAudioState.cs:29,36` | 4 refusal rules outside the service (table rows 13–16) |
| F2 | D1/D2, user rule | `AudioShipComponent`, `AudioDialogShipComponent`, `Squadron.cs:157–182` | unit code resolves sound data (`GetUnit`, `GetAbility`, `GetVoiceSet`, `Acceleration`) |
| F3 | user rule, A3 | `SuperWeaponFireService.cs:104,205–206`; `WorldMarkerController.cs:51,64` | own `AudioSource`s; no service decision; `SuperWeaponFireService` copies `Sfx[0]` |
| F4 | S3 / data closure | `AudioDialogShipComponent.cs:67` | `ShipAbilityId.HarmonicBomb` special case in code |
| F5 | S1, 200-line smell | `ShipSfxService.cs` 411 | actors: sound design (mix, caps), gameplay audibility (vision/cloak), dialogue (voice channel `:223–249`), pause (`:254`) |
| F6 | S1, C2 | `FactionAnnouncementService.cs` 335, 13 deps | economy events (`:125–213`) and battlefield events (`:215–283`) change for different features |
| F7 | split ownership | `InterfaceSfxService.cs:74` stops `ShipSfxSources.Voice`; `ShipSfxService.cs:282` stops it too; announcer volume = `ShipSfxData.VoiceVolume` (`InterfaceSfxService:45`) | one voice/announcer channel managed by 2 services |
| F8 | A3 (duplicate rule) | `ShipSfxService.cs:351–354`, `ShipAmbienceService.cs:154–157` | hostile audibility = visible + not cloaked (plan 15 F6) |
| F9 | wrong namespace | `MusicAudioData.cs`, `MusicData.cs` | `EmpireAtWar.Models.Audio` in `Services/Audio` (F7 legacy root) |
| F10 | wrong owner | `FactionFeedbackKind.cs` | economy event kind in Audio; on the wire in `PlayerEconomyFeedbackMessage` (plan 17) |
| F11 | static holder | `GraphicsUpscalerSupport.cs`, `MatchNebula.NebulaEnabled` | mutable static state + static event read by UI |
| F12 | dead base types (batch-1 decision) | `AudioService : Service`, `IAudioService : IService`, `MusicService : Service`, `IMusicService : IService`, `AudioShipComponent.Id`, `AudioDialogShipComponent.Id`, `IAudioShipComponent : IComponent` | delete with plan 01 wave |
| F13 | dead code (grep, 0 prod/test readers) | `FactionAnnouncerSet.MiningLost`, `ShipVoiceSet.Damage`, `InterfaceSfxData.AbilityActivated` | serialized fields; removing edits assets |
| F14 | unused imports | `using VContainer` in `ShipSfxService`, `MusicService`, `AudioSettingsApplier` | C2 cleanup |
| F15 | side effect in getter | `ShipSfxData.AlarmDelay:65` | property returns a new random value per read → `NextAlarmDelay()` |
| F16 | lifecycle | `AudioShipComponent.UpdateAudio` ticked by `Ship.SynchronizeComponents`; `OnDisable → Release` | agree with plan 05 F4 |

### SRP + Common Closure (C8)

| Group | Recent changes | One change → one group? | Actors |
|---|---|---|---|
| `ShipSfxService` + `ShipSfxData` + profiles + handle | `0e6c4362f` budgets, `63e6e11f4` audibility, `44dfcd250` hyperspace priority, `e18290ca9` weapon cadence, `428935d8f` harmonic bomb (added `IWorldSfxService`) | yes for mix/budget; ability feature reached in once | sound design + performance (one person); dialogue |
| Unit audio components | `859bf2dc6`, `6687e4771` dialogue; `8bdb13ae6` Falcon; `428935d8f` bomb; `0e6c4362f` | no: hero/ability features edit component code | dialogue design leaks into hero work |
| `FactionAnnouncementService` + `InterfaceSfxService` + `CaptureSiteAnnouncer` | `150c8e253` second station, `7cc62a327` placement feedback, `f9bff1e4b` replicated state, `d2ead5843`, `a4ac63bb9` | no: economy, network, capture features each edit the announcer | announcer design + 3 feature teams |
| Unit catalog data (`ShipSfxData.asset`) | 7 unit/weapon commits | yes (data only) | sound design |
| Graphics appliers + upscalers | `dd04e2e77` FSR3, `7df3fb0c1`/`9ee067d30` DLSS, `7908f9365`, `b51967c4f`, `7527e875e` | yes (+ settings UI for labels/event) | rendering/settings |

## Proposal

### Target folders

| Folder | Namespace | Types |
|---|---|---|
| `Platform/Audio/Ship` | `EmpireAtWar.Platform.Audio` | `ShipSfxService`, `IShipSfxService`, `IWorldSfxService`, `ShipSfxHandle`, `ShipCue` (new), `ShipSfxSources`, `ShipAmbienceService` + jobs + data |
| `Platform/Audio/Data` | same | `ShipSfxData`, `SfxProfile`, `ShipUnitAudioProfile`, `ShipAbilityAudioProfile`, `WeaponAudioProfile`, `WeaponFamilyAudioProfile`, `ShipVoiceSet`, `RandomAudioClips` (plan 01) |
| `Platform/Audio/Announcer` | same | `InterfaceSfxService` + iface + data, `FactionAnnouncer` (gate), `EconomyAnnouncer`, `BattlefieldAnnouncer`, `IFactionAnnouncer`, `FactionAnnouncerSet`, `AnnouncementPriority`, `AnnouncementCooldowns`, `AbilityTargetingSfx` |
| `Platform/Audio/Ui` | same | `UiSfxService`, `UiClickListener`, `UiSfxData`, `UiSelectSfx`, `SelectionSfx`, `MenuFactionSfxService` + iface |
| `Platform/Audio/Music` | same | `MusicService`, `MusicAudioData`, `MusicData` |
| `Platform/Audio` | same | `AudioService`, `IAudioService`, `AudioSettingsApplier`, `IAudioSettingsPreview` |
| `Platform/Graphics` | `EmpireAtWar.Platform.Graphics` | `DisplaySettingsApplier`, `IDisplayOptions`, `GraphicsSettingsApplier`, `IGraphicsOptions` |
| `Platform/Graphics/Upscalers` | same | `Fsr3Upscaler`, `Fsr3CameraHistory`, `Fsr3UpscalerOptions`, `DlssExecutionProbe`, upscaler probe (ex-`GraphicsUpscalerSupport`) |
| `Battle/Entities/Ship/Audio` (plan 05) | battle | `AudioShipComponent`, `AudioDialogShipComponent`, 2 ifaces, `ShipShieldAudioState`, `ShipEngineAudioState` |
| `Battle/Economy` | battle | `FactionFeedbackKind` → `EconomyFeedbackKind` |

### Rename map

- `FactionAnnouncementService → FactionAnnouncer` (gate) + `EconomyAnnouncer` + `BattlefieldAnnouncer` (split).
- `FactionFeedbackKind → EconomyFeedbackKind` (wire value unchanged: same member order).
- `IShipEngineAudioObserver → IShipMoveModelObserver` (plan 05). Optional: `IHealthAudioEvents → IHealthFeedbackEvents`.
- `ShipSfxData.AlarmDelay → NextAlarmDelay()`.
- `GraphicsUpscalerSupport` → instance probe inside `Upscalers`; static removed.
- No class uses `Director`/`Flow`/`Sequence`/`Orchestrator`.

### Splits (actor named)

1. `FactionAnnouncementService` (announcer design + economy + battlefield features): gate (`Announce`, clips, `_ended`, defeat) ~50 lines; `EconomyAnnouncer` (`:125–213` incl. replicated entry) ~110; `BattlefieldAnnouncer` (`:95–115`, `:215–283`) ~120. Pattern already exists: `CaptureSiteAnnouncer` uses `IFactionAnnouncer`.
2. `ShipSfxService` voice channel (dialogue actor), optional, second wave: `UnitVoiceChannel` (rename at synthesis) owns voice source + announcer source + `SfxDuckVolume` + music ducking (`ShipSfxService:223–249,282–283,320–327`, `InterfaceSfxService:58–92`). Fixes F7. Only if the user agrees; the cue API (above) is the priority.

### Interfaces

- Add: `ShipCue` enum; cue methods on `IShipSfxService` (see recommendation); `IGraphicsOptions.Upscalers` + `UpscalersChanged`.
- Delete candidates (C6): `IUiSfxService`, `IMusicService`. Drop `IService` base from `IAudioService`.
- Remove from Battle reach: `SfxProfile`, `ShipSfxData`, `ShipUnitAudioProfile`, `ShipVoiceSet`, `ShipAbilityAudioProfile`.

### Dead code (0 callers, grep)

- `FactionAnnouncerSet.MiningLost`, `ShipVoiceSet.Damage`, `InterfaceSfxData.AbilityActivated`. Removing them drops serialized data from `InterfaceSfxData.asset` / `ShipSfxData.asset` (harmless) — reserialize per AGENTS.

### Prefab/asset impact

- Serialized field names unchanged in every proposal. Namespace moves of `[Serializable]` classes (`SfxProfile` etc.) keep data unless used with `[SerializeReference]` (grep before moving; plan 01 note).
- `AudioShipComponent`, `AudioDialogShipComponent`, `ShipSfxSources`, `UiSfxMute`, `MatchNebula` are MonoBehaviours on prefabs (~80 units, `ShipSfxSources.prefab`) → move `.cs` + `.meta` via Unity-aware tooling only.
- Optional asset moves: `AudioDialogShipComponent.abilityVoice` (per prefab) → `ShipAbilityAudioProfile`; `HarmonicBombView.detonation` → catalog. Both need a migration script; not in the smallest change.
- `ScriptableObject` classes (`ShipSfxData`, `InterfaceSfxData`, `MusicAudioData`, `UiSfxData`, `ShipAmbienceData`) referenced by `SkirmishScope`, `MainMenuScope`, `ProjectScope` fields and Addressables (`MusicAudioData` by key `nameof`) → renames need the key/asset name kept.

### Order

1. `ShipAmbienceService` transform resolve at `Add` (fix desync). Tests: `ShipAmbienceJobTests` + new failure test.
2. Cue API + move rules 13–16 + handle unit type. Tests: `ShipSfxBudgetTests`, `ShipAbilityAudioTransitionTests`, `ShipShieldAudioStateTests`, `ShipSfxDataCoverageTests`, `RealEntityCompositionTests`.
3. Route `SuperWeaponFireService`, `WorldMarkerController` through services (after user answer).
4. Announcer split; `EconomyFeedbackKind` move (with plan 17).
5. Graphics: upscaler list into `IGraphicsOptions`; upscalers folder.
6. Folder/namespace move with the Platform wave.

### Affected tests (do not run)

- `Audio` (15 fixtures): `AudioSettingsApplierTests`, `FactionAnnouncementTests`, `FactionAudioAssetTests`, `FactionAudioDomainEventTests`, `HardPointDamageAudioTests`, `MenuFactionAudioTests`, `MusicReplacementAssetTests`, `MusicServiceTests`, `ShipAmbienceJobTests`, `ShipEngineAudioModelTests`, `ShipSfxBudgetTests`, `ShipSfxDataCoverageTests`, `ShipShieldAudioStateTests`, `SuperWeaponAudioTests`, `WorldMarkerAudioRoutingTests`.
- Others: `ShipAbilityAudioTransitionTests`, `ShieldAbilityMigrationTests`, `SuperWeaponTests` (Abilities); `WeaponTaxonomyTests` (Combat); `EmpireHeroCapitalTests`, `SeparatistHeroCapitalTests` (Ships); `MatchNebulaTests` (Map); `SettingsDraftEditorTests`, `SettingsServiceTests` (Ui); `RealEntityCompositionTests` (Composition).
- Categories: `Audio`, `Abilities`, `Ships`, `Combat`, `Map`, `Ui`, `Composition`, `Networking` (enum move).

## Risks

- Clock change at Fast speed if moved cooldowns use the service clock (open question 1).
- `ShipSfxBudgetTests` reaches service internals (budget assertions); cue API changes many call sites in that fixture.
- Routing orbital shots through the service makes them camera/fog-dependent — audible change.
- `EconomyFeedbackKind` travels on the wire as an int: keep member order (plan 17 rule).
- Moving MonoBehaviours without `.meta` breaks ~80 prefabs.
- `MusicAudioData` is loaded by Addressables key `nameof(MusicAudioData)` (`ProjectScope:69`, `MusicService:53`) — renaming the class breaks the key.

## Open questions

1. Moved cooldowns: real time (service clock; 4× longer in game time at Fast) or game time (`Time.time`, identical to today)?
2. "Only the selected unit speaks" (rule 22): keep in the dialog component as routing, or move into the service too (service then tracks selection per handle)?
3. Orbital super weapon shots and marker pings: route through the SFX/UI services (they become subject to camera, fog, budget), or keep them always audible as a documented exception?
4. Ship death: should ships play `ShipUnitAudioProfile.Explosion` on destruction like squadrons (see possible defect 1)?
5. Voice/announcer channel split (F7): do it, or leave the two services sharing the voice source?

### Needed from parallel plans

- Plan 18: ownership of `AudioSettingsData`/`GraphicsSettingsData` sanitizing (applier mutates `Upscaler`), `SettingsService` `is IDisplayOptions` branches, per-slice applier contract (`ISettingsApplier.Apply(SettingsData)` passes the whole object). Correct note line 27 (no prefs/JSON IO in `GraphicsSettingsApplier`).
- Plan 20: upscaler labels move to settings UI; subscribe to `IGraphicsOptions.UpscalersChanged` instead of the static event; menu faction clip per faction definition.
- Plans 15/17: client radar decision → alarm needs a `ContactAdded` event (above).
- Plan 02: `SHIP_SFX_TICK` → `IPostTickable` agreed; `INTERFACE_SFX_INITIALIZE` removable by creating sources in the constructor (`InterfaceSfxService.Initialize:32–47`).

## todo answers

- No `todo` comments in `Services/Audio`, `Services/Graphics`, `Components/Ship/Audio` (grep -i, working tree 2026-12-02).
- Related, outside scope: `ProjectScope.cs:70` "`MusicSource` magic string + `BeginPreload<GameObject>`" — audio side: the key is consumed only by `MusicService.SOURCE_PATH` (`MusicService.cs:23,54`). Make it one constant owned by `MusicService` (`MusicService.SOURCE_KEY`, read by `ProjectScope`). `GameObject` type is required by the cache (plan 02 answer). Alternative: put the source prefab reference on `MusicAudioData` (one less key).

## Possible defects (code read only; not reproduced)

1. **Ships play no destruction sound.** `AudioShipComponent.Release:159` calls `ReleaseShip(_ship)` with no explosion; `Ship.Release` plays only VFX (`Ship.cs:241`). `ShipUnitAudioProfile.Explosion` is used for hardpoint loss only (`:149`), which is refused once `IsDestroyed` (`ShipSfxService:137`). Squadrons do play it (`Squadron.cs:909–910`). Comment `AudioShipComponent.cs:133` ("The death cue covers the killing hit") points to a cue that does not exist. History: no commit ever passed an explosion for ships.
2. **Ambience freeze after one failed transform lookup** (`ShipAmbienceService.cs:124–125`, see Replay risk).
3. **Orbital shots ignore pause and fog** (`SuperWeaponFireService.cs:206`): one-shot on a cloned SFX source; no visibility check. Intended or not — open question 3.
4. **`GraphicsSettingsApplier.Apply` writes into the caller's settings** (`:95–96`): `Saved` can differ from disk without a save.
5. Shield cue cooldown starts even when the service refuses the cue (`ShipShieldAudioState:30,37`) → a refused "shields down" blocks the next one for 4 s. Likely intended; listed for the move.

## Not verified

- Reference counts are whole-word grep over `Assets/Scripts` (no Serena). Dead-code claims likewise.
- Whether alarm `SfxProfile`s are `localFeedback` (asset values not read).
- Whether `SuperWeaponFireService` runs on online clients.
- `[SerializeReference]` use of audio profile classes (not grepped).
- Lifecycle dispose order semantics of `SHIP_SFX_DISPOSE` (-1000) taken from plan 02.
- No diagram produced (Unity Editor required).
- Plan 05 cites `AudioShipComponent.cs:203–232` for F8; the file has 164 lines — real lines are `:110,124,148`.
