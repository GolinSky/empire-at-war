---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - synthesis
---
# S1 Consolidated Map — Facades (F)

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/S1_Consolidated_Map]]. Evidence: [[TODOs/Refactoring/Clean_Architecture_Review/03_Entity_Core - Facade Audit]], plans 05, 08, 11, 15, Q3. **This is the list the user asked to see before any facade suffix/prefix rule is approved.**

## Summary

- **64 facade interfaces + 1 facade class** (re-scanned 2026-12-02: interfaces deriving `IEntityFacade` transitively, production code). Matches the audit.
- Proposed renames: **16** (11 interfaces, 5 classes) + 1 merge + 1 delete group; 51 interfaces unchanged (13 + 51 = 64). **Approved: 2 renames/merges** (`ISquadron → ISquadronFacade`; `IWeaponReachFacade` merged into `IUnitCombatObserverFacade`, stations implement it) + the tooltip-facade deletion (Q6 Q11 B). Every other rename: **needs user approval**.
- New names checked: all free in `Assets/Scripts` (declaration scan 2026-12-02).
- Rule the renames would establish (audit proposal, **not approved**): `I<Capability>Facade`; `Observer` = read-only, `Replica` = network hook (`I<Capability>ReplicaFacade`), `Save` = save hook; no `Entity` prefix (exception `IEntityTransformFacade`); no `Ship` prefix when another unit kind implements it.
- Move: every facade leaves `Entities/BaseEntity/EntityFacades` for its owner feature in W5-a (decision after batch 1). Renames go in W3 after approval.
- Callers = production files naming the type, excluding the declaration file, **including implementers** (whole-word text scan). Tests = test files naming it.

> [!important] Status update 2026-12-02 (night) — overrides the status column below
> The user saw this list and approved **every rename in it**, exactly as proposed (`IHealthFacade → IDamageableFacade`, `IHealthDamageFacade → IDamageObserverFacade` included). Read every "needs user approval" below as **approved**.
> One exception: the `IWeaponReachFacade` merge into `IUnitCombatObserverFacade` is **dropped** by the user; both facades stay (waves note W8-n). It is not a rename; it would make stations pass 25 "is a mobile combat unit" checks in AI, repair and threat code.

## Renames proposed (need approval unless marked)

