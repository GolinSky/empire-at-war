using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Models.Health;

namespace EmpireAtWar.Entities.BaseEntity.EntityFacades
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
