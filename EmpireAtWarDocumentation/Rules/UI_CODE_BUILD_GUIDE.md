# UI Code Build Rule

- Scope: new UI features in Empire At War.
- Adapted from [SoulsLike UI Code Build Guide](obsidian://open?vault=SoulsLikeGameVault&file=Knowledge%2FGuides%2FUI%2FUI%20Code%20Build%20Guide).
- Before UI changes: read [[Rules/UI_UX_GUIDELINES]].
- Before new asset folders: read [[Architecture/PROJECT_ORGANIZATION]].
- Mixed existing responsibilities → [[Architecture/UI_REFACTORING_PLAYBOOK]].
- Popups and dialogs → [[Architecture/POPUP_SYSTEM]].

## 1. Plan the responsibilities

- Before implementation: list Model, View, and Presenter responsibilities.

- **Model:** Pure C# runtime state, rules, and C# events.
  - Keep Unity references, serialization, and prefab creation out of it.
- **View:** A top-level `<Feature>Ui : BaseUi` or existing project equivalent.
  - Render model state and forward input.
  - Use explicit `[SerializeField]` Inspector references for Unity components; serialized field names are unprefixed camelCase.
- **Presenter:** `I<Feature>Presenter` defines UI intent.
  - `<Feature>UiController` implements it, creates the view through `IUiService`, supplies its dependencies, and owns initialization and disposal.
  - Forward gameplay requests to a focused service.
- **Data and service when needed:** Put serialized configuration in a `Data` asset and gameplay or application flow in a service.
  - Do not create either solely to satisfy a template.

- One top-level C# type per file.
- Type-first `Assets/Scripts` layout: `Entities`, `Components`, `Services`.
- Do not import SoulsLike namespaces, `Assets/Scripts/Ui`, `CustomButton`, or unreviewed source-template patterns.

## 2. Wire the view lifecycle

1. Define `I<Feature>Presenter` only when the screen has user intents. Controllers use concrete screen views; world-space and shared widget interfaces remain where useful.
2. Create the view with `BaseUi` and a serialized `CanvasGroup` assigned in the Inspector.
   - Keep the view limited to rendering and input forwarding.
3. In `<Feature>UiController`, call `CreateUi<FeatureUi>()`; `IUiService` loads `typeof(TUi).Name` and instantiates the component under `IUiPlacement.GetParent<TUi>()`.
   - `UiPlacement` owns the single type-to-parent map; controllers never choose slots.
4. Supply the model, presenter, and data through explicit methods before `Initialize()`.
   - Test the setup order and required prefab references.
   - Subscribe in `Initialize()`; remove the same subscriptions in `Dispose()`.
   - **Model events — default owner is the view:** the view subscribes to the model's read-only observer interface (`I<Feature>ModelObserver`) and renders from its events; it never mutates the model.
   - A controller or service subscribes instead when the reaction exceeds the view's scope: route/flow changes, gameplay requests, cross-feature or non-visual work. Decide per event by scope and context; one owner per reaction, never both.
   - Control listeners (buttons, sliders) belong to the view, which forwards intents to `I<Feature>Presenter`.
   - For controls used by only one route on a shared view, raise a view event. The owning route subscribes when it creates the view and unsubscribes on disposal (`SaveBrowserUi.ModeSelected`).
   - Have `OnDestroy()` call `Dispose()` as a safety net.
5. Register the model, controller, service, and data in the owning **VContainer scope** with the lifetime the feature requires.
   - Do not make a prefab resolve feature-specific dependencies from a different container.

```text
CreateUi<TUi> -> AssignPresenter -> explicit model/data setup -> Initialize -> Show
```

- Controllers use `EmpireAtWar.Lifecycle.IInitializable` / `ILateDisposable`; the owning scope calls `RegisterLifecycle()` once.
- Screen identity and prefab key: concrete view type and `typeof(TUi).Name`.
- No screen subcontainers, screen-interface casts or `[Inject]` on screen views.
- Colocate `<Feature>Ui`, `I<Feature>Presenter` and `<Feature>UiController` under `Assets/Scripts/Ui/Hud/<Folder>/` or `Assets/Scripts/Ui/Menu/<Screen>/` (namespace per folder, root `AGENTS.md` → Feature Tree and Module Rules). Rules and authority stay in the Battle feature; Editor and Tests stay separate.
- Route controllers use `<Feature>RouteUiController` and `IUiRoute`; passive screens need no presenter interface.
- Scene-placed `LoadingUi` is owned by its local controller and does not depend on scene-bound menu/battle UI services.

## 3. Create the prefab

- Save reusable UI prefabs under `Assets/Prefabs/Ui/<Feature>/` where that feature folder fits the existing layout.
- Attach the top-level view to its intended root.
  - Assign its `CanvasGroup` and every serialized control, text, and icon reference in the Inspector.
- Keep child widgets as focused `MonoBehaviour` components unless they are independent top-level views.
- Apply [[Rules/UI_UX_GUIDELINES]] for buttons, color, and preservation of existing icons and panel styling.
- `Assets/ThirdParty/MPUIKit` is optional; use it when needed, without requiring conversion of standard UI components.
- Create or change prefabs with Unity-aware tooling.
  - Preserve metadata and serialized references; complete Unity import and save verification as required by the repository's asset-persistence rules.

## 4. Register the Addressable

- Add the UI prefab to the existing `Ui` Addressables group without changing `Assets/AddressableAssetsData` folder structure.
- Ensure the requested key `<Feature>Ui` resolves.
  - Use that direct Addressable address or the existing `Assets/Settings/AssetMappingData.asset` mapping from the key to the prefab's `AssetReference`.
- This project has one `assetMappings` dictionary in `AssetMappingData`; it does not have the source guide's `uiMappings` dictionary.
- Verify the prefab resolves through `IAssetService` and the view component matches the requested concrete view type.

## 5. Verify the completed UI

- Verify Inspector references, Addressable key/mapping, VContainer registrations.
- Verify initialization/disposal, input forwarding, model-to-view updates.
- Verify Unity import and Console state.
- Run automated tests only on explicit user request.

## 6. Shared button audio

- `UiClickListener` uses the active EventSystem's pointer and submit actions to observe the relevant uGUI `Button.onClick` for the frame. Let uGUI confirm the click so disabled controls and canceled presses stay silent.
- Use `UiSfxMute` on the Button GameObject when it already supplies its own click cue. World ability sounds and announcer lines serve separate feedback roles.
- Route selection feedback through `IUiSfxService`. The project service emits at most one cue per frame through the pause-safe 2D `Sfx` mixer route. Selection takes priority over click.
- Configuration lives in `Assets/Settings/Data/Models/Audio/UiSfxData.asset`. Setup and verification → [[Done/Features/Ui_Sfx_System]].
