using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public sealed class SquadronDestroyFacade : IDestroyFacade
    {
        private readonly SquadronHealthModel _health;

        public SquadronDestroyFacade(SquadronHealthModel health)
        {
            _health = health;
        }

        public void Destroy() => _health.Kill();
    }
}
