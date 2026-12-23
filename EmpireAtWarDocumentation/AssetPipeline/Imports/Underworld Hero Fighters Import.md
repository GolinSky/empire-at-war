# Underworld Hero Fighters Import

## Goal

- Bossk's Hound's Tooth and IG-88's IG-2000 as hero squadrons of the Underworld faction (user 2026-12-23).
- One craft each, max 1 owned, like every other hero fighter.

## Decision

- Chosen: tier peers set totals, the source sets the split. Hound's Tooth = Plo Koon tier, IG-2000 = Slave I tier.
- Why: vanilla skirmish prices are 1,200 and 1,700, the same two price steps the project's hero fighters use.
- Avoid: lore size for the Hound's Tooth (53.9 m → 17 units, longer than the Crusader corvette at 15.75).

## Important Values

| | Hound's Tooth | IG-2000 |
|---|---|---|
| `SquadronType` | `BosskHoundsTooth = 403` | `IG88IG2000 = 404` |
| Source model | `UV_HOUNDSTOOTH.ALO` | `UV_IG2000.ALO` |
| Size (units) | `7.63 × 3.96 × 12.00` | `4.99 × 0.89 × 6.33` |
| Price / build / level / population | 1,200 / 22 s / 2 / 2 | 1,700 / 22 s / 3 / 2 |
| Hull / shields | 1,800 / 2,300 | 4,800 / 3,200 |
| Cruise / combat | 72.8 / 78 | 64 / 69 |
| Nominal damage/s | 265 | 400 |
| Ability | none | Ion Shot |

- Weapons: `BosskLaser = 420` (HeroLaser, 225 damage/s), `BosskConcussionMissile = 421` (FighterMissile, 300 per attack run, ships only), `IG88Laser = 422` (HeroLaser, 400 damage/s). Unit scope, faction Underworld, red bolts.
- Build time = peers' 25 s less the faction's 10%.
- Voices: 15 Bossk clips (`BSK_*`, no subtitles in the source), 44 IG-88 clips (`U000_IG8*`); `ready` = first selection line. `UnderworldVoiceManifest.json` 410 → 469 clips.
- Engine and explosion sounds: Slave I row.

## Implementation

- Tooling: `Tools/Blender/UnderworldHeroFighters/` (README holds the rebuild order).
- View donor: `PloKoonDelta7BSquadronView` (one craft, one laser mount). Data donors: `JangoFettSlaveI` (Hound's Tooth), `BobaFettSlaveI` (IG-2000).
- Missile mount: `FighterTorpedoHardPoint` copied from the Clone Z-95 view → one volley per attack run, ships only.
- Addressables: views and previews → `UnderworldUnitViews`; data → `Data`; icons → `SharedIcons`.
- Test: `UnderworldHeroFighterTests` (`Squadrons`), not run.

## Edge Cases

- Sensor Jamming (source ability of the Hound's Tooth) needs a `SensorArray` hardpoint → squadrons cannot carry it → no ability.
- Corrupt Systems (source ability of the IG-2000) → Ion Shot, the same effect on the target.
- Hero squadrons get no fleet job row (`FleetJobsDataTests`).
- `UnderworldVoices.Verify` fails for any roster squadron without a voice row → add the voice set before or with the roster row.
- LOD1 hull copy fails the visible-normal limit (0.0064 > 0.005) on the IG-2000; meshes the prefab drops are excluded from that limit.
- Albedo alpha is the paint mask, not opacity → `alphaIsTransparency` off.

## Files

- `Assets/Art/{Models,Materials,Textures}/.../UnderworldShips/{BosskHoundsTooth,IG88IG2000}/`
- `Assets/Prefabs/Models/Squadrons/{BosskHoundsTooth,IG88IG2000}[SquadronView].prefab`
- `Assets/Prefabs/Ui/Reinforcement/{BosskHoundsTooth,IG88IG2000}ReinforcementView.prefab`
- `Assets/Settings/Data/Squadron/{BosskHoundsTooth,IG88IG2000}SquadronData.asset`
- `Assets/Audio/Voices/UnitDialogue/Underworld/{Bossk,IG88}/`

## TODO

- In-game check: flight, missile runs, Ion Shot, voices, icon.
- Lore lengths (20 m, 53.9 m) were not checked against a source.
