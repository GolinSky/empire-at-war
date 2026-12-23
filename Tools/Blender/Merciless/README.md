# Merciless

Tyber Zann's flagship, the hero version of the Aggressor-class Star Destroyer. `ShipType.Merciless = 405`. Import note: vault `AssetPipeline/Imports/Merciless Import`.

## Source

- Vanilla Forces of Corruption `The_Peacebringer` (`units_hero_underworld_tyber_zann.xml`), display text `TEXT_HERO_PEACEBRINGER` = "The Merciless". Model `uv_kraytclassdestroyer_tyber.alo`, `Scale_Factor` 1.2.
- Hull, lights and both turrets have the same triangles and UVs as the Aggressor; only the paint differs. The normal map has the same RGB. `Prepare.py` checks all of it.
- So the ship reuses the Aggressor's FBX, normal map, light texture and baked AO map (UV2). Own: albedo, team mask, materials, all prefabs and data.
- Not used: `stealth`, `buildup`, `charged` effect meshes, the death model, `PE_*` particles.

## Rebuild

`<work>` = any folder outside the repository. Run from the repository root.

1. `python Tools/Blender/Merciless/Prepare.py <work>`, then `python Tools/Blender/Merciless/Stage.py <work>` (numpy, Pillow). No Blender step.
2. `unity command script run --file Tools/Blender/Merciless/BuildMerciless.cs --entry MercilessBuilder.Art`, then `.Build`.
3. `Render.cs --entry RenderMerciless.Icon`; review images: `--entry RenderMerciless.Review --args '["<work>/render"]'`.
4. `BuildMerciless.cs --entry MercilessBuilder.Register`, then `.Roles`.
5. `Tools/Audio/ApplyUnderworldVoices.cs --entry UnderworldVoices.Apply` (first time only).
6. `Verify.cs --entry VerifyMerciless.Main` — throws with the list of wrong assets or registrations.

- `Art` and `Build` start from the saved Aggressor prefabs and data. After an Aggressor change rerun `Art`, `Build`, `Register`, `Roles`, `Verify`.
- `.Build` moves the wreck back to the generic `View` group and copies the Aggressor's roles → always run `.Register` and `.Roles` after it.
- The first `.Build` logs one `KeyNotFoundException: Merciless` (preview sync before registration). It does not return once the ship is registered.

## Mapping

- Same 14 hardpoints, ids, weapons and arcs as `Tools/Blender/Aggressor/README.md`; positions × 1.2. The ion cannon leads the plasma cannon (`salvoFollower`).
- Mega-cannon weapons 430 and 431 are scoped to the Underworld faction, because two ships mount them.

## Choices

- Abilities `FullSalvo` + `Cloak`. `PowerToMainBatteries` acts only on `mainBattery` mounts; both mega-cannons have the flag off (their muzzle blast would be huge), and every standoff ship must have Full Salvo.
- `CloakComponent` covers the hull, the lights and the engine glows, as on the Titan. Cloak material: the Vengeance's.
- Class mates: with three Underworld capital ships `ShipRoleRules` compares them with each other, so the Aggressor's roles changed too (`AggressorBuilder.Roles`).
