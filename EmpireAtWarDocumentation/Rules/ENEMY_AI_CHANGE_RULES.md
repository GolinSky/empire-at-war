---
type: engineering-reference
system:
  - enemy-ai
  - architecture
created: 2026-12-08
verified: 2026-12-08
verification: Decided by the user 2026-12-08 after the layers refactor
  (Review/Refactoring/Enemy_AI_Layers_And_Group_States); class names checked
  against live source.
---
# Enemy AI Change Rules

How to tune, modify and extend the enemy AI (`Assets/Scripts/Battle/EnemyAi`) without breaking its structure. Code style: [[Rules/CODE_RULES]]. Structure and history: [[Review/Refactoring/Enemy_AI_Layers_And_Group_States]].

## Rules

1. **Data first.** Unit jobs and grades, faction weights, template counts and difficulty numbers change in their data assets, with no code.
2. **One owner per number.** A threshold lives as a constant in the class that owns the behaviour. Never copy it.
3. **New group behaviour = new state class**, plus its place in the rule order and the state lists. No `if (state == X)` outside the state.
4. **When versus what.** When a behaviour starts or stops is the state's rules and gates. What ships do is its orders. A change touches one.
5. **New team cooperation = new team answer** plus its place in the answer list.
6. **New purchase = new purchase class** plus its place in the tick order. The economy never names a battle state; it reads a fact the state declares.
7. **Layers talk through contracts only:** state facts, the economy observer, the team models.
8. **Every switch gets a hold.** Any new either/or decision uses a hold or commitment timer, so it cannot flip each cycle.
9. **Every behaviour change ships with three things:** a telemetry row through that feature's recorder (fields only added, never renamed), one test of the rule, and a before/after run of `battle_gates.py` on a battle log.
10. **One behaviour change per commit**, never mixed with a refactor.

## Where each rule lands

| Rule | Place |
|---|---|
| 1 | `Assets/Settings/Data/AI/FleetJobs/<Faction>FleetJobs.asset` (job, grade, doctrine weights); the `FleetTemplatesData` asset they reference (counts per tier, `waveSeconds`); `EnemyAiDifficultyProfile` |
| 2 | The state, team answer, purchase or orders class of that behaviour. Other classes read it through that owner |
| 3 | `Group/States/Enemy<Name>State.cs` : `EnemyGroupState`; `_states` and `_rules` in `EnemyGroupStateMachine`; `EnemyGroupStateList` |
| 4 | Start/stop: `Allows`, the state's rules, `MustEnter`, `CanExit`, `MinSeconds`. Ships: `Execute` → `Orders/*` |
| 5 | `Team/Enemy<Name>Answer.cs` : `EnemyTeamAnswer`; order in `EnemyStrategicContextBuilder.TeamAnswersFor` |
| 6 | `Economy/Purchases/Enemy<Name>Purchase.cs`; call point in `EnemyProductionStrategy.EvaluateProduction`; facts on `EnemyGroupState` read through `IEnemyAiStateProvider` |
| 7 | `IEnemyAiStateProvider` (battle → economy), `IEnemyEconomyObserver` (economy → battle), `TeamAiCooperation`, `TeamAiPicture`, `TeamHumanAllies` |
| 8 | `EnemyAnswerHold`, `EnemyTargetCommitment`, a state's `MinSeconds` / `CanExit` |
| 9 | `Enemy<Feature>Recorder`; `Assets/Scripts/Tests/Editor/EnemyAi`; `Tools/BattleAudit/battle_gates.py <yyyyMMdd_HHmmss>` |

## Facts to know before tuning

- Template numbers are **counts per wave**, not ratios: target of a job = count × wave. `SuperHeavy` target = 0 until Anchor and CapitalCarrier stand at their targets, then min(count × wave, owned + offered super-heavy types) (2026-12-08).
- The tier (Poor, Medium, Rich) is the richest template whose bill at the **cheapest** offered grades fits money + income × `waveSeconds`. A bigger template needs a bigger budget.
- `MaxCount` in faction data caps a unit whatever the template wants (Executor 1, Titan 1, Tector 3).
- Purchase cap = live cap × (1 + `EnemyPurchaseMath.RESERVE_FLEETS`). Bought ships above the live cap wait off-map.
- Telemetry is the only view of a real battle: `LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry/<scene>_<time>_ai.csv`. Release builds write fewer row kinds than Development builds.

## Avoid

- A second copy of a threshold "for this one case" → rule 2.
- A special case added to `EnemyShipTaskGroup.Evaluate` or `EnemyGroupStateMachine.Evaluate` → it belongs in a state or a team answer.
- Economy code that compares `EnemyStrategicState` → add a fact to the state.
- Renaming a telemetry field or event → `Tools/BattleAudit` parses them; add fields at the end.
- Tuning by code when a data asset holds the number.
