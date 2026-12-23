# Interceptor IV Frigate

- Source: Forces of Corruption, `corruption/Data/models.meg` → `UV_InterceptorIV.alo` + `_HP00_F`, `_HP00_B-L`, `_HP00_B-R`; XML `Interceptor4_Frigate`, `HP_Interceptor_Frigate_00..02` in `config.meg`. Textures: `UV_InterceptorIV`, and from the base game `NV_pirate_frigate_BUMP`, `NV_Girders00`, `NV_sandcrawler_glow`.
- The hull ALO has holes where the weapons sit. The three `HP00` parts fill them at their source attachment bones, so `Convert.py` merges all four ALOs into one FBX.
- Left out: `HP_*_Blast` damage decals, shadow volume, collision.
- Length `63` units: `600 m × 0.105`. The source has no length in meters; it is 239 vanilla units long against 209 for the Nebulon-B, which is `63` here.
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

## Materials

- Hull: `Ship Lit`; source alpha is the team stripe mask (2.7% of the map), hue livery off.
- Girders: URP Lit with alpha clipping, because `Ship Lit` cannot clip. They stay out of the wreck, the preview and the hull bounds.
- Window: `Ship Light Overlay`. Engine glow: the shared `VictoryII_P_ISD_ENG_Material` discs.
- AO: `InterceptorIV_Hull_AO.png`, baked on UV2 (vault `AssetPipeline/Guides/SHIP_AO_BAKE`); bake again after a changed FBX.

## Rebuild

1. `python Tools/Blender/InterceptorIV/Prepare.py <work>` (needs Pillow)
2. `blender.exe -b --python Tools/Blender/InterceptorIV/Convert.py -- <work>` (portable 3.6.23)
3. Copy `<work>/InterceptorIV.fbx` to `Assets/Art/Models/UnderworldShips/InterceptorIV/` and `<work>/Textures/*.png` to `Assets/Art/Textures/Models/UnderworldShips/InterceptorIV/`.
4. `unity command script run --file Tools/Blender/InterceptorIV/<File>.cs --entry <Entry> --timeout 240 --json`, in order: `BuildInterceptorIV.cs` `InterceptorIVBuilder.BuildArt`, `InterceptorIVBuilder.Build`; `Render.cs` `RenderInterceptorIV.Main`; `BuildInterceptorIV.cs` `InterceptorIVBuilder.Register`; `Verify.cs` `InterceptorIVVerify.Run`.

`Build` and `Register` overwrite later tuning of the view, ship data and roster row.
