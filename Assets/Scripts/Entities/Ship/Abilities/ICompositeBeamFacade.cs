using UnityEngine;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Entities.Ship.Abilities
{
    public interface ICompositeBeamFacade : IEntityFacade
    {
        Transform Muzzle { get; }
    }
}
