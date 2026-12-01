---
category: Features
status: todo
created: 2026-12-01
updated: 2026-12-01
---
# Squadron Roster Expansion - Research

## Live squadron snapshot (2026-12-01)

- Source: `BalanceInventory.Build()` + `BalanceDpsEstimator.Estimate` (saved assets, empty draft) via `unity command script eval`.
- Base DPS = whole squadron; excludes accuracy, matrix, abilities, arcs. Hull/shields = member value × `MemberCount`.
- Delta-7 is not in the balance roster (unfielded) → excluded.

| Faction | Squadron | Class | Craft | Price | Lvl | DPS | Hull | Shields | Cruise/Combat |
|---|---|---|---|---|---|---|---|---|---|
| Republic | ARC-170 | Fighter | 8 | 450 | 5 | 286.2 | 2,088 | 184 | 62/70 |
| Republic | V-19 Torrent | Fighter | 8 | 400 | 1 | 222.2 | 1,720 | 152 | 73.8/84.2 |
| Republic | V-Wing | Interceptor | 6 | 625 | 5 | 414.8 | 1,086 | 90 | 79/87.4 |
| Republic | BTL-B Y-Wing | Bomber | 4 | 550 | 2 | 338.7 | 1,560 | 64 | 35.4/40.6 |
| Republic | NTB-630 | Bomber | 4 | 500 | 1 | 314.0 | 1,500 | 64 | 35.4/40.6 |
| CIS | Vulture | Fighter | 13 | 300 | 1 | 202.2 | 1,300 | 0 | 56.2/62.4 |
| CIS | Belbullab-22 | Interceptor | 11 | 350 | 1 | 209.7 | 374 | 0 | 64.5/72.8 |
| CIS | Droid Bomber | Bomber | 10 | 400 | 1 | 264.2 | 1,740 | 0 | 30.2/34.3 |
| CIS | Hyena | Bomber | 10 | 475 | 3 | 300.1 | 2,100 | 0 | 30.2/34.3 |
| Rebels | X-Wing | Fighter | 5 | 500 | 1 | 289.0 | 2,005 | 670 | 78/89.4 |
| Rebels | A-Wing | Interceptor | 4 | 750 | 1 | 367.4 | 1,560 | 516 | 86.3/97.8 |
| Rebels | BTL-A4 Y-Wing | Bomber | 3 | 600 | 1 | 363.0 | 1,620 | 120 | 39.5/45.8 |
| Empire | TIE Fighter | Fighter | 10 | 350 | 1 | 278.0 | 1,230 | 0 | 86/98 |
| Empire | TIE Brute | Fighter | 10 | 400 | 1 | 345.2 | 1,350 | 0 | 74/83 |
| Empire | TIE Avenger | Fighter | 10 | 500 | 3 | 310.0 | 2,040 | 260 | 69.7/78 |
| Empire | TIE Interceptor | Interceptor | 8 | 550 | 1 | 456.3 | 976 | 0 | 90/101 |
| Empire | TIE Defender | Fighter | 3 | 1,000 | 4 | 556.2 | 3,420 | 1,428 | 83.2/93.6 |
| Empire | TIE Bomber | Bomber | 6 | 450 | 2 | 294.0 | 1,800 | 0 | 41/47 |
| Empire | TIE Punisher | Bomber | 6 | 550 | 1 | 347.8 | 1,980 | 72 | 32.2/37.4 |

- `SquadronType` free IDs: Republic 11+, CIS 107+, Rebellion 304+.
- Existing abilities usable without code: `IonShot = 9`, `LockSFoils = 18`, `FighterCoordination = 52`, `BoostEnginePower = 4`.

## Final values (Phase C, 2026-12-01)

- Raw DPS from `BalanceDpsEstimator`; tuned through unit-scoped `damageMultiplier` of `WeaponType` 181–196 only. Hull/shields per craft.

