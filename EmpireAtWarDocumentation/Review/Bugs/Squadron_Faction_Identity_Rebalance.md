---
category: Bugs
status: review
design_state: applied
created: 2026-11-28
updated: 2026-11-28
system:
  - balance
  - squadrons
  - hangars
  - reinforcements
acceptance: pending-user
---
# Squadron Faction Identity Rebalance

## Goal
- Equal deployment: a similar ship (or station) fields the same number of squadrons for every faction. Swarm is shown by craft per squadron, not by squadron count.
- Strength follows price within a role. Faction identity comes from how stats are split, not from value per credit.
- Follow-up to [[Done/Bugs/Squadron_Faction_Balance]] (values since changed by `4262fc9e4`, `4c248f0b2`, `2f4a68e7e`, `04a925d0a`).

## Faction identity (user, 2026-11-28)
- Rebellion: tank + good weapons. Fewest craft, biggest bolt, most hull + shields per craft.
- Empire: fast, strong, fragile. Top speed per role, Republic-sized bolt, no shields, low hull.
- CIS: swarm. Most craft, weakest bolt and hull per craft; wins through numbers (enemy big bolts overkill small hulls).
- Republic: balanced. ARC-170 a little slow, more hull.
- Craft counts unchanged: Rebel 5/4/3, Republic 8/6/4, Empire 10/8/6, CIS 13/11/10.

## Findings (live 2026-11-28)
- Value per 100 credits (avg): CIS anti-fighter DPS `121`, Empire `79`, Republic `62`, Rebel `57`. Anti-capital: CIS `76.5`, Empire `61.9`, Rebel `58.7`, Republic `47.0`.
- Square-law value `M = N² × bolt × EHP / price²` (EHP vs fighter lasers = hull + 2 × shields): Vulture `11.17`, TIE Fighter `6.38`, V-19 `4.84`, X-Wing `4.21`, ARC-170 `3.69`.
- ~~CIS deploys most free squadrons~~ **Wrong (corrected 2026-11-28):** first dump ignored `ShipData.HangarMaxActive` (ship-wide cap; `0` = never launches) and matched ships by name prefix. Real simultaneous carrier launches: Rebel `27` (15 carriers), Empire `24` (11), Republic `11` (9), CIS `9` (10). Cap `0`: Executor, MC75, Dauntless, Nebula, Rothana, Imperator, Mandator, Bulwark, Bulwark II, Recusant Dreadnought.
- Station bays: CIS Vulture `5/20`, Empire TIE `4/12`, Republic ARC `3/9`, Rebel X-Wing `2/6`.
- ~~Bug: Republic Acclamator launches TIEs~~ **Not a bug:** it launches ARC-170, Y-Wing, V-19, V-Wing (`1/2` each, ship cap 1). The dump read Empire `AcclamatorAssault`.
- Republic Jedi heroes (2000) have 5400–6400 HP; CIS heroes (1500) have 7800–8400 HP and more DPS. The 3 CIS heroes have identical combat stats.
- `Delta7SquadronData` exists but no faction roster lists it.

## Rule
- Line fighters: `M = 5.5`. Interceptors: `M = 3.2` (they are bomber hunters, weaker vs fighters per credit).
- Bombers: anti-capital DPS = `0.6 × price` (60 per 100 credits); tune through `WarheadDamageMultiplier`.
- Build time = `price / 40` s, rounded.
- Hits-to-kill must clear breakpoints by ≥ 5% (hull 2 hits vs bolt 91 → hull ≥ 96).
- Verify with `Tools/SquadronRebalance/DuelSim.py` before applying; M ignores overkill, arcs, speed, regen.

