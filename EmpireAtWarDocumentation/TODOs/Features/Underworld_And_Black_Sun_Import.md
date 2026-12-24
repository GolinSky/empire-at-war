---
category: Features
status: in-progress
created: 2026-12-22
tags:
  - factions
  - ships
  - stations
  - import
  - balance
---
# Underworld and Black Sun Import

## Goal
- Import the Forces of Corruption underworld faction (Zann Consortium): 5 station levels + all ships.
- Rebalance to our numbers with existing weapons. New weapons: only the 2 Aggressor superweapons.
- Not here: the Merchant Space Dock and the ships it sells (Interceptor Frigate, IPV-1) → [[TODOs/Features/Merchant_Space_Dock]].
- Vanilla stats, hardpoints and model files: [[TODOs/Features/Underworld_And_Black_Sun_Import - Research]].

## Rules
- Every hardpoint is a health unit (engines, shield generators, hangars included).
- No hangar bays → no `HangarComponent`. None of the underworld ships carries squadrons.
- Point defense only on the Crusader and capitals; other ships ignore squadrons.
- All values below are **proposed**, not final. Tune with the battle simulator after import.
- Damage per second = `WeaponsData` family × caliber × mount ÷ reload, computed 2026-12-22. No accuracy, armor or `WeaponDamageMultiplier` included.

## Black Sun units
- **Assault Fighter** → cheap layer, 5 members, price 300.

## Underworld ships
- **StarViper** → advanced layer, 5 members, price 725–750. Peers: A-Wing, TIE Avenger.
- **Skipray Blastboat** → advanced bomber layer, 3 members, price 775. Lasers, ion, proton torpedoes. Peers: B-Wing, TIE Punisher.
- **Crusader gunship** → Corvette, hull 1,400, shields 1,000, speed 50, price 1,600, 22 s, pop 3.
  - 8× `DualLaser`, 4× `PointDefense` → 179 damage/s. Peer: Tartan 133 (1,200).
- **Interceptor IV** → Frigate, hull 4,500, shields 1,400, speed 45, price 2,400, 25 s, pop 3.
  - 2× `MediumQuadTurbolaser`, 1× `MediumDualMissileLauncher` → 133 damage/s. Peer: CD273 227 (2,200).
  - User decision 2026-12-22: medium, not heavy, turbolasers → frigate caliber rule holds (`SavedShipWeapons_RespectClassCaliberRules`). Was 2× `HeavyQuadTurbolaser`, 220 damage/s. Underpowered for 2,400 → balance pass.
- **Vengeance** → Cruiser, hull 14,000, shields 0, speed 45, price 3,500, 32 s, pop 4.
  - 2× `HeavyQuadMassDriver`, 2× `DualHeavyTurboLaser` → 398 damage/s. Peer: Arquitens 422 (3,500; hull + shields 15,600).
- **Aggressor** → Capital, hull 32,000, shields 12,000, speed 25, price 7,500, 65 s, pop 10.
  - 2× `HeavyOctupleTurbolaser` → 275 damage/s, plus the 2 superweapons below. Peer: ISD I 1,210 before its 1.3 multiplier (7,000).
- **Keldabe** → Capital, hull 32,000, shields 15,000, speed 30, price 6,800, 60 s, pop 8.
  - 4× `HeavyOctupleTurbolaser`, 2× `HeavyDualIonCannon`, 2× `HeavyQuadMassDriver` → 929 damage/s. Peer: Bulwark II 934 (6,500).
- Later: Hound's Tooth, IG-2000 (hero ships), Tyber's Aggressor (`Merciless`).

## New weapons: Aggressor superweapons
- Two bow cannons, each a targetable hardpoint, fired as one combo: ion strips shields → plasma hits the hull.
- **Ion mega-cannon:** 15,000 shield damage, no hull damage, 30 s reload → 500/s.
- **Plasma mega-cannon:** ignores shields, 12,000 hull damage + 4,000 blast, 30 s reload → 400/s + 133/s blast.
- Total with turbolasers ≈ 1,175/s against a shielded target with both effects counted, close to ISD I.
- Narrow front arc (vanilla 40°), long range. Losing a cannon removes that half of the combo.

