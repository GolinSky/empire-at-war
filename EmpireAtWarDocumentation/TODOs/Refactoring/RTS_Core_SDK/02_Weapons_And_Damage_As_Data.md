---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - data
  - weapons
  - combat
---
# 02 Weapons, Weapon Types And Damage Matrix As Data

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Related → [[TODOs/Refactoring/Settings_Hardpoints_Remote_Config]] (hardpoint data, blocked on user Q1–Q6); read it before step 3.

## Goal

- New weapon type, weapon, damage type and matrix row = assets only. `WeaponType`, `WeaponFamily`, `DamageType` no longer exist in package code.

## Facts (verified 2026-12-24)

- `Battle/Combat/Data/WeaponsData.cs` already holds the model as data: `families` (`WeaponFamilyRule`), `calibers`, `mounts`, `factionColors`, `weapons` (`WeaponDefinition`, ~156).
- `WeaponFamilyRule` fields: family, platform, damage type, damage, shots per salvo, shot interval, reload, range, `strikecraftOnly`, `preferredTarget`, `interceptable`, `targetSizeBias`, turn rate, shot/beam prefabs, projectile speed, color, size.
- `WeaponFamily` 15 values (9 ship + 6 strikecraft/hero). Code tests a specific member in 5 files, 14 uses: `WeaponProfileFactory` 4, `WeaponProfile` 4, `WeaponHardPoint` 3, `BomberTorpedoDamage` 2, `ArtilleryCapability` 1.
- `DamageType` 18 values. Specific-member tests in 11 files, 13 uses: `SquadronHealthModel` 2, `LuckyShotAbility` 2, `HealthModel`, `UnitHullScorchBlasts`, `EnemyUnitCommander`, `WeaponProfile`, `SuperlaserSettings`, `ProtonBeamSettings`, `HarmonicBombSettings`, `CompositeBeamAbility`, `CheatService` 1 each.
- `DamageMatrixData`: `DamageTypeProfile` per damage type (multiplier + accuracy per `ShipClass`, `VsShield`, `ShieldPiercing`), structure/building scales, `factionDamageScales`.
- `WeaponType` literals in prod code: 3. All three enums are stored as asset ints only (not in saves or on the wire).
- `WeaponTargetSelectionJob` holds no content enum: flags + ints.

## Decision

- Weapon type = `WeaponFamilyDefinition` asset (today's rule row). Damage type = `DamageTypeDefinition` asset holding its matrix row. Weapon = `WeaponDefinition` asset.
- Matrix columns = `ShipClass` (fixed, parent D3).
- Why assets over string ids: a reference cannot be mistyped; the Inspector picks it.
- Shot behaviour stays code: `BoltShot`, `MissileShot`, `BeamShot`, `IonPulseShot`. New look → new prefab. New behaviour → a `ShotEffect` subclass in the game assembly.

## Steps

- [ ] 1. Read the 14 `WeaponFamily.*` tests; replace each distinct test with a named flag on the family rule (expected: ships-only, artillery, bomber torpedo, point defense). No behaviour change.
- [ ] 2. Read the 13 `DamageType.*` tests; replace with flags on `DamageTypeProfile` or with a serialized damage-type reference on the ability settings that name one (`Superlaser`, `ProtonBeam`, `HarmonicBomb`, `CompositeBeam`, `LuckyShot`).
- [ ] 3. `DamageType` enum → `DamageTypeDefinition` asset; `DamageMatrixData` becomes the catalog. Migrate the 18 rows by script (lossless, absolute, re-runnable).
- [ ] 4. `WeaponFamily` enum → `WeaponFamilyDefinition` asset; `WeaponsData.families` becomes a list of references.
- [ ] 5. `WeaponType` enum → `WeaponDefinition` asset; `WeaponHardPoint` on every unit prefab references it. Migrate 96 ship + 46 squadron prefabs through `PrefabUtility.LoadPrefabContents` by script; re-run `WeaponLoadoutBaker`.
- [ ] 6. Audio rows keyed by weapon or family (`ShipSfxData`) → reference on the definition; fall back to the family.
- [ ] 7. Editor tools read definitions: hardpoint placement window, `Editor/Balance`, `Editor/BattleSimulator`, `BalanceAbilityAdapter`.

## Edge Cases

- Hot path: a weapon resolves its family flags, ranges and damage-type index once at registration; the job input layout does not change. Recompile + user Burst inspector check after step 4.
- Damage type index into native arrays → assigned from catalog order at battle start; never persisted.
- Prefab migration (step 5) rewrites ~140 prefabs → run once, verify hardpoint count and weapon per mount before/after with a dump diff; `ShipPrefabCharacterizationTests` guards contracts.
- Ship view variants inherit hardpoints (e.g. Invisible Hand is a Providence variant) → migrate the base, then check overrides.
- Caliber rule per class stays (class caliber limits win over a plan's loadout).
- Scripted `SaveAssets` can rewrite `_Color` on unrelated URP materials → restore `_Color`-only diffs.

## Verification

- `unity recompile --json`; `Combat`, `Ships`, `Squadrons`, `Balance` categories on user request.
- Dump of every unit's weapon list, DPS formula inputs and matrix values is identical before and after (script diff, not a pinned-value test).
- Add one throwaway weapon type + weapon + damage type by assets only → fires, hits, matrix applies; then delete.
- User: one battle; check bolts, missiles, beams, ion.
