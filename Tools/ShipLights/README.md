# Ship Lights Tools

Measure and fix unit light brightness. Rules and targets: vault `AssetPipeline/Guides/UNIT_LIGHT_BRIGHTNESS`.

Run from the repo root. Every `.cs` here is an Editor script for `unity command script run`; none is compiled into the project.

| Script | Args (JSON array) | Does |
|---|---|---|
| `FarNear.cs` | `[["XShipView"], [1.1,3,6], yaw, pitch, -1, save]` | Mean light per hull pixel (lights on − off) at each distance × hull radius. `save` → `Logs/ShipLights/fn_*.png` |
| `ViewMats.cs` | `[["XShipView"]]` | Lists every material: shader, overlay `_BaseColor`, emission map/colour, albedo |
| `OverlayTex.cs` | `[["XShipView"]]` | Overlay `_BaseMap` paths and `_UseTextureAlpha` |
| `ScaleView.cs` | `[["XShipView"], [k]]` | Every overlay `_BaseColor` × linear k (stored × k^(1/2.2)) |
| `SetEmis.cs` | `[[matName], [texPath or ""], [color]]` | Sets Ship Lit `_EmissionMap`/`_EmissionColor` on a material and its `_Wreck` copy |
| `MapAudit.cs` | `["filter"]` | Ship Lit materials with unassigned sibling `_Normal`/`_AO`/`_Spec`/`_Emissive` files |
| `premultiply_light_texture.py` | `--backup <dir> <png>...` | Bakes alpha mask into colour (zoom-fade fix) |

```bash
unity command script run --file Tools/ShipLights/FarNear.cs --args '[["TitanShipView","TectorShipView"],[1.1,3,6],120,12,-1,true]' --json
```

Standard measurement: angles (yaw,pitch) 120,12 · 300,10 · 200,35 · 30,−15; distances 1.1, 3, 6. Average the 12 `meanLight` values.
