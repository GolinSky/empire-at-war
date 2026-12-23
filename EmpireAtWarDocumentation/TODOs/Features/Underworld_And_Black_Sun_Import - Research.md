---
category: Features
type: research
created: 2026-12-22
tags:
  - factions
  - ships
  - stations
  - import
---
# Underworld and Black Sun Import - Research

Vanilla values read from the Forces of Corruption XML on 2026-12-22. Plans: [[TODOs/Features/Underworld_And_Black_Sun_Import]]; dock and its two pirate ships: [[TODOs/Features/Merchant_Space_Dock]].

## Sources
- Root: `D:/SteamLibrary/steamapps/common/Star Wars Empire at War/`.
- `corruption/Data/`: `models.meg`, `textures.meg`, `config.meg`, `Patch*.meg`. Base game: `GameData/Data/`.
- Format below: hull / shields; `hp` = hardpoint health; `6p/3–4 s` = 6 shots per salvo, recharge 3–4 s; `r` = range.

## Projectile damage
- Turbolaser (green, red) 15. Large laser 10. Medium laser 8. Small laser 5.
- Ion (small, large) 20, shields and energy only.
- Proton torpedo 20, concussion missile 18: ignore shields. Mass driver 10: ignores shields.
- Plasma turret 75. Diamond boron missile 150.

## Neutral stations
- **Merchant Space Dock** (chosen) `Skirmish_Merchant_Dock` in `secondarystructures.xml`; model `EB_construction_pod.alo`, scale 1.75, 4,508 visible triangles. Textures `EB_Station.tga`, `EB_Station_bump.tga`, `NB_Girder2.tga`.
  - 600 / 500, shield regen 10. No weapons. Capture radius 800, 15 s. Blocks enemy reinforcements within 800. Destroyed → returns after 80 s.
  - Older base-game version `N_Orbital_Construction_Pod`: hull 10000, no shields, capture 5 s.
  - Sells (price, build time): IPV-1 1200, 10 s; Interceptor Frigate 2200, 14 s; Assault Fighters 350, 8 s; Z-95 200, 8 s.
  - The underworld player gets IPV-1 in 8 s and a Jedi Cruiser (2100, 20 s) instead of the frigate.
- **Free-floating pirate station** `NB_GolanStation.alo` (FoC only, not chosen), 3,139 triangles with its 10 attachments. No reference in 1,034 vanilla XML files → no vanilla stats. Its texture is missing; `NB_APBase_B.tga` fits.
- **Pirate Asteroid Base** `NB_APBase.ALO` (in our game): 1600 / 300, regen 50. Use as the stat source.
  - Fighter bay hp 700. Shield generator hp 900. Weapons hp 400, r2200:
  - 2× concussion missile 3p/5 s; 4× green turbolaser 6p/5 s; 2× large green laser 6p/4 s.
  - Spawns: 3 Pirate Fighter squadrons, 1 IPV-1, 1 Pirate Frigate; replaces losses without limit.
- **Gravity Well Station** `NB_CommJamStation.alo` (in `GameData`), 1,044 triangles, hull 600, no weapons, capture radius 350, 13 s. Blocks reinforcements in radius 2200.
- **Uplink Station** `NV_DEFENSESATELLITE.ALO`, 1,380 triangles, 1000 / 500, large laser.
- **Dock prop** `EB_DOCK00.ALO`, 8,274 triangles.

## Black Sun pirates
- **Pirate Interceptor Frigate** `NV_PIRATE_FRIGATE.ALO`, scale 0.4, 2,939 triangles. 3200 / 700, regen 50, speed 2.2, turn 0.6, pop 3. Vanilla text calls it a cruiser.
  - Light proton torpedo hp 220, 3p/12 s, r1600; 2× green turbolaser hp 225, 6p/3–4 s, r1600. Ability: power to weapons.
  - Variants: Leader 600 / 400; Captain 2000 / 2000.
- **IPV-1** `NV_IPV1.ALO`, 610 triangles. 600 / 400, speed 2.75, cost 1200. 7× medium green laser 4p/3–4 s, r800. Ability: power to weapons.
- **Pirate Assault Fighter** `NV_black_sun_fighter.alo`, 1,052 triangles, 5 per squadron. 50 / 40, speed 4.3. Small red laser 4p/1.5 s.
- **Z-95** `RV_Z-95.ALO`, 5 per squadron (we already have a Clone Z-95).

