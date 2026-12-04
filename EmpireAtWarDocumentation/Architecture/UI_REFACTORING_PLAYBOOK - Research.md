# UI Refactoring Playbook

- Working reference: [[Architecture/UI_REFACTORING_PLAYBOOK]].
- Detailed plan/evidence; recorded status and dates retained.

- Reference implementation: `ReinforcementUi`.
- Use this procedure to refactor feature UI into MVP.

- Always read [`PROJECT_ORGANIZATION.md`](./PROJECT_ORGANIZATION.md) before applying this playbook.
- Its placement rules remain authoritative.

## Goal

- Refactor a feature into explicit Model-View-Presenter responsibilities:

| Part | Responsibility | Must not contain |
| --- | --- | --- |
| `<Feature>Data : Data` | Serialized configuration, prefab mappings, read-only lookup API | Runtime state, event subscriptions, gameplay flow |
| `<Feature>Model : Model` | Runtime state, rules, and C# events | `UnityEngine`, `[SerializeField]`, `ScriptableObject`, prefab creation |
| `<Feature>Ui : BaseUi` | Render state and forward user input | Gameplay rules, service orchestration, implicit container feature dependencies |
| `I<Feature>Presenter` | UI intent API | `ICommand` unless it is a real command object |
| `<Feature>UiController` | Create the UI, pass all dependencies through methods, initialize and dispose it | Gameplay implementation |
| `<Feature>Service : Service` | Gameplay/application flow and interaction with non-UI systems | `UiService`, `BaseUi`, UI prefab creation, UI event rendering |

## Apply This Refactor When

- Dependency injection fails to resolve a required dependency while a UI prefab is being created in a different scope.
- A UI inherits `BaseUi<TModel>` or `BaseUi<TModel, TCommand>` and depends on feature bindings that are not visible to the UI factory.
- A model is a `ScriptableObject` that mixes serialized configuration with mutable runtime state and events.
- A controller creates or updates UI and also performs gameplay work.
- A service depends on `IUiService`, a concrete UI, `BaseUi`, or UI-only types.
- An interface named `I...Command` only forwards UI intent and does not represent an executable command object.

- Missing Inspector reference or local rendering bug → fix locally when MVP boundaries already hold.

## Target Flow

```mermaid
flowchart LR
    Installer["Owning VContainer scope"] --> Data["FeatureData asset"]
    Installer --> Model["FeatureModel : Model"]
    Installer --> Service["FeatureService"]
    Installer --> Presenter["FeatureUiController / Presenter"]
    Data --> Model
    Data --> Service
    Model --> Service
    Presenter --> UiService["IUiService.CreateUi&lt;TUi&gt;"]
    UiService --> View["FeatureUi : BaseUi"]
    Presenter -->|"AssignPresenter / explicit data setup"| View
    View -->|"user intent"| Presenter
    Presenter -->|"request"| Service
    Service -->|"state changes"| Model
    Model -->|"C# events"| Presenter
```

- Parent UI factory creates the prefab.
- `<Feature>UiController` supplies feature dependencies after creation.

## Required Refactoring Order

- Follow phases in order.
- Verify data migration before deleting the old model asset.

### 1. Reproduce and map the current feature

1. Record the exact exception or incorrect behavior.
2. Find the concrete UI type/prefab, its `typeof(TUi).Name` key, placement entry and owning installer.
3. List every model field and classify it using the table below.
4. List every controller dependency and mark it as UI, gameplay, configuration, or infrastructure.
5. Record the current asset path, GUID, Addressables entry, and repository mapping when applicable.

- Precise `graphify-out` path → inspect that dependency chain.
- Package noise or unproven edge → inspect live source; do not invent relationships.

