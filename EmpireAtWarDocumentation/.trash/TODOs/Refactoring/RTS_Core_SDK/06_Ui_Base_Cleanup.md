---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - ui
---
# 06 UI Base Cleanup

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs → [[TODOs/Refactoring/RTS_Core_SDK/01_Seam_Cuts]]. Read first: [[Rules/UI_UX_GUIDELINES]], [[Rules/UI_CODE_BUILD_GUIDE]].

## Goal

- `Ui/Base` is a reusable MVP base: `BaseUi`, `UiController`, `UiService`, popups, tooltips, fade, cancel routing.
- It names no Battle, Menu, Hud, DOTween or MPUIKit type → moves into the package (`RtsCore.Ui`).

## Facts (verified 2026-12-24)

- `Ui/Base`: 86 files, ~70 clean. Project imports found: `Battle.Entities` 9, `Battle.Economy` 6, `Battle.Players` 6, `Battle.Map` 4, `Battle.Health` 4, `Ui.Menu.Skirmish` 2, `Ui.Menu.Online` 2, `Platform.Camera.Cinematic` 1.
- `UiService.CreateUi<TUi>()` loads `typeof(TUi).Name` through the asset service → every screen needs a prefab + address. Unchanged by this plan.

## Steps

- [ ] 1. Move out 16 game files: `Popups/PlanetSelection*` (3) → `Ui/Menu/Skirmish`; `Popups/SteamInvite*` (2) → `Ui/Menu/Online`; `UnitLabels` + 10 unit tooltip files (`EntityTooltipContent`, `HealthTooltipStats`, `ShipAbilityTooltipContent`, `UnitMatchupResolver`, `UnitRosterTooltips`, `UnitSheet`, `UnitSheetCatalog`, `UnitStatRows`, `UnitTooltipContent`, `WorldTooltips`) → `Ui/Hud/Shared`. Move-only commit.
- [ ] 2. `UiSlot` (13-value enum, fixed array) → slots declared by the HUD layout prefab; `UiService` keeps a slot → parent map. `UiPlacement` HUD specifics → `Ui/Hud`.
- [ ] 3. `TooltipContent.PopulationCost` → generic rows; the unit sheet fills them.
- [ ] 4. `IHudVisibility` → `Ui/Base` (from `Platform/Camera/Cinematic`).
- [ ] 5. DOTween out of base: `FadeUi`, `HudButtonAttention`, `UiRejectBlink` → `Ui/Hud/Shared` (template). `Fade` stays in base only if it runs without DOTween.
- [ ] 6. MPUIKit out of base: `Widgets/UiHighlight` → `Ui/Hud/Shared`.
- [ ] 7. `SkirmishUiRoutePosition`, `TutorialAnchorId` → their features.
- [ ] 8. Add `Ui/Base` to the R8 `Sdk` list (plan 01) → 0 exceptions. Then move into the package (plan 02 mechanics).

## Edge Cases

- Type renames change Addressables keys → none planned; moves only. `UiLoadKeyAddressablesTests` guards it.
- Step 2 touches every HUD screen's parent → saved prefab read-back for each; user opens each screen once in game.
- Paid UI art (SCI-FI UI Pack, `CoreGameHud` fonts) stays in the game; the starter needs its own neutral skin (plan 07).

## Verification

- `unity recompile --json`; `Ui`, `Core` categories on user request.
- User: production panel, ship panel, pause, end game, settings, skirmish setup, one tooltip of each kind.
