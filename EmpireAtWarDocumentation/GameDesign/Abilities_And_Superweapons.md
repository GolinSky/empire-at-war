---
type: design-reference
system:
  - abilities
  - superweapons
design_state: implemented
verified: 2026-10-30
verification: source-and-assets
---
# Abilities and Superweapons

## Goal

- Current activation, targeting, timing and special-weapon rules.
- Related: [[GameDesign/Units_And_Factions]], [[GameDesign/Combat]], [[GameDesign/Production_And_Research]], [[GameDesign/Modes_And_Victory]], [[GameDesign/Save_And_Load]].

## Rules

- Ships and squadrons list assigned `ShipAbilityId` values; `ShipAbilityCatalog` supplies shared definitions, settings, active duration, recovery, targeting and AI-use category.
- Identical display names can have different IDs/settings. Resolve the unit's assigned ID before describing an ability.
- Lifecycle: `Ready → Active → Recovering → Ready`. Recovery begins when the active effect stops, including cancellation.
- A duration of `20 s` and recovery of `50 s` means up to `70 s` between activations when the effect runs to completion.
- Toggle effects remain active until stopped; ordinary timed effects expire. Phased effects can finish according to their own execution state.

## Implementation

### Activation and cancellation

- Activation requires a living caster, no ion disable, an assigned ready slot and any ability-specific requirements.
- While cloaked, the service rejects activation of abilities other than Cloak.
- Tractor Beam additionally requires a surviving tractor-beam hardpoint; Dauntless Sensor Jamming requires a surviving sensor array; Fighter Coordination requires a surviving command array.
- Pressing an ability with cancellable active instances cancels those selected instances and targeting; the same press does not also start ready instances.
- Non-targeted abilities attempt activation for each selected caster. Targeted abilities enter pending enemy-target selection.
- Target must be alive, hostile by player-team relations and not cloaked. Ability-specific checks may restrict target classes/capabilities.
- Immediate activation requires planar distance within the definition's range. An eligible out-of-range caster with a cast-order facade receives a move-and-cast order.
- Caster death ends ordinary running effects. Phased abilities may explicitly survive caster death.
- Ion disable stops ordinary active effects; phased implementations own their additional termination rules.

### Automatic player ship powers

- Standard shield/weapon automation applies to local human ships. Eligibility is data: `ShipAbilityDefinition.autoPower` (`AutoPowerRole` None/Shields/Weapons) in `ShipAbilityCatalog`. Current: Shields `3`; Weapons `5, 10, 12, 20, 23, 24, 31, 32, 33, 38` (Boost Weapon, Main Batteries `24` incl. Allegiance/ISD II, laser beams `10`/`33`). Squadrons with Seismic Charge use its separate member-count rule. New abilities default to `None`.
- 2026-11-07 extension (ships only): every catalog ability has a role. Target `1,6,7,8,9,16,22,25`; Engage `19,35,36,42,50,51,52`; Defensive `2,39`; Cloak `11`; Travel `4,14,21,30,37,40`. `18` Lock S-Foils (squadron toggle) and `54` Seismic Charge stay `None`.
- Role conditions (`AutoPowerSituation.Wants`): Cloak → heavy shield loss + hull <`35%` + visible hostile in radar (a ship built without shields, e.g. Vengeance: any hull loss in the 3 s window in place of the shield burst, 2026-12-23); Defensive → heavy loss + shields <`60%` + hostile; Target → acceptable hostile in ability range; Engage → meaningful engaged force (heavy loss does not block); Travel → Move/WaypointMove/Retreat order and no visible hostile in radar.
- Selection: first wanted role in `Cloak → Defensive → Shields/Weapons → Target → Engage → Travel` with a ready slot. A recovering Shields/Weapons power never swaps to the other power, but lower non-power roles may still fire.
- Automatic targets come from one service, `AbilityTargetCoordinator`, for the player and every AI (2026-11-30).
  - Player's choice first: open target pick or a cast approach (`UseAbility`) → no automatic targeted start on that ship.
  - Attack target valid and in range → used by every ability.
  - Attack target valid, out of range → laser beams (Superlaser, Laser Beam, Proton Beam, Composite Beam), Assault and Concentrate Fire wait; other abilities pick their own target at once.
  - Attack target not valid for the ability → own pick.
  - Own pick: ability ranking, else warships before strikecraft, then nearest.
  - Tractor Beam: one automatic beam per enemy ship, all owners. A manual pick is always allowed.
  - Laser beams: station or structure → no limit; ship → skipped once the expected damage already aimed at it covers its shields + hull. An ordered target ignores both limits.
