# Sundered Heart Import

## Goal

- Captain Raymus Antilles' hero corvette from vanilla Empire at War as a Rebel hero ship (user 2026-12-24).
- Model, icon, voice and stats only. Weaken Enemy and engine boost wait (user 2026-12-24).

## Decision

- Chosen: Rebellion `ShipType.SunderedHeart = 333`, class `Corvette`, hero, one at a time.
- Why: the only Rebel corvette flagged as hero in both games (`Sundered_Heart`, same values in Forces of Corruption).
- Donor: Corellian Corvette (components, weapons, textures, engine sounds).

## Important Values

- Size `11.78 × 9.00 × 17.16` units at the Corellian Corvette's scale (15.8 units / 160.2 source units).
- Hull 1,800, shields 1,000, `ShieldRegenMultiplier` 2 (source 30/s against the corvette's 15/s).
- Price 3,000, build 30 s, max 1 (source). Population 3 (source: same as the corvette). Level 2 (project choice, as the Millennium Falcon).
- Speed 65, turn 75 (corvette 55 / 60). Source: 4.9 against 2.45, twice the corvette.
- 8 `Laser`, 2 `PointDefense`, all full circle. 12 health units: 10 weapons, engine, shield generator.
- Abilities: none. AI job Screen / Quality.
- Roles `Fragile, Fast, AntiStrikecraft`.

## Implementation

- Tooling: `Tools/Blender/SunderedHeart/` (README: rebuild order, mount mapping).
- Shared with the corvette: `CorellianCorvette_Hull_*` albedo, normal, team mask. Own: mesh, materials, AO map on UV2.
- Voice set `Antilles` in `Tools/Audio/UnitDialogueManifest.json`: 6 select, 6 move, 6 attack lines; alarm lines = shared Rebel set; `ready` = first select line.
- Icon: hull render, as every ship. The source icon is a portrait.

## Edge Cases

- ALAMO importer UV convention is `(u, -v)`; `1 - v` differs by a whole tile and gives the same picture on a repeating texture.
- Source engine markers (`Engines_small`) sit beside the outrigger nozzles → nozzle centers measured on the mesh rims: `(±4.231, ±0.886, −8.578)`, width 1.28.
- 15 large nozzles, 4 trails allowed → trails on the outriggers, glow discs on all 15; 12 small nozzles have no glow.
- Third corvette on the Rebel roster → `ShipRoleRules` compares the class inside the faction → Corellian Corvette roles `Balanced, Dps, Fast, AntiStrikecraft, AntiCapital` → `Balanced, AntiStrikecraft`. The AI no longer counts it for strike groups (`EnemyStrikeGroupRules.STRIKE_ROLES`).
- AI flagship: only heroes of `Cruiser` size or larger (`EnemyFlagship.SMALLEST_FLAGSHIP`, user 2026-12-24) → this corvette never leads the main force; the AI still buys it first as a hero.
- `ShipAoBake.Run` needs an existing texture folder; a ship that shares its textures has none → `Art` creates it.

## Files

- `Assets/Art/Models/RebellionShips/SunderedHeart/SunderedHeart.fbx`
- `Assets/Prefabs/Models/Ships/Rebellion/{Models/SunderedHeart,View/SunderedHeartShipView}.prefab`
- `Assets/Prefabs/Models/Wrecks/SunderedHeartWreckView.prefab`, `Assets/Prefabs/Ui/Reinforcement/SunderedHeartReinforcementView.prefab`
- `Assets/Settings/Data/Ship/Rebellion/SunderedHeartShipData.asset`, `Assets/Settings/Data/Models/Wrecks/Rebellion/SunderedHeartWreckData.asset`
- `Assets/Audio/Voices/UnitDialogue/Rebellion/Antilles/`

## TODO

- Abilities: Weaken Enemy (lines `ANT0601–0605`) and engine boost.
- In-game check: engine glow and trails, gun positions, wreck, voices, speed.
- EditMode tests not run: `Ships`, `EnemyAi`, `Economy`, `Audio`, `Balance`. Compile and `Verify.cs` passed 2026-12-24.
