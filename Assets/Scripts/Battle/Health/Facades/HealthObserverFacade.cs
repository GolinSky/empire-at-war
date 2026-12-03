namespace EmpireAtWar.Battle.Health
{
    public sealed class HealthObserverFacade : IHealthObserverFacade
    {
        public IHealthModelObserver Health { get; }

        public HealthObserverFacade(IHealthModelObserver health) => Health = health;
    }
}
