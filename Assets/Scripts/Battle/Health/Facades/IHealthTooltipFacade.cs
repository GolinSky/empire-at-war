using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Health
{
    /// <summary>Hull, shield and regeneration values for tooltips (ships, squadrons, platforms, mining facilities).</summary>
    public interface IHealthTooltipFacade : IEntityFacade
    {
        IHealthTooltipObserver Health { get; }
    }
}
