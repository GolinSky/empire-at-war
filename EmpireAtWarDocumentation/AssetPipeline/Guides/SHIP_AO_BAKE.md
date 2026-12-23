---
type: engineering-reference
system: [rendering, asset-pipeline]
created: 2026-12-10
verified: 2026-12-10
---
# Ship AO Bake

## Rules

- Baked AO goes on **UV2**, never UV0. Hull UV0 reuses and tiles texture space (measured 2–280× texel sharing on 69 of 103 maps, 2026-12-10) → a UV0 AO bake averages unrelated surfaces.
- Material switch: `_OcclusionUV` (Ship Lit + Ship Wreck, `[Enum(UV0,0,UV2,1)]`, float, no keyword). 1 = sample `_OcclusionMap` with `TEXCOORD1`. Older UV0 AO maps keep 0.
- Set `_OcclusionUV` on the live **and** wreck material (wrecks reuse live meshes; `WreckMaterialSyncTests` compares them).
- Hand-made AO from source packs stays on UV0; do not re-flag without checking its UVs.

## Procedure

1. Assign the AO texture path (any placeholder PNG) and set `_OcclusionUV = 1` on live + wreck materials.
2. `unity command script eval --code "return EmpireAtWar.Editor.Rendering.ShipAoUv2LayoutBuilder.Build();" --timeout 1800` → writes `Assets/Settings/Lighting/ShipAoUv2Layout.json`, reimports listed models (~75 s for 150 models).
3. `unity command script eval --code "return EmpireAtWar.Editor.Rendering.ShipAoBaker.Bake();" --timeout 3600` (optional material-name filter argument) → overwrites each AO PNG at 512 px (~4 min for 103 maps).
4. Check: no material over 1.0× UV2 texel sharing; render the unit; console clean.

## Implementation

- `ShipAoScope`: Ship Lit materials with AO map + `_OcclusionUV = 1` in `Assets/Prefabs/Models` (wreck prefabs skipped); first renderer per (material, mesh, submesh).
- `ShipAoUv2LayoutBuilder`: groups materials that share a mesh; packs each group's meshes as squares (side ∝ √world area, 2-texel gap, min area 0.2% of largest); chart margin 4 texels.
- `ShipAoUv2Postprocessor`: on model import, `Unwrapping.GenerateSecondaryUVSet` per listed mesh, then scales UV2 into its rect. Retries with 32-bit indices. Mesh `.asset` files (Rebel station hulls, Endurance) get UV2 written directly by the builder.
- `ShipAoBaker` / `ShipAoRays` / `ShipAoTexels`: preview scene, one world-space `MeshCollider` of the unit's active Ship Lit renderers (an inactive branch, e.g. a station level, bakes against itself only); `RaycastCommand` batches, 64 cosine rays per side, both sides, keeps the more open side; length 8% of bounds diagonal, linear falloff; 16 dilation passes.

## Edge Cases

- **`Build()` damages 6 mesh assets on every run** (measured 2026-12-23): `UnwrapMeshAssets` unwraps `RebelSpaceStationLevel1–5Hull.asset` and `Endurance_3_Slot0.asset` again, and the result differs (vertex count 9576 → 9540, UV2 shift up to 0.13) → their AO maps no longer match. Until the builder skips unchanged entries: re-bake those two units after `Build()`, or append only the new entries to the layout and import the listed models (done for Underworld).
- FBX reimport is stable: UV2 of all 507 listed FBX meshes was bit-identical after a full reimport.
- **After appending to `ShipAoUv2Layout.json`, reimport every listed model, not only the new one** (measured 2026-12-23, pirate hulls): importing only the new FBX left 532 meshes of other ships without UV2 in the Library for ~3 min; reimporting all 169 listed models (~60 s) restored 538 meshes bit-identical. Likely cause (not proven): every listed model depends on the layout file, so its change makes Unity fall back to an older cached import. Safe one-ship entry: `Tools/ShipAo/BakeShipAo.cs` → `ShipAoBake.Run <hull material path>` (appends the entry, imports all listed models, skips the 6 mesh assets, bakes with the material filter).
- Same risk in any other Library (Jenkins worktree) when it receives a layout change → run `ShipAoBake.ImportListedModels` there before a build, or clear its cached model imports. Not checked on Jenkins.
- Import settings: ships `maxTextureSize` 256, `_OcclusionStrength` 0.65; stations and satellites 512, strength 1; all linear, trilinear, no alpha.

- Unwrap may split vertices at seams → vertex count grows; editor bakers that read vertices still work (geometry unchanged).
- A material that is a small submesh of a big mesh uses only its own charts: Empress `Slot04` covers ~1% of its map.
- Meshes keyed by name inside a model; two in-scope meshes with the same name in one model → builder throws.
- Fully buried faces bake black (≈25% of kitbash maps); hidden in game.

## Files

- `Assets/Scripts/Editor/Rendering/ShipAo*.cs`
- `Assets/Art/Shaders/Units/ShipLitForwardPass.hlsl`, `ShipWreckForwardPass.hlsl`, `ShipLitInput.hlsl`
- Plan: [[Review/Bugs/Ship_AO_UV2_Rebake]]
