using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Abilities;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Orders a unit to close to the ability range of the target and then use the ability.
    /// Any later order replaces the pending cast.
    /// </summary>
    public interface IAbilityCastFacade : IEntityFacade
    {
        void CastAbility(ShipAbilityId id, IEntity target, float range);
    }
}
