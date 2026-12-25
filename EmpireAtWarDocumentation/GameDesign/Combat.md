---
type: design-reference
system:
  - combat
  - weapons
  - health
design_state: implemented
verified: 2026-11-19
verification: Reviewed affected source and regression fixtures. Unity 6000.4.7f1
  compiled with zero errors. Test execution and battle acceptance pending.
---
# Combat

## Goal

- Current weapon, targeting, damage, shield and hardpoint rules.
- Related: [[GameDesign/Units_And_Factions]], [[GameDesign/Abilities_And_Superweapons]], [[GameDesign/Commands_And_Controls]], [[GameDesign/Visibility]].

## Rules

- Weapon identity, weapon family, damage type and target class are separate concepts. Resolve IDs through current enums/catalogs; old import names are not current damage formulas.
- Each installed mount uses its own weapon profile and firing arc. Mount count alone does not establish DPS, coverage, time to kill or matchup outcome.
- Unit movement/radar data does not supply a universal gun range. `WeaponComponent.Initialize` sets each mount's reach from `profile.Range × VisionMultiplier`.
- `DamageMatrixData` owns class damage/accuracy, shield multipliers and shield-piercing flags. Weapon caliber and current modifiers add separate multipliers.

## Implementation

### Weapon taxonomy

- `WeaponDefinition` selects family, caliber, range class, mount and variant multipliers; `WeaponProfileFactory.Create` builds the runtime profile.
- Single-shot damage = family damage × caliber damage × range-class damage × barrel count × definition damage multiplier.
- Range = family range × caliber range × range-class range × definition range multiplier.
- Reload = family reload × range-class reload × definition reload multiplier.
- Every weapon fires the family's `ShotsPerSalvo` at `ShotInterval`; burst fire patterns were removed 2026-10-25.
- Mount enum value supplies barrel count. A multi-barrel mount multiplies damage per shot; it does not automatically multiply the salvo's shot count.
- Squadron-platform weapons have zero turret turn rate because flight provides aiming.

### Firing cycle and comparison

- Reload starts at salvo start. `CycleSeconds = max(reload, (shotsPerSalvo − 1) × shotInterval)`.
- Raw profile DPS = `damage × shotsPerSalvo / CycleSeconds`; this excludes accuracy, armor/shields, arcs, travel, movement, interception and ability effects.
- Effective DPS for engagement-range selection includes class accuracy, accuracy bias, range-class accuracy, class damage and damage bias.
- Engagement distance is the longest reach covering at least `60%` of effective DPS against the target class. No effective damage → use the longest weapon reach.
- This engagement heuristic uses the hull/class matrix; it is not a full shield-aware combat simulator.

### Artillery standoff

- Explicit Attack, including formation Attack: Victory I, Republic Victory, MC30c, Recalcitrant and Peleset use the longest surviving launcher reach. Profundity, AttackMove, Guard and Hunt retain ordinary engagement.
- Approach to 90% of effective launcher reach from outside range. Stop and fire at the first ordinary or artillery reach, including at close range. Hull clearance can raise the approach radius.
- The longest surviving missile or torpedo determines distance, capped at the longest surviving main-battery reach (2026-11-16). Shorter launchers and secondary guns may be out of range. All usable launchers gone → ordinary pursuit; all main batteries gone → launcher reach only.
- The cap keeps the approach goal within main-battery reach. In-range holds keep the attack target in the ship's forward half-plane.

### Stop and leave distance

- Measured from the ship's center to the target's nearest standing hardpoint, as a share of engagement range.
- Ship target: hold from `1.0×`, close in again beyond `1.1×` (`HELD_REACH_FACTOR`; the target can drift back).
- Structure (`IStructureKindFacade`: station, platform, mining facility): a flying ship stops at `0.8×`, closes in again beyond `1.0×`. Artillery launcher ring: `0.9×` / `1.0×`. Attack, AttackMove, Guard and Hunt share it (`ShipEngagement.IsCloseEnough`, `CanHoldOn`, `CanEngage(isHolding)`).
- A ship whose leg ends between `0.8×` and `1.0×` (crowded ring) holds there; it does not keep retrying.
- Why (2026-12-23): at `1.0×` most guns sit behind the ship's center and fall short; when the near hardpoints die, the `1.1×` margin kept ships holding with no gun in reach.
- Simulated on Golan III + Empress, all ships, no avoidance or turning: average firepower in reach over the fight 35% → 85%; ships stuck with nothing in reach 35% → 0%.
- Avoid: applying the `1.1×` margin to anything that cannot move.
- Guard: `ShipPursuitTests` (`Attack_StructureAtTheEdgeOfReach…`, `Attack_HeldShipClosesInOnce…`, `AttackMove_StoppedShipClosesOnAStructure…`).

