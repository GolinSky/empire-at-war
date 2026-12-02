# Clean Architecture — Working Rules

> [!warning] Review guidance only (2026-12-02)
> Reference for [[TODOs/Refactoring/Clean_Architecture_Review]]. Not project policy yet. Root `AGENTS.md` wins on every conflict; open conflicts are listed in that plan. Copied verbatim from the user's source file.

Dec 2, 2026

## How to use this

The whole book reduces to one rule: **source code dependencies point from details toward policy, never the other way.** Everything below is either a way to decide what is policy and what is detail, or a technique for keeping the arrows pointing the right way.

Each rule has an ID (P1, B3, ...) so you or an agent can cite it in a review, and a reference to the chapter it comes from. The rules are my paraphrase of *Clean Architecture* (Robert C. Martin, 2017), written from memory of the book, so use the chapter refs to check the wording. Chapter titles are given so you can find them if your edition numbers differently.

Two things the book itself says about applying rules:

- The goal of architecture is to minimise the human effort needed to build and maintain the system. A rule that raises that effort in your case is being misapplied. (Ch 1, What Is Design and Architecture?)
- Structure matters more than current behaviour: a program that works but cannot be changed becomes useless, one that is easy to change can be made to work. (Ch 2, A Tale of Two Values)

**Scope note.** Rich versus anemic models and domain services are not topics of this book; they come from Domain-Driven Design. The book only requires that entities hold the critical business rules and know nothing about use cases, and it explicitly allows an entity to be either an object with methods or plain data structures plus functions (Ch 22). So entities are kept minimal here.

## Terms

| Term | Meaning in the book | Where |
| --- | --- | --- |
| Policy | Any rule the software embodies: how inputs become outputs. A business calculation is policy, and so is a report format or an input validation. All code is policy at some level. | Ch 19, Policy and Level |
| Level | Distance from the inputs and outputs. The further a policy is from I/O, the higher its level. | Ch 19 |
| High-level policy | Policy far from I/O. It changes rarely and for important business reasons. Business rules are the highest. | Ch 19, Ch 20 |
| Low-level policy | Policy close to I/O: formatting, protocol handling, persistence, device handling. It changes often and for less important reasons. | Ch 19 |
| Detail | Whatever the policy does not need to know about in order to be correct: database, web, UI, framework, devices, delivery mechanism. | Ch 15, Ch 30–32 |
| Entity | An object holding a small set of Critical Business Rules together with the Critical Business Data they operate on. The book's example is a Loan: it holds balance, rate and schedule, and offers operations such as make a payment, apply interest, charge a late fee. | Ch 20, Business Rules |
| Use case | Application-specific business rules: a description of how an automated system is used, stating the input, the output and the steps between. It decides how and when the entities' rules are invoked. Also called an interactor. | Ch 20, Ch 22 |
| Boundary | A line across which source code dependencies are controlled. On one side the code knows nothing about the other side. | Ch 17, Ch 18 |
| Boundary crossing | A function on one side calling a function on the other and passing data. | Ch 18, Boundary Anatomy |
| Plugin | A component the core does not know about and that depends on the core. Low-level components should be plugins to high-level ones. | Ch 17, Ch 19 |
| Component | The unit of deployment: a jar, DLL, gem, package. The smallest thing that can be deployed on its own. | Ch 12, Components |
| Actor | A group of people who want the system to change for the same reason. | Ch 7, SRP |
| Humble Object | The hard-to-test part of a behaviour, stripped down until it holds almost no logic. Sits at a boundary. | Ch 23 |
| Main | The component that creates and wires everything. The dirtiest, lowest-level detail. | Ch 26 |
| Volatile vs stable | Volatile code is under active change. Stable code is hard to change because much depends on it. | Ch 11, Ch 14 |

## Policy rules

High and low are relative: a policy is higher than another if it is further from input and output. Rank the code first, then point the dependencies.

