# Clean Architecture — Agent Checklist

> [!warning] Review guidance only (2026-12-02)
> Used by the module reviews in [[TODOs/Refactoring/Clean_Architecture_Review]]. Not project policy yet. Root `AGENTS.md` wins on every conflict. Rule IDs → [[Rules/CLEAN_ARCHITECTURE_RULES]].

A condensed, imperative form of the Clean Architecture rules, for an agent to follow. Rule IDs refer to clean-architecture-rules.md.

**Before writing code**

1. Name the use case being changed and the actor who asked for it. (A1, P9)
2. Classify every piece of code you will touch as entity, use case, adapter or detail. If unsure, ask which is further from I/O. (P1)
3. Check that the change stays on one axis. If it serves two actors or two use cases, split it. (A1, A2, S1)

**While writing code**

4. Entities and use cases import nothing from adapters, frameworks, database or web code. No framework or engine types, annotations, HTTP objects, storage models, query languages or third-party SDK types. (D1, X1–X3)
5. When a use case needs something from outside, declare an interface next to the use case and implement it in the outer layer. (D2, P3, S5)
6. Pass only plain data structures across a boundary. Do not return entities or database rows from a use case, and do not accept framework request objects into one. (D3, D4)
7. Keep controllers, presenters and gateways thin: they convert data and delegate. Views and raw database calls hold no logic. (D8)
8. Construct concrete implementations only in Main or the composition root. (X5, S5)
9. Do not merge code that merely looks alike across use cases, actors or layers. Merge only when every change to one must also be made to the other. (A4, A5)
10. Do not add a special case on a concrete type or vendor in a caller. Fix the implementation so it honours the interface. (S3)
11. Do not introduce a dependency cycle between components or packages. (C4)
12. Do not make stable, widely used code depend on code that changes often. (C5, P5)

**When adding structure**

13. Add a boundary only where a detail may plausibly change or an axis of change is visible. Otherwise add nothing, or a partial boundary, and say which. (B4, B8)
14. Choose the weakest boundary form that works: source-level before separate deployables, deployables before services. (B6)
15. Do not split into services to get decoupling. (B7)
16. Keep entities minimal: only rules the business would apply without software. Put automation-specific flow in the use case. (P6)

**Before finishing**

17. Confirm the business rules touched can be tested with no database, web server, UI or framework running. (D7)
18. Confirm tests go through a stable API, not through the GUI and not mirroring class structure. (B10, X6, X7)
19. List every rule ID knowingly broken, with the reason. The book treats boundaries as cost trade-offs, so a justified exception is acceptable and a silent one is not. (B8)
