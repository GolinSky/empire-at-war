---
category: Refactoring
status: done
created: 2026-12-24
tags:
  - sdk
  - data
  - weapons
  - combat
acceptance: passed
updated: 2026-12-25
completed: 2026-12-25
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

## Result (2026-12-24, commit `8fee10ef8`)

- **Changed decision:** weapons, families and damage types stay **rows** in `WeaponsData.asset` and `DamageMatrixData.asset`, not one asset each. Why: the tables already hold all data; ids stay the old numbers → no migration of ~140 prefabs, no new asset loads. Steps 3–5 below are replaced by this.
- `WeaponType`, `WeaponFamily`, `DamageType` = typed numbers with no named members (same shape as units, factions, planets). Each row has a stable text `key` (= old enum name).
- Rules that code looked up by name are flags:
  - `WeaponFamilyRule.traits` (`WeaponTraits`): `ShipsOnly`, `Launcher`, `PointDefense`, `SquadronWarhead`, `BomberTorpedo`, `CaliberBoltLength`.
  - `DamageTypeProfile`: `strikesHullDirectly`, `laser`.
- Ids that game code must name: `KnownWeapons` (`LASER_BEAM`, `COMPOSITE_BEAM`), `KnownDamageTypes` (`COMPOSITE_BEAM`, `PRECISION_STRIKE`). Tests: `TestWeapons`, `TestWeaponFamilies`, `TestDamageTypes`.
- Editor and tool scripts name a row by key: `EditorWeaponCatalog.Weapon("HeavyTurboLaser")`, `.Family("…")`, `.Damage("…")`. Unknown key → exception.
- Inspector fields show the keys as a list (`WeaponTypeDrawer`, `WeaponFamilyDrawer`, `DamageTypeDrawer`). Logs and telemetry write keys through `CombatLogKeys`.
- New weapon = one row in `WeaponsData.weapons` with a free number + key. New family = one row in `families` + traits. New damage type = one row in `DamageMatrixData.damageTypes`. No code.
- Super weapon ids 16, 17, 18 have no row in `WeaponsData`; their stats live in `SuperWeaponData`. Do not reuse these numbers.
- Checks: 153 weapon profiles and 18 damage rows identical before and after (script dump); compile 0 errors. Full EditMode run 2026-12-25: 7,121 of 7,141 pass; 15 failures came from plans 02 and 03, fixed in `c07272478` (8 fixtures, 232 tests pass); the other 5 are the older `Health` prefab failures.
- No Burst type changed → no Burst inspector check.
- **Done 2026-12-25.** The user played the current project and confirmed: "i checked - it worked". Acceptance passed; queue line removed.
- Throwaway-row check → [[TODOs/Refactoring/RTS_Core_SDK/10_Proof_Project]] (not done here). Step 6 → [[TODOs/Refactoring/RTS_Core_SDK#Follow-ups from plans 01–03 (optional)]].
- Question for the user (`WeaponDefinition.faction` and `scope` have values but no runtime reader: keep or delete) → [[TODOs/Refactoring/RTS_Core_SDK#Open questions (user)]] question 6.
- Reusable guidance: none new; the row + key + traits shape is described in this Result section and in [[Rules/CODE_RULES]] (growing content lives in data).

## Steps

- [x] 1. Read the 14 `WeaponFamily.*` tests; replace each distinct test with a named flag on the family rule (expected: ships-only, artillery, bomber torpedo, point defense). No behaviour change.
- [x] 2. Read the 13 `DamageType.*` tests; replace with flags on `DamageTypeProfile` or with a serialized damage-type reference on the ability settings that name one (`Superlaser`, `ProtonBeam`, `HarmonicBomb`, `CompositeBeam`, `LuckyShot`).
- [x] 3. (done as rows, see Result) `DamageType` enum → `DamageTypeDefinition` asset; `DamageMatrixData` becomes the catalog. Migrate the 18 rows by script (lossless, absolute, re-runnable).
- [x] 4. (done as rows, see Result) `WeaponFamily` enum → `WeaponFamilyDefinition` asset; `WeaponsData.families` becomes a list of references.
- [x] 5. (done as rows, no prefab migration, see Result) `WeaponType` enum → `WeaponDefinition` asset; `WeaponHardPoint` on every unit prefab references it. Migrate 96 ship + 46 squadron prefabs through `PrefabUtility.LoadPrefabContents` by script; re-run `WeaponLoadoutBaker`.
- Not in this plan (optional follow-up in the master plan): 6. Audio rows keyed by weapon or family (`ShipSfxData`) → reference on the definition; fall back to the family. Rows stay keyed by the weapon or family number.
- [x] 7. Editor tools read definitions: hardpoint placement window, `Editor/Balance`, `Editor/BattleSimulator`, `BalanceAbilityAdapter`.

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
- Add one throwaway weapon type + weapon + damage type by assets only → fires, hits, matrix applies; then delete. Not done here → plan 10.
- User: one battle; check bolts, missiles, beams, ion.
