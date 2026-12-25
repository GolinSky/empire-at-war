---
category: Refactoring
status: todo
created: 2026-12-25
tags:
  - sdk
  - target-project
  - ships
  - blender
---
# 11 Space RTS Target Project

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Donor = this repo. Target = `F:\Private\space-rts` (user, 2026-12-25).

## Goal

- Target project is set up to work in with agents: rules, MCP servers, vault, architecture and ship guidance.
- First real work there: ships modelled in Blender from the user's mockups, built so hardpoints, the red weapon-boost light and the shield work.
- Base systems + menu, loading and one battle scene (one planet, asteroids, fog, dust) arrive as the package, not as copied code.

## Facts (checked 2026-12-25)

- Target: empty URP sample project, Unity `6000.7.1f1`, no git repo, no `CLAUDE.md`, no vault. Packages: Input System `6.7.0`, URP `17.7.0`, uGUI `2.7.0`, `com.unity.pipeline` `1.2.0`.
- Donor: Unity `6000.4.7f1`, Input System `1.19.0`, URP `17.4.0`, pipeline `1.0.1`.
- Package `com.golinsky.rts-core` 0.1.0 builds to `F:\Private\rts-core` (`Tools/RtsCore/Build-Package.ps1`, `2c8354ce9`). Not yet compiled outside the donor; a throwaway proof project (`F:\Private\rts-core-proof`, donor Unity version) is being brought to 0 compile errors.
- No setup command yet (plan 07): layers, Addressables entries, scenes and startup data are not created automatically.
- Ship features and their donor code:

| Feature | Runtime | Editor tool |
|---|---|---|
| Hardpoints as health targets | `Battle/Health/HardPoints`, `HealthComponent.ShipUnits`, `EntityBindings.Injectables` | `Editor/Ship/HardPoints` (placement window) |
| Weapons on mounts | `Battle/Combat/WeaponHardPoint` | `WeaponLoadoutBaker` |
| Red light on weapon boost | `Battle/Entities/Ships/WeaponPowerBeacons/WeaponPowerBeaconComponent`, ability `BoostWeaponPower` | `Editor/Ship/WeaponPowerBeaconSetup` |
| Shield | `Battle/Health/Shield`, `Battle/Health/Visuals/Shield` | `Editor/Ship/ShieldHullBaker` |
| Engine glow and plume | engine hardpoints | `ShipEngineGlowSetup`, `ShipEnginePlumeSetup` |
| Pick, vision, height hulls | – | `ShipPickHullBaker`, `ShipVisionHullBaker`, `ShipHullHeightBaker` |

- Vault guidance that exists: [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]] (steps 3–9: FBX round trip, gameplay size, prefab + hardpoints, registrations, preview/wreck/icon, team colors), [[AssetPipeline/Guides/UNIT_LIGHT_BRIGHTNESS]], [[AssetPipeline/Guides/SHIP_ENGINE_TRAIL_GUIDE]], [[AssetPipeline/Guides/SHIP_AO_BAKE]].
- No note describes the weapon power beacons or the ship prefab contract as a whole → must be written from source.

## Decision

- Code reaches the target as the package (`"com.golinsky.rts-core": "file:F:/Private/rts-core"`), read-only there. A defect is fixed in the donor, the package is rebuilt. Why: one source of the code; the user wants no package he edits per game.
- Guidance is copied and trimmed, not linked: the target vault must stand alone.
- **Open (user): Unity version.** Recommended: recreate the target on `6000.4.7f1` now and upgrade donor and target together later. Why: the package is only known to compile on the donor version; Input System `1.19` → `6.7` and URP `17.4` → `17.7` are untested. Keeping `6000.7.1f1` = an unknown number of compile fixes that must also keep the donor compiling.

## State (2026-12-25)

- Plan only. The user asked for the plan, not for work in the target: a started phase 1 run was stopped at once.
- Left in the target by that run: an empty `.git` folder (`git init`). Nothing else was added, changed or deleted.
- **Do not touch `F:\Private\space-rts` until the user asks.**

## Phase 1 — can be done now (no package needed)

- [ ] 1. Repo: `git init`, Unity `.gitignore`, `.gitattributes`; delete the sample (`Assets/TutorialInfo`, `Readme.asset`, `SampleScene`). No remote.
- [ ] 2. `AGENTS.md` + `CLAUDE.md` wrapper (`@AGENTS.md`), trimmed from the donor:
  - Keep: final response, note writing flow, Unity tooling and CLI argument rules, asset persistence, C# editing workflow, architecture shapes (entity component / UI MVP / service / facade), entity components, every hardpoint is a target, code rules summary, naming, serialized field naming.
  - New: package code under `Packages/com.golinsky.rts-core` is read-only → fix in the donor, rebuild, never edit `Library/PackageCache`; game code lives in `Assets/Game` with its own assembly and registers through `GameInstaller`.
  - Drop: Jenkins, Penpot, donor test table and categories, feature-tree dependency rules R1–R8 (they guard the donor), plan history.
