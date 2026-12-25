---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - package
---
# 01 Seam Cuts In Place

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Evidence → [[TODOs/Refactoring/RTS_Core_SDK - Research#Leaks in the future package contracts]].

## Goal

- The package candidate set names no game type. No file moves, no namespace change.
- Proof: new dependency rule R8 with 0 exceptions.

## Steps

- [ ] 1. Add an `Sdk` module list to `Tests/Editor/Core/DependencyModules.txt` (candidate types/folders from Research → `Package (wave 1)`) and rule R8: `Sdk` names nothing outside `Sdk`. Record the first failure list in this note; do not add exception lines.
- [ ] 2. `IEntityStatus`: remove `ShipClass`. New template-side `IUnitClassFacade` (`Battle/Entities/Shared/Facades`) returns it. 40 prod files read `Status.ShipClass` → `GetFacade<IUnitClassFacade>().ShipClass`; hot or per-shot readers cache it at registration.
- [ ] 3. `PlayerSlot`, roster, `ILocalPlayer`, `LineupRules` stay template. Package keeps `PlayerId`, `TeamId`, `OwnerRelation`, `PlayerController`, `IPlayerRelations`, `IMatchSession`, `OfflineSession`. Check these 7 name no `PlayerSlot`.
- [ ] 4. `EntityInstaller`: split. Package part registers entity + locator + lifecycle; template part adds `HealthObserverFacade`, `MiniMapKindFacade`.
- [ ] 5. `DynamicEntityInstaller`: base takes a component list; `EntityBindings` (18 fields) stays template.
- [ ] 6. `LifecycleOrders`: mechanism (`[LifecycleOrder]`) in package; constants file moves to `Composition` (template).
- [ ] 7. `BattleProfilerMarkers` → `Platform/Diagnostics`. `SequenceExtensions` → delete (0 users outside Core).
- [ ] 8. `OrderedLifecycleCoordinator` → no `BattleSystemAttribution` reference: attribution through an interface the template implements.
- [ ] 9. `AssetLifetimeScope` → no `ProjectScope` name; asset service through its interface.
- [ ] 10. `BattleOrchestrator`: move the two simulation-restart methods and the `BattleDefinition`/`IGameFlow` reads to a template collaborator. It stays the only writer of `Time.timeScale`.
- [ ] 11. `NativeArrayBuffer`, `CleanupFailures` → `public`. Remove unused `using` lines in `Entity.cs`, `BattleOrchestrator.cs`, `BattleStartupSequence.cs`.

## Edge Cases

- Step 2 on a batch path (`TargetSelectionCapture` calls `ShipClass.IsStrikecraft()`) → it already holds concrete components; read the class from the template type, not through the facade.
- Step 4/5 change registration code → `BattleScopeTickOrderSnapshotTests` must stay unchanged.
- Step 10 is a behaviour-neutral split; one commit, not mixed with moves.

## Verification

- `unity recompile --json` after each step.
- `DependencyDirectionTests` (R8 = 0), `BattleScopeTickOrderSnapshotTests`, `RealEntityCompositionTests` — on user request.
- User: one skirmish.
