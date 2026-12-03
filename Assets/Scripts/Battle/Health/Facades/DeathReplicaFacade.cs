using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Health
{
    public sealed class DeathReplicaFacade : IDeathReplicaFacade
    {
        private readonly HealthModel _healthModel;

        public DeathReplicaFacade(HealthModel healthModel)
        {
            _healthModel = healthModel;
        }

        public void Die() => _healthModel.Kill();
    }
}