### Attack target destroyed

- Direct Attack can replace a destroyed target with a contact already inside this ship’s weapon reach. The ship holds position and drops that automatic target if it leaves reach.
- With no replacement, the ship holds. Explicit Attack can pursue. AttackMove continues to its ordered destination.

### Capital siege and hull facing

- `Dreadnought` mounted weapons deal ×5 damage, `BattleCruiser` ×4 and `Capital` ×3 against the main station, second station and every defense platform (`SiegeDamage.GetMultiplier`). `HeavyCruiser` and smaller classes deal ×1.0. Mining facilities, other targets and direct-damage abilities retain their existing damage rules.
- Apply the factor before the shield/hull calculation and the damage tick split. Caliber, research, mitigation, shield piercing and hardpoint overflow still apply.
- Stationary attacking ships favor the smallest sampled turn with the most usable main-battery mounts, using live mount and hardpoint positions. Eligible headings keep the attack target ahead. When no main battery has a solution, score surviving secondaries, then point the bow at the target if no mount can fire. Navigation controls heading during travel.
- Main batteries keep the target within 15° of the bow; secondaries only within 90°. A hull with no `mainBattery` mount (or whose flagged guns are outranged by its unflagged ones) turns up to 90° side-on at the edge of range → flag every heavy-caliber mount that can fire forward, long-range missile launchers included. Leave side-only mounts unflagged: a ship left with only those must still turn to use them. Flagged 2026-12-22: Nebula 18, Mediator 20, Endurance 12, Bothan Assault Cruiser 4 (2 forward heavies + 2 ion cannons; its other 2 heavies are side-only). Cost: Endurance fires ~30% less at 900+ units, Bothan ~5% less. Flagged 2026-12-23: Munificent 4 (2 forward heavy turbolasers + 2 heavy ions); simulated firepower −25–30% inside 850 units, −6% beyond, because its broadside guns only open 20° off the bow. Titan +4 siege ions (16), Tector +4 heavy dual ions (12): their flagged turbolasers (877 units) were outranged by unflagged ions (975); Keldabe every heavy but the stern mass driver (7; 11 after the same-day rebuild added 4 dual turbolasers, firepower measured before it). Simulated firepower at 400–850 / 850–1,100 units: Titan −12% / −23%, Tector 0% / −9%, Keldabe +2% / −21%. The Nebula broke again after the reach rule that covered it (`6a1fcecf4`) was removed by `2b25d7747`. Guard: `ForwardMainBatteryTests.SavedShipKeepsItsBowOnATargetOutToItsLongestGunRange`.
- Every gun on a `Corvette`-class ship has a full-circle yaw arc, −180..180 (user 2026-12-23). Hull occlusion is ignored. New corvettes follow it. Guard: `CorvetteLoadoutTests`.
- Contact-limited `BattleCruiser` and `Dreadnought` ships approach eligible structures to navigation hull contact plus 1 unit. The station uses its live hull envelope and the hold gate adds a further 1-unit tolerance.

### Target selection

- Candidate targets must be eligible and alive; strikecraft-only profiles reject non-strikecraft.
- Preferred target category is considered first; other eligible targets are considered when the preferred category cannot be reached.
- Range uses planar X/Z distance, so height tiers alone do not move ships outside weapon reach.
- A mount must fit its local yaw arc; a turnable mount aligns before starting its salvo. Destroyed mounts do not start new salvos.
- Hit roll compares a random value against matrix accuracy × profile accuracy multiplier × caliber accuracy bias × current accuracy modifier.
- Successful shots schedule their impact; continuous damage is divided across damage ticks. Interceptable projectiles can be removed before impact.

### Hull, shields and hardpoints

