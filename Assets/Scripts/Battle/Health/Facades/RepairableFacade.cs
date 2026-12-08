using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Health
{
    public sealed class RepairableFacade : IRepairableFacade
    {
        private readonly HealthModel _health;

        public RepairableFacade(HealthModel health)
        {
            _health = health;
        }

        public bool NeedsRepair => _health.NeedsRepair;
        public float HullPercentage => _health.HullPercentage;
        public float MaxHull => _health.MaxHull;

        public void Repair(float fraction) => _health.Repair(fraction);
    }
}
