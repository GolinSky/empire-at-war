using UnityEngine;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    public interface ICompositeBeamFacade : IEntityFacade
    {
        Transform Muzzle { get; }
    }
}
