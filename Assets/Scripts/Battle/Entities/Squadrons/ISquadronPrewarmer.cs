using System.Threading;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public interface ISquadronPrewarmer
    {
        Awaitable PrewarmAsync(CancellationToken cancellationToken);
    }
}
