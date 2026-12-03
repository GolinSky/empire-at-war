using System.Threading;
using UnityEngine;

namespace EmpireAtWar.Battle.Flow
{
    public interface IBattleStartupSequence
    {
        /// <summary>Loads the map and prepares the battle; completes when the battle can run.</summary>
        Awaitable RunAsync(CancellationToken cancellationToken);
    }
}
