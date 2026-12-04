using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public sealed class NavigateState : IShipState
    {
        private readonly IShipMovement _shipMoveComponent;

        private Vector3 _destination;

        private bool _hasPendingDestination;

        public bool IsComplete => !_shipMoveComponent.IsMoving;

        public NavigateState(IShipMovement shipMoveComponent)
        {
            _shipMoveComponent = shipMoveComponent;
        }

        public void SetWorldDestination(Vector3 destination)
        {
            _destination = destination;
            _hasPendingDestination = true;
        }

        public void Enter()
        {
            if (!_hasPendingDestination)
            {
                throw new InvalidOperationException("NavigateState requires a destination before Enter.");
            }

            _shipMoveComponent.MoveToPosition(_destination);
            _hasPendingDestination = false;
        }

        public void Tick(float deltaTime)
        {
        }

        public void Exit()
        {
        }
    }
}
