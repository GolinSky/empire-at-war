using System;
using System.Collections.Generic;
using UnityEngine;
using EmpireAtWar.Battle.Map;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public class ShipService : IShipService
    {
        private const float SHIP_CAPTURE_STRENGTH = 1f;

        private readonly List<IShipEntity> _shipEntities = new List<IShipEntity>();

        public event Action<IShipEntity> ShipAdded;

        public event Action<IShipEntity> ShipRemoved;

        public IReadOnlyList<IShipEntity> Ships => _shipEntities;

        public void Add(IShipEntity entity)
        {
            _shipEntities.Add(entity);
            ShipAdded?.Invoke(entity);
        }

        public void Remove(IShipEntity entity)
        {
            if (_shipEntities.Remove(entity))
            {
                ShipRemoved?.Invoke(entity);
            }
        }

        public void AddShipStrength(Func<Vector3, bool> contains, CaptureStrengthBuilder tally)
        {
            foreach (IShipEntity ship in _shipEntities)
            {
                if (contains(ship.WorldPosition))
                {
                    tally.Add(ship.Owner, SHIP_CAPTURE_STRENGTH);
                }
            }
        }
    }
}
