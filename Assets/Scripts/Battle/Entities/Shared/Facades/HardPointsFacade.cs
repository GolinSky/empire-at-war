using System.Collections.Generic;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Entities
{
    public sealed class HardPointsFacade : IHardPointsFacade
    {
        private readonly IHardPointsSource _source;

        public IReadOnlyList<IHardPointStatus> HardPoints => _source.HardPoints;

        public HardPointsFacade(IHardPointsSource source)
        {
            _source = source;
        }
    }
}