- Incoming damage first receives the target's `DamageTakenMultiplier`.
- Live shields absorb non-piercing damage with the damage type's shield multiplier. Shield damage does not also apply the hull/class multiplier.
- A shield-breaking hit clamps shields to zero; excess damage from that hit does not spill into hull.
- Shield-piercing damage, absent shields or lost shield generators → hull/class damage path.
- No installed hardpoints → direct hull damage. With hardpoints → selected hardpoint damage, plus hull damage × that hardpoint's `HullDamageMultiplier`.
- A destroyed hardpoint still carries its configured contribution to hull damage on later hits; destroying every hardpoint is not a separate replacement for reducing hull to zero.
- Destroying the last shield-generator hardpoint sets shields to zero and prevents regeneration.
- Hull reaching zero destroys the entity. Weapon fire, subsystem loss and death behavior depend on the installed components.

### Regeneration and squadron health

- Ship regeneration adds `ShieldRegenerateValue × ShieldRegenMultiplier` each configured regeneration interval, up to maximum shields.
- `ShieldRegenerateDelay` is the timer interval in this implementation; taking damage does not reset it in `HealthComponent.ApplyDamage`.
- Squadron health is per member, including separate member shields; losing the final member destroys the squadron.
- Squadron laser/fighter-laser damage against shields also uses `LaserShieldDamageMultiplier`.
- Squadron shield-breaking hits carry the unabsorbed raw damage into the hull/class damage path. Hull repair, where configured, affects surviving damaged members and does not resurrect destroyed members.

### Squadron roles and hero strikecraft (2026-11-10)

- Roles (2026-11-21): `FighterLaser` and `InterceptorLaser` rows are equal vs Fighter/Bomber/Interceptor; interceptors win through bigger bolts and kill fighters and bombers faster. Fighters are cheaper, slower, tougher.
- Standard fighter/interceptor pairs: interceptor bolt > fighter bolt; fighter hull + shields > interceptor; fighter speed < interceptor; interceptor price > fighter price (`WeaponTaxonomyTests`). Elite Avenger durability, speed, DPS and price follow its own ladder.
- Empire squadrons: fastest per role, strong weapons, no shields and low hull (TIE Avenger, Punisher, Defender, Darth Vader exempt).
- Survivability vs lasers/PD: Fighter toughest; Interceptor hard to hit but fragile; Bomber easiest to kill.
- Interceptor class (`ShipClass.Interceptor`) → `TIEInterceptor`, `TIEAvenger`, `AWing`, `VWing`. Each uses a unit-scoped weapon definition in the `InterceptorLaser` family (`24`). TIE Avenger also carries its existing fighter missile.
- `Belbullab22` uses `ShipClass.Fighter` and its own `FighterLaser` profile (`BelbullabTripleLaser`). CIS carrier lineups retain it pending [[TODOs/Features/Squadron_Roster_Expansion]].
- The 29 carriers audited in the original rebalance cover Fighter, Bomber and Interceptor; later roster coverage remains under review. Automatic launch selection rotates across eligible bays. Each launch spends one unit of battle stock, including the initial launch.
- Exact carrier counts and regular squadron values → [[Review/Bugs/Carrier_and_Squadron_Rebalance]].
- Hero class `ShipClass.HeroStrikecraft = 9`: `BobaFettSlaveI`, `JangoFettSlaveI`, `HanSoloMillenniumFalcon`; their unit weapons (`123`, `125`, `126`) use family `HeroLaser = 25`.
- Rule: every non-HeroLaser row's hero effectiveness (damage × accuracy) ≤ `0.5×` its fighter value. Only `HeroLaser` hits heroes normally.
- Hero shields still take full shield multipliers; resistance comes from accuracy (shields) and accuracy × damage (hull).
- `IsStrikecraft()` includes `HeroStrikecraft`. New `ShipClassValues` columns default to `0` — fill every matrix row and caliber bias when adding one.
- Gap: hero capital ships fire ordinary ship weapons, so they get no bonus against hero strikecraft.

## Important Values

