using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public sealed class ShipDestroyFacade : IDestroyFacade
    {
        private readonly HealthModel _healthModel;

        public ShipDestroyFacade(HealthModel healthModel)
        {
            _healthModel = healthModel;
        }

        public void Destroy()
        {
            _healthModel.Kill();
        }
    }
}
