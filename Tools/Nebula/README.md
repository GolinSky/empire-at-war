# Match nebula

- `SkirmishVfx.prefab` contains a single raymarched volume and a baked full-sky star mesh.
- `MatchNebula.Awake` chooses one of the 16 compositions assigned to the cloud prefab once per match. The previous selection is excluded within the session.
- Selection uses its own random stream. Re-enabling the object does not change the composition.
- Procedural fields (0–5) store cool emission, warm emission, absorbing dust and gas density. Picture fields (6–15, material `_ImageField` = 1) store sqrt(light colour) in RGB and dust in A.
- Original fields use 512 × 320 × 48 (30 MiB each). The ten picture fields use 384 × 272 × 24 (9.6 MiB each). Both use RGBA32 with CPU readability disabled. Baking runs in the Editor.
- Rendering: 128 samples, premultiplied emission/transmittance, opaque depth clipping; queue 2560 follows stars at 2550 and precedes planet clouds/atmosphere.
- Stars: one baked mesh (`Art/Models/Vfx/StarSphere.asset`, 30,000 fine + 300 bright) on a full sphere centered on the camera by `NebulaStars.shader`; one draw, no per-frame CPU. Rebuild: menu `Empire At War/Rendering/Rebuild Star Sphere` (`StarSphereMeshBuilder`).
- Internal drift moves fine turbulence slowly; the composition stays fixed in world space for camera parallax.

## Picture nebulae (6–15)

- Source pictures: `References/Source/NN-Name.png`. `python Tools/Nebula/prepare_references.py` → `References/Name.png` (768 × 542): stars and background removed, picture fitted 5% inside the frame, ragged 16% edge fade → the volume never shows its box.
- `BakeImage` extrudes each picture into a soft slab (σ 3.5–10% of depth, bent by noise, faded before the z faces); column light = picture colour, so shape and colour follow the reference.
- Light uses `pow(rgb, 1.7)`, not 2.2: lifts dim bodies the battle tonemapper crushes. Brightness: `_Emission` 4.5, dust `_Extinction` 4 in `BuildNebula.BakeReferenceMaterials`.
- CrimsonTides uses the same picture as JadeAbyss, VerdigrisCrown the same as EmeraldDawn.

## Build and preview

Run from the repository root with Unity open:

```powershell
unity command script run --file Tools/Nebula/BuildNebula.cs --entry BuildNebula.Run --timeout 150 --json
unity command script run --file Tools/Nebula/BuildNebula.cs --entry BuildNebula.BuildReferenceVariants --timeout 120 --json
unity command script run --file Tools/Nebula/PreviewNebula.cs --entry PreviewNebula.Run --args '["final"]' --json
```

- `BuildReferenceVariants` bakes the ten additions and keeps the original six fields intact. `Run` rebuilds all fields and the star mesh. Both preserve existing asset GUIDs and the configured volume renderer and impostor references.
- Shape authoring: `Assets/Art/Shaders/Vfx/NebulaFilamentBake.compute`.
- Palette, emission, and extinction live in `BuildNebula.cs` and the generated materials in `Assets/Art/Materials/Vfx/Nebula/`.
- Builder restores its authored material values; update those values in `BuildNebula.cs` when changing the default art direction.
- Previews read the current prefab rotation and use the gameplay camera and Coruscant post-processing. Output is `output/NebulaRebuild/`. Pass `'["preview",6]'` to preview only the ten newer fields.

## Variants added — 2026-11-25

- Jade Halo (3): broken teal ring, gold rim. Rose Hourglass (4): tilted bipolar lobes. Frost Streams (5): three wavy horizontal bands.
- Added by baking only variants 3–5 with the builder's settings; existing fields and the volume object were not rebuilt.
- Previews: `output/NebulaRebuild/candidate-*.png`. Not yet seen in a live match; tests not run (local override).

## Verification — 2026-10-07

- `MatchNebulaTests`: three EditMode tests passed, including 60 selections, no consecutive repeats, distinct fields, valid shaders, persistent stars, and unchanged gameplay RNG.
- Two live match loads selected Violet Pillars then Ember Wings; exactly one `MatchNebula` was active.
- Final textures were reimported from disk and rendered again; all three retain their data with CPU readability disabled.
- Full volume bounds top: −45,782 units. Largest tested Coruscant scale (10.5) extends to −32,684 units → more than 13,098 units of clearance.
- Live match inspection showed planet occlusion and camera parallax. Captured GPU frame samples were 1.57–1.92 ms on the current machine; these are snapshots, not a benchmark or a before/after comparison.
- Unrelated existing UI disposal exceptions (`BaseUi.SetParent`, `CoreGameUiController`, `EconomyUiController`) occurred when leaving matches; no nebula shader/import errors were observed.
