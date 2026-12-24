using System.Threading;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public interface ISquadronPrewarmer
    {
        /// <summary>Builds the pool's squadrons, waiting a frame whenever <paramref name="budget"/> is spent.</summary>
        Awaitable PrewarmAsync(FrameBudget budget, CancellationToken cancellationToken);
    }
}