- **P1. Rank by distance from I/O.** To decide which of two pieces of code is higher level, ask which is further from the inputs and outputs. Reading a device or writing to a socket is lowest; a rule that transforms data without touching I/O is higher. (Ch 19)
- **P2. Dependencies follow level, not data flow.** Data often flows input → rule → output. Source dependencies must not copy that shape. Both the reader and the writer depend on the rule; the rule depends on neither. The book's encryption example shows this: Encrypt owns the reader and writer interfaces, and the console classes implement them. (Ch 19)
- **P3. Low-level policy is a plugin to high-level policy.** The high-level component declares the interface it needs; the low-level component implements it. (Ch 19, Ch 17)
- **P4. Group policy by reason and rate of change.** Policies that change for the same reason at the same time belong in the same component. Policies that change for different reasons or at different times belong in different components. (Ch 19; this is SRP and CCP restated)
- **P5. Higher policy must be protected from lower policy's changes.** Low-level code changes often and for trivial reasons. A change there must never force a change, or even a recompile, in high-level code. (Ch 19, Ch 8)
- **P6. Two kinds of business rule, two levels.** Entities are the rules the business would follow by hand. Use cases are the rules that exist because the system is automated. Use cases depend on entities; entities know nothing about use cases. (Ch 20)
- **P7. Use cases do not describe the UI.** A use case specifies the input, the output and the processing steps. Nothing in it should reveal whether delivery is web, console or an API. (Ch 20)
- **P8. Policy is the valuable part; details are deferred.** A good architecture lets you postpone decisions about database, web server, framework and protocol, and change them later. The more of these you can leave undecided, the better. (Ch 15, What Is Architecture?)
- **P9. The top-level structure shows the use cases.** A reader opening the repository should see what the system does (orders, payroll, bookings), not which framework it uses. (Ch 21, Screaming Architecture)

### Business rules, entities and use cases (Ch 20, Business Rules)

Chapter 20 separates three things that are often blurred together.

| Concept | Definition | Loan example from the book |
| --- | --- | --- |
| Critical Business Rule | A rule that makes or saves the business money and would exist even if done by hand | The bank charges N% interest on a loan |
| Critical Business Data | The data those rules need, which would also exist without a computer | Loan balance, interest rate, payment schedule |
| Entity | An object that binds a small set of critical rules to their critical data | Loan, with make payment, apply interest, charge late fee |
| Use case | Rules that only make sense in an automated system; it directs the entities | Gather contact info for a new loan: accept and validate name, address and other details, get a credit score, deny if the score is too low, otherwise create the Customer and start loan estimation |

- **E1. An entity is pure business.** It stands alone as a representation of the business. It must not know about storage, user interface, frameworks or any third-party component, and it could be used unchanged in a different application of the same business.
- **E2. An entity is a concept, not a language feature.** It needs no object-oriented language. The only requirement is that the critical rules and the critical data they act on are bound together in one separate module.
- **E3. Not every business rule is an entity.** A rule such as "do not offer a loan estimate until contact details are validated and the credit score is acceptable" exists because of the automated workflow. It belongs in a use case.
- **E4. A use case describes inputs, outputs and steps, nothing about delivery.** It says what data comes in, what goes out and what happens between. It does not say how the data reaches the user or where it comes from.
- **E5. Use cases depend on entities, never the reverse.** Entities are higher level because use cases sit closer to the inputs and outputs. An entity has no knowledge of the use cases that drive it.
- **E6. A use case takes a request structure and returns a response structure.** Both are plain data with no dependency on delivery or framework types. Do not put entity references in them, even when the fields look the same: entities and these structures change for different reasons.
- **E7. Business rules are the reason the system exists.** They should be the most independent and most reusable code in the system; everything else is a plugin to them.

## The Dependency Rule

Source code dependencies point only inward, toward higher-level policy. All of this section is Ch 22, The Clean Architecture, unless marked.

The circles, from innermost (highest level) to outermost (lowest):

| Circle | Holds | May know about |
| --- | --- | --- |
| Entities | Enterprise-wide critical business rules and their data | Nothing else |
| Use cases | Application-specific rules; orchestrate entities; define input and output ports | Entities |
| Interface adapters | Controllers, presenters, gateways; convert data between the use-case form and the external form | Use cases, entities |
| Frameworks and drivers | Database, web framework, UI, devices; mostly glue code | Everything inward |