## Turbolaser variants (optional)
- Use `WeaponDefinition` with `scope` Faction: color override and small damage/reload/range multipliers. No new weapon system.
- Proposal: underworld heavy turbolasers fire slower and hit harder at equal damage/s (damage ×1.25, reload ×1.25).

## Underworld stations
- 5 levels map 1:1 to our station levels. Our shared station hull is 576,000 / 192,000; keep it, take only models and weapon types from vanilla.
- Weapons: `StationHeavyQuadTurboLaser`, `StationLaser`, `StationMediumProtonTorpedo`, `StationQuadIonCannon`, `HeavyQuadMassDriver`. Total damage per level = our other stations at that level.
- Vanilla plasma turret → no `PlasmaCannon` entry exists in `WeaponsData` (enum only). Replace with `HeavyQuadMassDriver`.
- Vanilla Main Cannon (level 3+, 6,000 damage, range 20,000) → leave out.

## Abilities
- Reuse: Vengeance → `Cloak`; Interceptor IV → `FullSalvo`; Skipray → sensor jamming (`DauntlessSensorJamming` is the ship version).
- Missing in our game: self-destruct (Vengeance, Aggressor), shield leech (Keldabe), buzz droids (StarViper), laser defense (Crusader; its point defense covers it).

## Decisions for the user
- Underworld: playable fifth faction, or unit pack for neutral pirates?
- Build the missing abilities now or later? Recommended: later; first import with reused ones.

## Execution (2026-12-22 → 2026-12-23)
- Working assumptions, not yet confirmed by the user: playable fifth faction `FactionType.Underworld = 4`; missing abilities later.
- Ids: `ShipType` Crusader 400, InterceptorIV 401, Vengeance 402, Aggressor 403, Keldabe 404; `SquadronType` StarViper 400, SkiprayBlastboat 401, AssaultFighter 402.
- `WeaponType`: AssaultFighterLaser 220, StarViperLaser 400, Skipray 411–413, AggressorIonMegaCannon 430, AggressorPlasmaMegaCannon 431.
- Each unit: `Tools/Blender/<Name>/` (README, build + `Verify.cs`) and `AssetPipeline/Imports/<Name> Import`. Stations: [[AssetPipeline/Imports/Underworld Space Station Import]].
- Verification: `unity recompile` 0 errors (2026-12-23); every unit's `Verify.cs` passed on saved assets; coordinator cross-unit script passed (hardpoints in `ShipUnits` + `Injectables`, visible hulls, no `LODGroup`, bow +Z, Addressables groups, regen table). **Unity tests not run. Nothing checked in game.**

### Imported values
- Assault Fighter: cheap, 5 craft, hull 290 / shields 60, price 300, level 1. Model from base-game archives.
- StarViper: advanced interceptor, 5 craft, hull 235 / shields 80, price 750, level 3, laser ×8.0.
- Skipray: advanced bomber, 3 craft, hull 440 / shields 170, price 775, level 3. No ability (sensor jamming needs a `SensorArray` hardpoint).
- Crusader: level 1, max 20, length 15.75. Anti-strikecraft role. `BoostWeaponPower` as on the Tartan, 5 alert lamps (user decision 2026-12-23).
- Interceptor IV: level 2, max 3, length 63, radar 975. Full Salvo ≈ neutral on this loadout.
- Vengeance: level 3, max 20, length 44.4, `ShieldRegenMultiplier` 0, Cloak. Auto Power cloaks it: 0 max shields → hull loss is sampled, cornered = hull < last-stand threshold + hull lost in the loss window (`AutoPowerDecider.SampleLoss`, `AutoPowerCombatSnapshot.IsCornered`).
- Aggressor: level 4, max 3, length 147.6, radar 1,125. All 4 mounts `mainBattery` off; ion mount `salvoFollower` → plasma mount.
- Keldabe: level 4, max 10, length 148.5, height tier `Low`.
- Stations: same seven station weapons as the other four factions at every level, point defense included (user decision 2026-12-23) → 1,282 / 2,564 / 5,128 / 7,692 / 10,256 damage/s. The 8 point-defense mounts sit on one side; range 300 covers the hull. Hangar: Assault Fighter (12 reserve, 3 active). Radius 396 → 261. Main Cannon left out.

