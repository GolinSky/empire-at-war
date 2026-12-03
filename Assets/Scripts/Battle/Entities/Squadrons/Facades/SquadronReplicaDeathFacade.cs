using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public sealed class SquadronReplicaDeathFacade : IDeathReplicaFacade
    {
        private readonly SquadronHealthModel _health;

        public SquadronReplicaDeathFacade(SquadronHealthModel health)
        {
            _health = health;
        }

        public void Die() => _health.Kill();
    }
}