- **D1. Nothing inner names anything outer.** No function, class, variable or data format declared in an outer circle may be mentioned by code in an inner circle.
- **D2. When control must flow outward, invert the dependency.** A use case that must call a presenter or a database declares an interface (an output port or gateway) in its own circle. The outer circle implements it. Control flows out; the source dependency still points in. (Ch 22, Ch 11)
- **D3. Only simple data crosses a boundary.** Pass plain data structures or function arguments. Never pass an entity or a database row across. The data takes the form most convenient for the inner circle.
- **D4. Request and response models are independent.** They must not derive from or reference framework types such as an HTTP request. Do not embed entities in them either: the two change for different reasons, and sharing them couples them. (Ch 20)
- **D5. Storage and external-system access stays in the gateway layer.** Use cases see a gateway interface with business-named methods. The book's example is SQL and ORMs. The same holds for save files, web APIs and third-party SDKs: their query language, formats and types stay on the outer side of that interface. (Ch 22, Ch 23)
- **D6. Four circles is an example, not a law.** You may need more or fewer. The Dependency Rule applies however many there are.
- **D7. The test of success.** Business rules can be tested without UI, database, web server or any other external element. If they cannot, a dependency points the wrong way.
- **D8. Split behaviour at boundaries with the Humble Object pattern.** Put everything hard to test (rendering, the actual database call) in an object with almost no logic. Put the logic in a testable object next to it. A presenter builds a view model of ready-to-display strings and flags; the view only copies them to the screen. (Ch 23, Presenters and Humble Objects)

Why polymorphism matters here: it lets any source dependency be pointed against the flow of control, which is what makes D2 possible. (Ch 5, Object-Oriented Programming)

## Boundaries

A boundary is defined by what the source code on each side knows, not by how the code is deployed. The book does not use the words hard and soft. It gives two scales that together cover the idea: how physically strong a boundary is (Ch 18) and how completely it is built (Ch 24).

### Where to draw them

- **B1. Draw lines between what matters and what does not.** Business rules matter. The GUI, the database and the framework do not matter to the business rules, so a line goes between each of them and the rules. (Ch 17, Boundaries: Drawing Lines)
- **B2. Every arrow across a line points toward the business rules.** The rules own the interface; the detail implements it and becomes a plugin. (Ch 17)
- **B3. Draw a line wherever there is an axis of change.** Code on either side changes at a different rate and for a different reason. See the next section. (Ch 17, Ch 7)
- **B4. Boundaries exist to defer decisions.** Each one should let you postpone or swap a detail without touching policy. A boundary that buys no such option is cost with no return. (Ch 15, Ch 17)

### Physical strength (Ch 18, Boundary Anatomy)

From weakest to strongest. The same dependency discipline applies at every level.

| Form | What separates the sides | Cost of a crossing | Notes |
| --- | --- | --- | --- |
| Source-level (monolith) | Only disciplined source dependencies inside one executable | A function call | The lightest form. Invisible at deployment, still valuable. Uses polymorphism to invert dependencies. |
| Deployment component | Separately deployable binaries: jar, DLL, shared library | A function call | Same code structure as above, delivered as separate units. |
| Thread | Nothing | n/a | Threads are a way of scheduling execution, not a boundary. |
| Local process | Separate address spaces on one machine, talking through sockets or queues | Moderate; keep traffic low | Lower-level processes are plugins to higher-level ones. |
| Service | Separate processes, usually across a network | Very slow; avoid chatty calls | The strongest form. |

- **B5. A higher-level process or service never names a lower-level one.** Its source must not contain the lower one's name, address or registry key. (Ch 18)
- **B6. Start with the weakest form that works.** Keep the option of moving a boundary to a stronger form later. Decoupling can be at source, deployment or service level, and a good architecture lets that choice change as the system grows. (Ch 16, Independence)
- **B7. Services are not an architecture.** Splitting into services does not by itself decouple anything: services sharing data or a cross-cutting feature still change together. Architectural boundaries run through services, and each service needs the Dependency Rule inside it. (Ch 27, Services: Great and Small)

### Completeness (Ch 24, Partial Boundaries)

A full boundary has interfaces in both directions, separate input and output data structures, and independent build and deployment. That is expensive. Three cheaper forms hold a place for one:

| Partial form | What you build | What you give up |
| --- | --- | --- |
| Skip the last step | All the interfaces and data structures of a full boundary, kept in one component | Nothing enforces the separation; it tends to erode |
| One-dimensional boundary | An interface in one direction only (Strategy pattern); the client uses it, the implementation sits behind it | The reverse direction is unprotected; a back-channel can appear |
| Facade | A class that lists the services as methods and forwards to them | No dependency inversion at all; the client still depends transitively on everything behind it |

- **B8. Decide boundaries by weighing cost, not by principle.** Building a boundary nobody needs is expensive. Adding one late is also expensive and risky. Guess, build a partial one where the need is likely, and watch. (Ch 25, Layers and Boundaries)
- **B9. Revisit as the system evolves.** Note where a full boundary may be needed, watch for friction there, and promote or drop the partial boundary when the evidence arrives. It is not a one-time decision. (Ch 25)
- **B10. Tests are on the far side of a boundary.** They are the outermost circle: they depend on everything and nothing depends on them. Give them a stable API to test through so that structural refactoring does not break them. (Ch 28, The Test Boundary)