## Proposed stats — fighters and interceptors
| Squadron | Craft | Price | Bolt vs fighter | Hull | Shields | M now → new |
|---|---:|---|---|---|---|---|
| X-Wing | 5 | 600 → 500 | 91.1 keep | 426 → 362 | 120 → 121 | 4.21 → 5.50 |
| V-19 | 8 | 450 → 400 | 56.3 keep | 208 keep | 32 → 18 | 4.84 → 5.49 |
| ARC-170 | 8 | 550 → 450 | 56.3 keep | 246 → 263 | 32 → 23 | 3.69 → 5.50 |
| TIE Fighter | 10 | 275 → 350 | 47.3 → 56.3 | 102 → 124 | 0 | 6.38 → 5.70 |
| Vulture | 13 | 180 → 300 | 31.5 keep | 68 → 96 | 0 | 11.17 → 5.68 |
| A-Wing | 4 | 840 → 650 | 245.3 → 200 | 332 → 254 | 76 → 84 | 2.69 → 3.20 |
| V-Wing | 6 | 750 → 550 | 164.3 → 140 | 176 → 164 | 32 → 14 | 2.52 → 3.20 |
| TIE Interceptor | 8 | 550 → 450 | 108 → 120 | 100 → 84 | 0 | 2.28 → 3.19 |
| Belbullab-22 | 11 | 300 → 350 | 49.5 → 60 | 60 → 54 | 0 | 3.99 → 3.20 |

- Empire variants to the same `M`: TIE Brute price `425 → 400`, hull `146 → 160`; TIE Avenger `525 → 500`, hull `156 → 192`; TIE Defender price `1000` keep, hull `840 → 960`.
- Vader escorts follow the TIE Fighter (hull 124, bolt 56.3) — `DarthVaderSquadronTests` contract.
- Luke wingmen follow the X-Wing (hull 362, shields 121).

### Hits to kill (row shoots column, proposed)
| Shooter ↓ / target → | X-Wing | V-19 | ARC | TIE | Vulture | A-Wing | V-Wing | TIE Int | Belbullab |
|---|---|---|---|---|---|---|---|---|---|
| X-Wing | 7 | 3 | 4 | 2 | 2 | 5 | 3 | 1 | 1 |
| V-19 / ARC / TIE | 11 | 5 | 6 | 3 | 2 | 8 | 4 | 2 | 1 |
| Vulture | 20 | 8 | 10 | 4 | 4 | 14 | 7 | 3 | 2 |
| A-Wing | 4 | 2 | 2 | 1 | 1 | 3 | 1 | 1 | 1 |
| V-Wing | 5 | 2 | 3 | 1 | 1 | 4 | 2 | 1 | 1 |
| TIE Interceptor | 6 | 3 | 3 | 2 | 1 | 4 | 2 | 1 | 1 |
| Belbullab-22 | 11 | 5 | 6 | 3 | 2 | 8 | 4 | 2 | 1 |

## Proposed stats — bombers (anti-capital target 0.6 × price)
| Squadron | Price | Anti-capital DPS now → target | `WarheadDamageMultiplier` |
|---|---|---|---|
| Y-Wing Bomber (Reb) | 680 → 600 | 399 → 360 | × 0.90 |
| Y-Wing (Rep) | 650 → 550 | 305 → 330 | × 1.08 |
| NTB-630 | 550 → 500 | 259 → 300 | × 1.16 |
| TIE Bomber | 450 keep | 275 → 270 | keep |
| TIE Punisher | 600 → 550 | 376 → 330 | × 0.88 |
| Droid Bomber | 300 → 400 | 230 → 240 | × 1.04 |
| Hyena Bomber | 400 → 475 | 305 → 285 | × 0.93 |

- Bomber hulls unchanged (bombers outlast fighters, `04a925d0a`).

## Proposed — heroes
- Obi-Wan, Mace, Anakin: price `2000 → 1600` (HP per 100 credits 270–320 → 337–400).
- Jango, Ventress, Tann: price `1500 → 1700`.
- Plo Koon 1200, Han 1800, Luke 3000, Boba 1700, Vader 2000: keep.

## Proposed — speed
- Empire top speed per role: TIE Fighter `80/90 → 86/98` (X-Wing 78/89).
- ARC-170 stays slowest Republic fighter (62/70). CIS Vulture stays 56/62.

## Proposed — deployment
### Station bay (all factions)
- `3 active / 9 reserve`: CIS Vulture `5/20 → 3/9`, Empire TIE `4/12 → 3/9`, Rebel X-Wing `2/6 → 3/9`, Republic ARC `3/9` keep.

