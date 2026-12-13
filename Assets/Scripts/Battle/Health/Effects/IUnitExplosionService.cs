using System.Collections.Generic;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Health
{
    public interface IUnitExplosionService
    {
        /// <summary>Plays an explosion of the given kind that covers the hull renderers' bounds.</summary>
        void Spawn(IReadOnlyList<Renderer> hullRenderers, UnitExplosionKind kind, float coverageScale = 1f,
            PlayerId? soundOwner = null, bool bigSound = false);
    }
}
