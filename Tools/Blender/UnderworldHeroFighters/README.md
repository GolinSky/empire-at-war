# Underworld hero fighters

Bossk's Hound's Tooth (`SquadronType.BosskHoundsTooth = 403`) and IG-88's IG-2000 (`SquadronType.IG88IG2000 = 404`): one craft each, hero roster rows of the Underworld faction.

## Source

- Vanilla Forces of Corruption `corruption/Data/models.meg`: `UV_HOUNDSTOOTH.ALO` (809,070 B), `UV_IG2000.ALO` (792,141 B). Textures `UV_HOUNDSTOOTH[_BUMP].DDS` (512²), `UV_IG2000[_BUMP].DDS` (256²). Archive members and hashes: `Evidence/<Stem>Provenance.json`.
- Unit data: `config.meg` `UNITS_HERO_UNDERWORLD_BOSSK.XML` (`Houndstooth`), `UNITS_HERO_UNDERWORLD_IG88.XML` (`IG-2000`), `HARDPOINTS_UNDERWORLD.XML`.
- Kept: the `_LOD0` hull. Dropped from the prefabs: `_LOD1` hull copy, shadow volume, collision box, muzzle flash planes (their `W_LASER_SMALL` texture stays in staging).
- Bow `-Y`, up `+Z` in the source; `+Z` forward in Unity (asserted: every mount sits ahead of the center).
- `MuzzleA_00/01` → one laser mount at their center. Hound's Tooth `MuzzleB_00/01` → one missile mount at their center.

## Size

- Fighter scale: lore length against the ARC-170 (12.71 m = 4.02 units). The two lengths below are community values, not checked against a source during the import.
- IG-2000: 20 m → `6.33` units long (`4.99 × 0.89 × 6.33`).
- Hound's Tooth: 53.9 m → 17 units, longer than the Crusader corvette (15.75). Capped at `12` (`7.63 × 3.96 × 12.00`), just above the Millennium Falcon (10.98).

## Values (`Integrate.cs`, absolute)

| | Hound's Tooth | IG-2000 |
|---|---|---|
| Tier peer | Plo Koon | Slave I |
| Price / build / level / population | 1,200 / 22 s / 2 / 2 | 1,700 / 22 s / 3 / 2 |
| Hull / shields | 1,800 / 2,300 | 4,800 / 3,200 |
| Cruise / combat speed | 72.8 / 78 | 64 / 69 |
| Weapons | `BosskLaser = 420` (225 damage/s), `BosskConcussionMissile = 421` (300 per attack run, ships only) | `IG88Laser = 422` (400 damage/s) |
| Ability | none | Ion Shot |

- Hull to shield split follows the source (500 / 650 and 750 / 500); totals follow the tier peer.
- Build time: the peers' 25 s less the faction's 10%.
- Source abilities: Sensor Jamming needs a `SensorArray` hardpoint (squadrons have none) → not given. Corrupt Systems disables an enemy ship → Ion Shot.
- The missile mount is a `FighterTorpedoHardPoint` copied from the Clone Z-95 view: one volley per attack run, ships only.
- Red bolts on both lasers, as in the source.
- No fleet job row: `FleetJobsDataTests` forbids hero squadrons there.

## Rebuild order

1. `python Tools/Blender/UnderworldHeroFighters/Extract.py` → `Temp/SquadronImport/<Stem>/Source`.
2. `python Tools/Blender/UnderworldHeroFighters/Prepare.py` → audit, PNG textures, material manifest.
3. `blender.exe --background --factory-startup --python-exit-code 3 --python Tools/Blender/UnderworldHeroFighters/export_hero.py -- <Stem>` (portable 3.6.23, once per stem) → FBX, icon, `Evidence/<Stem>ConversionVerification.json`.
4. `unity command script run --file Tools/Blender/UnderworldHeroFighters/BuildArt.cs --entry HeroFighterArt.Apply --json`
5. `unity command script run --file Tools/Blender/UnderworldHeroFighters/Integrate.cs --entry HeroFighterIntegration.Apply --json` → views (Plo Koon donor), placement previews, data, registry rows. Needs the enum lines in `SquadronType.cs` and `WeaponType.cs`.
6. Voices: sets `Bossk` and `IG88` in `Tools/Audio/UnderworldVoiceManifest.json`, then `UnderworldVoices.Apply` and `.Verify` (`Tools/Audio/ApplyUnderworldVoices.cs`).
7. `unity command script run --file Tools/Blender/UnderworldHeroFighters/Verify.cs --entry HeroFighterVerify.Run --json` → 72 assertions and `Temp/SquadronImport/UnderworldHeroFighters/Peers.png`.

Stems: `BosskHoundsTooth`, `IG88IG2000`.

## Team color

- Squadron views have no `UnitRenderStateComponent`, so the craft are not tinted by owner; the marker icon frame carries the team color.
- Both sources store a paint mask in the albedo alpha (`MeshBumpColorize.fx`). If fighters get tinting, export that alpha to a texture and assign it to `_TeamMaskMap`.