## Underworld ships
- **StarViper** `NV_VIRAGO.ALO`, scale 0.9, 1,048 triangles, 5 per squadron. 60 / 40, speed 5.8, cost 250 (multiplayer 675). Small green laser 2p/1 s. Ability: buzz droids.
- **Skipray Blastboat** `UV_SKIPRAY.ALO`, scale 1.5, 2,976 triangles, 3 per squadron. 50 / 55, speed 3.6, cost 500 (700). Small green laser 6p/0.5 s; small ion 6p/0.6 s; 2× proton torpedo 8 s, r700. Ability: sensor jamming.
- **Crusader gunship** `UV_CrusaderClassCorvette.alo`, scale 0.56, 2,636 triangles. 800 / 700, regen 12, speed 3.8, turn 1.5, cost 1400 (1900), pop 2. 12× medium red laser 5p/2–3 s, r800, not destroyable. Ability: laser defense.
- **Interceptor IV** `UV_InterceptorIV.alo`, scale 0.35, 2,270 triangles. 2500 / 750, regen 40, speed 2.9, turn 0.8, cost 2400, pop 3. Concussion missile hp 425, 6p/4–5 s, r1200; 2× green turbolaser hp 350, 4p/1.5 s, r1600. Ability: full salvo. Vanilla text: a modified Black Sun pirate frigate.
- **Vengeance** `UV_VENGEANCE.ALO`, scale 0.9, 2,425 triangles. 4000 / 0, heavy armor, speed 2.5, turn 2.0, cost 2800 (3300), pop 3. 2× mass driver hp 800, 8p/3–4 s, r1700; 2× green turbolaser hp 300, 5p/3–4 s, r2200; engines hp 300. Abilities: stealth, self-destruct.
- **Aggressor** (`Krayt_Class_Destroyer`) `UV_KRAYTCLASSDESTROYER.ALO`, 3,714 triangles. 7000 / 1800, regen 48, speed 1.5, turn 0.4, cost 4500 (4800), pop 4. Every hardpoint hp 1000: shield generator, engines, 2× green turbolaser 8p/3–4 s, r2200.
  - Ion mega-cannon: 600 damage, shields and energy only, 10 s, r2200, arc 40°.
  - Plasma mega-cannon: 400 damage + 300 blast in radius 200, ignores shields, 10 s, r2200, arc 40°.
  - Ability: self-destruct.
- **Keldabe** `UV_KedalbeBattleship.alo`, 2,182 triangles. 7500 / 2200, regen 45, speed 1.8, turn 0.4, cost 6000 (5300), pop 4. Hp 425 each: 4× red turbolaser 8p/3–4 s, r2000; 2× large ion 3p, r2000; 2× mass driver 8p, r1800. Shield leech hp 250; 2× engines hp 200. Ability: shield leech, 55 s recharge.

## Heroes and others
- **Hound's Tooth** (Bossk) `UV_HoundsTooth.ALO`: 500 / 650, speed 6.5, multiplayer cost 1650. 2 medium red lasers, concussion missiles.
- **IG-2000** (IG-88) `UV_IG2000.ALO`: 750 / 500, speed 5.5, multiplayer cost 2400. 2 medium red lasers.
- **Merciless** (Tyber Zann) `UV_KRAYTCLASSDESTROYER_TYBER.ALO`: stats not read.
- **Eclipse** `UV_Eclipse_UC.alo`: 50000 / 0, story ship.
- Transports: `UV_VehTransport.alo` 350 / 50; `UV_RZ-52BoardingShip.ALO` 250 / 50; `UV_TyLander.alo` 250 / 50.
- Satellites: plasma `NV_LDS.ALO` 1200 / 500; diamond boron missile `NV_MDS.ALO` 1000 / 600; sensor scrambler `NV_LRS.alo` 1000 / 800.

## Underworld stations
- Every weapon hp 450; fighter bay and shield generator hp 900. Each level keeps the weapons of the level before.
- **Level 1** `UB_01_STATION.ALO`, 4,021 triangles, 1600 / 300, cost 1000. Mass driver, large laser, turbolaser. Spawns 2 StarViper, 2 Skipray.
- **Level 2** `UB_02`, 4,875 triangles, 2200 / 750, cost 1600. Adds large laser, turbolaser, proton torpedo. Spawns a Crusader.
- **Level 3** `UB_03`, 5,981 triangles, 3000 / 2000, cost 3000. Adds large ion, mass driver, proton torpedo, Main Cannon (hp 900, 6000 damage + 1000 blast in radius 300, r20000).
- **Level 4** `UB_04`, 6,759 triangles, 5000 / 4500, cost 5800. Adds ion, plasma turret, turbolaser. Spawns an Interceptor IV.
- **Level 5** `UB_05`, 8,299 triangles, 7000 / 9000, cost 7500. Adds ion, mass driver, plasma, proton torpedo, turbolaser.
- Attachments: `UB_01_Station_HP01_COM`, `_SHG`; `UB_03_STATION_HP03_GUN`, `_PT`; `UB_04_STATION_HP04_PC`; `UB_05_STATION_HP05_IC`, `_PT`, `_TBL`.
- Textures: `UB_station.tga`, `UB_station_bump.tga`, `UB_girder.tga`, `W_BuildingLights_2.tga`.

## Rejected
- Mod model `Pirate_Starbase` (Steam Workshop `1770851727`) and in-project `SpaceStationModular` → user rejected 2026-12-22.