### Superweapons as built
- Ion: Ion family, damage type override `IonCannon` → 15,000 to shields, 0 to hull. Plasma: MassDriver family, override `PlasmaCannon` → pierces shields, 12,000 before the class matrix (capital hull ×0.6 = 7,200) + 4,000 blast to the target's allies within 80 units of a hull edge. Both 30 s, range 877.5.
- Code: `WeaponDefinition` (`overrideDamageType`, `blastDamage`, `blastRadius`), `WeaponProfile`, `WeaponBlast`, `WeaponHardPoint.salvoFollower` (plasma fires 1 s after the ion).
- `PlasmaCannon` damage row was already used by the orbital plasma superweapon (plan text above is wrong on "enum only").
- One hit kills a frigate or corvette regardless of shields → tune by the two `damageMultiplier`s.

### Buff pass (user-approved 2026-12-23, after the first battles)
- Why: telemetry of the user's battle (`Battle_20261223_101238`) → a Vengeance fired 27 shots/min at 100% of its designed rate (Victory 141, Centax 112); vanilla hulls carry too few mounts. No arc, range or aim defect found.
- Lore: no official length exists for any of the five ships (game-only designs); Aggressor text says "similar" to an Imperial-class Star Destroyer.
- **Keldabe** (close to ISD I): hull 42,000, shields 26,000, price 7,000, `WeaponDamageMultiplier` 1.3, +4 `DualHeavyTurboLaser`, +4 `PointDefense` → 16 weapons, 1,576 damage/s, length 165, role Brawler, AI job Anchor/Quality.
- **Aggressor** (fragile artillery, like a small Xyston): hull/shields unchanged, +4 `HeavyDualMissileLauncher`, +4 `PointDefense` → 12 weapons, 1,707 damage/s; mega-cannon range 877.5 → 1,072.5; `usesArtilleryStandoff` on (holds ~1,050; its two turbolasers reach 877.5); Full Salvo added because `ShipAbilityCatalogTests` requires it on every standoff ship; length 175; AI job Artillery/Quality only (Anchor row removed). `BattleSaveValidator` gives older Aggressor saves the ability slot.
- **Vengeance**: hull 17,000, +4 `MediumQuadTurbolaser` → 8 weapons, 554 damage/s, 57 shots/min; `mainBattery` on the two mass drivers (muzzle blast, bow facing).
  - User 2026-12-23: wants 900–1,000 damage/s → `WeaponDamageMultiplier` 1.7 → 941 damage/s (mass driver shot 2,450). AI strength mark 30% above the Arquitens, 22–27% below the Gladiator. The battle simulator ignored `WeaponDamageMultiplier`; fixed the same day (`SimUnitFactory` applies it to every ship mount; 16 ships have one).
  - User 2026-12-23: hull +30% → 22,100; price 3,500 → 4,000. Role Balanced → Brawler. AI strength mark 49% above the Arquitens, 11–16% below the Gladiator.
- **Interceptor IV**: hull 5,000, shields 2,000, +2 `MediumQuadTurbolaser`, +1 `MediumDualMissileLauncher`, +2 `MediumDualLaser` → 8 weapons, 305 damage/s, 72 shots/min, length 78. Its view, ship data, preview and wreck data got new GUIDs in the rebuild; every reference was re-registered (no stale reference in `Assets`).
- **Crusader**: unchanged (already ahead of the Tartan per credit, 235 shots/min).
- New mounts have no turret art except the Interceptor IV's two shoulder pods; hull meshes untouched, so the AO maps still fit.
- Verification: each ship's `Verify.cs` and the coordinator review passed after the dock session's Editor reload; `unity recompile` 0 errors. Tests not run.
- Open: Full Salvo on the Aggressor cuts the mega-cannons to a third while active; pirate Interceptor Frigate (1,800: 6,000 / 3,000) now has more hit points than the Interceptor IV (2,400: 5,000 / 2,000).