## Axes of change

An axis of change is a reason for code to change that is independent of the other reasons. The same idea appears at three scales in the book: SRP for classes, the Common Closure Principle for components, and the axis of change that creates an architectural boundary (Ch 7, closing section).

The axes the book names:

| Axis | What varies along it | How to cut | Where |
| --- | --- | --- | --- |
| Actor | Who asks for the change: each group of stakeholders has its own reasons | Separate code that serves different actors | Ch 7, SRP |
| Layer (horizontal) | Kind of concern: UI, application-specific rules, application-independent rules, persistence. Each changes at its own rate | Horizontal layers with dependencies pointing at the rules | Ch 16, Independence |
| Use case (vertical) | The feature: adding an order changes for different reasons than deleting one | Thin vertical slices through the layers, one per use case, that do not overlap | Ch 16 |
| Level | Distance from I/O: low-level code changes more often | Low level plugs into high level | Ch 19 |
| Detail technology | Which database, framework, UI or device | A boundary with the detail as plugin | Ch 17, Ch 30–32 |

- **A1. Find the actors first.** List who can request changes and what each one cares about. Code responsible to two actors will be changed by one and break the other. (Ch 7; applied in Ch 33, Case Study: Video Sales)
- **A2. Cut both ways.** A system is divided by layers and by use cases at once. The UI of add-order is separate from the UI of delete-order, and both are separate from their own use-case rules. (Ch 16)
- **A3. Things that change together stay together.** Do not split code that always changes for the same reason into separate components; it only multiplies the places a change must touch. (Ch 13, CCP)
- **A4. Beware accidental duplication.** Two pieces of code that look alike but serve different actors or use cases are not duplicates. They will diverge. Merging them couples two axes of change. True duplication is when every change to one must be made to the other. (Ch 16; the Employee example in Ch 7)
- **A5. Same data, different shape per layer is fine.** A database record, an entity and a view model may look almost identical early on. Keep them separate anyway: they sit on different axes and will drift apart. (Ch 16)
- **A6. Axes are discovered, not known up front.** Watch which code actually changes together and for whom, and move the lines when the evidence disagrees with the original guess. (Ch 25, Ch 14)

## SOLID, as this book states it

The book's wording differs from most articles, especially for SRP. It also shows each principle at the architectural scale, not only for classes.

### S1. Single Responsibility (Ch 7)

A module should be responsible to one, and only one, actor.

- It does **not** mean a module does one thing. That rule is for functions.
- Symptom 1, accidental duplication: an Employee class holds pay calculation (finance), hours reporting (operations) and saving (DBAs). A shared helper changed for finance silently breaks operations.
- Symptom 2, merges: people from different teams edit the same file for unrelated reasons.
- Fix: separate the functions by actor into different classes that share only the data. A facade can front them if callers want one entry point.

### S2. Open-Closed (Ch 8)

Behaviour should be extendable without modifying existing code.

- Architectural form: arrange components in a dependency hierarchy so that higher-level components are protected from changes in lower-level ones.
- If A must be protected from changes in B, then B depends on A.
- The book's report example: the interactor is the most protected; controllers, presenters, views and database all depend toward it. Adding a new output format touches no existing rule code.
- Avoid transitive dependencies: do not depend on things you do not use directly.

### S3. Liskov Substitution (Ch 9)

Implementations of an interface must be usable interchangeably by callers that know only the interface.

- Not only about inheritance. It applies to any interface, including REST services that must honour the same contract.
- The sign of a violation is a special case in the caller: an `if` on the concrete type or vendor. The book's taxi-dispatch example ends with a configuration table of exceptions for one non-conforming company.

### S4. Interface Segregation (Ch 10)

Do not depend on things you do not use.

- Class form: split a fat interface so each client sees only the operations it calls.
- Architectural form: depending on a module that drags in something you do not need (a framework bound to a specific database) exposes you to its changes and failures.

### S5. Dependency Inversion (Ch 11)

Source dependencies should refer to abstractions, not to volatile concretions.

- Stable concrete things are fine to depend on: the standard library, the language's string type. The rule targets code under active change.
- Do not reference volatile concrete classes. Use an abstract factory when you must create one.
- Do not inherit from volatile concrete classes. Inheritance is the strongest source dependency.
- Do not override concrete functions. Make the function abstract and provide implementations.
- Never mention the name of anything concrete and volatile.
- Some component must hold the concrete wiring. That is Main. (Ch 26)
- Across an architectural boundary, control flows one way and source dependencies point the other. The curve dividing abstract from concrete is the boundary.

