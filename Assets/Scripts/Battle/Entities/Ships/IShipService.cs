using System;
using System.Collections.Generic;
using UnityEngine;
using EmpireAtWar.Battle.Map;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public interface IShipService
    {
        event Action<IShipEntity> ShipAdded;

        event Action<IShipEntity> ShipRemoved;

        IReadOnlyList<IShipEntity> Ships { get; }

        void Add(IShipEntity entity);

        void Remove(IShipEntity entity);

        /// <summary>Adds every ship inside the area to the capture tally; a ship weighs 1.</summary>
        void AddShipStrength(Func<Vector3, bool> contains, CaptureStrengthBuilder tally);
    }
}
