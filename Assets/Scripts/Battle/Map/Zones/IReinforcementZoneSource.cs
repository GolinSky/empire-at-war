using System.Collections.Generic;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Read access to the live reinforcement zones.</summary>
    public interface IReinforcementZoneSource
    {
        IReadOnlyList<ReinforcementZone> Zones { get; }
        float SquadronCaptureWeight { get; }
        (float Friendly, float Hostile) GetTeamStrengths(ReinforcementZone zone, PlayerId owner);
    }
}
