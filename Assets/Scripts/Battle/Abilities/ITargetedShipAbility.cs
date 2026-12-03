using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>A running ability aimed at one enemy entity.</summary>
    public interface ITargetedShipAbility
    {
        IEntity Target { get; }
    }
}
