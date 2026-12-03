using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Entities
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