| Existing member | Destination |
| --- | --- |
| `[SerializeField]` configuration | `<Feature>Data` |
| Serialized dictionary wrapper | Encapsulate inside `<Feature>Data`; expose a lookup method |
| Mutable runtime value | `<Feature>Model` |
| Runtime rule or state transition | `<Feature>Model` |
| C# state event | `<Feature>Model` observer API |
| Unity widget or scene reference | `<Feature>Ui` |
| UI input intent | `I<Feature>Presenter` |
| UI creation and lifecycle | `<Feature>UiController` |
| Gameplay flow or external-system coordination | `<Feature>Service` |

### 2. Create `<Feature>Data` first

- Create the class under its owner feature (`Assets/Scripts/Battle/<Feature>` for game data; historical text said `Entities/<Feature>`):

```csharp
[CreateAssetMenu(fileName = nameof(FeatureData), menuName = "Data/Feature Data")]
public class FeatureData : Data
{
    [SerializeField] private DictionaryWrapper<Key, Value> values;

    public Value GetValue(Key key)
    {
        // Keep serialized representation private and expose a focused API.
    }
}
```

- Move every serialized data field from the old model into this class.
- Keep dictionary wrappers private.
  - Do not expose the mutable dictionary.
- Move safe configuration lookup methods with the fields they query.
  - `GetSpawnPrefab` is the Reinforcement example.
- Do not move mutable match/session state into the data asset.
- Place the asset under `Assets/Settings/Data/<Feature>`.

### 3. Migrate the asset through Unity-aware tooling

- Use the official `unity` CLI and Unity asset APIs to preserve metadata and references.

1. Create the new `<Feature>Data` asset.
2. Read the old model asset properties.
3. Dry-run the complete property patch when the Unity tool supports it.
4. Copy every serialized value and object reference.
5. Re-read the new asset and compare the complete serialized payload.
6. Update repository and Addressables mappings without changing the structure of `Assets/AddressableAssetsData`.
7. Reimport and confirm there are no related console errors.
8. Only after all checks pass, remove the old model asset through Unity-aware tooling.

- Stop the migration if any field, list element, dictionary key, object reference, GUID mapping, or Addressables entry cannot be verified.

### 4. Refactor the model to plain C# `Model`

- The model becomes a constructor-injected pure C# object:

```csharp
public class FeatureModel : Model, IFeatureModelObserver
{
    private readonly FeatureData _data;

    public FeatureModel(FeatureData data)
    {
        _data = data;
    }
}
```

- Rules:

