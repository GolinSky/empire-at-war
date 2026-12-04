using EmpireAtWar.Battle.Entities;
using System.Collections.Generic;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Health
{
    public sealed class HardPointsFacade : IHardPointsFacade
    {
        private readonly HealthComponent _source;

        public IReadOnlyList<IHardPointStatus> HardPoints => _source.HardPoints;

        public HardPointsFacade(HealthComponent source)
        {
            _source = source;
        }
    }
}