- Automatic Concentrate Fire may direct idle, AttackMove or Hunt units. Allies already on Attack keep that target, formation and hardpoint. Manual Concentrate Fire can redirect allies from an existing Attack order.
- Settings → Gameplay → “Ships use power abilities automatically”: default on, applied through saved settings. A controls per-ship preference; global off retains it.
- Single selected ship → automatic starts paused; multi-selection → automatic starts continue. Group A: any eligible ship off → all on; otherwise all off.
- Automatic decisions run in `IPostTickable`, after UI input. Automatic requests go through `TryRequestActivation`; authority rechecks range and current Attack intent. Manual `Press` can begin a cast approach. Turning automation off affects future starts.
- An active slot blocks automatic starts, except `Target`-role abilities (Tractor Beam, lasers): they neither block nor wait for another ability. Manual `Press` delays new starts by `2 s`; selection/automation suspension preserves that deadline.
- Ability icons observe lifecycle-only `ShipAbilitySlot.StateChanged` for immediate state changes; ordinary UI Update renders timers without repeated group scans.
- `ShipAbilityCatalog.AutoPower` owns tuning: `0.5 s` decisions, `4` casters/frame, `3 s` shield window, `25%` positive shield loss, shields below `60%`, hull below `35%`, `2` matching checks.
- Priority: last-stand Weapons → Shields → normal Weapons. Chosen power unavailable/recovering → no fallback.
- Shield power requires positive maximum shields and currently available regeneration; suppression, recovery lockout or lost generators block it. Zero current shields alone does not block regeneration.
- Shield samples approximate damage by summing positive drops. Reset on max-shield/suppression revision, health restore, suspension and monitoring gap over `3 s`; retain at most `64` drops.
- Weapons require live applicable main mounts within actual weapon-to-target range and living visible uncloaked hostiles. Cached loadout range alone is insufficient.
- Meaningful engaged force: profile hull/piercing DPS against caster class ≥ `0.5 ×` Corellian Corvette reference DPS; exclude a lone strikecraft entity. Last stand additionally requires local hostile/allied combat advantage ≥ `1.5`; caster counts among allies.
- Force thresholds are initial tuning; battle/balance acceptance is pending. Snapshot candidates in `512`-unit spatial cells once per completed cycle; scan nearby cells per caster and finish bounded caster batches before replacing the snapshot.
- Battle simulation does not register the human automation service; enemy AI remains unchanged.
- Shared Power to Shields id `3`: `15 s` active, `40 s` recovery, regeneration `×4`, damage/speed `×0.75`, cancellable. Removed IDs `13,15,17,26,34,45,53` remap in `AbilitySlotSave.Id` before validation/restore.
- Preserve saved remaining recovery, even above `40 s`; reject multiple saved shield slots after remap instead of deduplicating. `UnitSave.autoPowerDisabled` defaults false in older saves.

### Seismic Charge (Harmonic Bomb ID 54)

- Jango and Boba Fett share catalog ID `54` (`ShipAbilityId.HarmonicBomb`). Manual activation instantly drops a stationary charge at the caster’s current position; no enemy selection or approach order.
- Fuse `1.5 s` + recovery `18.5 s` → `20 s` between activations. Save/load discards in-flight effects and restores the surviving caster’s remaining fuse plus recovery as cooldown.
- Detonation starts a travelling wave (2026-11-30). Its front reaches `336` units (user: `210 → 420` 2026-11-30, then −20% 2026-12-01) at `1.07 s` after detonation, ease-out `1 − (1 − t)³`: `73%` of the radius in the first half, then slows to ≈ `87 u/s` at the edge; each tick hits targets in the band `(previous front, front]`, once per bomb. No falloff. Fighters: 3D distance from the bomb. Ships/stations: centre distance − hull footprint (`ShipAbilityRange.FootprintRadius`), clamped ≥ 0. Non-squadron targets take `ShipDamage` once; each live squadron member takes `Damage × FighterDamageMultiplier`.
- A fighter that leaves before the front arrives, or enters behind it, is not hit. Wave radius has one source: the bomb's nested `ShockwaveView` (`HarmonicBombView.WaveRadiusAt`). Visual overshoot past `336` (to `353`) deals no damage.
- Allies are immune. Ships and structures with health facades can be hit; heroes have no special immunity. The `HypervelocityGun` damage type uses existing shields/armor rules, so base damage is not guaranteed hull loss.
- Snapshot before damage callbacks; recheck entity registration/identity, destruction and member identity/generation before each hit. No collider-based duplicate damage or Physics query.
- AI and player autofire require three visible, uncloaked hostile members in range. Manual drops have no enemy-count requirement; detonation can hit unseen enemies.
- Battle-owned pooled charges survive caster movement, death and despawn. Local area vision controls drawing; battle disposal/reset returns charges and views.
- Successful local activation plays the pilot’s voice line; each fuse expiry requests `EXP_SIZEMIC_CHARGE_2.WAV` once at the fixed position, including an empty blast, without extra predelay.
- Pooled visual (2026-12-03): core pulse → refractive sphere expands to `0.18 ×` blast radius (`0.20 s`), holds with animated refraction (`0.40 s`), then implodes (`0.15 s`). Detonation plays the white flash and planar XZ fire ring with a cyan edge that follows the damage front to the ability radius.
- The distortion copies the frame only while the wave is fog-visible and inside the camera frustum (`ShockwaveView.SetOnScreen`). Not counted in `UnitExplosionService.MAX_ACTIVE_SHOCKWAVES`.
- Evidence → [[Done/Features/Harmonic_Bomb_Ability]], [[Review/Features/Seismic_Charge_Travelling_Wave]]. In-battle acceptance pending.

