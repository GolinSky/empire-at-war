using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>Settings of a lasting ability that decide on their own when it should end, for AI and auto-power.</summary>
    public interface IShipAbilityAutoStopRule
    {
        bool ShouldAutoStop(ShipAbilityDependencies dependencies, IAbilityCasterFacade caster);
    }
}
