using System;

namespace EmpireAtWar.Battle.Entities
{
    [Flags]
    public enum UnitHighlight
    {
        None = 0,
        Hovered = 1,
        Selected = 2,
        AttackTargeted = 4
    }
}
