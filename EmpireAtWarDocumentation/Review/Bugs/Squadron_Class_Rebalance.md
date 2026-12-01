---
category: Bugs
status: review
created: 2026-12-01
updated: 2026-12-01
acceptance: pending-user
---
# Squadron Class Rebalance

## Goal

- TIE Avenger → Interceptor; fastest TIE; priced and powered between TIE Interceptor and TIE Defender; no ability.
- Belbullab-22 → strong CIS Fighter; keep 11 craft.
- V-19 price cut so the new Republic fighters do not dominate it.
- Part of [[TODOs/Features/Squadron_Roster_Expansion]] (Phase R). Runs in parallel with model imports; touches no import files.

## Problems (live 2026-12-01)

- TIE Avenger: price 500 < TIE Interceptor 550, level 3; DPS 310, hull 2,040, shields 260, cruise 69.7 / combat 78.
- Belbullab-22: Interceptor, 11 craft × 34 hull = 374 total, no shields, DPS 210, price 350.
- V-19: 400 credits, DPS 222, 1,720 hull → worse than planned Z-95 (375, DPS 245, 1,600 + 150 shields).
- Snapshot: [[TODOs/Features/Squadron_Roster_Expansion - Research]].

## Decision (user 2026-12-01)

| Squadron | Field | Now | Target |
|---|---|---|---|
| TIE Avenger | `ShipClass` | Fighter (0) | Interceptor (7) |
| | DPS | 310 | ≈490 (Interceptor 456 < Avenger < Defender 556) |
| | Hull | 2,040 | 2,040 |
| | Shields | 260 | 520 |
| | Cruise / combat | 69.7 / 78 | **94 / 106** — fastest TIE (TIE Interceptor 90 / 101) |
| | Abilities | `BoostWeaponPower (5)` | **none** (user) |
| | Price / build | 500 / 13 s | 750 / 19 s |
| Belbullab-22 | `ShipClass` | Interceptor (7) | Fighter (0) |
| | Craft | 11 | **11 (user: keep all)** |
| | Hull / shields | 374 / 0 | ≈1,900 / 220 (≈173 / 20 per craft) |
| | DPS | 210 | ≈300 (strong: ≥ ARC-170 286) |
| | Cruise / combat | 64.5 / 72.8 | tune ≈72 / 82 (faster than Vulture 56 / 62) |
| | Price | 350 | tune ≈450–500 to pay for strength |
| V-19 Torrent | Price | 400 | **350** (user) |

- Why Avenger 750: eHP per credit Interceptor 1.8 → Avenger 3.4 → Defender 4.8 keeps the elite ladder.
- Delta-7: no change (unfielded).

## Implementation

- [x] Run DuelSim against the seven planned opponents. Set Belbullab to 500 credits and 72/82 speed.
- [x] Apply and reserialize the affected assets through Unity `SerializedObject`. Keep Belbullab at 11 craft. V-19 and Belbullab keep their build times.
- [x] Avenger uses an InterceptorLaser profile and retains missile `134`. Remove Boost Weapon Power from the Avenger roster of abilities. Legacy saves drop that slot during validation.
- [x] Belbullab keeps weapon ID `122` with its unit-scoped FighterLaser profile. Remove its icon from the CIS interceptor matchup row pending the roster expansion.
- [x] Retain carrier bay assignments. Adjust eight reserves to preserve fleet value and cheaper-wing stock ordering. See [[Review/Bugs/Carrier_and_Squadron_Rebalance]].
- [x] Recompute `UnitRole` for the seven fielded Empire/CIS fighters and interceptors using the ship role median bands, comparing across factions when a faction has fewer than three regular peers in class.
- [x] Update obsolete `WeaponTaxonomyTests` cases and cover the Avenger save migration. Review `ShipAbilityCatalogTests`, `BalanceInventoryTests`, `HangarModelTests`, `SquadronPrefabVisualsTests`, `CarrierDeploymentTests` and `TooltipPrefabTests`.
- [x] Unity recompile: zero errors and warnings. EditMode: `Balance` 74/74, `Squadrons` 238/238, `Combat` 389/389, `Abilities` 299/299. `BattleSaveServiceTests` 60/60, `CarrierDeploymentTests` 3/3, `ResurgentShipTests` 8/8, `TooltipPrefabTests` 9/9, `ShipSfxDataCoverageTests` 6/6, `EndGameLossCatalogTests` 3/3. Repeated Combat after the roster enum/profile changes: 389/389.
- [ ] In battle, check the three purchase choices, Avenger interception, Belbullab screen behavior, and CIS/Resurgent launches.
- Canonical rules updated in [[GameDesign/Combat#Squadron roles and hero strikecraft (2026-11-10)]].

## DuelSim

- Live opposing stats. 300 trials for 1v1 and sequential kills, 40 trials per group-size step for equal-strength interpolation (10 opposing squadrons, seeds 2201–2207).
- Strength ratio estimates how many opponents one tuned squadron is worth. Price ratio is tuned price divided by opponent price.

| Tuned squadron | Opponent | Sequential kills, old → new | 1v1 wins | Price ratio | Strength ratio |
|---|---|---:|---:|---:|---:|
| Avenger | TIE Interceptor | 1.26 → 2.31 | 100% | 1.36 | 1.57 |
| Avenger | X-Wing | 0.40 → 1.86 | 100% | 1.50 | 1.50 |
| Avenger | A-Wing | 0.20 → 1.02 | 98% | 1.00 | 1.17 |
| Belbullab | Vulture | 0.09 → 2.93 | 100% | 1.67 | 1.79 |
| Belbullab | ARC-170 | 0.00 → 0.95 | 87% | 1.11 | 1.07 |
| Belbullab | X-Wing | 0.00 → 0.83 | 66% | 1.00 | 1.04 |
| Belbullab | TIE Fighter | 0.01 → 1.32 | 100% | 1.43 | 1.32 |

- Tier check: TIE Defender won all 300 one-on-one trials against Avenger (seed 2208).
- Belbullab implied prices: 536 / 480 / 520 / 461 credits (mean 499). Final raw DPS ≈300, squadron hull 1,903, shields 220. Its 72/82 speed sits above Vulture and ARC-170 and below V-19. DuelSim excludes speed, flight paths, regeneration and abilities.
- Avenger raw DPS ≈490. Nominal capital hull DPS 34.28 → 21.95, including the unchanged shield-piercing missile. The missile deals 0.5× hull damage to interceptors at 0.45 accuracy (0.60 vs fighters). Incoming fighter/interceptor laser accuracy drops from 0.80 to 0.75.

## Edge Cases

- Target class selects incoming matrix columns. The Avenger's InterceptorLaser family selects its outgoing row and reduces its anti-ship laser damage.
- Supersedes [[Done/Bugs/Fighter_Interceptor_Rebalance]] for Avenger/Belbullab only; its other values stay.
- Resurgent hangar launches Avengers → carrier stock value changes.
- The retired Avenger ability previously applied the live shared 0.5 speed multiplier while active. Other Boost Weapon Power users retain the shared behavior.

## Files

- `Assets/Settings/Data/Squadron/TIEAvengerSquadronData.asset`, `Belbullab22SquadronData.asset`, `V19TorrentSquadronData.asset`.
- Faction roster (price/build/level) via Balance editor.
