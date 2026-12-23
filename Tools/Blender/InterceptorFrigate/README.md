# Pirate Interceptor Frigate

- Source: vanilla Forces of Corruption `NV_PIRATE_FRIGATE.ALO` + base game weapon parts `NV_pirate_frigate_HP00_{F,B-L,B-R}.alo`. Archives, members and SHA-256: `Evidence/Provenance.json`.
- `ShipType.InterceptorFrigate = 500`. The plan asked for 400; the Underworld import owns 400-404.
- Sold at the Merchant Space Dock to every faction. Prices, limits, AI jobs and role flags: `Tools/DockShop/PirateShipRosters.cs`; dock stock: `DockShopUiBuilder.SetDockShips`.

## Conversion
- Hull 2,011 + girders 52 + window 2 + torpedo launcher 446 + turbolasers 140 / 120 = **2,771 visible triangles**. The three source damage decals (168) make the 2,939 of the research note.
- Weapon parts sit at their source `Attachment_Bone`. Decals, shadow volume and collision stay in the FBX and `.blend`; prefabs drop them.
- The ALAMO importer welds the shadow and collision helpers (594 of 2,342 and 617 of 618 triangles). Visible meshes are complete.
- FBX round trip: position error 0.000068 source units, UV error 0 (`Evidence/Conversion.json`).
- Size: 20.9 x 14.9 x **58.0**. Vanilla: 273 units against 209 for the Nebulon-B (63 here). Kept below that hull and above CD-273 (53), because it is a cheap frigate.

## Hardpoints (all seven are health units)
| Id | Name | System | Source bones |
|---|---|---|---|
| 0 | TorpedoLauncher | `MediumProtonTorpedo`, -90..90 | `FP_F-L_00`, `FP_F-R_00` |
| 1 | TurbolaserLeft | `MediumQuadTurbolaser`, main battery, -135..30 | `FP_B-L_00`, `FP_B-L_01` |
| 2 | TurbolaserRight | `MediumQuadTurbolaser`, main battery, -30..135 | `FP_B-R_00`, `FP_B-R_01` |
| 3 | Engines | engines | middle of the four `Pe_pirateglow` nozzles |
| 4 | ShieldGenerator | shield generator | none; top of the dorsal block |
| 5 | PointDefenseLeft | `PointDefense`, 360° | none; (-5, 3.5, -16), flat shoulder beside the engine block |
| 6 | PointDefenseRight | `PointDefense`, 360° | none; (5, 3.5, -16) |

- Point defense (user, 2026-12-23): no turret art. The mounts stay after all other hardpoints, because damage is routed by `ShipUnits` index.

## Choices
- Donor of view, data, wreck and placement preview: CD-273. Radar 900 = turbolaser range 776.25 x 1.16, as Nebulon-B and Pelta.
- Turbolasers: medium quad, as on the Interceptor IV, because `WeaponTaxonomyTests` bans heavy turbolasers on frigates (user, 2026-12-22). Base damage 110/s without the point defense, 142/s with it (2 x 16).
- Hull 6,000, shields 3,000, damage x2 (`ShipData.WeaponDamageMultiplier`): the user's values of 2026-12-23, not the vanilla 3,200 / 700. Effective damage 284/s, 64 of it point defense. `ShipRoleRules.TotalDamage` and the role flags leave the multiplier out.
- Population 4 (user, 2026-12-23), stored only in the `ships` row of each of the five faction assets; `PirateShipRosters` writes it.
- Shield regeneration: Carrack's tiers (Republic asset, 65/s for a frigate; the Rebellion asset gives 80).
- Sounds: Nebulon-B rows. The source unit uses the Nebulon-B engine loops; no frigate-class ship has its own voices.
- Team color: source alpha is a painted mask (2.7 % of the atlas) → `_TeamMaskMap`, strength 1. No hue livery: the red in the albedo is rust.
- AO: `InterceptorFrigate_Hull_AO.png`, baked on UV2, strength 0.65, on the live and the wreck hull (vault `AssetPipeline/Guides/SHIP_AO_BAKE`). Girders and window have none.
- Girders: URP Lit cutout, because Ship Lit has no alpha clipping. Window: `Ship Light Overlay`.
- Addressables: view, wreck and placement in `View` (every faction buys it), data in `Data`, icon in `SharedIcons`.

## Rebuild
1. `python Tools/Blender/InterceptorFrigate/Prepare.py`
2. `blender.exe -b --python Tools/Blender/InterceptorFrigate/Convert.py` (portable 3.6.23, own background process)
3. `unity command script run --file Tools/Blender/InterceptorFrigate/<file> --entry <entry> --timeout 200 --json`: `Build.cs` `InterceptorFrigateBuilder.BuildArt` → `.Build` → `Render.cs` `RenderInterceptorFrigate.Main` → `Build.cs` `InterceptorFrigateBuilder.Register` → `Verify.cs` `InterceptorFrigateVerify.Run`
- `.Build` recreates the view, data and preview with new GUIDs → always run `.Register` after it, then `PirateShipRosters.Apply` for the role flags.
- `.BuildArt` and `.Build` keep the AO map and its material values. Changed FBX → bake again after `.Build`:
  `unity command script run --file Tools/ShipAo/BakeShipAo.cs --entry ShipAoBake.Run --args '["Assets/Art/Materials/Models/PirateShips/InterceptorFrigate/InterceptorFrigate_Hull.mat"]' --timeout 580 --json`
- `RenderInterceptorFrigate.Mounts` → previews with every weapon mount marked (point defense green); writes no asset.
- Only the guns, point defense, loadout or radar changed → `InterceptorFrigateBuilder.ApplyArmament`; only hull, shields, speed or damage multiplier → `.ApplyStats`. Both keep the GUIDs; then `PirateShipRosters.Apply` for the role flags.

## Not verified
- No Unity tests and no Play Mode run: firing, ability, wreck and fog in battle are unchecked.
