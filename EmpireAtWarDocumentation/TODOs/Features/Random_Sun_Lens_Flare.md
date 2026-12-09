---
category: Features
status: in-progress
created: 2026-12-09
updated: 2026-12-09
---
# Random Sun Lens Flare

## Goal

- Each battle shows one lens flare on the battle sun, picked from a list of flare assets.
- Same battle → same flare: after save/load and on every online client.
- No new system: extend the existing sun owner.

## Current state (verified 2026-12-09)

- Sun: `Assets/Prefabs/Light/Directional Light.prefab`, nested in `Assets/Prefabs/View/LifetimeScopes/SceneContext.prefab`.
- The light prefab has `LensFlareComponentSRP` → `Assets/Settings/Render Pipelines/Lens Flares/Sun.asset` (6 elements, `useOcclusion` 0, `allowOffScreen` 0, intensity 1).
- Committed `SceneContext.prefab` removes that component (`m_RemovedComponents`). Working tree restores it (uncommitted, user edit) → flare is live only in the working tree.
- `Lens Flares/` folder is untracked; it holds 1 flare asset (`Sun.asset`) + 3 textures (`Ring`, `PartialRIng`, `Shimmer`).
- `BattleAtmosphere` (`Battle/Map/Environment`, on `SceneContext` → `Planet Atmosphere`) already owns the sun: `Apply(PlanetAtmosphere)` writes sun colour, intensity, ambient, grade.
- `PlanetAtmosphereApplier` (`Battle/Map`, plain C#, `IObserver<BattleMap>`) calls `Apply` once per battle.
- `BattleDefinition.Map.Seed`: random per battle (`SkirmishPreset.NewMapSeed`), saved in `SkirmishSetupSave.mapSeed`, already injected into `BattleMapLoader`.
- All 6 URP assets: `m_SupportDataDrivenLensFlare: 1`.
- No C# names `LensFlareComponentSRP` or `LensFlareDataSRP` today.
- 57 planet prefabs carry their own `LensFlareComponentSRP` with the package `Default Lens Flare (SRP)` → not part of this plan.

## Decision

- **Chosen:** flare list in `PlanetAtmosphereSettings`; `PlanetAtmosphereApplier` picks by map seed; `BattleAtmosphere` writes it to the sun's `LensFlareComponentSRP`.
- Why: `BattleAtmosphere` is the only writer of the sun; 0 new types; one write at battle start; seed needs no save or network data.
- Avoid: a new `SunFlare*` system or a script on the light prefab (second owner of the sun); `UnityEngine.Random` / static `System.Random` like `MatchNebula` (flare changes after load, differs per client).
- Flow: `BattleDefinition.Map.Seed` → `PlanetAtmosphereSettings.GetSunFlare(seed)` → `BattleAtmosphere.Apply(atmosphere, flare)` → `sunFlare.lensFlareData`.

## Decisions (2026-12-09)

- D1 Pool: one list for all planets. Proposed default, used without a user answer → reopen if a per-biome list is wanted (`PlanetAtmosphere.SunFlares`).
- D2 Flare assets (user): `Sun.asset` + `Packages/com.unity.render-pipelines.core/Runtime/RenderPipelineResources/Default Lens Flare (SRP).asset` (guid `bd7eaf3bd49c39f4cb77bd809459aa72`), in that order.
- D3 Quality: flare on at all 6 quality levels. Proposed default, used without a user answer.

## Implementation

1. `PlanetAtmosphereSettings`: `[SerializeField] private LensFlareDataSRP[] sunFlares`; `IReadOnlyList<LensFlareDataSRP> SunFlares`; `GetSunFlare(int mapSeed)` → `sunFlares[(int)((uint)mapSeed % (uint)sunFlares.Length)]`.
2. `BattleAtmosphere`: `[SerializeField] private LensFlareComponentSRP sunFlare`; `Apply(PlanetAtmosphere atmosphere, LensFlareDataSRP flare)` adds `sunFlare.lensFlareData = flare`.
3. `PlanetAtmosphereApplier`: add `BattleDefinition battle` to the constructor; `UpdateState` passes `_settings.Atmospheres.GetSunFlare(_battle.Map.Seed)`.
4. `SceneContext.prefab` (Unity API, never by hand): bind `BattleAtmosphere.sunFlare` to the nested light's `LensFlareComponentSRP`. Needs the restored component committed first.
5. `PlanetAtmosphereSettings.asset`: fill `sunFlares`; `SetDirty` + `SaveAssets`.
6. One `unity recompile --json` after steps 1–3; console check.

## Edge Cases

- `MapSpec.Seed` is used only by `MapType.Full`; another map type with seed 0 → always entry 0.
- Negative seed → `uint` cast keeps the index in range.
- Empty `sunFlares` → divide by zero at battle start; the test below guards the asset.
- `useOcclusion` 0 → the flare shows through ship hulls and the planet; unchanged by this plan.
- `RealEntityCompositionTests` instantiate `SceneContext.prefab` without the scene → `sunFlare` must be a prefab value, not a scene override (rule from [[Done/Features/Planet_Biome_Atmosphere_Plan]]).
- Cost: 1 draw per flare element; no occlusion pass. Unmeasured; each new asset's element count sets the cost.

## Tests (category `Map`, plus `Core` for `SerializedReferenceTests`)

- `PlanetAtmosphereTests.View_AppliesSunAmbientAndGrade`: bind `sunFlare`, assert `lensFlareData` is the passed asset.
- New: `SunFlares` not empty, no null entry; `GetSunFlare` returns the same asset for the same seed and an entry of the list for negative, 0 and large seeds.
- `SerializedReferenceTests`: add `BattleAtmosphere.sunFlare`.
- Review only: `RealEntityCompositionTests` (`Composition`), `DependencyDirectionTests` (`Battle/Map` → `Battle/Flow` already exists in `BattleMapLoader`).

## Files

- `Assets/Scripts/Battle/Map/PlanetAtmosphereSettings.cs`
- `Assets/Scripts/Battle/Map/PlanetAtmosphereApplier.cs`
- `Assets/Scripts/Battle/Map/Environment/BattleAtmosphere.cs`
- `Assets/Scripts/Tests/Editor/Map/PlanetAtmosphereTests.cs`, `Assets/Scripts/Tests/Editor/Core/SerializedReferenceTests.cs`
- `Assets/Prefabs/View/LifetimeScopes/SceneContext.prefab`
- `Assets/Settings/Data/Models/Map/PlanetAtmosphereSettings.asset`
- `Assets/Settings/Render Pipelines/Lens Flares/*.asset`

## TODO

- [x] D2 answered by the user; D1 and D3 use the proposed defaults.
- [x] Flare assets: 2 entries (D2).
- [x] Code steps 1–3; `unity recompile --json` → 0 errors, 0 warnings.
- [x] Prefab + settings asset (steps 4–5) through the Unity API; persisted on disk.
- [x] Tests authored: `PlanetAtmosphereTests` (`View_AppliesSunAmbientAndGrade` updated, `SunFlares_HaveSeveralDistinctAssets`, `GetSunFlare_IsStableAndInListForSeed` ×6 seeds), `SerializedReferenceTests` + `BattleAtmosphere.sunFlare`.
- [ ] Run `Map`, `Core`, `Composition` (`RealEntityCompositionTests`): not run (tests only on request).
- [ ] User in-game look: flare differs between battles, same after load.

## Outcome (2026-12-09)

- Commit `f87e86cdf`. No deviation from the plan; 0 new types.
- `SceneContext.prefab`: `BattleAtmosphere.sunFlare` → stripped `LensFlareComponentSRP` `&4183596769105335699` of the nested `Directional Light`; `m_RemovedComponents: []` (flare component restored) is in the same commit.
- `PlanetAtmosphereSettings.asset` `sunFlares`: `69ffd98bf7a2a4bf9a1217c6d30c381d` (Sun), `bd7eaf3bd49c39f4cb77bd809459aa72` (package default).
- `Lens Flares/` folder (Sun.asset + `Ring`, `PartialRIng`, `Shimmer` textures, LFS) is now tracked.
- 2 flares → a battle shows one of 2 looks; more variants = add assets to `sunFlares`, no code.
- Console after the asset script: 145 `_MainTex` material errors from another session's `eval.cs`; none from this change.
- Seen, not changed: `SceneContext.prefab` still stores `m_EditorClassIdentifier` `EmpireAtWar.Components.Environment.BattleAtmosphereView` for `BattleAtmosphere`; `PlanetAtmosphereSettings.Get` has one-line `if` bodies without braces.
- Reusable guidance: none new; the prefab-value rule is already in [[Done/Features/Planet_Biome_Atmosphere_Plan]].
- Stays in `TODOs/`: related tests not run.
