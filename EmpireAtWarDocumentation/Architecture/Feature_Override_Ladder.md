---
type: engineering-reference
system:
  - architecture
  - sdk
created: 2026-12-25
verified: 2026-12-25
verification: Read against live source at 64b1ed0b2; game-assembly samples
  compiled against RtsCore; not played in a battle.
---
# Feature Override Ladder

How one game changes behaviour without editing the package. Package = `Assets/Scripts` (`RtsCore`). Game = its assets + its own assembly (here `Assets/Game`, `EmpireAtWar.Game`). Plan → [[TODOs/Refactoring/RTS_Core_SDK/08_Feature_Override]].

## Rules

- Use the first rung that works: data → prefab → extension type → module copy.
- Game code sees only `public` members of `RtsCore`; `internal` is open to `RtsCore.Editor` and `EmpireAtWar.Tests` only.
- A new hook in the package needs a game that uses it now ([[Rules/CODE_RULES]] → `Design`).

| Rung | Today |
|---|---|
| 1 Data | works |
| 2 Prefab | works for everything loaded by key; not for prefabs set directly in a field |
| 3 Extension type | works: abilities, shot effects, save steps, scope registrations. Not: hint conditions, battle modes |
| 4 Module copy | not built |

## Rung 1: data

| Change | Asset |
|---|---|
| Start factions, planets, tutorial battle, hull strike damage | `GameDefaultsData` |
| Parts off for the whole game (super weapons, capture sites, mining, economy, fog, platforms, research) | `GameFeaturesData` → `BattleFeatures` |
| Faction roster, research, structures, super weapons, AI fleet | `FactionCatalog`, `FactionDefinition` (`fleetJobs` → `FleetJobsData`) |
| Ships, squadrons | `UnitCatalog`, `ShipDefinition`, `SquadronDefinition` + `ShipData` / `SquadronData` |
| Weapons, families, damage matrix | `WeaponsData`, `DamageMatrixData` |
| Planets, map tuning | `PlanetCatalog`, `PlanetDefinition`, `MapArchetype`, `MapGenerationSettings` |
| Platforms, mining facilities, super weapons, research | `DefendPlatformCatalog`, `MiningFacilityCatalog`, `SuperWeaponCatalog`, `ResearchDefinition` |
| Abilities of an existing kind | row in `ShipAbilityCatalog` |
| Tutorial lessons from existing conditions | `HintTrack`, `HintLesson`, `HintDefinition` |

Example, a second weaker superlaser:

1. `ShipAbilityCatalog`: new row, free number, new `key`, settings `SuperlaserSettings`, lower `damage`.
2. `ShipData.abilities`: add the number. `ShipSfxData.abilities`: add a sound row.
3. `unity command rts_core_validate_content`.

- Fixed in code: `EnemyAiDifficultyProfile` (4 difficulty tables), `MapArchetypeKind` (7 kinds), `BattleFeatures`, `SiteFacilityType`.

## Rung 2: prefab

- `AddressableHandleLoader.ResolveKey` → `AssetMappingData.GetAssetKey(key)`: mapped key → that asset's GUID; no row → the key itself as an Addressables address.
- Battle preloads and later loads use the same loader → one row covers both.
- `UiService.CreateUi<T>()` loads key `typeof(T).Name`. Example, an own look for `CoreGameUi`:

1. Copy `CoreGameUi.prefab` into the game; keep the `CoreGameUi` component on the root.
2. Make the copy Addressable; `AssetMappingData`, row `CoreGameUi` → the copy.
3. Open the screen: no code changes.

- Limits:
  - Root must carry the requested component, else `MissingComponentException`. All its serialized fields must stay bound.
  - `Assets/Add to Asset Mapping` refuses a key that maps to another asset → change the row in the Inspector.
  - `LoadComponent<T>` accepts a subclass, so a prefab can carry a game subclass of an unsealed screen (`CoreGameUi`, `ShipUi`, `SettingsUi`). Most screens are `sealed` (`EndGameUi`, `HintUi`, `TooltipUi`) → look only.
  - The presenter stays the package's.
- Effects: weapon shots → `shotPrefab` / `beamPrefab` in `WeaponsData`; wrecks → `UnitWreckData.prefab`. These are references, not mapping keys.
- Not reachable by key: effects set in `BattleScope` fields (`hardPointExplosion`, `impactEffectPrefab`, `unitExplosionPrefab`, `firingHaze`). Needs the game's own copy of the battle scene.

## Rung 3: extension type

