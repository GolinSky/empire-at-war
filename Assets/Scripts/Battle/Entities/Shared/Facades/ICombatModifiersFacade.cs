using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Entities
{
    public interface ICombatModifiersFacade : IEntityFacade
    {
        CombatModifiers Modifiers { get; }
    }
}