- It inherits `EmpireAtWar.Mvc.Model` (`Assets/Scripts/Core/Model.cs`; plain C#, no Unity base).
- It has no `[CreateAssetMenu]` and no `[SerializeField]` members.
- It is not instantiated as a Unity asset.
- Dependencies are supplied through the constructor.
- It owns runtime values, rules, and plain C# events.
- Its public observer interface exposes only what the view needs to observe or query.

- `Data` inherits `ScriptableObject`.
- Constructor-injected data is allowed; `Model` owns no Unity lifecycle or serialization.
- Do not call Unity APIs from the model.

### 5. Split gameplay from UI

- Rename the old gameplay controller to `<Feature>Service` when it primarily performs application/gameplay work.

- The service may depend on:

- `<Feature>Model`
- `<Feature>Data`
- input, camera, entity factories, repositories, or other gameplay services

- The service must not depend on:

- `IUiService`
- `BaseUi` or a concrete feature UI
- UI widgets
- UI creation or UI disposal
- UI-only presenter lifecycle

- Visual change → view.
- UI input and request choice → presenter.
- Gameplay request implementation → service.

### 6. Rename a false command to a presenter

- When `I<Feature>Command` is only the API called by the view, rename it to `I<Feature>Presenter` and remove the `ICommand` inheritance.

```csharp
public interface IFeaturePresenter
{
    void HandleUserRequest(string id);
}
```

- Do not retain `ICommand` just to satisfy `BaseUi<TModel, TCommand>`.
- The view will no longer inherit that generic base.

### 7. Make the view inherit non-generic `BaseUi`

- The view receives feature dependencies through explicit setup methods:

```csharp
public class FeatureUi : BaseUi
{
    // Inspector-owned widgets; explicit AssignPresenter / SetData methods.
    // Initialize control listeners only after setup; remove them in Dispose.
}
```

- Rules:

- Inherit `BaseUi`, not `BaseUi<TModel>` or `BaseUi<TModel, TCommand>`.
- Do not use container property injection for feature model, presenter, or data dependencies.
- Provide dependencies through methods before `Initialize()`.
- Test that the controller supplies dependencies before `Initialize()` and that required prefab references are assigned.
- The controller owns model subscriptions; views own Unity control listeners initialized after setup.
- Unsubscribe symmetrically in `Dispose()`.
- Make `Dispose()` safe when called more than once.
- Call `Dispose()` from `OnDestroy()` as a lifecycle safety net.
- Keep the view limited to rendering and forwarding input.

- Setup order:

```text
CreateUi<TUi> -> AssignPresenter -> explicit data setup -> Initialize -> Show
```

- Do not call `Initialize()` from `Awake` or `Start` when dependencies are supplied after prefab creation.

### 8. Add `<Feature>UiController`

- The UI controller is the presenter and owns the dynamically created UI lifecycle:

```csharp
public class FeatureUiController : UiController, IFeaturePresenter, IInitializable, ILateDisposable
{
    private FeatureUi _ui;

    public FeatureUiController(IUiService uiService, IUiCancelRouter cancelRouter)
        : base(uiService, cancelRouter) { }

    public void Initialize()
    {
        _ui = CreateUi<FeatureUi>();
        _ui.AssignPresenter(this);
        // Pass feature data explicitly and subscribe to model state here.
        _ui.Initialize();
        _ui.Show();
    }

    public void LateDispose()
    {
        // Unsubscribe from model state even when the scene has destroyed the view.
        if (_ui != null) _ui.Dispose();
    }
}
```

- `IUiService.CreateUi<TUi>()` returns the requested concrete `BaseUi` subclass; no screen-interface cast.
- `UiPlacement` owns all type-to-parent entries; controllers never choose slots.
- Verify concrete prefab type, placement parity, setup order and Inspector references in EditMode tests.
- Colocate view, presenter intent interface and controller in the feature folder/namespace; passive screens omit presenter contracts.
- The controller forwards UI requests to the service.
- The controller does not reimplement gameplay rules.
- Only one owner creates and initializes this feature UI.

### 9. Bind the final object graph

- Register all feature objects in the scope that owns their gameplay lifetime:

```csharp
AssetRegistrations.RegisterShared<FeatureData>(builder, Assets);
builder.Register<FeatureModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
builder.Register<FeatureService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
builder.Register<FeatureUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
// Owning scope calls RegisterLifecycle() once.
```

- Use the project binding extensions that match the type.

- The owning VContainer scope registers data, model, service, and UI controller.
- `IInitializable` / `ILateDisposable` come from `EmpireAtWar.Lifecycle`; ordered lifecycle dispatch owns callbacks.
- UI prefab receives feature bindings explicitly from the controller.

## Reinforcement Reference Implementation

| Before | After |
| --- | --- |
| Serialized `ReinforcementModel` asset | `ReinforcementData : Data` asset under `Assets/Settings/Data/Reinforcement` |
| Model mixed configuration and runtime state | `ReinforcementModel : Model` with constructor-injected `ReinforcementData` |
| `ReinforcementController` mixed responsibilities | `ReinforcementService` for gameplay flow |
| `IReinforcementCommand : ICommand` | `IReinforcementPresenter` without `ICommand` |
| Generic injected `ReinforcementUi` | `ReinforcementUi : BaseUi` with explicit setup methods |
| UI created from gameplay controller/service | `ReinforcementUiController` creates, configures, initializes, and disposes it |
| Enum-based UI creation and screen casts | `CreateUi<ReinforcementUi>()` returns the concrete view |

- Reinforcement dependency flow:

```text
HumanPlayerScope (UI controller only on the local human; renamed from LocalPlayerScope 2026-11-07)
  -> ReinforcementData
  -> ReinforcementModel(data)
  -> ReinforcementService(model, data, gameplay dependencies)
  -> ReinforcementUiController(uiService, service, model, data)
       -> CreateUi<ReinforcementUi>()
       -> SetModel(model)
       -> AssignPresenter(controller)
       -> SetData(data)
       -> Initialize()
       -> Show()
```

- Failure: generic UI base resolves feature dependencies during construction in the wrong container.
- Solution: explicit setup after `CreateUi`.

## Verification Checklist

- Check in order; automated execution still requires explicit user authorization.

- [ ] The original UI exception or bug is reproducible before the change.
- [ ] The new data asset exists before the old model asset is removed.
- [ ] Every serialized field and object reference matches the old asset.
- [ ] Repository and Addressables mappings point to the new data asset.
- [ ] `<Feature>Model` inherits `Model` and contains no Unity serialization attributes.
- [ ] `<Feature>Service` has no UI dependency or UI creation code.
- [ ] `I<Feature>Presenter` does not inherit `ICommand`.
- [ ] `<Feature>Ui` inherits non-generic `BaseUi`.
- [ ] All required view dependencies are passed through methods before `Initialize()`.
- [ ] Every subscription added in `Initialize()` is removed in `Dispose()`.
- [ ] The UI prefab carries concrete `<Feature>Ui`; its key is `typeof(TUi).Name` and its placement is registered.
- [ ] The owning scope registers data, model, service, and UI controller.
- [ ] A focused test can create/inject the UI prefab without resolving feature dependencies from the prefab container.
- [ ] Scripts compile and Unity console contains no new related errors.
- [ ] Play Mode verifies creation, input forwarding, model events, rendering, and disposal.
- [ ] The final diff contains no unrelated formatting, asset, scene, or user-layout changes.

- If full scene validation is blocked by an unrelated pre-existing installer or scope error, document the exact blocker and keep it outside this refactor.
- Do not broaden the change unless requested.

## Common Failure Modes

- **Deleting the model asset first:** serialized values or references become unrecoverable.
  - Create, copy, compare, remap, then delete.
- **Keeping the generic `BaseUi` inheritance:** The generic view base still tries to inject feature dependencies during prefab construction.
- **Calling `Initialize()` too early:** setup methods have not supplied the required dependencies.
- **Leaving UI creation in the service:** the gameplay layer remains coupled to UI lifetime and factory scope.
- **Moving mutable state into `Data`:** the shared ScriptableObject becomes runtime session state.
- **Exposing dictionary wrappers:** callers can mutate configuration instead of using a focused lookup API.
- **Keeping `ICommand` on a presenter:** an unrelated abstraction controls the view hierarchy and DI shape.
- **Subscribing twice or not disposing:** callbacks duplicate or target destroyed views.
- **Editing `.asset` YAML or `.meta` files manually:** object references or GUIDs can be lost.
  - Use Unity-aware tooling.
- **Changing `Assets/AddressableAssetsData` structure:** this violates project organization constraints.
- **Fixing unrelated scene binding failures:** it expands scope and makes verification ambiguous.

## Per-UI Work Record

- Copy this section into the task notes before refactoring the next UI:

```text
Feature/UI:
Observed exception or bug:
Reproduction steps:
UI prefab, concrete type and key:
UI creation path/container:
Owning installer and scope:
Current model asset path/GUID:
Serialized fields moving to Data:
Runtime fields staying in Model:
Lookup API moving to Data:
Current controller responsibilities:
Gameplay dependencies moving to Service:
UI lifecycle moving to UiController:
Command interface renamed to Presenter:
New Data asset path/GUID:
Repository/Addressables mappings:
Focused verification:
Play Mode verification:
Unrelated blockers:
```

- Complete when applicable checks pass and the original bug no longer reproduces.
