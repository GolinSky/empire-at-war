# AotR Capitals Import

## Goal

- Tagge Battlecruiser, Dor'bulla, Qunaalac and hero Bloodstar for the Underworld; the mod's Keldabe for the merchant dock (user 2026-12-24). Source: Awakening of the Rebellion, local Steam Workshop item `1397421866`.

## Decision

- `TaggeBattlecruiser = 407`, `Dorbulla = 408`, `Qunaalac = 409`, `Bloodstar = 410` → Underworld station roster.
- `MandalorianKeldabe = 502` → `Ships` + `dockShips` of all five factions. The station `Keldabe` (404) stays as it is (assumption, not confirmed by the user).
- Bloodstar: hero, one at a time. Why: unique mercenary hero in the mod (Bar-Kooda's ship).
- Tagge length 336 units = 3,200 m. Why: 1,277 is the mod's model units (≈ 2,170 m against its 1,600 m ISD); lore says more than 3,200 m.

## Important Values

Balance values are provisional. Tagge hull, shields, damage ×1.8 and price are the user's (2026-12-24; first import 75,000 + 35,000, ×1.6, 16,000). Price 18,000: near Home One (250,000 hull + shields, 20,000).

| Ship | Class | Length | Hull + shields | Damage/s | Speed | Price / build / pop / level / limit |
|---|---|---|---|---|---|---|
| Tagge | BattleCruiser | 336 | 100,000 + 100,000 | 2,915 | 22 | 18,000 / 81 s / 20 / L5 / 3 |
| Dor'bulla | Capital | 180 | 32,000 + 24,000 | 1,259 | 28 | 5,500 / 45 s / 8 / L3 / 10 |
| Qunaalac | Capital | 140 | 25,000 + 22,000 | 1,388 | 38 | 6,000 / 50 s / 8 / L4 / 10 |
| Bloodstar | Capital, hero | 138 | 55,000 + 35,000 | 2,471 | 26 | 12,000 / 63 s / 10 / L4 / 1 |
| Mandalorian Keldabe | Capital | 165 | 56,000 + 32,000 | 2,309 | 28 | 11,000 / 58 s / 12 / L4 / 3 (user 2026-12-25, was 9,000 and 8; same as the station Keldabe) |

- Mandalorian Keldabe buffed 2026-12-24 with the station Keldabe (user; first import 50,000 + 26,000, ×1.3, 7,500; now ×2). The user gave no numbers; basis: ISD II strength and value per credit.

- Abilities: Tagge `BoostWeaponPower` + `TractorBeam`; Dor'bulla `BoostShieldPower`; Qunaalac `Pursuit`; Bloodstar `ConcentrateFire` + `BoostShieldPower`; Mandalorian Keldabe `BoostWeaponPower`.
- Hangars: Tagge, Dor'bulla and Bloodstar 3 bays each (user 2026-12-24: Dor'bulla and Bloodstar act as carriers, were 2); Assault Fighter, StarViper and Skipray, one of each out at once. Launches per battle: Dor'bulla 4 / 3 / 3, Bloodstar 5 / 4 / 5. Qunaalac and Mandalorian Keldabe none.
- Health units: 40 / 38 / 24 / 35 / 30.
- AI jobs: Tagge and Bloodstar Anchor Quality, Dor'bulla CapitalCarrier Standard, Qunaalac Line Quality, Mandalorian Keldabe Anchor Standard (Underworld: Quality, dearer than the station Keldabe).

## Implementation

- Tooling: `Tools/Blender/AotrCapitals/` (README: rebuild order; `Verify.cs`: 1,059 checks passed 2026-12-24).
- Dock: `Tools/DockShop/PirateShipRosters.cs`, `DockShopUiBuilder.cs`.
- Voices: mod recordings for Dor'bulla/Qunaalac and Bloodstar; Tagge ← Aggressor set, Mandalorian Keldabe ← Keldabe set.

## Edge Cases

- Tagge height (2026-12-24): tier `Lowest`, bank 23.4° → 12°, stored hull span −93.7..72.3 → ±57.3. Why: 183 units wide; above 12° it reached DH-Omni, Bloodstar and both Keldabes, and its 118-unit glow discs were measured as hull (reached Praetor and Malevolence). Smallest gap now 1.3 (DH-Omni), Keldabe 8.2.
- Avoid: tier `Deep` → overlaps Lucrehulk and Mandator; lowering `Lowest` itself → moves 10 ships.
- `ShipHullHeightBaker` skips engine glow since 2026-12-24.
- DH-Omni (2026-12-24): bank 31.2° → 4°, hull span −49.84..53.57. Limit: Captor above it (gap 0.4).
- Lucrehulk (2026-12-24): bank 31.2° → 8°, hull span −73.56..55.88 (mesh vertices, as in `BuildLucrehulk.cs`). Limit: Malevolence below it (gap 1.4). `ShipHullHeightBaker` measures boxes → top 60.2, reaches the DH-Omni.
- Do not run `Bake Hull Heights` for all ships: 84 ships store spans measured at older, smaller bank angles → a rebake widens most of them and breaks the tier gaps.
- New class mates move medians → Venator II lost `Fast` (speed 25 = new Republic capital median).
- Sails are see-through glow sheets in the mod, not solid panels.
- Bloodstar has no engine mesh in the source → glow discs placed on the nozzle floors.
- `Tools/ShipLights/FarNear.cs` hides engine glow → dark nozzles in its renders are expected.

## TODO

- Tests updated, not run: `FactionRosterTests`, `SurvivalGameplayTests`, `ShipSystemHardpointTests`.
- In-game check → [[TODOs/User_Acceptance_Queue]].
- Ambient occlusion maps, team color.
