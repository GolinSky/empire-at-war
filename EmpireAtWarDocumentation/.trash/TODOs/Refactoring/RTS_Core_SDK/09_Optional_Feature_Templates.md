---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - templates
---
# 09 Optional Feature Templates

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs → [[TODOs/Refactoring/RTS_Core_SDK/07_Starter_Project]] (export script).

## Goal

- Each optional feature has an export manifest. A new game pulls a feature when it needs it, then owns the copy.
- Export on demand: write a manifest only when a game asks for the feature.

## Catalog

| Feature | Files | Needs | Stays behind |
|---|---|---|---|
| Squadrons + hangars | `Entities/Squadrons` 71, `Shared/Markers` 14 | starter | S-foils |
| Abilities | `Abilities` root + `AutoPower` ~57, 3–4 sample effects | starter | ~50 named effects, superweapons |
| Economy + production | `Economy` root + `Production` ~40, production HUD | stations | dock shop, heroes |
| Research | `Economy/Research` 8 | economy | – |
| Reinforcement | `Economy/Reinforcement` 26, `Map/Zones` 11 | economy | 155 per-unit preview prefabs |
| Capture sites | `Map/Capture` 5, `Map/CaptureSites` 29, build screen | economy, structures | site builders with hardcoded models |
| Defend platforms, mining | 9 + 10 + `Structures` 6 | capture sites | 11 platform types |
| Map generation | `Map/Generation` 33, `Hazards` 12, `Environment` 14 | level contract | 57 planets |
| Enemy AI | `EnemyAi` 295 (45.8k lines) | stations, zones, economy, squadrons, capture sites | fleet-job grades, difficulty numbers |
| Networking + saves | `Platform/Networking` 157 + `Platform/Saves` 39 | Mirror, Steamworks | save migrations, App ID |
| Tutorial | `Tutorial` 94 | HUD anchors | 106 hints, 32 lessons |
| Balance tools | `Editor/Balance` 57, `Editor/BattleSimulator` 29 | combat data classes | – |
| Survival / simulation modes | `Flow` ~23, menus | modules (plan 04) | – |
| Graphics extras | `Platform/Graphics` 20 | URP | FSR/DLSS packages |

## Rules

- A manifest is valid when the export script reports 0 references outside (manifest ∪ package ∪ its `Needs`).
- Networking: messages are exported into the game's namespace; ids are frozen from that game's first release.
- Enemy AI: export only for a space-fleet game with stations and zones. Otherwise write a new AI on the package's `IEntity` + facades; reuse `EnemyAiScheduler`, `ResponseCurve`, `HostileThreatMap` as copied helpers.
- Promotion (parent D5): a template unchanged in the second game → candidate for the package. Candidates today: replication math, `IReplicatedState` registry, wallet/income interfaces.

## Edge Cases

- A feature improved in the new game → port back by hand; no shared source by design.
- Template depends on a later version of the package → manifest records the minimum package version.

## Verification

- Per export: the receiving project compiles; the feature's logic fixtures (exported with it) pass on user request; user checks it in one battle.
