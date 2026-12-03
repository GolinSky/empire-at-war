using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// Lets an IEntity fake answer IHealthObserverFacade the way EntityInstaller does in a real entity: with its own
    /// status object when that is a full health observer.
    /// </summary>
    public static class TestHealthFacade
    {
        public static bool TryGet<TFacade>(IEntityStatus status, out TFacade facade) where TFacade : IEntityFacade
        {
            if (typeof(TFacade) == typeof(IHealthObserverFacade) && status is IHealthModelObserver health)
            {
                facade = (TFacade)(IEntityFacade)new HealthObserverFacade(health);
                return true;
            }

            facade = default;
            return false;
        }
    }
}