| Current                                           | Proposed                                                                                | Owner            | Reason in plain words                                            | Callers prod / tests     | Status                                             | Source           |
| ------------------------------------------------- | --------------------------------------------------------------------------------------- | ---------------- | ---------------------------------------------------------------- | ------------------------ | -------------------------------------------------- | ---------------- |
| `ISquadron`                                       | `ISquadronFacade`                                                                       | Squadrons        | it is a facade but lacks the suffix                              | 14 / 7 (3 fakes)         | **approved**                                       | decision 01–03   |
| `IWeaponReachFacade`                              | merged into `IUnitCombatObserverFacade`                                                 | Combat           | one combat read facade; stations implement the merged one        | 2 / 0                    | **approved**                                       | decision 01–03   |
| `IEntityDestroyFacade`                            | `IDestroyFacade`                                                                        | Health           | `Entity` prefix adds nothing                                     | 4 / 1                    | needs user approval                                | audit, 08        |
| `IEntityHighlightFacade`                          | `IHighlightFacade`                                                                      | Orders/Selection | same                                                             | 3 / 1                    | needs user approval                                | audit            |
| `UnitHighlightFacade` (class)                     | `HighlightFacade`                                                                       | Orders/Selection | match its interface                                              | impl                     | needs user approval                                | audit            |
| `IEntitySelectionFacade`                          | `ISelectionFacade`                                                                      | Orders/Selection | `Entity` prefix adds nothing; also make `SelectionType` get-only | 11 / 9                   | needs user approval                                | audit            |
| `IEntitySelectionObserverFacade`                  | `ISelectionObserverFacade`                                                              | Orders/Selection | same                                                             | 3 / 1                    | needs user approval                                | audit            |
| `IHangarCommand`                                  | `IHangarFacade`                                                                         | Squadrons        | `Command` is the old word for facade                             | 7 / 2                    | needs user approval                                | audit, 09        |
| `IHealthFacade`                                   | `IDamageableFacade`                                                                     | Health           | it only applies damage; "health" suggests reading health         | 18 / 7                   | needs user approval                                | audit, 08        |
| `IHealthDamageFacade`                             | `IDamageObserverFacade`                                                                 | Health           | read-only damage events → `Observer` suffix (optional in audit)  | 5 / 1                    | needs user approval                                | audit, 08        |
| `IReplicaDeathFacade`                             | `IDeathReplicaFacade`                                                                   | Health           | network hooks put `Replica` last                                 | 3 / 0                    | needs user approval                                | audit, 08, 17    |
| `HealthReplicaDeathFacade` (class)                | `DeathReplicaFacade`                                                                    | Health           | match its interface                                              | impl                     | needs user approval                                | audit            |
| `IShipAbilityFacade`                              | `IAbilityCasterFacade`                                                                  | Abilities        | squadrons implement it too; members all kept (Q3 ↺)              | 67 / 12                  | needs user approval                                | audit, 11; Q3 Q9 |
| `IShipAbilityCastFacade`                          | `IAbilityCastFacade`                                                                    | Abilities        | squadrons implement it too                                       | 3 / 0                    | needs user approval                                | audit, 11        |
| `ShipCombatObserverFacade` (class)                | `UnitCombatObserverFacade`                                                              | Combat           | squadrons register it too; matches interface                     | impl                     | needs user approval                                | audit, 05        |
| `ShipVisionFootprint` (class)                     | `ShipVisionFootprintFacade`                                                             | Vision           | missing suffix                                                   | impl                     | needs user approval                                | audit, 15        |
| `ShipMarqueeHull` (class, direct `IEntityFacade`) | `ShipMarqueeHullFacade`                                                                 | Orders/Selection | missing suffix                                                   | 1 (`SelectionQuery:381`) | needs user approval                                | audit, 12        |
| `IEntityTooltipFacade` + 5 `*TooltipFacade`       | deleted; UI builds tooltips from facades; +1 new health-tooltip facade (name not given) | Ui               | 5 Battle files name UI types                                     | 6 / 0                    | approved (Q6 Q11 B, confirm vs Q5 done: Q5 agrees) | Q6, Q5           |

- Optional split, **not decided**: plan 11 `IAbilitySlotsFacade { Slots; EntityId }` as the read side of `IAbilityCasterFacade` (~11 files change one type name). Q3 only decided "keep all members".
- Structural edits, **not renames**: `IUnitOrderReplicaFacade : IUnitOrderObserverFacade` (audit, not decided); `IStructureKindFacade` gains `TypeId` and is registered on `MiningFacility`, `IStructureSaveFacade` drops `Kind`/`TypeId` (**approved**, Q2 Q7 → W5-d); `IMoveFacade.MoveTo(Vector2)` deleted (D, W1).

## Unchanged facades (51 interfaces)

