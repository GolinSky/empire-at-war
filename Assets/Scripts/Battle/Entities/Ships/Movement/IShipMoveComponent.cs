using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    /// <summary>Movement as the owning ship entity sees it: behaviour API plus wiring and notifications.</summary>
    public interface IShipMoveComponent : IShipMovement
    {
        event Action<Vector3> DestinationChanged;

        event Action<Vector3> LookingAt;


        event Action HyperSpaceCompleted;

        /// <summary>Raised when <see cref="IShipMovement.IsMoving"/> flips; the argument is the new value.</summary>
        event Action<bool> MovingChanged;

        float NavigationSpeed { get; }

        /// <summary>The visible hull, banked into turns: a wreck takes its pose.</summary>
        Transform HullTransform { get; }

        void ApplyMoveCoefficient(float coefficient);

        void HandleSelection(bool isSelected);

    }
}
