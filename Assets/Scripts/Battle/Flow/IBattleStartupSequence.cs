using System.Threading;
using UnityEngine;

namespace EmpireAtWar.Battle.Flow
{
    public interface IBattleStartupSequence
    {
        /// <summary>Loads the map and prepares the battle; completes when the battle can run.</summary>
        Awaitable RunAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Finishes the preparation the first seconds of a battle do not need; runs in battle frames, a little
        /// per frame.
        /// </summary>
        Awaitable FinishInBattleAsync(CancellationToken cancellationToken);
    }
}
