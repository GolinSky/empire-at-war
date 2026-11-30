---
category: Bugs
status: blocked
created: 2026-11-29
tags:
  - bugs
  - abilities
  - ui
---
# Tractor Beam Not Interactable

## Goal

- Player can press Tractor Beam on every ship that owns it (report: Resurgent, right after spawn).
- Same guarantee for the other hardpoint-bound abilities: Ion Pulse, Sensor Jamming, Fighter Coordination.

## Status

- Blocked: root cause not reproduced. Data and spawn rules are clean (below).
- Needs from user: what the button shows when it fails → see `Repro Questions`.

## Verified 2026-11-29

- Rule: `ShipAbilitySlot.IsAvailable` → `ShipAbilitySettings.HasRequiredSubsystem` → a live hardpoint of `RequiredSubsystem` in `HealthModel.HardPointModels`.
- Audit script over all `ShipData` (ability → required hardpoint → `HealthComponent.ShipUnits`): **0 ships miss a required hardpoint; 0 locked above level 1.**

| Ability | Hardpoint | Ships | Result |
|---|---|---|---|
| `TractorBeam` | `TractorBeam` | Allegiance, Chimaera, Devastator, Executor, ISD I, ISD II, Resurgent, Tector, Titan, Victory I, Victory II, Xyston, Endurance, Liberator, Imperator | OK; 1 hardpoint each, Endurance 2 |
| `IonPulse` | `IonPulseCannon` | Malevolence | OK, 2 |
| `DauntlessSensorJamming` | `SensorArray` | Interdictor SD, Dauntless | OK, 1 |
| `FighterCoordination` | `CommandArray` | none | no ship uses it |

- Ships use the hull budget (`ShipData.UsesHullHardPointBudget => true`) → hardpoint health > 0 at spawn.
- New test `RealEntityCompositionTests.SpawnedShip_EveryAbilityIsPressable` (Resurgent, ISD II): real `ShipFactory.Create` → every slot `IsAvailable` and `CanPress`. **Passed 2/2.**
- `TractorBeamSettings.CanTarget`: BattleCruiser tier 6 → may target tiers 1–5. OK.

## Ruled Out

- Missing or unregistered tractor hardpoint on any ship.
- Hardpoint `unlockLevel` > 1.
- Zero hardpoint health at spawn.
- Hull-tier table missing a class.

## Open Causes (ranked)

1. **Auto power owns the button.** `autoPower: 3` (Target), `canCancel: 1`, `isToggle: 0` → `CanPlayerCancel` false. Auto power fires at the first valid target → 20 s Active + 25 s Recovering, button disabled the whole time, then fires again. Check: `Gameplay.AutoPowerAbilities` on?
2. **Single tractor hardpoint destroyed.** 14 of 15 ships have 1. Destroyed → ability gone for the battle (repair never revives hardpoints). Button shows no cooldown and no reason.
3. **Hazard at the spawn point.** `HazardService` → `AddAbilitySuppression` when `BlocksSpecialAbilities`; skipped only while `IShipArrivalFacade.IsArriving`. Card shows "Abilities Jammed", all abilities grey.
4. **UI only.** Model says pressable, button not: `ShipAbilityBarUi` reuses its group lists; `ShipAbilityButtonUi.Render` runs from `Update`. Not reproduced by reading.
5. **Restored state.** Save load or online replica restores the slot as Recovering / hardpoint at 0%.

6. **Auto power fires during the target pick (added 2026-11-30, confirmed in source, not in game).** Press Tractor Beam → manual hold lasts `manualActionDelay` (`2 s`) → pick takes longer → auto power fires at its own target → the click is rejected, button on cooldown. Fix planned in [[TODOs/Features/Auto_Ability_Target_Coordinator]] (`B1`, Phase 0).

## Repro Questions

- Only Tractor Beam disabled, or Power to Main Batteries too?
- Cooldown number on the button? "Abilities Jammed" on the card?
- Auto power on or off? Skirmish, save load or online client?
- Fresh from reinforcement, or after a fight?

## Implementation (after repro)

1. Extend `SpawnedShip_EveryAbilityIsPressable` to the failing path (reinforcement spawn, save load or replica) until it fails.
2. Fix by cause:
   - 1 → manual press takes priority: let the player cancel or retarget an auto-started Tractor Beam, or exclude it from auto power.
   - 2 → design decision: second tractor hardpoint, higher `healthWeight`, or tooltip "Tractor beam destroyed".
   - 3 → reinforcement spawn avoids ability-blocking hazards, or accept and show the reason.
   - 4 → EditMode UI test on `ShipAbilityBarUi.SetSlots` re-selection.
3. Tooltip states why an ability is disabled (destroyed subsystem / jammed / auto power) → `ShipAbilityTooltipContent`.
4. Data guard: test that every ship ability with `RequiredSubsystem` has that hardpoint in `ShipUnits` at `unlockLevel` 1 (today only `BalanceValidation` checks, in the editor tool).

## Side Findings

- Orphan special hardpoints (hardpoint, no ability): Bothan Assault Cruiser, Nebula, Mandator (TractorBeam ×1), Quasar Fire (TractorBeam ×2), Allegiance, Resurgent, Endurance (CommandArray), Titan (SensorArray). Targetable, do nothing.
- Gladiator, Lupus: 1 `HardPoint` in the prefab not listed in `HealthComponent.ShipUnits`.

## Files

- `Assets/Scripts/Entities/Ship/Abilities/ShipAbilitySlot.cs`
- `Assets/Scripts/Services/ShipAbilities/ShipAbilitySettings.cs`
- `Assets/Scripts/Services/ShipAbilities/Abilities/TractorBeam/`
- `Assets/Scripts/Entities/ShipUi/ShipAbilityButtonUi.cs`, `ShipAbilityBarUi.cs`
- `Assets/Scripts/Services/Hazards/HazardService.cs`
- `Assets/Scripts/Tests/Editor/Core/RealEntityCompositionTests.cs`
- `Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset`
