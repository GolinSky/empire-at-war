namespace EmpireAtWar.Battle.Health
{
    public sealed class HealthTooltipFacade : IHealthTooltipFacade
    {
        public IHealthTooltipObserver Health { get; }

        public HealthTooltipFacade(IHealthTooltipObserver health) => Health = health;
    }
}
