# Kandosii Import

## Goal

- Kandosii-type dreadnaught from Awakening of the Rebellion (local Steam Workshop item `1397421866`) as an Underworld capital (user 2026-12-23).

## Decision

- Chosen: Underworld capital `ShipType.Kandosii = 406`, armored hull without shields, between Vengeance and Keldabe.
- Why: in the mod it is an Underworld unit at 89% of the Keldabe's price, 22,000 hull, 0 shields (Keldabe 24,000 + 12,000).
- Avoid: class `Dreadnought`. The name says dreadnaught; its mod tier is a capital (population 8, ISD I price).

## Important Values

- Size `33.3 × 58.9 × 130.0` units. Length = 165 (our Keldabe) × 746.5 / 944.6 (mod Kandosii / mod Keldabe).
- Hull 48,000 (user 2026-12-25: cut; was 80,000 from 2026-12-23, first import value 48,000), shields 0, speed 27, `HardPointBudgetMultiplier` 1.5.
- Damage 882 × 1.7 = 1,500 per second: 2 `DualHeavyTurboLaser`, 5 `MediumQuadTurbolaser`, 4 `LightQuadTurbolaser`, 4 `HeavyDualLaser`, 2 `HeavyDualMissileLauncher`, 4 `PointDefense`.
- Price 6,200, build 50 s, population 8, level 4, max 10.
- 24 health units: 21 weapons, 2 engines, hangar last. No shield generator.
- Ability: Power to Weapons. Hangar: StarViper, reserve 3, one out.
- Roles `Balanced, Ordnance` (`Brawler` at 80,000 hull; Aggressor and Merciless → `Dps, Fragile`). AI job Anchor / Standard.

## Implementation

- Tooling: `Tools/Blender/Kandosii/` (README: mount table, rebuild order).
- Donor view and data: Bulwark II (as the Keldabe). Audio row and voice set: Keldabe (the mod reuses its `KAD` lines).
- Four hull materials (one per source texture set), two light overlays, one engine glow material.
- Turrets turned about their own up axis so the barrels face the bow; the bones' rest yaw is arbitrary.

## Edge Cases

- Albedo alpha 0 everywhere → no team mask, no livery. The hull shows no owner color.
- Albedo texture mean (0.19) is not hull brightness: the atlas has unused dark areas. A ×1.9 lift made the icon 0.77 luminance with 45% clipped pixels → albedos staged unchanged (icon 0.43).
- Bow slit turrets (`HP_T01–04`): an outward move along +Y pushed them through the upper slab → they stay on their sockets.
- Fourth capital in the faction → class medians move → Aggressor and Merciless role flags changed (rerun their `Roles` entries).
- `UnitHelperMeshStripper.FindHelpers` lists the disabled shield shell with `BlockedBy` set; only unblocked helpers count.
- `UnderworldVoices.Verify` needs a `shipVoices` row for every roster ship → voice set before or with registration.

## Files

- `Assets/Art/{Models,Materials,Textures}/.../UnderworldShips/Kandosii/`
- `Assets/Prefabs/Models/Ships/Underworld/{Models/Kandosii,View/KandosiiShipView}.prefab`
- `Assets/Prefabs/Models/Wrecks/KandosiiWreckView.prefab`, `Assets/Prefabs/Ui/Reinforcement/KandosiiReinforcementView.prefab`
- `Assets/Settings/Data/Ship/Underworld/KandosiiShipData.asset`, `Assets/Settings/Data/Models/Wrecks/Underworld/KandosiiWreckData.asset`

## TODO

- In-game check: turret and mount positions, hangar launch above the aft deck, engine glow and plumes, lamps, voices.
- Ambient occlusion map (other Underworld ships have one).
- Team color mark, if the hull should show its owner.
- Turret art for the four light quad turbolasers.
