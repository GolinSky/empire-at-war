using UnityEngine;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;

namespace EmpireAtWar.Battle.Abilities
{
    public sealed class CompositeBeamFacade : ICompositeBeamFacade
    {
        public Transform Muzzle { get; }

        public CompositeBeamFacade(ShipEntity ship)
        {
            Muzzle = ship.CompositeBeamMuzzle;
        }
    }
}
