using System.Threading;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    /// <summary>
    /// Builds one player's squadrons ahead of use. A step ends early, without an error, when the player's scope closes.
    /// </summary>
    public interface ISquadronPrewarmer
    {
        /// <summary>
        /// Builds the squadrons the player's station launches as the battle opens, waiting a frame whenever
        /// <paramref name="budget"/> is spent.
        /// </summary>
        Awaitable PrewarmStationAsync(FrameBudget budget, CancellationToken cancellationToken);

        /// <summary>
        /// Builds the rest of the pool: squadrons for production and for the hangars of the faction's ships.
        /// Squadrons spawned meanwhile are built on demand.
        /// </summary>
        Awaitable PrewarmFleetAsync(FrameBudget budget, CancellationToken cancellationToken);
    }
}
