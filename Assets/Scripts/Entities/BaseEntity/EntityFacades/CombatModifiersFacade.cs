using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;

namespace EmpireAtWar.Entities.BaseEntity.EntityFacades
{
    public class CombatModifiersFacade : ICombatModifiersFacade
    {
        public CombatModifiers Modifiers { get; }

        public CombatModifiersFacade(CombatModifiers modifiers)
        {
            Modifiers = modifiers;
        }
    }
}