### Checked current ability examples

| ID / definition | Active / recovery | Effect or restriction |
|---|---|---|
| `14` — CR90 Power to Engines | `20 / 50 s` | Speed `×2`, fire delay `×3`, shield regeneration `×0`; cannot manually cancel |
| `5` — Boost Weapon Power | `7 / 50 s` | Reload `×0.1`, within-burst interval `×0.1`, speed/shield regeneration `×0.5`; damage unchanged; cancellable |
| `18` — Lock S-Foils | Toggle / `0 s` | Speed `×1.3`, fire delay `×3`, shield regeneration `×3`; press again to reopen |
| `11` — Cloak | `80 / 10 s` | Sets cloaked state; cancellable; generic implementation has no recent-damage activation test |
| `22` — Tractor Beam | `20 / 25 s` | Enemy ship of a lower class than the caster (`Corvette` < `Frigate` < `Cruiser` < `HeavyCruiser` < `Capital` < `BattleCruiser` < `Dreadnought`; same class, strikecraft and `Structure` immune) within `500` units; target speed `×0.25`; cancellable |

- Boost Weapon Power timing verified 2026-11-14: activation/cancellation/expiry retimes pending waits. Bursts can overlap older projectiles within a prewarmed cap; one shot per mount per frame remains the limit. Gameplay/profiling acceptance → [[Done/Bugs/Boost_Weapon_Power_Fire_Rate_Fix]].
- These are shared definition/settings values; not every unit has these abilities.
- Tractor Beam ends when its selected hardpoint or target is destroyed, caster is ion-disabled, or the target leaves range; caster death also ends it.
- Old fleet proposals describe Titan cloak and Allegiance Concentrated Fire. Do not infer current assignments from those proposals; check the unit asset and catalog.
- Active ability save handling is distinct from normal expiration; see [[GameDesign/Save_And_Load]].

## Important Values

### Superweapon construction and use

- All four faction definitions currently permit Ion Cannon, Hypervelocity Gun and Plasma Cannon; availability also depends on battle mode/features.
- Each type builds one use: `Unavailable → Charging → Ready`; firing consumes it and returns that type to `Unavailable`.
- Firing starts a `120 s` cooldown for that type. Rebuilding is allowed while cooling; `CanFire` requires both Ready state and expired cooldown.
- Build cancellation returns Charging to Unavailable. Production costs, queue/refund behavior and unlocks are covered by [[GameDesign/Production_And_Research]].

| Superweapon | Credits | Build | Required level | Population / maximum |
|---|---:|---:|---:|---|
| Ion Cannon | 5,600 | 80 s | 3 | 0 / 1 |
| Hypervelocity Gun | 5,600 | 90 s | 3 | 0 / 1 |
| Plasma Cannon | 5,600 | 80 s | 3 | 0 / 1 |

### Superweapon impacts

| Superweapon | Saved shot profile | Additional behavior |
|---|---|---|
| Ion Cannon | `3 × 15,000`, `0.5 s` shot spacing | IonCannon matrix: shield multiplier `1`, hull multiplier `0`; surviving target disabled for `30 s` |
| Hypervelocity Gun | `10 × 300`, `0.1 s` shot spacing | Non-piercing; shield multiplier `2`; hull multiplier `1` except Structure `0.5` |
| Plasma Cannon | `1 × 6,000` | Shield-piercing; `1,000` area damage within `30` planar units; class multipliers still apply |