### Hangars, hero and price (user 2026-12-23, after the five-faction comparison)
- Comparison (saved assets, all five factions): Underworld led every ship class in damage per 1,000 credits (corvette 112 vs 41–90, frigate 127 vs 74–103, cruiser 235 vs 84–149, capital 226 vs 144–203); no carrier, hero, heavy cruiser, battlecruiser or dreadnought; Vengeance at 4,000 matched the Victory I (4,800) in a kill-time duel.
- **Vengeance**: price 4,000 → 4,800. Role Brawler → Balanced by the shared rules.
- **Interceptor IV**: hull 6,000, shields 2,500, price 2,400. Carrier: bays Assault Fighter 4/1 and StarViper 2/1 (reserve / max active), `HangarMaxActive` 2, launch 4 s then every 1 s. `HangarBay` hardpoint = `ShipUnits` index 10 (last), local (0, -6.5, -4). Roles gain Carrier. GUIDs unchanged.
- **Keldabe**: hull 46,000, shields 28,000, price 7,000 (2026-12-24: 48,000, 36,000, 8,500, damage ×1.8). Carrier as the ISD I: Assault Fighter 5/1, StarViper 3/1, Skipray 4/1, `HangarMaxActive` 3. `HangarBay` = `ShipUnits` index 19 (last), local (0, -14.7, 17). Roles Brawler, Fast, Carrier (Fast: the faction's three capitals are compared with each other).
- **Merciless** (`ShipType.Merciless = 405`, hero, max 1): Tyber Zann's Aggressor (`The_Peacebringer` in the game files, shown as "The Merciless"). Price 11,000, build 70 s, level 4, capacity 10; hull 45,000, shields 18,000, `WeaponDamageMultiplier` 1.3 → 2,219 damage/s; length 210 (Aggressor × 1.2); same 14 hardpoints as the Aggressor; abilities Full Salvo + Cloak; 43 Tyber Zann voice clips; AI job Artillery / Quality.
  - Same triangles and UVs as the Aggressor → reuses its FBX, normal map, light texture and AO map; own paint, materials, view, wreck, preview, icon. Tooling `Tools/Blender/Merciless/`, note [[AssetPipeline/Imports/Merciless Import]].
  - `WeaponsData` rows 430 / 431: scope Unit (Aggressor) → Faction (Underworld); stats unchanged.
  - Aggressor roles → Balanced, MissileSpecialist, Artillery (the faction now has three capitals to compare).
  - Xyston superlaser: user lowered it the same day (see `GameDesign/Abilities_And_Superweapons` → Xyston superlaser): 40,000 against capitals, battlecruisers and dreadnoughts → the Merciless (63,000) survives one beam. No hero rule exists in code; heroes survive on hit points.
- Side effects: the Carrier role makes the enemy AI land the Interceptor IV and the Keldabe in the back line, as it does the ISD I. `BattleSaveValidator` adds the new hardpoint to older saves at full health.
- Tests changed, not run: `ShipAssetIntegrityTests` (Keldabe left the non-carrier case), `AggressorSuperweaponTests` (ion → plasma pair also covers the Merciless).
- Verification: `Verify.cs` of Merciless, Aggressor, Keldabe, Interceptor IV, Vengeance passed; coordinator review (hardpoints = health units = injectables, hangar component and bays, Addressables) passed; `unity recompile` 0 errors. Not played.
- Editor restart the same day: UPM could not replace six `Library/PackageCache` folders (EPERM) while Serena's C# language server held their DLLs → `Tools/Serena/Stop-Serena.ps1`, reopen Unity, `Start-Serena.ps1`.

### Point defense pass (user 2026-12-23, evening)
- **Interceptor IV**: +2 `PointDefense` at `ShipUnits` 11 / 12, local (∓6, 8.3, -20), stern side walls; `WeaponDamageMultiplier` 1 → 1.5 (337 × 1.5 = 505 damage/s; 457 against ships); population 3 → 4. Hull, shields, price, hangar unchanged.
- **Aggressor** and **Merciless**: +2 `PointDefense` each (4 → 6) at `ShipUnits` 14 / 15, belly of the lower engine boom: Aggressor (∓4.27, -20.59, -52.15), Merciless × 1.2. Base 1,707 → 1,739 damage/s (Merciless × 1.3 = 2,261).
  - Role flag by the shared rules: MissileSpecialist → AntiStrikecraft on both (6 point defense mounts outnumber 4 launchers). Battle effect: none (Artillery already puts them in the back row; only frigates and smaller pick squadrons as targets); the tooltip label changes.
- **Keldabe**: +4 `PointDefense` (4 → 8) at `ShipUnits` 20–23: chin (∓3, -29.2, 62) and outer stern wings (∓41, -1.6, -38). 1,277 × 1.3 = 1,660 damage/s. `HangarBay` stays index 19.
- Merchant Interceptor Frigate: +2 `PointDefense`, population 4 → see `TODOs/Features/Merchant_Space_Dock`.
- All new mounts: health units appended at the end, in `Injectables`, no turret art, hull meshes and AO maps untouched, GUIDs unchanged.
- Verification: the five `Verify.cs` scripts and the coordinator review passed (13 / 16 / 24 / 16 / 7 hardpoints = health units = injectables); saved roles of all Underworld and merchant ships equal `ShipRoleRules.Propose`; `unity recompile` 0 errors. Tests not run, not played.
- Editor: an Asset Store "License revoked" window blocked every command 16:42–17:03 and cleared by itself.

### Build time, Keldabe abilities, match log check (user 2026-12-23, night)

- Build time −10% on the faction's own units; merchant ships (IPV-1, Interceptor Frigate) keep the five-faction value.
  - Ships: Crusader 22 → 20, Interceptor IV 25 → 22, Vengeance 32 → 29, Keldabe 60 → 54, Aggressor 65 → 58, Merciless 70 → 63.
  - Squadrons: StarViper 19 → 17, Skipray 19 → 17, Assault Fighter 9 → 8.
  - Before the cut the values sat in the other factions' band (ISD I 7,000 / 65 s, Imperator 7,000 / 60 s, TIE Fighter 300 / 9 s).
- Keldabe: Power to Shields + Power to Weapons, five alert lamps, save migration for slot-less saves (`BattleSaveServiceTests` case added, not run).
- Match `Battle_20261223_183625` (Underworld vs Republic), `_fire.csv`:
  - Every Underworld weapon fired. Weapon rows are shared with the other factions → same reload; own rows: the two mega-cannons (30 s).
  - Arc width, non-point-defense mounts: Underworld 196° average, Empire 256°, Separatist 242°, Republic 217°, Rebellion 199°.
  - Keldabe `HeavyQuadMassDriver`: 2.6 s average turret turn, 16% of turns dropped, ~60% of the turbolasers' fire rate. Cause: 20°/s turn rate on a 270° arc; the stern mount cannot fire into the forward 90°. Not changed.
- Hardpoint health: no Underworld value comes from the original game. Ships use `HardPointHealthBudget` (hull × 1.35 split by type weight; all `healthWeight` 1). Per weapon hardpoint: Crusader 126, Interceptor IV 570, Vengeance 3,141, Keldabe 2,416, Aggressor 2,541, Merciless 3,574 (ISD I 1,669, merchant Interceptor Frigate 1,013). User (2026-12-23): low on all six → new per-ship `ShipData.HardPointBudgetMultiplier` (`IHealthData`, default 1, scales the hull share in `HealthModel`, simulator and Balance window follow) set to 1.5 on the six Underworld ships = hull × 2.0, the share structures use. Now: Crusader 189, Interceptor IV 856, Vengeance 4,711, Keldabe 3,625, Aggressor 3,812, Merciless 5,360. Why 1.5: agent's choice, the user gave no number. Merchant ships unchanged. `HealthModelTests.HullBudget_UnitMultiplierScalesMountHealth` added, not run.
- Hero fighters imported (user 2026-12-23, "import Bossk and IG-88 as hero squadrons") → `AssetPipeline/Imports/Underworld Hero Fighters Import`. Hound's Tooth 1,200 / level 2 / 1,800 hull / 2,300 shields / 265 damage/s, no ability; IG-2000 1,700 / level 3 / 4,800 / 3,200 / 400 damage/s, Ion Shot. Tests not run, nothing checked in game.
- Source data of the hero fighters:
  - Bossk, Hound's Tooth: `UNITS_HERO_UNDERWORLD_BOSSK.XML` → `Houndstooth`, `UV_HOUNDSTOOTH.ALO` (+ `_D`), `UV_HOUNDSTOOTH.DDS` (+ `_BUMP`), hull 500, shields 650, 2 lasers + 2 concussion missiles, Sensor Jamming, skirmish price 1,200, 9 `BOSSK_*_ENG.MP3`.
  - IG-88, IG-2000: `UNITS_HERO_UNDERWORLD_IG88.XML` → `IG-2000`, `UV_IG2000.ALO` (+ `_D`), `UV_IG2000.DDS` (+ `_BUMP`), hull 750, shields 500, 2 lasers, Corrupt Systems, skirmish price 1,700.
  - Urai Fen and Silri have no space unit.

### Unlock levels (user 2026-12-23, late)

- Fighter, bomber and interceptor from station level 1: StarViper 3 → 1, Skipray Blastboat 3 → 1, Assault Fighter already 1.
- Merciless (Tyber Zann's hero ship) 4 → 3.

### Kandosii (user 2026-12-23, late: "find Kandosii Dreadnought in Awakening of the rebellion locally - import it")

- Imported as Underworld capital `ShipType.Kandosii = 406` → `AssetPipeline/Imports/Kandosii Import`.
- Price 6,200, level 4, hull 80,000 (user 2026-12-23; first import value 48,000), no shields, 1,500 damage/s, 24 health units, Power to Weapons, StarViper hangar.
- Aggressor and Merciless role flags changed with the fourth capital (shared rules).
- Tests not run, nothing checked in game. No AO map, no team color mark.

### Tagge, Dor'bulla, Qunaalac, Bloodstar (user 2026-12-24)

- Imported from Awakening of the Rebellion as `ShipType` 407–410; Bloodstar is a hero, limit 1 → [[AssetPipeline/Imports/AotR Capitals Import]].
- Tests updated, not run; nothing checked in game. No AO maps, no team color.

### Bolt colors per unit (user 2026-12-24)

- Decision: lasers, turbolasers, point defense, mass drivers and torpedoes take the original game's color. Plasma shots stay as they are.
- `WeaponComponent.boltColors` on the view prefab: `WeaponFamily` → color, wins over the weapon and faction color for every owner. Families not listed keep the old color.
- Forces of Corruption colors: red = Crusader, Keldabe, Underworld station; green = Aggressor, Merciless, StarViper. Mass drivers orange (Keldabe, Vengeance). Torpedoes red (station, Skipray).
- Awakening of the Rebellion colors: Bloodstar red (its 4 DBY-827 guns too), Kandosii orange, Tagge blue.
- Unchanged, already green: Interceptor IV, Dor'bulla, Qunaalac, Vengeance turbolasers.
- Dock ships → [[TODOs/Features/Merchant_Space_Dock]].
- Never add a `MassDriver` color to the Aggressor or Merciless → it recolors the plasma mega-cannon.
- Rebuilding a view prefab drops the colors → rerun `Tools/BoltColors/UnitBoltColors.cs` (`UnitBoltColors.Apply`; `Report` lists the resolved colors).
- Compiled; resolved colors read back from the saved prefabs. `UnitBoltColorTests` added, not run. Not checked in game.

### Open: user decisions
- Ship prices: user is deciding from the Underworld vs Empire table (2026-12-23). Simulator break-even: Crusader 1,600 → 1,750; Interceptor IV 2,400 → 1,800 or damage ×1.7; Vengeance 3,500 → 4,000; Keldabe 6,800 → 5,700 or damage ×1.45; Aggressor keep 7,500. Per credit, Keldabe and Aggressor sit near Empire heavy cruisers (Victory I: 36,000 HP, 954 damage/s, 4,800), not ISD I (70,000 HP, 1,573 damage/s, 7,000).
- Point defense for Aggressor and Keldabe (Aggressor cannot shoot squadrons). Station: decided, done.
- Battle simulator brought in line with the battle rules on 2026-12-23 (warheads, per-unit range multiplier, faction damage scale, run-only torpedoes, preferred targets, opening spread, blast, follower pair): 0 profile mismatches over 136 units. Squadron results moved (2 B-Wing vs 2 TIE Punisher 3% → 53%; 2 StarViper vs 2 TIE Avenger 54% → 79%), so the squadron tuning below was done on the old simulator → redo it.
- Squadron layer band (45–55%) met against 4 of 11 peers only: the peers themselves are far apart (T-Wing beats TIE Fighter 100%). Ours tuned to mid-pack.

### Decided 2026-12-23
- Auto Power cloak for shieldless ships: done (`475cf02ef`).
- Crusader ability: done (`e4ae26479`). Station point defense: done (`471e6a535`).
- Online: `LOBBY_PROTOCOL_VERSION` 9 → 10 (`092e2dca6`). App version: Jenkins raises the patch on each release.

### Open: work
- Done 2026-12-23: ambient-occlusion maps baked for the 5 hulls and the station, live and wreck materials ([[AssetPipeline/Guides/SHIP_AO_BAKE]]). Not checked in battle.
- Voices done 2026-12-23: 367 vanilla Forces of Corruption clips (8 unit sets, faction default, 20 announcer slots, ready lines, StarViper engine loop). Procedure and mapping: `Tools/Audio/UnitDialogue.md` → `Underworld`; listening acceptance pending.
- Menu faction sound: `InterfaceSfxData.underworldSelected` = `U000_TYB3304_ENG` ("Everyone has a price."). `MenuFactionAudioTests` updated, not run. Music is the shared list.
- Roster has no bomber before level 3.
- Turbolaser variants (optional) not started.
- In-game acceptance: arcs, ion → plasma order and Aggressor bow facing, Keldabe at height −154, Vengeance 7 units above flight height, StarViper height 7.1, station radius 261 (mine/pad spacing), wrecks, placement previews, team colors.

## Steps
- [x] User decides the points above. (Assumed, see Execution; Interceptor IV guns decided 2026-12-22.)
- [x] Phase 1 — Crusader, Interceptor IV, Vengeance, Keldabe with existing weapons.
- [x] Phase 2 — Aggressor + 2 superweapons.
- [x] Phase 3 — StarViper, Skipray, Assault Fighter.
- [x] Phase 4 — stations level 1–5 and faction entry.
- [ ] Phase 5 — simulator pass done (squadrons tuned, ship prices open with the user); icons, wrecks, AO and voices done.
- [ ] Unity tests for the import (`Combat`, `Ships`, `Squadrons`, `Balance`, `Composition`, `EnemyAi`, `Ui`, `Health`, `Map`, `Economy`, `Audio`): not run.

## Edge Cases
- `HasShields` is false at 0 shields and tooltips hide the row. Vengeance would be a ship with 0 shields → check the shield effect and AI target scoring.
- `W_blast*` meshes are damage overlays → exclude from the import.

## Files
- Guides: [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]], [[AssetPipeline/Guides/SPACE_STATION_MODEL_IMPORT_GUIDE]].
- `Tools/AloImport/source_audit.py` — archive and model reader.