| Saved rule | Value / effect |
|---|---|
| Laser family baseline | `6` damage, `3` shots, `0.1 s` spacing, `1.5 s` reload, `300` range before caliber/range/variant multipliers |
| Turbolaser family baseline | `16` damage, `3` shots, `0.2 s` spacing, `4 s` reload, `450` range before multipliers |
| Laser damage matrix | Hull / accuracy: Fighter `2.5×` / `0.7`, Bomber `2.1875×` / `0.9`, Interceptor `3.125×` / `0.55`, Hero `0.5×` / `0.4`. Capital hull `0.25×`. Shield damage: ship `0.5×`, squadron `1×` before per-unit modifiers. |
| PointDefense matrix | Hull / accuracy: Fighter `4×` / `0.75`, Bomber `3.5×` / `0.95`, Interceptor `5×` / `0.65`, Hero `0.5×` / `0.45`. Shield damage: ship `0.25×`, squadron `1×`. |
| FighterLaser damage matrix | Fighter `1.5×`/`0.8`; Bomber `1.5×`/`0.85`; Interceptor `1.5×`/`0.75`; Hero `0.3×`/`0.4`; Capital `0.03×`; shields `0.5×` |
| InterceptorLaser matrix (`14`) | Fighter `1.5×`/`0.8`; Bomber `1.5×`/`0.85`; Interceptor `1.5×`/`0.75`; Hero `0.3×`/`0.4`; Corvette `0.048×`; Capital `0.0095×`; ship shields `0.5 × 0.19` (large-ship values ÷2.1 to offset bigger bolts) |
| HeroLaser matrix (`15`) | Fighter/Bomber `2×`/`0.95`; Interceptor `2×`/`0.9`; Hero `1×`/`0.8`; Corvette `0.4×`; Frigate `0.25×`; Capital `0.1×`; ship shields `0.5 × 0.6` |
| Faction damage scale | `DamageMatrixData.factionDamageScales`; applied per hit in `WeaponComponent.ApplyDamage` by the unit's own faction. Rebellion Ion `0.6×` (2026-11-24). AI strength rating applies it to ships and squadrons (`UnitCombatProfileCatalog` → listing faction); stations and satellites are still rated unscaled |
| Ion damage matrix | Shields `1.65×` (2026-11-24: halved from `3.3×`, ion ships out-broke Empire shields; 2026-11-22: was `3×`, briefly `4.2×`); ordinary ship/structure hull `0.25×` (was `0.1×`); strikecraft hull `0×`; non-piercing |
| ProtonTorpedo matrix | Shield-piercing; `HeavyCruiser` `1.1875×`, `Capital` `1.25×`, `BattleCruiser` `1.5×`, `Dreadnought` `1.75×` |
| Warship class ladder | `Corvette → Frigate → Cruiser → HeavyCruiser → Capital → BattleCruiser → Dreadnought`; `HeavyCruiser` matrix interpolates `Cruiser`–`Capital`, `BattleCruiser` keeps prior `HeavyCapital`, `Dreadnought` steps beyond (`Laser` `0.15×`, `Turbolaser` `0.7×`, `HeroLaser` `0.05×`) |
| Weapon caliber biases | `Light` dmg `1/1/0.95/0.925/0.9/0.85/0.8` (acc `1`); `Medium` dmg `0.85/1/.../1` (acc `0.85/1/.../1`); `Heavy` dmg `0.6/0.95/1.1/1.175/1.25/1.35/1.45` (acc `0.55/0.85/0.95/0.975/1/1/1`) |
| Hardpoint class minimums | `Corvette` `100`, `Frigate` `150`, `Cruiser` `200`, `HeavyCruiser` `225`, `Capital` `250`, `BattleCruiser` `300`, `Dreadnought` `350` |
| Shield regen tiers (per tick) | `Shared`/`Wavecrest` (`Frigate` `30` on Wavecrest) `5/25/90/117/216/400/1111`; `Empire` `4.75/23.75/85.5/111/205/380/600`; `Rebellion` `5.5/27.5/99/129/238/440/1222` |

- Matrix rows describe one stage of the calculation, not final damage after weapon caliber, research and abilities.
- Example: CR90's saved loadout is eight `Light Laser Cannon` mounts. Its current base durability and purchase cost are in [[GameDesign/Units_And_Factions]].

## Edge Cases

- Siege range, projectile-flight gating, wasted shots and interpretation of directional DPS → [[Rules/WEAPON_EFFECTIVE_DPS_LIMITATIONS]] (2026-11-14 audit snapshot).
- Capital siege and forward battery implementation → [[Done/Features/Capital_Siege_And_Forward_Batteries_Plan]].

- A visible turret mesh is not proof of an installed firing mount. Check the gameplay prefab and effective nested overrides.
- `ShipData.Range` is radar; historical notes describing it as weapon range predate the per-weapon system.
- Point-defense target restrictions and missile interception are separate mechanisms; inspect `StrikecraftOnly`, `Interceptable` and installed interceptor components.
- General weapon profiles are derived; ability/superweapon settings also contain serialized profiles with their own values. Do not apply the family factory formula to every stored profile.
- Verified from current source and saved rule assets on `2026-11-17`; runtime behavior and balance were not playtested in this documentation pass.

