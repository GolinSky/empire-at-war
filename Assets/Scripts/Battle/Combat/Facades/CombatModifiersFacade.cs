using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Combat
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