### Carrier bays — one rule by ship size (`UnitCapacity`)
- **Superseded:** this table ignored the ship cap; applied rule is in **Applied**.

| Tier | Capacity | Per bay active / reserve |
|---|---|---|
| Light | ≤ 5 | 1 / 3 |
| Medium | 6–10 | 1 / 4 |
| Heavy | 11–20 | 1 / 6 |
| Super | ≥ 25 | 2 / 8 |

- Totals (active, carriers only): Republic `35 → 30`, CIS `46 → 31`, Rebel `44 → 47`, Empire `39 → 40`.
- Biggest cuts: Captor, DH-Omni, Invincible `6 → 3`; Providence, Invisible Hand, Rothana, Resolute, MC80 Justice `5 → 3`; Acclamator/Quasar Fire/Bulwark `4 → 3`.
- Raised: Home One `3 → 6`, Viscount Prototype `2 → 4`, Resurgent `3 → 6` (Super tier).

### Reinforcement purchase
- Population cost: regular squadrons `1`, heroes `2–3` — keep.
- Build time follows `price / 40`: X-Wing `15 → 13` s, TIE Fighter `10 → 9`, Vulture `8 → 8`, ARC-170 `8 → 11`, A-Wing `6 → 16`.

## DuelSim results (2026-11-28)
- Script: scratch wrapper on `Tools/SquadronRebalance/DuelSim.py` (live assets untouched; DuelSim's own `PRICES` table is stale: X-Wing 750, A-Wing 1050).
- Live, equal-credit group fights (3000 credits): Vulture wins 100% vs every line fighter; 1 X-Wing loses 100% to 2 TIE Fighters.
- Formula proposal (table above): **fails**. TIE Fighter wins 91–100% vs all line fighters; X-Wing loses all. Square-law `M` does not predict DuelSim.
- Anchor tuning (hull + shields scaled until 50% vs TIE Fighter / TIE Interceptor in exact equal-credit groups):

| Squadron | Hull / Shields (tuned) | Scale vs formula |
|---|---|---|
| X-Wing | 425 / 142 | 1.17 |
| ARC-170 | 298 / 26 | 1.13 |
| V-19 | 249 / 22 | 1.20 |
| Vulture | 112 (→ 108 off breakpoint) | 1.17 |
| TIE Brute | 169 (→ 180) | 1.06 |
| TIE Avenger | 191 / 24 | 1.00 |
| TIE Defender | 1141 / 476 | 1.19 |
| A-Wing | 401 / 133 | 1.58 |
| V-Wing | 213 / 18 | 1.30 |
| Belbullab-22 | floor 0.40 still wins | bolt 60 too high |

- Cross check of tuned values: **not transitive**. V-19 beats 5/6 line fighters, ARC-170 loses 5/6, Belbullab (bolt 49.5, hull 54) beats every interceptor. Group fights are near 0% / 100%: one hit more or less flips them.
- 38 thin breakpoints remain (e.g. X-Wing → ARC-170 4 hits with 0.7% hull left; TIE Int → V-Wing exact kill).
- Conclusion: per-shot damage breakpoints decide fights, so one-anchor tuning cannot balance the roster. Next: fewer bolt tiers (Rebel 91, standard 56, CIS 31.5, interceptors) with hulls set by designed hits-to-kill, then an all-pairs tuner.

## Tuned stats (PairTuner, 2026-11-28) — replaces the fighter/interceptor table above
- Tool: `Tools/SquadronRebalance/PairTuner.py` + `PairTunerConfig.json` (read-only; see `Tools/SquadronRebalance/README.md`).
- Balance check = **fair price** from tie counts vs every other unit (10 enemy squadrons vs N, interpolated; least squares on log value). Win-share tables mislead: a ~5% value edge wins ~100% of equal-credit group fights.
- Hull alone is a weak lever (only hits-to-kill thresholds matter); tuning moved hull + bolt, then breakpoints were cleared by hand.

| Squadron | Craft | Price | Fair price | Bolt vs fighter | Hull | Shields | Worst pair residual |
|---|---:|---:|---:|---:|---:|---:|---:|
| X-Wing | 5 | 500 | 486 | 91.1 | 401 | 134 | 12% |
| ARC-170 | 8 | 450 | 438 | 56.3 | 261 | 23 | 6% |
| V-19 | 8 | 400 | 389 | 56.3 | 215 | 19 | 6% |
| TIE Fighter (anchor) | 10 | 350 | 350 | 56.3 | 122 | 0 | 8% |
| TIE Brute | 10 | 400 | 412 | 69.9 | 135 | 0 | 8% |
| TIE Avenger | 10 | 500 | 496 | 56.3 | 204 | 26 | 7% |
| Vulture | 13 | 300 | 298 | 31.5 | 100 | 0 | 12% |
| A-Wing | 4 | 650 | 636 | 192 | 412 | 136 | 7% |
| V-Wing | 6 | 550 | 535 | 140 | 181 | 15 | 2% |
| TIE Interceptor (anchor) | 8 | 450 | 450 | 115.5 | 82 | 0 | 7% |
| Belbullab-22 | 11 | 350 → **325** | 325 | 38.6 | 34 | 0 | 6% |

- All fair prices within 3% of the set price (model noise); Belbullab set to its fair price.
- Counters left (residual = how far one pair is from the fair-price line): X-Wing and Vulture ±12% (X-Wing bolt overkills 100-hull Vultures in 2 hits → swarm edge vs Rebels, intended).
- Thin breakpoints left: 2, both V-Wing at +10% attacker damage (X-Wing 3 hits, Vulture 7 hits). Clearing needs V-Wing EHP +20%; accepted.
- Identity holds: Rebel highest hull+shields and bolt; Empire no shields, low hull, Brute 69.9 bolt; CIS most craft, lowest bolt and hull; ARC-170 more hull than V-19.
- Not tuned in DuelSim: bombers (anti-capital via `WarheadDamageMultiplier` table above), heroes, TIE Defender, deployment.
- Weapon bolt changes to apply: TIE Fighter `47.3 → 56.3` (Vader escorts too), TIE Brute `56.3 → 69.9`, TIE Avenger `57.4 → 56.3`, A-Wing `245.3 → 192`, V-Wing `164.3 → 140`, TIE Interceptor `108 → 115.5`, Belbullab `49.5 → 38.6`.

## Applied (2026-11-28)
- Script: `Tools/SquadronRebalance/ApplyIdentityRebalance.cs` (`unity command script run --file … --entry ApplyIdentityRebalance.Apply`); absolute values, safe to re-run.
- Squadron data: tuned hull/shields (table above, A-Wing `390 / 129`), TIE Defender `1140 / 476`, Vader escorts `122 / 0`, Luke wingmen `424 / 168`, TIE Fighter speed `86 / 98`.
- Bomber `WarheadDamageMultiplier`: Y-Wing Bomber `0.9`, Y-Wing `1.08`, NTB-630 `1.16`, TIE Punisher `0.88`, Droid `1.04`, Hyena `1.333 → 1.2397`.
- `WeaponsData` `damageMultiplier`: 131 / 165 TIE `2.1 → 2.5022`, 132 Brute `0.8741 → 1.0862`, 133 Avenger `2.55 → 2.5022`, 141 A-Wing `10.9 → 8.2667` (bolt 186), 140 V-Wing `7.3 → 6.2222`, 139 TIE Int `4.8 → 5.1333`, 122 Belbullab `0.7333 → 0.5719`. Each type is used by one squadron only.
- Prices (build = price / 40 s): A-Wing `750` 19 s, X-Wing `500` 13, Y-Wing Bomber `600` 15, ARC-170 `450` 11, Y-Wing `550` 14, NTB-630 `500` 13, V-19 `400` 10, V-Wing `625` 16, Belbullab `350` 9, Droid `400` 10, Vulture `300` 8, Hyena `475` 12, TIE Fighter `350` 9, TIE Bomber `450` 11, Avenger `500` 13, TIE Int `525` 13, Brute `400` 10, Punisher `550` 14, Defender `1000` 25.
- Interceptor group prices ×1.15 vs the tuner anchor to keep `WeaponTaxonomyTests` rules (interceptor costs more than its faction's fighters; fighter tougher than its interceptor) → A-Wing retuned `390 / 129`, bolt `186` (fair ≈ 737).
- Heroes: Obi-Wan / Mace / Anakin `1600`; Jango / Ventress / Tann `1700`.
- Station bays: all factions `3 / 9`.
- Carrier hangars (D3, user 2026-11-28 "equalize per ship size"; entry `ApplyIdentityRebalance.ApplyCarriers`): ship cap `HangarMaxActive` + reserve by size — Light ≤ 5 cap `1` / reserve `6`, Medium ≤ 10 `2 / 12`, Heavy ≤ 20 `3 / 18`, Super `4 / 24`; per-bay `maxActive` = ceil(cap / bays), reserve spread evenly. Ships with cap `0` untouched (2026-11-19 decision). 34 carriers changed. Simultaneous launches: Rebel `27 → 29`, Empire `24 → 20`, Republic `11 → 14`, CIS `9 → 15` (Rebel highest only by carrier count).
- New test `CarrierDeploymentTests` (Ships): same size class → same launch + reserve across factions; bigger class never fewer. `QuasarFireHangarTests` now asserts bay types + launches (no pinned counts). `BattleSaveServiceTests.Validator_MigratesVersion4CarrierStock…` expectation clamps at 0 like `HangarStockMigration`.
- Carrier verification: reserialize + `SaveAssets`, 0 console errors. `Ships` 493/493, `Squadrons` 236/236, `EnemyAi` 846/846, `GameFlow` 228/228, `Balance` 74/74.
- Not DuelSim-verified: bombers, heroes, TIE Defender, carrier counts (design rule, not simulated).
- Verification: Unity refresh + explicit-path reserialize + `SaveAssets`; no import/serialization errors. Tests: `Squadrons` 236/236, `Combat` 366/366, `Balance` 74/74, `Economy` 146/146, `Ships` 491/491, `GameFlow` 228/228, `EnemyAi` 846/846 (before the carrier step).
- Gotcha: `Resources.UnloadAsset` on dirty assets left fake-null references in loaded catalogs (`Object at index 0 is null` in 46 tests) → fixed by `EditorUtility.RequestScriptReload()`.

## Battle check 2026-11-28 19:13 (Empire P0/P2 vs Rebellion P1/P3, ~17 min, after both apply steps)
- Source: `BattleTelemetry/Loading_20261128_191339_{squadrons,ai,ai_orders}.csv`. Ignore `start` rows at 620.70 (pool prewarm, 36 per player).
- Avg squadrons alive: Rebel `40.8`, Empire `21.4` (peak Rebel 64 vs Empire 27 at ~1357 s).
- Not from spawning: hangar launches Empire `266` vs Rebel `257`; purchased squadrons only 5–15 per player (~4%) → the battle is hangar-driven, price parity barely applies.
- From survival: median life Rebel `96 s` vs Empire `37 s`. X-Wing `120` vs TIE Fighter `63`; A-Wing `60` vs TIE Interceptor `12`; Y-Wing Bomber `56` vs TIE Bomber `19`.
- TIE Interceptor: 34 / 44 deaths in dogfights — X-Wing bolt `91.1` one-shots hull `82`. Cross-role pairs (interceptor vs fighter) were never tuned.
- TIE Bomber: 48 / 66 deaths attacking ships — hull `300`, no shields vs Y-Wing `540 / 40`.
- Free hangar squadrons carry their price value: X-Wing `500` vs TIE `350`, A-Wing `750` vs TIE Int `525`, Y-Wing Bomber `600` vs TIE Bomber `450` → equal launch slots give Rebels ~40% more squadron value per slot.
- Rebels also fielded more ships (`163` vs `117`) and more launching carriers (`89` vs `67`; Nebulon-B 36 built).
- Fix (user 2026-11-28 "value-based hangars + TIE fixes"): bay reserve = ship budget / bays / squadron price (min 1, round half up); budgets Light `2700`, Medium `5400`, Heavy `8100`, Super `10800`, station `4050` (X-Wing 8, ARC 9, TIE 12, Vulture 14). Launch caps unchanged. TIE Interceptor hull `82 → 122` (survives one X-Wing hit up to +34% damage), price `525 → 550` (fair-price +5%). TIE Fighter + Vader escorts `122 → 123` (fighter tougher than interceptor; 123 is thin-free). TIE Bomber unchanged: DuelSim wipe time per 100 credits `1.37 s` vs Y-Wing Bomber `0.98 s`.
- `CarrierDeploymentTests` now: same size → same launches + same reserve credit value (± half a squadron per bay); bigger never less; cheaper bay ≥ pricier bay on one ship.

## Battle check 2026-11-28 20:02 (Rebellion P0/P2 vs Empire P1/P3, 19 min; TIE Fighter still 122)
- Avg alive Empire `36.8` vs Rebel `36.7`; no Empire bay ran empty. Hangar launches Empire `345` vs Rebel `183`; purchases 10–12.
- Median life: TIE Interceptor `12 → 68 s`, TIE Bomber `19 → 74 s`, TIE Fighter `63 → 100 s`; X-Wing `249 s`.
- Watch: Empire fielded more ships (`161` vs `107`); X-Wing lives ~2.5× a TIE vs 1.43× price → re-check with equal fleets. Interdictor (1 bay) launched 44 (cap 2, reserve 15).

## Ship guns vs squadrons (user 2026-11-28)
- `DamageMatrixData` Laser (0) and PointDefense (1) vs strikecraft restored to pre-`4c248f0b2` values: damage fighter `2`, bomber `1.75`, interceptor `2.5`, hero `0.5`; `squadronShieldMultiplier` Laser `2`, PD `4`. Accuracy unchanged.
- Hulls stayed doubled (`4c248f0b2`) + rebalance → one mount kills a squadron ~2× faster than during the cut, still 2–8× slower than before 27 Nov (X-Wing vs one Laser `132 → 531 → 265 s`; TIE Fighter `40 → 195 → 98 s`; Vulture `24 → 206 → 103 s`). User: keep as now.
- Tests on this step not run (user stopped them for the commit).

## Decisions
- [x] D1: parity model approved (user, 2026-11-28): equal deployment counts; strength per credit equal per role.
- [x] D2: stat tables applied ("Apply all", 2026-11-28).
- [x] D3: equalize per ship size, strict, using ship cap (2026-11-28); no dedicated-carrier bonus.
- [x] D4: hero prices only; the 3 CIS heroes keep shared stats.
- [x] D5: `Delta7` stays out of rosters.

## TODO
- [x] Decisions D1–D5.
- [x] Run DuelSim on proposed values; retune breakpoints (PairTuner, 2026-11-28).
- [x] Apply squadron data, faction prices/build times, weapon bolts, warhead multipliers (2026-11-28).
- [x] Station bays `3 / 9` (2026-11-28).
- [x] D3: carrier hangars equalized per ship size (2026-11-28).
- [x] D2/D4/D5 by "Apply all" (2026-11-28): stat tables applied; hero prices only (CIS heroes keep shared stats); Delta-7 stays out of rosters.
- [x] Faction descriptions: squadron `description` fields are empty; nothing to update.
- [x] Tests reviewed and run (see Applied): `WeaponTaxonomyTests`, `DarthVaderSquadronTests`, `LukeRedSquadronTests`, `HangarModelTests` unchanged; `QuasarFireHangarTests`, `BattleSaveServiceTests` updated; `CarrierDeploymentTests` added.
- [ ] User battle check → [[TODOs/User_Acceptance_Queue]].

## Files
- `Assets/Settings/Data/Squadron/*SquadronData.asset`
- `Assets/Settings/Data/Factions/*/*Faction.asset` (price, build time)
- `Assets/Settings/Data/Models/Weapon/WeaponsData.asset`
- `Assets/Settings/Data/Models/SpaceStation/SpaceStationData.asset`
- Ship data assets (`hangarBays`)
- `Tools/SquadronRebalance/DuelSim.py`
