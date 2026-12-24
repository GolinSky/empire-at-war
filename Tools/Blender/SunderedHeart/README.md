# Sundered Heart

Captain Raymus Antilles' modified Corellian Corvette, a Rebel hero corvette. `ShipType.SunderedHeart = 333`. Import note: vault `AssetPipeline/Imports/Sundered Heart Import`.

## Source

- Vanilla Empire at War `Sundered_Heart`, same values in Forces of Corruption. Model `rv_antilliesvette.alo` in `GameData/Data/models.meg`.
- Two hull meshes: `Corvette` (2,546 triangles, the corvette with moved side guns) and `Box03` (1,096, the four outrigger engines and arcs).
- Same textures as the Corellian Corvette → the project's `CorellianCorvette_Hull_*` albedo, normal and team mask are shared. Own: mesh, materials, AO map, icon, prefabs, data.
- Not used: `engines` and `Engines_small` marker meshes, particles, the death model.

## Rebuild

`<work>` = any folder outside the repository. Run from the repository root; Unity in Edit Mode.

1. `uv run --no-project --with pillow --with numpy python Tools/Blender/SunderedHeart/Prepare.py <work>`
2. `blender.exe -b --python-exit-code 3 --python Tools/Blender/SunderedHeart/Convert.py -- <work>` (portable 3.6.23) → `<work>/SunderedHeart.fbx`, `Mounts.json`. Copy the FBX to `Assets/Art/Models/RebellionShips/SunderedHeart/`.
3. `unity command script run --file Tools/Blender/SunderedHeart/BuildSunderedHeart.cs --entry SunderedHeartBuilder.Art`, then `.Build`.
4. `Tools/ShipAo/BakeShipAo.cs --entry ShipAoBake.Run --args '["Assets/Art/Materials/Models/RebellionShips/SunderedHeart/SunderedHeart_Hull.mat"]' --timeout 580` (reimports all models once), then `SunderedHeartBuilder.RenderIcon`.
5. `python Tools/Blender/SunderedHeart/StageVoices.py` (first time only).
6. `SunderedHeartBuilder.Register`, `.Voices`, `.Roles`.
7. `Verify.cs --entry VerifySunderedHeart.Main` → first line `ALL OK` or `FAILED`.

- `Build` starts from the saved Corellian Corvette view and data, moves the wreck back to the `View` group and copies the corvette's roles → always run `Register` and `Roles` after it.
- The first `Build` logs `KeyNotFoundException: SunderedHeart` (preview sync before registration).

## Mapping

- Scale: 15.8 units / 160.2 source units, the Corellian Corvette's own → size `11.78 × 9.00 × 17.16`. Converter bakes the size; every prefab scale is 1.
- Mount ids and weapons of the Corellian Corvette: 0–7 `Laser`, 8–9 `PointDefense`, 10 engine, 11 shield generator. Side guns 2, 5, 6, 7 sit on the hero's own `MuzzleA_*` bones; the rest keeps the corvette's place, moved by the hull center offset (z +0.678).
- Glow discs: the corvette's 11 nozzles plus the four large outrigger nozzles. The 12 small nozzles have none. Trails: the four outriggers (limit of 4 per ship).

## Choices

- No abilities (user 2026-12-24). Source abilities: Weaken Enemy (`Unit_Energy_Flux_Antilles` lines `ANT0601–0605`) and engine boost.
- Speed 65 / turn 75 against the corvette's 55 / 60. The source hero is twice as fast (4.9 / 2.45).
- `Roles` also rewrites the Corellian Corvette: with a third Rebel corvette `ShipRoleRules` compares the class inside the faction, and the corvette's speed and damage are now the median.
- Level 2 is the project's choice, as the Millennium Falcon.
- Icon: hull render, as every ship. The source icon `i_button_captain_antillies.tga` is a portrait.
