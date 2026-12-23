# Interceptor IV Frigate

- Source: Forces of Corruption, `corruption/Data/models.meg` → `UV_InterceptorIV.alo` + `_HP00_F`, `_HP00_B-L`, `_HP00_B-R`; XML `Interceptor4_Frigate`, `HP_Interceptor_Frigate_00..02` in `config.meg`. Textures: `UV_InterceptorIV`, and from the base game `NV_pirate_frigate_BUMP`, `NV_Girders00`, `NV_sandcrawler_glow`.
- The hull ALO has holes where the weapons sit. The three `HP00` parts fill them at their source attachment bones, so `Convert.py` merges all four ALOs into one FBX.
- Left out: `HP_*_Blast` damage decals, shadow volume, collision.
- Length `78` units (user 2026-12-23; the first import used `600 m × 0.105 = 63`). `BuildVisual` alone resizes the ship; it leaves the FBX, its UV2 and the AO map untouched.
- Radar `975`: covers the missile range `948.75`; CD-273's `855` does not.
- `ShipType.InterceptorIV = 401`. Donor for the view, data, wreck data and placement preview: CD-273. Engine and explosion sounds: Nebulon-B row. Voices: own vanilla set (`Tools/Audio/UnitDialogue.md` → `Underworld`).

## Mounts

| Id | Hardpoint | Source bone | Weapon | Yaw |
|---:|---|---|---|---|
| 0 | `MissileLauncher` | `FP_F-L_00`, `FP_F-R_00` | `MediumDualMissileLauncher` | -90..90 |
| 1 | `TurbolaserLeft` | `FP_B-L_00/01` | `MediumQuadTurbolaser`, main battery | -135..30 |
| 2 | `TurbolaserRight` | `FP_B-R_00/01` | `MediumQuadTurbolaser`, main battery | -30..135 |
| 3 | `Engines` | center of the four `Pe_pirateglow` nozzles | — | — |
| 4 | `ShieldGenerator` | derived: top of the aft dorsal block | — | — |
| 5 | `ShoulderTurbolaserLeft` | added, aft shoulder; half-size copy of the wing pod | `MediumQuadTurbolaser`, main battery | -135..30 |
| 6 | `ShoulderTurbolaserRight` | added, mirror of 5 | `MediumQuadTurbolaser`, main battery | -30..135 |
| 7 | `DorsalLauncher` | added, grille hatch on the dorsal spine; no extra art | `MediumDualMissileLauncher` | -142..142 |
| 8 | `FlankLaserLeft` | added, grille bay on the bow flank; no extra art | `MediumDualLaser` | -165..15 |
| 9 | `FlankLaserRight` | added, mirror of 8 | `MediumDualLaser` | -15..165 |
| 10 | `HangarBay` | added 2026-12-23: flat belly plate between the wing pods (0, -6.5, -4); no art | — | — |
| 11 | `PointDefenseLeft` | added 2026-12-23: crest of the aft side wall (-6, 8.3, -20); no art | `PointDefense` | -180..180 |
| 12 | `PointDefenseRight` | added, mirror of 11 | `PointDefense` | -180..180 |

- `WeaponDamageMultiplier` `1.5` scales every mount, point defense included.

## Hangar

- Two bays: Assault Fighter (reserve 4), StarViper (reserve 2), one squadron out per bay, `HangarMaxActive` 2. First launch after 4 s, then 1 s apart.
- Both bays share hardpoint 10: it is destroyed → no more launches. Squadrons appear at (0, -15, -2), below the hull.
- `AddHangar` creates the `HangarComponent`, because CD-273 has none.

## Materials

- Hull: `Ship Lit`; source alpha is the team stripe mask (2.7% of the map), hue livery off.
- Girders: URP Lit with alpha clipping, because `Ship Lit` cannot clip. They stay out of the wreck, the preview and the hull bounds.
- Window: `Ship Light Overlay`. Engine glow: the shared `VictoryII_P_ISD_ENG_Material` discs.
- AO: `InterceptorIV_Hull_AO.png`, baked on UV2 (vault `AssetPipeline/Guides/SHIP_AO_BAKE`); bake again after a changed FBX.

## Rebuild

1. `python Tools/Blender/InterceptorIV/Prepare.py <work>` (needs Pillow)
2. `blender.exe -b --python Tools/Blender/InterceptorIV/Convert.py -- <work>` (portable 3.6.23)
3. Copy `<work>/InterceptorIV.fbx` to `Assets/Art/Models/UnderworldShips/InterceptorIV/` and `<work>/Textures/*.png` to `Assets/Art/Textures/Models/UnderworldShips/InterceptorIV/`.
4. `unity command script run --file Tools/Blender/InterceptorIV/<File>.cs --entry <Entry> --timeout 240 --json`, in order: `BuildInterceptorIV.cs` `InterceptorIVBuilder.BuildArt`, `InterceptorIVBuilder.Build`; `Render.cs` `RenderInterceptorIV.Main` (`HangarBelow.png`, `HangarSide.png` mark the bay; `PointDefenseTop.png`, `PointDefenseSide.png`, `PointDefenseStern.png` mark the point defense); `BuildInterceptorIV.cs` `InterceptorIVBuilder.Register`; `Verify.cs` `InterceptorIVVerify.Run`.

To change size or mounts, skip steps 1-3 and `BuildArt`: run `BuildVisual`, `Build`, `Render`, `Register`, `Verify`. For stats, price or the hangar, `Build`, `Register`, `Verify` are enough. `Build` keeps the GUIDs of existing assets.

`Build` and `Register` overwrite later tuning of the view, ship data and roster row.