## Files

- `Assets/Settings/Data/Models/Weapon/WeaponsData.asset` — family/caliber/range rules and weapon definitions.
- `Assets/Settings/Data/Models/Weapon/DamageMatrixData.asset` — class accuracy/damage and shield rules.
- `Assets/Scripts/Battle/Combat/Data/WeaponProfileFactory.cs` — `Create`; `Assets/Scripts/Battle/Combat/Data/WeaponProfile.cs` — `CycleSeconds`, `DamagePerSecond`.
- Damage type, weapon and family ids → `key` on each row of `DamageMatrixData.asset` and `WeaponsData.asset` (`Assets/Settings/Data/Models/Weapon/`); `Assets/Scripts/Battle/Entities/Shared/ShipClass.cs` — ship class ids.
- `Assets/Scripts/Battle/Combat/WeaponComponent.cs` — `Initialize`, `RollHit`, `ApplyDamage`; `Assets/Scripts/Battle/Combat/WeaponModel.cs` — `RollHit`.
- `Assets/Scripts/Battle/Combat/WeaponEngagementRange.cs` — `Calculate`, `EffectiveDamagePerSecond`.
- `Assets/Scripts/Battle/Combat/WeaponTargetSelectionJob.cs` — preferred targets, range and arcs; `Assets/Scripts/Battle/Combat/WeaponTargetSelector.cs` — planar aim checks.
- `Assets/Scripts/Battle/Health/HealthModel.cs` — `ApplyDamage`, `AbsorbsDamage`, `DamageHardPoint`, `DamageHull`.
- `Assets/Scripts/Battle/Health/HealthComponent.cs` — `Tick`, `ApplyDamage`; `Assets/Scripts/Battle/Entities/Squadrons/Health/SquadronHealthModel.cs` — `ApplyDamage`, `RepairHull`.

### Carrier balance verification

- Hangar `maxActive` is potential capacity, not live air strength. Compare launch throughput, recent-launch limits, full-squad survival, finite stock, stations and direct purchases together.
- `HangarModel.SquadronLost` frees an active slot without resetting launch cooldown. Per-bay recent launches expire after 5 s; normal launch intervals and active/stock limits still apply.
- CIS carrier interval → 1 s, initial delay 4 s. Station active/stock → CIS 5/20, Empire 4/12, Republic 3/9, Rebellion 2/4; station initial delay/interval 1/3 s.
- Shared battle launch ceiling remains 10/s. Existing station saves preserve saved stock/cooldown; fresh matches use the new stock.
- 2026-11-12 balance rejection and recorded combat evidence → [[Review/Bugs/Carrier_and_Squadron_Rebalance - Research]].


### Squadron member-count rework · 2026-11-14

- Runtime members come from prefab health/flight fighter lists; MemberCount and weaponLoadout are baked metadata. Resize complete craft subtrees, preserve additionalGuns/death bindings and torpedo fighter indices, then rebake.
- Current regular sizes F/I/B: Rebel5/4/3, Republic8/6/4, Empire10/8/6, CIS13/11/10. Exact stats and34 carrier caps/total-launch stock → [[Review/Bugs/Carrier_and_Squadron_Rebalance]]. Heroes remain one craft.
- Base regular HullRepairPerSecond=0; shield regeneration is per craft. Serialize HP/s×ShieldRegenerateDelay as the tick amount; reduced squadron shields/recovery are intentional.
- All34 carrier initial/interval targets4/1 s; global10 launches/s and5 s per-bay recent window retained. Stations preserve existing quantities/timing; separate economic balance is still open.
- PendingLaunchCount=sum(min(remaining stock, max(0, active cap−live count))) across enabled operational bays. AI purchase room counts live carrier wings + pending slots, and theoretical wings only for undeployed carriers. Orphan wings after carrier death remain an association limitation.
- Weapon157 is Rebel BTL-A4's unit-scoped proton torpedo; shared72 is unchanged. Never retune a shared definition to achieve one squadron's budget.
- Member-array save/replica contracts require the exact live prefab count. Use fresh matches after count changes; no legacy health migration implemented.
- Verification: Unity compilation/live profiles and saved binding/loadout inspection21/21;17 regular budgets within0.0000191 total DPS. Tests and gameplay acceptance not run; Tools/SquadronRebalance/LiveInspection.json records the asset check.
