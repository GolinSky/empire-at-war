using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Components.Squadrons.Health;

namespace EmpireAtWar.Entities.Squadrons.EntityFacades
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