- Shot numbers are profile values before target modifiers and hardpoint-to-hull scaling, not guaranteed damage to final hull.
- Primary target gate: hostile, alive, non-strikecraft, `HealthModel.HasUnits`, and an `IHealthFacade`. No global range check appears in `SuperWeaponFireService.CanTarget`.
- Superweapon hits select a random surviving hardpoint; with none surviving, existing hardpoint slots still carry hull damage.
- Plasma splash visits the target's allied team, excluding the primary target; it does not select the shooter's team.
- Repeated ion hits refresh an existing disable to at least `30 s`; they do not stack independent disables.
- Ion stun settings: speed `×0.001`, fire delay `×5`, shield regeneration `×0`, plus `IsIonDisabled` for other system restrictions.

### Xyston superlaser (ability 58)
- Data: `ShipAbilityCatalog.asset` → `SuperlaserSettings`: `damage` 80,000 × a scale per target; beam 6 s, recovery 60 s, range 1,500. Shields absorb it first; the hull takes the rest at full value (matrix row neutral, no hull scale).
- Damage per beam (2026-12-23): station 262,080; structure 131,040; dreadnought, battlecruiser, capital 40,000; heavy cruiser 39,312; cruiser 32,760; frigate 13,104. Fighters and corvettes cannot be targeted.
- User 2026-12-23: capital, battlecruiser and dreadnought scale 1 → 0.5 (80,000 → 40,000). Replaces the rule of 2026-12-10 that one beam destroys every non-hero capital: now 8 of 25 capitals die to one beam (hull + shields ≤ 40,000), no battlecruiser, no dreadnought.
- Kept: battlecruisers and dreadnoughts take exactly the capital damage; no hero capital dies to one beam (hit points only, no hero rule in code). Guard: `XystonShipTests.Superlaser_HitsBattleCruisersAndDreadnoughtsAsCapitalsAndNoHeroCapitalDiesToOneBeam`.
- `XystonShipTests.Superlaser_ScalesByTargetClass…` needs the scales in descending order: capital scale ≥ heavy cruiser scale (0.4914).

## Edge Cases

- Duration, recovery and fire delay are different quantities. A tooltip's word “cooldown” must be checked against the actual definition.
- Ability definition labels/descriptions are descriptive text; concrete settings and implementation determine behavior.
- Ability/superweapon profiles can be serialized directly; their numbers do not necessarily come from general weapon-family rules.
- This reference verifies source and saved assets on `2026-10-30`; it does not claim every ability was exercised in Play Mode or every unit assignment was audited.

## Files

- `Assets/Scripts/Battle/Abilities/AutoPower/PlayerAutoPowerService.cs`, `AutoPowerCombatSnapshot.cs`, `AutoPowerRules.cs`, `AutoPowerMonitor.cs`, `AutoPowerTuning.cs` — player decisions, spatial snapshots and tuning.
- `Assets/Scripts/Battle/Abilities/ShipAutoPowerFacade.cs`; `Assets/Scripts/Platform/Saves/UnitSaveService.cs` — live observations and per-ship preference persistence.

- `Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset` — checked definition IDs and managed-reference settings.
- `Assets/Settings/Data/Factions/Shared/SuperWeaponCatalog.asset` — prices, build times and levels.
- `Assets/Settings/Data/Models/SuperWeapons/SuperWeaponData.asset` — shot, stun and area profiles.
- `Assets/Settings/Data/Models/Weapon/DamageMatrixData.asset` — IonCannon, HypervelocityGun and PlasmaCannon interactions.
- `Assets/Scripts/Battle/Abilities/ShipAbilityService.cs` — `Press`, `TryFindUsableSlot`, `TryActivate`, `SubmitTarget`, `Advance`.
- `Assets/Scripts/Battle/Abilities/ShipAbilitySlot.cs` — availability and lifecycle; `Assets/Scripts/Battle/Abilities/ShipAbilityDefinition.cs` — definition fields.
- `Assets/Scripts/Battle/Abilities/Effects/TractorBeam/TractorBeamAbility.cs` — `CanStart`, `IsComplete`; `Assets/Scripts/Battle/Abilities/Effects/Cloak/CloakAbility.cs` — cloak state.
- `Assets/Scripts/Battle/Abilities/SuperWeapons/SuperWeaponModel.cs` — `CanPurchase`, `CanFire`, `Consume`, `COOLDOWN_DURATION`.
- `Assets/Scripts/Battle/Abilities/SuperWeapons/SuperWeaponFireService.cs` — `CanTarget`, `ApplyHit`, `ApplyAreaDamage`, `ApplyStun`.
- `Assets/Scripts/Battle/Players/PlayerRoster.cs` — team relations used for targeting.
