using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Combat
{
    public interface ICombatModifiersFacade : IEntityFacade
    {
        CombatModifiers Modifiers { get; }
    }
}