| Facade | Owner | Callers prod / tests | Note |
|---|---|---|---|
| `IAbilityFacingFacade` | Abilities | 3 / 2 | move |
| `IAttackFacade` | Orders | 11 / 4 | exposes `PaceCluster` by design |
| `IAttackMoveFacade` | Orders | 5 / 2 | — |
| `ICombatModifiersFacade` | Combat (type `CombatModifiers` → Shared) | 19 / 12 | no read-only split (Q3) |
| `ICompositeBeamFacade` | Abilities | 3 / 1 | moves from `Entities/Ship/Abilities` |
| `IConstructionFacade` | Structures | 5 / 0 | `Completed` event proposed (plan 10, not decided) |
| `IDefendPlatformTypeFacade` | Structures | 3 / 2 | — |
| `IEntityTransformFacade` | Shared | 78 / 30 | keeps `Entity` prefix (AGENTS) |
| `IFocusFireFacade` | Orders | 5 / 2 | — |
| `IFogVisibilityFacade` | Vision | 18 / 9 | — |
| `IGravityWellEmitterFacade` | Abilities | 3 / 1 | — |
| `IGuardFacade` | Orders | 5 / 2 | — |
| `IHangarAirWingFacade` | Squadrons | 4 / 0 | impl may move to `HangarAirWing` (plan 09, E) |
| `IHangarSaveFacade` | Squadrons | 2 / 0 | narrow `Restore` signature (plan 09, not decided) |
| `IHardPointAttackFacade` | Orders | 6 / 1 | — |
| `IHardPointsFacade` | Health | 9 / 1 | — |
| `IHuntFacade` | Orders | 5 / 2 | — |
| `IMiningFacilityFacade` | Structures | 9 / 3 | — |
| `IMoveFacade` | Orders | 15 / 5 | loses `MoveTo(Vector2)` |
| `INavigationFootprintFacade` | Navigation | 11 / 8 | — |
| `IPlayerBaseFacade` | Structures (SpaceStation) | 2 / 5 | `IsPlayerBase()` → SpaceStation (decision) |
| `IProductionBaseFacade` | Economy | 3 / 1 | — |
| `IRepairSourceFacade` | Health | 5 / 3 | repair target contract kept (decision) |
| `IRepairableFacade` | Health | 3 / 3 | — |
| `IReplenishWingmenFacade` | Squadrons | 3 / 0 | — |
| `IRetreatFacade` | Orders | 5 / 3 | — |
| `ISFoilsFacade` | Squadrons | 2 / 0 | — |
| `ISecondStationFacade` | Structures | 7 / 2 | — |
| `IShipArrivalFacade` | Navigation | 4 / 1 | — |
| `IShipAutoPowerFacade` | Abilities | 9 / 1 | — |
| `IShipEngagementFacade` | Orders | 2 / 1 | `NoteOrderKept` telemetry smell (plan 16) |
| `IShipRouteReplicaFacade` | Navigation | 4 / 0 | network hook |
| `IShipSpeedFacade` | Navigation | 3 / 0 | telemetry hook; `ShipSpeedSample` moves with it |
| `ISquadronFighterSpreadFacade` | Squadrons | 3 / 1 | — |
| `ISquadronMembersFacade` | Squadrons | 2 / 1 | — |
| `ISquadronTargetMarkFacade` | Squadrons | 2 / 0 | — |
| `IStationDurabilityFacade` | Structures | 2 / 1 | — |
| `IStationHullFacade` | Structures | 6 / 3 | — |
| `IStationLevelFacade` | Structures | 5 / 1 | — |
| `IStopFacade` | Orders | 5 / 2 | — |
| `IStructureKindFacade` | Structures | 6 / 2 | + `TypeId` (approved, W5-d) |
| `IStructureSaveFacade` | Persistence hook | 6 / 0 | − `Kind`/`TypeId` (approved, W5-d) |
| `IUnitCombatObserverFacade` | Combat | 10 / 3 | absorbs `IWeaponReachFacade` (approved) |
| `IUnitExplosionFacade` | Health | 5 / 2 | — |
| `IUnitOrderObserverFacade` | Orders | 26 / 11 | — |
| `IUnitOrderReplicaFacade` | Orders | 4 / 1 | derive from observer (not decided) |
| `IUnitSaveFacade` | Persistence hook | 6 / 0 | — |
| `IUnitTypeFacade` | Shared | 28 / 11 | — |
| `IVisionFootprintFacade` | Vision | 7 / 5 | impl renamed above |
| `IWaypointMoveFacade` | Orders | 6 / 3 | — |
| `IWeaponTargetReplicaFacade` | Combat | 5 / 0 | network hook |

- Not merged on purpose (audit): the 7 order facades; callers use subsets, 6 test fakes implement 1–2.
- Hot-path condition (Q7 P18, P21): facade list order = registration order; hot facades (`ICombatModifiersFacade`, `IEntityTransformFacade`, health) keep their positions when bindings are split.