| Squadron | Class | Craft | Price / build / lvl | DPS (vs Fighter / vs Capital) | Hull / shields per craft | Cruise | Roles |
|---|---|---|---|---|---|---|---|
| A-6 | Fighter | 8 | 300 / 8 s / 1 | 215 (258 / 12.9) | 200 / 10 | 73.8 | Balanced, AntiStrikecraft |
| Clone Z-95 | Fighter | 6 | 375 / 10 s / 1 | 232 (264.5 / 21.5) | 300 / 25 | 68 | Balanced, Slow, AntiStrikecraft |
| Naboo N-1 | Fighter | 5 | 425 / 11 s / 2 | 260 (242.5 / 70.3) | 270 / 50 | 82 | Fragile, Fast, AntiStrikecraft |
| Tri-Fighter | Interceptor | 8 | 500 / 13 s / 2 | 340 (408 / 3.2) | 190 / 0 | 85 | Balanced, AntiStrikecraft |
| Mankvim-814 | Interceptor | 10 | 325 / 9 s / 1 | 290 (348 / 2.8) | 120 / 0 | 90 | Brawler, AntiStrikecraft |
| Coyote | Bomber | 6 | 375 / 10 s / 1 | 235 (73 / 178) | 233 / 0 | 40 | Balanced, Fast, MissileSpecialist |
| T-Wing | Interceptor | 5 | 400 / 11 s / 1 | 285 (342 / 2.7) | 220 / 60 | 82 | Brawler, Slow, AntiStrikecraft |
| E-Wing | Fighter | 4 | 700 / 18 s / 3 | 375 (382 / 75.7) | 550 / 175 | 84 | Dps, Fragile, Fast, AntiStrikecraft |
| B-Wing | Bomber | 3 | 750 / 19 s / 3 | 430 (104 / 202); ion vs shields 192 | 800 / 250 | 39.5 | Balanced, Dps, Fast, IonSpecialist, AntiCapital |
| U-Wing | Fighter | 3 | 550 / 14 s / 2 | 180 (216 / 10.8) | 850 / 280 | 60 | Brawler, Slow, AntiStrikecraft |

- Republic rule holds: every new Republic squadron below ARC-170 (raw 286.2, vs Fighter 267.0, hull 2,088, price 450). Z-95 lowered 245 → 232 raw because vs Fighter reached 279.
- B-Wing split: laser 20% / ion 45% / torpedo 35% of raw DPS → shield breaker; hull damage vs Capital below Y-Wing (289.6).
- Changed from the provisional table after DuelSim: A-6 DPS 195 → 215 + hull 163 → 200/craft; Z-95 hull 267 → 300; Mankvim hull 80 → 120 + DPS 260 → 290; Tri-Fighter hull 150 → 190; T-Wing DPS 305 → 285 + price 450 → 400; U-Wing hull/shields 1,067/333 → 850/280 (price stays 550 to keep `Brawler`).
- Roles: `ShipRoleRules` bands; peers = same faction + class, all factions when fewer than 3. Rebalance convention: `FighterLaser`/`InterceptorLaser` count as anti-strikecraft, fighter missiles/torpedoes as missiles, `FighterIon` as ion; `AntiCapital` by damage only for bombers. Existing squadrons' roles left unchanged.
- Registered SFX donors: V-19 (A-6, Z-95, N-1), Vulture (Tri-Fighter, Mankvim, Coyote), X-Wing (T-Wing, E-Wing, U-Wing), Y-Wing BTL-A4 (B-Wing). No dedicated sounds.
- CIS interceptor matchup icon → Tri-Fighter. Carrier bays unchanged (rebalance kept Belbullab in CIS bays).

## DuelSim (2026-12-01)

- Script: scratch driver importing `Tools/SquadronRebalance/DuelSim.py` read-only; live assets and roster prices; 300 trials, seed 4401. DuelSim ignores ion, torpedo runs, speed, arcs, regeneration and abilities.
- Kills = fresh opponents destroyed in a row (a → b / b → a); 1v1 = win share; price = a / b.

