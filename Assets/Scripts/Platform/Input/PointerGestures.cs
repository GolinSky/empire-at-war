using System;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Core;
using EmpireAtWar.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Platform.Input
{
    public sealed class PointerGestures : IPointerGestures, IInitializable, ITickable, ILateDisposable
    {
        // Matches the Input System UI module's click speed.
        private const float DOUBLE_COMMAND_SECONDS = 0.3f;
        private const float DOUBLE_COMMAND_PIXELS = 16f;

        private readonly IPointerInput _pointerInput;
        private readonly IUiHitTest _uiHitTest;
        private readonly IShipAbilityTargeting _abilities;
        private readonly PendingOrder _targeting;
        private readonly SuperWeaponTargetingModel _superWeapons;

        private readonly MouseDragState _drag = new MouseDragState();

        private readonly GameInputActions.BattleActions _battle;
        private bool _commandPressedInWorld;
        private Vector2 _selectPressPosition;
        private Vector2 _selectReleasePosition;
        private Vector2 _commandPressPosition;
        private float _lastCommandTime = float.NegativeInfinity;
        private Vector2 _lastCommandPosition;

        public int CommandClickCount { get; private set; }

        public event Action<Vector2> WorldPressed;

        public event Action<Vector2> WorldClicked;

        public event Action<Vector2> WorldCommandPressed;

        public event Action<Vector2> WorldCommanded;

        public event Action<Vector2> DragStarted;

        public event Action<Vector2> DragChanged;

        public event Action<Vector2> DragEnded;
        public event Action DragCanceled;

        public PointerGestures(IPointerInput pointerInput, IUiHitTest uiHitTest, InputActionsProvider provider,
            IShipAbilityTargeting abilities, PendingOrder targeting, SuperWeaponTargetingModel superWeapons)
        {
            _battle = provider.Actions.Battle;
            _pointerInput = pointerInput;
            _uiHitTest = uiHitTest;
            _abilities = abilities;
            _targeting = targeting;
            _superWeapons = superWeapons;
        }

        public void Initialize()
        {
            _battle.Select.performed += CaptureSelectPress;
            _battle.Select.canceled += CaptureSelectRelease;
            _battle.Command.performed += CaptureCommandPress;
        }

        public void LateDispose()
        {
            _battle.Select.performed -= CaptureSelectPress;
            _battle.Select.canceled -= CaptureSelectRelease;
            _battle.Command.performed -= CaptureCommandPress;
        }

        // A single input update can process a whole drag before the gameplay tick.
        private void CaptureSelectPress(InputAction.CallbackContext context) =>
            _selectPressPosition = EventPosition(context);

        private void CaptureSelectRelease(InputAction.CallbackContext context) =>
            _selectReleasePosition = EventPosition(context);

        private void CaptureCommandPress(InputAction.CallbackContext context) =>
            _commandPressPosition = EventPosition(context);

        private Vector2 EventPosition(InputAction.CallbackContext context) =>
            context.control.device is Pointer pointer ? pointer.position.ReadValue() : _pointerInput.Position;

        public void Tick()
        {
            if (!_battle.Select.enabled)
            {
                _commandPressedInWorld = false;
                CancelDrag();
                return;
            }

            Vector2 position = _pointerInput.Position;
            if (_battle.Command.WasPressedThisFrame())
            {
                _commandPressedInWorld = !_uiHitTest.IsOverUi(_commandPressPosition);
                if (_commandPressedInWorld)
                    WorldCommandPressed?.Invoke(_commandPressPosition);
            }
            bool commandReleased = _battle.Command.WasReleasedThisFrame();
            bool commandWorld = commandReleased && _commandPressedInWorld && !_uiHitTest.IsOverUi(position);
            if (commandReleased && !commandWorld && _targeting.Pending == UnitOrderAction.AttackMove)
                LogDroppedCommand(_commandPressedInWorld ? position : _commandPressPosition);
            if (commandReleased) _commandPressedInWorld = false;
            if (_abilities.IsWaitingForTarget || _targeting.Pending != null || _superWeapons.Pending != null)
            {
                CancelDrag();
                // A world left-click leaves any armed mode; it never selects in the same press.
                if (_battle.Select.WasPressedThisFrame() && !_uiHitTest.IsOverUi(_selectPressPosition))
                {
                    _abilities.CancelTargeting();
                    _superWeapons.Cancel();
                    if (_targeting.Pending != null) _targeting.Cancel();
                    return;
                }
                if (commandWorld)
                    InvokeCommand(position);
                return;
            }
            if (_battle.Select.WasPressedThisFrame())
            {
                Press(_selectPressPosition);
            }

            bool selectReleased = _battle.Select.WasReleasedThisFrame();
            if (_drag.IsPressed && !_drag.StartedOverUi && !selectReleased)
            {
                Track(position);
            }

            if (selectReleased)
            {
                Release(_selectReleasePosition);
            }

            if (commandWorld)
            {
                InvokeCommand(position);
            }
        }

        private void InvokeCommand(Vector2 position)
        {
            float now = Time.unscaledTime;
            bool isRepeat = now - _lastCommandTime <= DOUBLE_COMMAND_SECONDS &&
                            (position - _lastCommandPosition).sqrMagnitude <=
                            DOUBLE_COMMAND_PIXELS * DOUBLE_COMMAND_PIXELS;
            CommandClickCount = isRepeat ? CommandClickCount + 1 : 1;
            _lastCommandTime = now;
            _lastCommandPosition = position;
            WorldCommanded?.Invoke(position);
        }

        // TEMP diagnostics for the attack-move bug: remove once the cause is fixed.
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private static void LogDroppedCommand(Vector2 position)
        {
            string blocker = "unknown";
            UnityEngine.EventSystems.EventSystem eventSystem = UnityEngine.EventSystems.EventSystem.current;
            if (eventSystem != null)
            {
                var results = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
                eventSystem.RaycastAll(new UnityEngine.EventSystems.PointerEventData(eventSystem) { position = position },
                    results);
                if (results.Count > 0)
                    blocker = $"'{results[0].gameObject.name}' (root '{results[0].gameObject.transform.root.name}', " +
                              $"module {results[0].module.GetType().Name})";
            }
            Debug.Log($"[AttackMoveDebug] dropped: right-click counted as over UI; top UI hit {blocker}");
        }

        private void Press(Vector2 position)
        {
            bool isOverUi = _uiHitTest.IsOverUi(position);
            _drag.Begin(position.ToNumerics(), isOverUi);
            if (!isOverUi)
            {
                WorldPressed?.Invoke(position);
            }
        }

        private void CancelDrag()
        {
            bool wasDragging = _drag.HasDragged;
            _drag.End();
            if (wasDragging) DragCanceled?.Invoke();
        }

        private void Track(Vector2 position)
        {
            System.Numerics.Vector2 movement = _drag.Move(position.ToNumerics());
            TryStartDrag(position);
            if (_drag.HasDragged && movement.LengthSquared() > Mathf.Epsilon)
            {
                DragChanged?.Invoke(position);
            }
        }

        private void Release(Vector2 position)
        {
            if (_drag.IsPressed && !_drag.StartedOverUi)
            {
                if (TryStartDrag(position))
                {
                    DragChanged?.Invoke(position);
                }

                if (_drag.HasDragged)
                {
                    DragEnded?.Invoke(position);
                }
                else if (!_uiHitTest.IsOverUi(position))
                {
                    WorldClicked?.Invoke(position);
                }
            }

            _drag.End();
        }

        private bool TryStartDrag(Vector2 position)
        {
            if (!_drag.TryStartDrag(position.ToNumerics()))
            {
                return false;
            }

            DragStarted?.Invoke(new Vector2(_drag.PressPosition.X, _drag.PressPosition.Y));
            return true;
        }
    }
}
