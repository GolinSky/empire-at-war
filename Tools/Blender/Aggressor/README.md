# Aggressor-class Star Destroyer

Underworld capital ship, `ShipType.Aggressor = 403`. Import note: vault `AssetPipeline/Imports/Aggressor Import`.

## Source

- Vanilla Forces of Corruption `Krayt_Class_Destroyer`: `uv_kraytclassdestroyer.alo` (`models.meg`), textures from `textures.meg`, unit and hardpoint XML from `config.meg` / `Patch2.meg`. The `_TYBER` hero variant is the Merciless.
- The hull ALO has no weapon art. Five `Model_To_Attach` models sit on their `HP_*_Bone`: ion cannon, plasma cannon, left and right turbolaser, shield generator.
- 3,574 triangles = hull 2,604 + attachments 884 + lights 86. Excluded: `*_Blast` damage overlays (140), `shadow`, `COLLISION`, `SHIELD`, hidden `engines_*` cards.

## Rebuild

`<work>` = any folder outside the repository. Run from the repository root.

1. `python Tools/Blender/Aggressor/Prepare.py <work>` — reads the archives, flattens the ALO geometry (needs numpy).
2. `blender.exe -b --factory-startup --python Tools/Blender/Aggressor/Convert.py -- <work>` — Blender 3.6.23; writes `.blend` and `.fbx`, checks the round trip.
3. `python Tools/Blender/Aggressor/Stage.py <work>` — FBX and textures into `Assets/` (needs Pillow).
4. `unity command script run --file Tools/Blender/Aggressor/BuildAggressor.cs --entry AggressorBuilder.Art`, then `.Build`.
5. `Render.cs --entry RenderAggressor.Icon`; review images: `--entry RenderAggressor.Review --args '["<work>/render"]'`.
6. `BuildAggressor.cs --entry AggressorBuilder.Register`, then `.Roles` (rerun `.Roles` after any weapon change).
7. `Verify.cs --entry VerifyAggressor.Main` — throws on the first run with a wrong asset or registration.

- Length change only: `.Visual` instead of `.Art`, so textures, FBX and the baked AO stay untouched.
- Mega-cannon range: `.Cannons` sets `WeaponsData` rows 430 and 431 to the Heavy Dual Missile Launcher's range.

Steps can run again: they keep asset GUIDs and touch only the Aggressor rows of shared registries. `Build` resets the view and data to the values in the script.

## Mapping

| Id / `ShipUnits` index | Hardpoint (under `BankingBody`) | Source | Weapon | Arc |
|---|---|---|---|---|
| 0 | `TurbolaserLeft` | `MuzzleB_01` | `HeavyOctupleTurbolaser` | -135..20 |
| 1 | `TurbolaserRight` | `MuzzleB_00` | `HeavyOctupleTurbolaser` | -20..135 |
| 2 | `ShieldGenerator` | `HP_Shld_00_Bone` | - | - |
| 3 | `Engines` | `HP_E_MainEngines` | - | - |
| 4 | `IonMegaCannon` | `MuzzleA_00` | `AggressorIonMegaCannon` | -20..20 |
| 5 | `PlasmaMegaCannon` | `MuzzleA_01` | `AggressorPlasmaMegaCannon` | -20..20 |
| 6 / 7 | `MissileLauncherForwardLeft` / `Right` | slotted port, upper forward flank | `HeavyDualMissileLauncher` | -160..15 / -15..160 |
| 8 / 9 | `MissileLauncherAftLeft` / `Right` | slotted port, lower midship flank | `HeavyDualMissileLauncher` | -160..15 / -15..160 |
| 10 / 11 | `PointDefenseBowLeft` / `Right` | bow deck | `PointDefense` | 360 |
| 12 / 13 | `PointDefenseWingLeft` / `Right` | wing deck | `PointDefense` | 360 |
| 14 / 15 | `PointDefenseAftLeft` / `Right` | belly of the lower engine boom | `PointDefense` | 360 |

- Shots start at the hardpoint transform; there is no separate muzzle object. The two cannons were moved from the source bone (3-4 units inside the barrel) to the barrel end.
- The ion mount's `salvoFollower` is the plasma mount; it is empty on every other mount. Both cannon arcs must stay equal.
- `mainBattery` is off on all four guns: the main-battery muzzle blast scales with shot width and would be huge for the plasma shot.
- Both cannon weapons are scoped to the Underworld faction: the Merciless mounts them too (`Tools/Blender/Merciless`). Rebuild it after an Aggressor change.

## Choices

- Length 175 units: "similar in size to an Imperial-class Star Destroyer" (ISD I 168, Tector 180). Mount and nozzle points are measured on a 147.64-unit hull and scaled.
- Artillery: `usesArtilleryStandoff` on, Full Salvo ability (every standoff ship needs it). The launchers have no turret art; they use the ports painted on the hull.
- Donor of the prefab wiring and data defaults: `ISDIShipView`, `ISDIShipData`. Shield regeneration: `UnderworldShipShieldRegenTiersData`. Hangar, beacons, exhaust particles and the 1.3 damage multiplier are removed.
- Team color: the source albedo alpha is the authored mask (2.8% of the texture) → `_TeamMaskMap`, strength 1.
- Lights: alpha baked into color; `_BaseColor` 1.8 → about 0.0094 light per hull pixel (12 `FarNear` views; target 0.010).
- Engine glow: shared `EngineGlowDisc` + `EngineGlow_Yellow` on the 4 main and 4 small nozzles; trails on the 4 main ones.
