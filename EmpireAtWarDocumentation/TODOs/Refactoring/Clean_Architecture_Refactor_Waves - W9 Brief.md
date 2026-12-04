# W9 Brief

Texts: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W9 Prep]] (§ below) + [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W9 Prep - Project Organization]]; apply their "Live check" blocks first. Start after W8.

## 1. Goal
Refactor rules into `AGENTS.md` and the vault; stale notes fixed; folded plans closed.

## 2. Steps
1. `Editor/RenderAuditOrchestrator` → `RenderAuditCaptureTool`; Serena rename_symbol; `Tools/EditorHub/README.md` lines 48, 51.
2. `AGENTS.md` (Edit), live lines:
   - before 158: `Feature Tree and Module Rules` (§1.1; standing exceptions `ControlGroupAssignmentFlow`, `FactionDefinition`).
   - 168 `*View` line; after 170 `Naming` (§1.2).
   - 193: `IXComponent` has no base interface (§1.3).
   - 206–208: SOLID → Interfaces, High Cohesion, Injection (§1.4).
   - after 228: raycast rule, `SelectionQuery` (§1.5).
   - 235: named lookups; one `Time.timeScale` writer (§1.6).
   - new `Change Safety`, `Hot Paths` (§1.7).
   - 244–254: Project Placement (§1.8).
   - 276–278: File Organization and Conventions (§1.9).
   - 331–352: Test Selection table with live paths (§1.10).
3. `Rules/BATTLE_PERFORMANCE_GUIDELINES`: new `## Refactor conditions` from `Q7_CPU_Hot_Path_Protection`; empire-vault patch_note.
4. `Architecture/PROJECT_ORGANIZATION`: body replaced by the Project Organization draft; write_note.
5. Stale notes per §3.1–3.7 (patch_note): `Multiplayer_Reconnect`, `Enemy_AI_Objectives` (+ `Known AI advantages`), `Map_Archetypes`, `Map_Generation`, `UNITY_JOBS_AND_THREADING_RULES`, `Faction_Scalability`, `Hardpoint_Health_From_Hull_Plan`.
6. 37 reference notes with legacy `Assets/Scripts/{Services,Entities,Components,BaseSystem,Utils}/` paths: one scripted rewrite from S1 Moves; type cases by hand.
7. `Project_Organization_Followup`: step 1 done, keep steps 2–7, add `Assets/TestResults_*.xml` to step 5.
8. Q7 optional CPU wins → one `TODOs/TODOs.md` item each.
9. `Tools/Jenkins/TEST_INVENTORY.md`: fixtures added since W0 + category counts.

## 3. Decisions already made
- Allowed lookups: `SelectionQuery` raycast, `CachedAssetService`, `UiClickListener`.
- `Orchestrator` = a scene's entry point; `TutorialDirector` keeps its name.
- Q7 conditions live in `Rules/BATTLE_PERFORMANCE_GUIDELINES`; `AGENTS.md` links there.

## 4. Stop and ask only if
New dependency exception, behaviour change not in the step, symbol not found.

## 5. Tests at wave end
`Run-EditModeTests.ps1 -Category Core`; `-TestName DependencyDirectionTests`.

## 6. User checks at wave end
- Read the `AGENTS.md` diff; Editor Hub render audit capture still runs.

## Open
- 4th lookup: `HintElementPreviewView.GetComponentsInChildren<Behaviour>` — allow or remove?
- Prep item 4: add any Q8 implicit rules?
- Prep item 5: optional §1.11 in or out?
- Prep item 8: close `Type_File_Split_And_Placement` and `Injection_And_Guard_Conventions`; null guards now or on touch?
- Cheats, `CinematicCamera` still in `Entities/`, `Services/` (H11): table rows?
- `Platform/Assets` also `GameFlow`?
