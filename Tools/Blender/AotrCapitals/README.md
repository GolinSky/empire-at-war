# Awakening of the Rebellion capitals

- Four Underworld station ships and one merchant dock ship from Awakening of the Rebellion 2.11 (Steam Workshop `1397421866`, read only). Original rights stay with their owners.
- One pipeline for all five; per-ship input is `Specs.json` (models, textures, glow) and `SHIPS` in `BuildAotrCapitals.cs` (guns, systems, values).

| `ShipType` | Source model | Sold | Size (units) | Units per source unit |
|---|---|---|---|---|
| `TaggeBattlecruiser` 407 | Tagge Battlecruiser | Underworld station | 183.2 × 78.2 × 336 | 0.26302 |
| `Dorbulla` 408 | Dor'bulla | Underworld station | 53.3 × 70.3 × 180 | 0.24905 |
| `Qunaalac` 409 | Qunaalac | Underworld station | 42.0 × 22.4 × 140 | 0.25010 |
| `Bloodstar` 410 (hero) | `Bloodstar.ALO` + `T_Bloodstar_01…04.ALO` | Underworld station, limit 1 | 58.9 × 76.1 × 138 | 0.17496 |
| `MandalorianKeldabe` 502 | the mod's Keldabe | merchant dock, all five factions | 101.6 × 49.2 × 165 | 0.17467 |

- Tagge length: the mod model is 1,277 source units, about 2,170 m against the mod's own 1,600 m ISD. Lore gives more than 3,200 m → baked at 3,200 m × 0.105 = 336 units.
- Bloodstar has no lore length → same scale as the mod's Keldabe against our 165-unit Keldabe.
- `MandalorianKeldabe` is separate from the station `Keldabe` (404), which is unchanged.
- Lights: `LightIntensity` per ship, `Tools/ShipLights/FarNear.cs` average over 4 angles × 2 distances: Tagge 0.010, Dor'bulla 0.005 (thin window rows), Qunaalac 0.016 with its sails, Bloodstar 0.009, Mandalorian Keldabe 0.010.
- Energy sails (Dor'bulla, Qunaalac): two-sided see-through glow, one layer of the mod's stacked copies.
- Bloodstar engines: the mod has particles only → `glow.discs` in `Specs.json` puts a disc on each nozzle floor.
- Point defense on `deck:`/`keel:` sockets has no source hardpoint: every Underworld capital carries point defense. The Bloodstar uses all eight mounts of the mod (four armed there).
- Balance values are provisional.

## Rebuild

From the repository root, `<work>` = any empty folder, `<Ship>` = a `ShipType` name:

1. `uv run --no-project --with pillow python Tools/Blender/AotrCapitals/Prepare.py --work <work> --ship <Ship>`
2. `blender.exe -b --python-exit-code 3 --python Tools/Blender/AotrCapitals/Convert.py -- <work> <Ship>` (portable 3.6.23 with the ALAMO add-on; writes `Mounts/<Ship>.json`)
3. `uv run --no-project --with pillow python Tools/Blender/AotrCapitals/Stage.py --work <work> --ship <Ship>`
4. `unity command script run --file Tools/Blender/AotrCapitals/BuildAotrCapitals.cs --entry AotrCapitalsBuilder.Build --args '["<Ship>"]' --json`, then `.SetPowerAbility`, `.Register`. Reruns keep GUIDs and overwrite tuned values.
5. Dock ship: `Tools/DockShop/PirateShipRosters.cs` `.Apply`, then `DockShopUiBuilder.SetDockShips`.
6. Voices: `Tools/Audio/ApplyUnderworldVoices.cs` `.Apply` and `.Verify`.
7. `.SetRoles` for every ship last: the flags compare class mates.
8. `--file Tools/Blender/AotrCapitals/Verify.cs --entry AotrCapitalsVerify.Run` → 1,059 checks, including the median role rules for every ship in the game.

- The first `Build` logs `KeyNotFoundException` from the reinforcement preview postprocessor: the view is saved before `Register` adds its `ReinforcementData` row. `Register` syncs the preview.
- `PirateShipRosters.Apply` removes `Fast` from the Venator II: the dock Keldabe moves the Republic capital speed median to exactly its 25.
- `FarNear.cs` hides engine glow by material name; dark nozzles in its pictures are not a fault.

## Not done

- No ambient occlusion maps, no team color mask, no specular maps.
