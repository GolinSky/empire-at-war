---
category: Refactoring
status: todo
created: 2026-12-14
updated: 2026-12-14
tags:
  - settings
  - hardpoints
  - balance-editor
  - remote-config
---
# Settings, Hardpoint Data and Remote Config

## Goal

- Reorganize player settings and designer config data before adding a remote layer.
- Replace the hardpoint data shape the user dislikes (seen in Balance Editor → Compare).
- Add Unity Remote Config to override chosen balance values without a new build.

Order: **A Settings → B Hardpoints → C Remote Config**. C depends on A's override seam and B's final data shape.

Evidence and file map: [[TODOs/Refactoring/Settings_Hardpoints_Remote_Config - Research]].

## Open Questions (user)

1. **Hardpoints — what bothers you most in Compare?** Candidates: DPS counts locked and out-of-arc mounts; info hidden in a popup; rows named by GameObject; health only "level 1"; no per-mount DPS.
2. **Hardpoint health source:** keep derived budget (hull × ratio × weights) or store explicit per-hardpoint HP in data?
3. **Hardpoint values location:** move `healthWeight`, `unlockLevel`, `WeaponType`, arcs, `mainBattery` from prefab into `ShipData` (one entry per mount, keyed by stable id) or keep on prefab?
4. **Settings naming:** rename designer ScriptableObjects `*Settings` → `*Data`/`*Config` so "Settings" means player prefs only?
5. **Remote Config scope:** balance only (economy, prices, weapons, AI difficulty), or also feature flags / MOTD? Offline single-player must still work → cached/default values.
6. **Multiplayer:** host's remote values must reach clients (lobby handshake), or both sides fetch? Mismatch = desync risk.

## Phase A — Player Settings and Config Data

- [ ] A1 Settings migration: use `SchemaVersion` in `SettingsData.FromJson` (today overwritten unconditionally, line 47); add per-version steps.
- [ ] A2 Narrow read contracts: consumers get `I<Section>Preferences` (like `ICameraPreferences`) instead of `ISettingsService.Saved.X.Y` (~10 sites).
- [ ] A3 Uniform appliers: remove 4× `applier is IDisplayOptions` special cases in `SettingsService`; appliers stop mutating settings (`GraphicsSettingsApplier.cs:95`).
- [ ] A4 Split app state from preferences: lobby slots + consent flag → own store; one generic "set and save" path replaces `SetShowHints` / `SetLobbyOccupant` / `AnswerUsageDataConsent`.
- [ ] A5 `Sanitize()` on every section (Lobby, Input, Gameplay, Privacy, Diagnostics missing).
- [ ] A6 Designer data: one load path per asset (Addressables by type vs scope `[SerializeField]`; `MapGenerationSettings` on both `ProjectScope` and `BattleScope`); tidy `Assets/Settings/Data` root and `Models/` mix.
- [ ] A7 UI: split `SettingsRouteUiController` (388), `SettingsUi` (312), `SettingsDraftEditor` (299) — suggest only, needs approval.

## Phase B — Hardpoint Data

- [ ] B0 User answers Q1–Q3; agree target shape.
- [ ] B1 Stable hardpoint identity: runtime ignores `HardPoint.Id` and routes by `ShipUnits` index; glow `engineHardPointIndex`, saves and replication are positional. Pick one key. **Frozen:** saves/replication → migration or protocol bump.
- [ ] B2 One list of record: `ShipUnits`, `WeaponComponent.hardPoints`, `EntityBindings.Injectables`, hangar refs kept in sync only by `ShipHardPointRegistry`. Derive the rest (editor bake or validation).
- [ ] B3 One health model: ships = budget (ignore `healthOverride`, `hullDamageMultiplier`); structures = per-type `hardPointHealth` + `healthOverride`. Same field, two meanings.
- [ ] B4 Remove duplicate loadout logic (`WeaponLoadoutBaker.DeriveLoadout` vs `BalanceDerivedData.Rebuild`); decide whether locked mounts count.
- [ ] B5 Enum-indexed arrays (`HardPointHealthSettings.typeWeights`, `classMinimums`) → keyed entries.
- [ ] B6 Compare tab: per-mount rows (type, weapon, DPS, arc, unlock level, HP per level), DPS that skips locked mounts, inline instead of popup only.
- Rule kept: every hardpoint stays a health target (AGENTS.md "Every Hardpoint Is a Target").

## Phase C — Unity Remote Config

- [ ] C0 User answers Q5–Q6; create UGS project environments (dev / production) in the Unity Dashboard (user).
- [ ] C1 Add packages `com.unity.remote-config` + Authentication (anonymous sign-in); `com.unity.services.core` already present.
- [ ] C2 `IRemoteBalance` service in `Platform/` (new area, e.g. `Platform/RemoteConfig`): fetch once at boot, cached → default fallback, never block offline start.
- [ ] C3 Override layer: apply remote values on top of loaded ScriptableObjects **without writing assets**; one `const` key per value; JSON per data type (`GetJson`).
- [ ] C4 Multiplayer: host sends applied values or hash in lobby; refuse mismatch.
- [ ] C5 Telemetry: log `assignmentId` / config origin with battle analytics.
- [ ] C6 Tests: override applies, fallback on no network, unknown keys ignored.

## Edge Cases

- Remote values arrive after battle start → apply only at next battle; never mid-battle.
- `ConfigOrigin.Default` (first run offline) → shipped asset values.
- Balance Editor writes assets; Remote Config overrides at runtime → Compare tab must show which values are overridden.
- Consent: Remote Config sends a player id; check `PrivacySettingsData` consent rules.

## Files

- Settings: `Assets/Scripts/Platform/Settings/`, `Ui/Menu/Settings/`, `Composition/Scopes/ProjectScope.cs:102-123`.
- Hardpoints: `Battle/Health/Visuals/HardPoint.cs`, `Battle/Combat/WeaponHardPoint.cs`, `Battle/Health/HealthComponent.cs`, `Battle/Health/Data/HardPointHealthSettings.cs`, `Editor/Ship/HardPoints/`.
- Compare: `Editor/Balance/BalanceCompareSummary.cs`, `BalanceHardpointsPopup.cs`, `BalanceDpsEstimator.cs`, `BalancePrefabBindings.cs`.
- Prior work: [[Done/Tooling/GameDesign_Balance_Editor]], [[TODOs/Refactoring/Original_Values_Rebalance]] (hardpoint simplification pending).
