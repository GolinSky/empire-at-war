using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Map
{
    public interface ICaptureSitePresence
    {
        (float Friendly, float Hostile) GetTeamStrengths(ICaptureSite site, PlayerId owner);

        bool HasHostileUnits(ICaptureSite site, PlayerId owner);
    }
}