| Squadron | Opponent | Kills a→b / b→a | 1v1 | Price ratio |
|---|---|---:|---:|---:|
| A-6 | Vulture | 1.35 / 0.06 | 100% | 1.00 |
| A-6 | TIE Fighter | 0.57 / 0.89 | 29% | 0.86 |
| A-6 | V-19 | 0.26 / 1.01 | 3% | 0.86 |
| Clone Z-95 | TIE Fighter | 1.09 / 0.23 | 95% | 1.07 |
| Clone Z-95 | ARC-170 | 0.26 / 1.00 | 3% | 0.83 |
| Clone Z-95 | V-19 | 0.54 / 0.84 | 27% | 1.07 |
| Naboo N-1 | TIE Fighter | 0.94 / 0.43 | 74% | 1.21 |
| Naboo N-1 | V-19 | 0.84 / 0.52 | 59% | 1.21 |
| Tri-Fighter | TIE Interceptor | 0.76 / 0.72 | 48% | 0.91 |
| Tri-Fighter | V-Wing | 0.78 / 0.64 | 61% | 0.80 |
| Tri-Fighter | X-Wing | 0.69 / 0.72 | 52% | 1.00 |
| Tri-Fighter | ARC-170 | 0.81 / 0.60 | 70% | 1.11 |
| Mankvim | TIE Fighter | 0.84 / 0.66 | 70% | 0.93 |
| Mankvim | TIE Interceptor | 0.63 / 0.84 | 37% | 0.59 |
| T-Wing | TIE Fighter | 0.78 / 0.66 | 52% | 1.14 |
| T-Wing | TIE Interceptor | 0.30 / 1.18 | 3% | 0.73 |
| E-Wing | X-Wing | 1.17 / 0.04 | 100% | 1.40 |
| E-Wing | TIE Avenger | 0.63 / 0.85 | 29% | 0.93 |
| E-Wing | TIE Defender | 0.00 / 2.52 | 0% | 0.70 |
| U-Wing | TIE Interceptor | 0.75 / 0.65 | 45% | 1.00 (at 550) |
| U-Wing | Belbullab-22 | 1.02 / 0.15 | 90% | 1.10 (at 550) |

- Bomber hunting (seconds to wipe one bomber squadron): Tri-Fighter → Y-Wing 4.3, → TIE Bomber 4.9; Mankvim → Y-Wing 5.4, NTB-630 4.5, TIE Bomber 5.8; T-Wing → TIE Bomber 5.8, Droid Bomber 6.4, Hyena 6.5.
- Bomber survival vs TIE Fighter / X-Wing: Coyote 4.9 / 5.9 s (375 cr); Droid Bomber 6.4 / 6.5 (400); Hyena 6.4 / 9.7 (475); B-Wing 11.7 / 12.6 (750); Y-Wing BTL-A4 5.4 / 6.8 (600).
- Breakpoints: T-Wing vs TIE Interceptor swings 94% → 3% between raw DPS 305 and 285 (hits-to-kill on 122-hull craft); kept 285 with price 400.

## Source models (verified present 2026-12-01)

| Squadron | `.alo` | Size |
|---|---|---|
| B-Wing | `D:/SteamLibrary/steamapps/workshop/content/32470/1770851727/Data/Art/Models/Rebel_B_Wing.ALO` | 638,745 B |
| E-Wing | `…/1770851727/Data/Art/Models/Rebel_E_Wing.ALO` | 1,091,273 B |
| U-Wing | `…/1770851727/Data/Art/Models/Rebel_U_Wing.ALO` | 1,356,811 B |
| T-Wing | `…/1770851727/Data/Art/Models/Rebel_T_Wing.ALO` | 260,235 B |
| Clone Z-95 | `…/1129810972/Data/Art/Models/REV_Z95.alo` | 1,821,081 B |
| Naboo N-1 | `…/1129810972/Data/Art/Models/ReV_n1_fighter.ALO` | 144,005 B |
| A-6 | `…/1129810972/Data/Art/Models/ReV_Republic_Fighter.ALO` | 259,538 B |
| Tri-Fighter | `…/1976399102/Data/Art/Models/CIS_Trifighter.alo` | 1,330,624 B |
| Mankvim | `…/1976399102/Data/Art/Models/mankvim.alo` | 261,760 B |
| Coyote | `…/1976399102/Data/Art/Models/CIS_CoyoteBomber.alo` | 778,364 B |

- Workshop IDs: `1770851727` Remake 4.0, `1129810972` Republic at War, `1976399102` Fall of the Republic.
- Fallback B-Wing: FoC `corruption/Data/models.meg` → `DATA/ART/MODELS/RV_BWING.ALO`.
- Textures not yet audited per model; Remake `Data/Art/Textures` holds `Rebel_U_Wing.DDS`, `Rv_B_Wing.dds` (+ `_B`/`_n`).
- A-6 and Coyote lore specs unverified; roles provisional.

## Dropped from external proposal

- K-Wing, Nantex: not requested by user.
- Delta-7 reclass: user — Delta-7 is not used as a squadron.