- [ ] 3. Local MCP configs, same four files as the donor (`.mcp.json`, `.codex/config.toml`, `.agents/mcp_config.json`, `.gemini/mcp_config.json`):
  - `unity` → `unity mcp --project-path .`
  - `blender` → `uvx mcp-for-blender==2.1.3`
  - `space-rts-vault` → mcpvault over stdio on the target vault folder (own `Tools/McpVault` install).
  - `serena` → own backend on port `9123` with its own start script (the donor's `9122` backend must never switch projects).
  - `context7` as in the donor. `graphify` later, when the target has code of its own. No Penpot.
- [ ] 4. Vault `SpaceRtsDocumentation/`: `00_Home`, `Rules/` (`CODE_RULES`, note flags, documentation organization), `Architecture/`, `AssetPipeline/Guides/`, `TODOs/TODOs.md`, plan lifecycle folders.
- [ ] 5. Architecture notes for the main systems, written from donor source and notes, without donor content names:
  - Composition and lifecycle (scopes, `GameInstaller`, `[LifecycleOrder]`; from [[Architecture/VCONTAINER_LIFECYCLE]]).
  - Content model: how a faction, ship, squadron, weapon, damage type and planet is defined (definition asset + catalog row, stable id and key).
  - Entity model: data → model → component → entity, facades.
  - Battle flow: menu → loading → battle, `GameDefaultsData`, `GameFeaturesData`.
  - Map: planet + archetype + seed, asteroids, nebula fog, dust (from [[Architecture/Map_Generation]], [[Architecture/Map_Archetypes]]).
- [ ] 6. `AssetPipeline/Guides/SHIP_AUTHORING_FROM_BLENDER` — the note the Blender work follows. Written from the donor code in the table above plus the four donor guides:
  - Blender scene: units, forward and up axis, origin, mesh split, naming.
  - One empty per hardpoint, by type (weapon mount with caliber and arc, point defense, engine, shield generator, hangar, tractor) → every one becomes a health target.
  - Weapon power beacon positions (red light while `BoostWeaponPower` is on).
  - Shield: what `ShieldHullBaker` needs from the hull mesh.
  - Engines: glow and plume anchors.
  - Textures: light overlay and emission rules, AO on UV2, team color mask.
  - FBX export settings; then the Unity steps in order (import, gameplay size, prefab contract, bakers, data, definition, preview, wreck, icon) and which are manual until `Ship From Model` exists.
  - A checklist the agent runs before export.
- [ ] 7. First ship in Blender from a mockup, following note 6 → `.blend` + FBX under `Assets/Art/Models/Ships/<Name>/` in the target. Needs: the mockup folder from the user and the Blender MCP connected.

## Phase 2 — starts when the package compiles in an empty project

- [ ] 8. Install the package and the listed git packages in the target; 0 compile errors.
- [ ] 9. Base systems + menu, loading and battle scenes: target-owned copies of the three scenes and the startup prefab with the target's data assigned. Needs the setup command (plan 07) or one manual pass that the setup command is then written from.
- [ ] 10. One battle map: one planet copied from the donor as the target's own content under a neutral name, with asteroids, nebula fog and dust. Asteroid prefabs (`RockyAsteroid01–10`, `AsteroidFieldVolume`) count as donor content today → move to the package's shared set first.
- [ ] 11. First ship from step 7 as a playable unit: prefab contract, hardpoints, beacons, shield, bakers, data, definition.

## Edge Cases

- Mockups show weapons the rules do not allow for the ship's size class → the caliber rule wins; change the loadout, not the rule.
- A hardpoint left out of health is forbidden, also when a mockup has decorative guns: either a health target or plain mesh detail.
- Imported meshes are single-sided → back-face effects leave gaps; check shield and glow from several angles.
- Package is ~800 MB; 560 MB = 15 baked nebula textures. The target gets all of them until the package splits optional art.
- Vendor code and art inside the package keep donor GUIDs → never import the same vendor asset into the target separately.
- Two Unity Editors open (donor + target) → every Unity CLI call names its project.

## Verification

- Phase 1: a new agent session opened in the target loads `CLAUDE.md`, reaches every MCP server, and can answer "where do I put a weapon hardpoint" from the target vault alone.
- Step 7: the pre-export checklist of note 6 passes; FBX imports in Unity with the expected node names.
- Phase 2: defined in [[TODOs/Refactoring/RTS_Core_SDK/10_Proof_Project]].