| Type | Today | Why |
|---|---|---|
| `ShipAbilitySettings` + `IShipAbility` | works | `[SerializeReference]` field; `ShipAbilityFactory` calls `Settings.CreateAbility`; the type picker lists every loaded assembly |
| `ShotEffect` | works | `WeaponsData` fields take any `ShotEffect`; `ShotEffectPool` uses the base type |
| `ISaveMigrationStep` | works | `SaveMigrationSteps` takes the list; 3 steps in `Assets/Game/Saves` |
| `GameInstaller` | works for project, main menu, battle scopes | set on `ProjectScope`; `EmpireAtWarInstaller` |
| `IHintCondition` | no | `HintConditionId` enum + switch in the sealed `HintConditionFactory` |
| `IBattleMode` | no | `GameMode` enum + switch in `BattleModes.Create` |

```csharp
[Serializable]
public sealed class SlowSettings : ShipAbilitySettings
{
    [SerializeField] private CombatStatModifier modifier;
    public CombatStatModifier Modifier => modifier;
    public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) => new SlowAbility(this);
}
```

- Ability rules are optional interfaces on the settings: `IShipAbilityTargetRule`, `IShipAbilityAutoUseRule`, `IShipAbilityReadiness`, `IShipAbilityDamageEstimate`.
- Ability limits:
  - `ShipAbilityDependencies` is a fixed set of services; a game service cannot be passed in.
  - `AbilityUnitParts` is a fixed list of hull parts.
  - `ShipAbilityTooltipContent` shows only range, duration and cooldown for an unknown kind; `UnitCombatProfileCatalog` rates only `SuperlaserSettings`.
  - Balance window: unknown kind → its numbers and switches, no range limits (`64b1ed0b2`).
- `BoltShot` prefabs are drawn by `BoltFlightBatch`: a subclass changes data only, not the drawing. A shot with its own drawing derives from `ShotEffect`.
- Save steps cover abilities, hangars and ship sellers; any other save change needs a new method on the interface.

### Replacing a battle service

- VContainer gives a single dependency the last registration, and `InstallBattle` runs last:

```csharp
public override void InstallBattle(IContainerBuilder builder) =>
    builder.Register<HoldZonesRule>(Lifetime.Singleton).As<IBattleOutcomeRule>();
```

- Applies to every mode → inject `BattleDefinition` and check `Mode`.
- The package class stays registered: it still ticks, stays in `IReadOnlyList<T>`, and consumers of the concrete type still get it. Safe for passive rules (`IBattleOutcomeRule`), not for `VisionService`.
- Player services (economy, AI, hints) register in the child scopes `HumanPlayerScope` / `AiPlayerScope` → no game hook; a battle registration does not win there.

### What the missing two need

- Hint condition: a condition object on `HintDefinition` / `HintLesson` (`[SerializeReference]`) or a game factory asked for unknown ids, plus access to the services the 27-parameter factory holds.
- Battle mode: mode id instead of `GameMode`, a registration list, and mode data for menu entry, `BattleSetupSave`, preload, music and end screen. Today they compare `GameMode` members.

## Rung 4: module copy (design note, not built)

- Needs: a way to leave the package registration out. `BattleScope` creates its 4 modules itself; player scopes have no game hook.

| Copy | Size | Must implement | Blocks today |
|---|---|---|---|
| Vision | 35 files, 2,107 lines | `IVisionService` (used in every battle feature), `ITeamContacts`, `IRadarComponent`, `IRadarModelObserver`; facades `IFogVisibilityFacade`, `IVisionFootprintFacade` | below |
| Tutorial | 94 files, 4,635 lines | `IHintPresenter`, `IHintService`, `IHintProgressRepository` | below |

- Vision blockers:
  - 4 classes take the concrete `VisionService`: `EnemyBaseFogLift`, `SpectatorFogLift`, `HostVisionRevealSender`, `ClientVisionRevealReceiver` → need an interface with `SetFogLifted`, `SetReplicaReveal`, `CopyActiveReveals`, `ForgetReveals`.
  - `EntityBindings` holds the concrete `FogVisibilityComponent` and `RadarComponent` of every unit prefab; `EntityFeatureBindings` creates `RadarModel`; `MiniMapFogMask` uses `FogMaskGrid`.
  - `RadarScanService` uses the internal `BattleProfilerMarkers`.
  - Smallest useful cut: replace `VisionService` only, keep fog drawing and radar.
- Tutorial blockers: registered in `HumanPlayerScope`; `TutorialSetupHintsUiController` creates `HintUi`; saves store `HintProgress`. No `Battle` code names it, so it is the easiest first copy.

## Edge Cases

- A copy gets no package fixes → note the package version in its files.
- Vision and radar are hot paths → keep jobs, layout and call frequency ([[Rules/BATTLE_PERFORMANCE_GUIDELINES]]).