## Component principles

These govern packages, modules and deployable units: what goes inside one (Ch 13, Component Cohesion) and how they depend on each other (Ch 14, Component Coupling).

| ID | Principle | Rule |
| --- | --- | --- |
| C1 | Reuse/Release Equivalence (REP) | What is reused together is released together, under one version. A component's contents should make sense as a single releasable thing. |
| C2 | Common Closure (CCP) | Put in one component the classes that change for the same reasons at the same times. Separate those that change for different reasons. SRP for components. |
| C3 | Common Reuse (CRP) | Do not force users of a component to depend on things they do not need. Classes not tightly bound together do not belong in the same component. ISP for components. |
| C4 | Acyclic Dependencies (ADP) | The component dependency graph has no cycles. Break a cycle by inverting one dependency with an interface, or by extracting the shared part into a new component. |
| C5 | Stable Dependencies (SDP) | Depend in the direction of stability. A component meant to change easily must not be depended on by one that is hard to change. |
| C6 | Stable Abstractions (SAP) | A component should be as abstract as it is stable. Stable components hold interfaces so they can be extended; unstable ones hold concrete code. |

- **C7. The three cohesion principles pull against each other.** REP and CCP make components larger, CRP makes them smaller. Early in a project favour CCP, because ease of development matters more than reuse; shift toward REP and CRP as the project matures. (Ch 13)
- **C8. Component structure cannot be designed top-down first.** It is a map of buildability and maintainability, and it grows and changes with the system. (Ch 14)
- **C9. Stability is measurable.** Instability I = outgoing dependencies ÷ (incoming + outgoing). I = 0 is maximally stable, I = 1 maximally unstable. Along any dependency, I should decrease. (Ch 14)
- **C10. Avoid the two bad zones.** Stable and concrete is the zone of pain: rigid, hard to change, much depends on it. Abstract with nothing depending on it is the zone of uselessness. (Ch 14)
- **C11. Use the compiler to enforce boundaries where you can.** If every type is public, the package structure is only a convention and the architecture can be bypassed. Restrict visibility so that illegal dependencies do not compile. (Ch 34, The Missing Chapter, by Simon Brown)

## Details

A detail is anything the business rules can be correct without. Details are plugins, decided late and replaceable.

- **X1. The database is a detail.** The data model matters to the architecture; the database technology does not. It is a mechanism for moving data between disk and memory. Business rules must not know how or where data is stored: no tables, file formats, query languages or storage SDK types. (Ch 30, The Database Is a Detail)
- **X2. The web is a detail.** The GUI is an I/O device. Business rules must not know whether they are delivered by web, desktop, console or API. (Ch 31, The Web Is a Detail)
- **X3. Frameworks are details.** A framework asks you to commit to it and commits to nothing in return. Keep it in the outer circle. Do not derive business objects from framework base classes (a web framework's model class, a game engine's component class), and do not let framework annotations or types spread into entities and use cases. (Ch 32, Frameworks Are Details)
- **X4. Some dependencies you accept.** The language's standard library is one you cannot avoid. Make that choice deliberately, knowing it is permanent. (Ch 32)
- **X5. Main is the dirtiest detail.** It creates factories, strategies and concrete implementations, injects them, and then hands control to the high-level policy. Dependency-injection containers belong here and nowhere deeper. Main is a plugin to the application, so there can be several: one per environment or configuration. (Ch 26, The Main Component)
- **X6. Tests are details too.** Nothing depends on them. Tests coupled to the structure of the code, one test class per production class, make the system rigid. Test through a stable API that hides structure. (Ch 28)
- **X7. Do not depend on volatile things in tests either.** A test that drives business rules through the GUI breaks whenever the GUI changes. (Ch 28)
- **X8. Hardware and firmware are details.** In embedded work, isolate the hardware behind a hardware abstraction layer and the OS behind an OS abstraction layer. (Ch 29, Clean Embedded Architecture)
- **X9. Package layout is an implementation detail that can undo the design.** By layer, by feature, ports and adapters, and by component all can express the same architecture. What matters is whether the layout plus access modifiers actually prevents the forbidden dependencies. (Ch 34)

## Checklist for an AI agent

A condensed, imperative form of the rules above, short enough to paste into an agent's instructions. Language-neutral. IDs point back to the full rule.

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
