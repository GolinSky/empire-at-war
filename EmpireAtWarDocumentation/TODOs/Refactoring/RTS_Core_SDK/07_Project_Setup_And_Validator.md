---
category: Refactoring
status: in-progress
created: 2026-12-24
tags:
  - sdk
  - tooling
  - content
---
# 07 Project Setup, Create Commands, Validator

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs → [[Review/Refactoring/RTS_Core_SDK/06_Package_Layout_And_Assembly]]. Overlaps [[TODOs/Refactoring/Faction_Scalability]] Phase 4 (`Tools/Validate Faction Content`): build one validator.

## Goal

- Empty project + package → one command makes it runnable. Content is created by menu commands. A validator names every missing piece before Play.
- No template is shipped: setup generates project state; it copies no game.

## Setup command (`RTS Core → Setup Project`, also a `[CliCommand]`)

- Checks required third-party (VContainer, script-utils, BurstTriangulator, Mirror, DOTween, MPUIKit…) and lists what is missing with the install source. Stops if any is missing.
- Layers and tags the package expects (`LayerData`).
- Addressables: groups + entries for package prefabs and data (addresses = class names), from a manifest inside the package.
- Build scenes; input actions; render pipeline asset; audio mixer.
- Empty root data in `Assets/Settings/Data/`: `FactionCatalog`, unit catalogs, `WeaponsData`, `DamageMatrixData`, `PlanetCatalog`, `EconomyData`, `BattleRulesCatalog`, `MatchupRules`, audio data sets, `AssetMappingData`, game defaults, platform config, module list.
- Absolute and re-runnable: a second run changes nothing.

## Create commands (`Create → RTS → …`)

| Command | Creates and registers |
|---|---|
| Faction | `FactionDefinition` + catalog entry + station slots + AI fleet jobs asset |
| Ship | definition + `ShipData` + roster entry; `Ship From Model` builds the view prefab contract from a mesh, then the hardpoint window and bakers finish it |
| Squadron | definition + data + view through `SquadronViewPrefabBuilder` |
| Weapon Type | `WeaponFamilyDefinition` |
| Weapon | `WeaponDefinition` under a type |
| Damage Type | `DamageTypeDefinition` with a default matrix row |
| Planet | `PlanetDefinition` + catalog entry |

## Validator rules (`RTS Core → Validate Content`, `[CliCommand]`, non-zero exit on errors)

- Definition ↔ data ↔ view prefab ↔ icon ↔ preview present; address unique; asset addressable.
- Unit prefab contract: required components; every `HardPoint` in `HealthComponent.ShipUnits` and `EntityBindings.Injectables`; bays > 0 ↔ `HangarComponent` + Hangar hardpoint.
- Weapon on a mount: type has a rule, caliber allowed for the class, damage type has a matrix row for every size class.
- Faction: roster not empty, station view, AI data when the faction can be AI, bolt color; missing optional audio = warning.
- Planet: prefab, archetype, preview, unique id.
- Stable ids unique across each catalog.
- Enabled modules have their catalogs filled.

## Steps

- [ ] 1. Setup command, with a dry-run that prints the change list.
- [ ] 2. Verify in an empty project whether package scenes can be build scenes; if not, setup copies the three scenes into `Assets/Scenes`.
- [x] 3. Create commands (thin: create assets, link, register; no wizard UI beyond a name field).
  - State 2026-12-25: `Assets/Scripts/Editor/ContentCreation`, menu `Assets/Create/RTS/…`, `unity command rts_core_create_content --kind … --name …`. `ContentCreationTests` 13/13 on in-memory catalogs; menu and command not yet run on the real ones.
  - Id = highest id in the catalog + 1; key = name without spaces; a taken key → nothing is created.
  - Ship/squadron data → Addressables entry in the group of the existing unit data, address = asset name. Definitions, factions and planets need none.
  - Station slots of a faction are not created; the validator asks for them.
  - Not checked by the validator after creation: ship numbers (speed, hull, shields = 0), roster price/build time/capacity = 0, weapon family damage, range and shot prefab.
- [ ] 4. `Ship From Model`: audit what `Editor/AloImport` recipes do after the model exists, lift the generic part (components, `EntityBindings`, health units, collider, bakers).
- [x] 5. Validator + the same rules as EditMode fixtures (wiring only).
  - State 2026-12-25: `Assets/Scripts/Editor/Validation`, menu `RTS Core/Validate Content`, `unity command rts_core_validate_content` (exit `6` on errors). `ContentValidatorTests` 32/32, `ShipPrefabCharacterizationTests` 2/2.
  - Empire at War → 9 errors, 0 warnings, all content defects: Malevolence has 4 Hangar hardpoints but no bays; the 5 space stations link their hangar to the shield generator (no Hangar hardpoint). Listed in `ContentValidatorTests.KNOWN_DEFECTS`; delete the line when the content is fixed.
  - Not checked: caliber per ship class (the rule exists only in `WeaponTaxonomyTests`, not in data); matrix value per class (`ShipClassValues` always holds all).
- [ ] 6. `Documentation~/`: setup, one page per content kind, fixed rules a game cannot change (parent D3).

## Edge Cases

- Rules report, never auto-fix.
- Setup must not touch an existing project's unrelated layers or Addressables groups → it adds, never removes; conflicts are reported.
- Empire at War runs the validator too: each error is a real content defect or a wrong rule.
- No Star Wars asset is a default: default projectile and explosion prefabs in the package must be checked for borrowed art before publishing (plan 09).

## Verification

- Validator on Empire at War → 0 errors, or each error listed as a defect.
- Remove one registry entry on purpose → the validator names it.
- Setup on an empty project → 0 compile errors, 0 missing scripts, validator reports only "no content yet".
