using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;

namespace EmpireAtWar.Battle.Economy
{
    public interface IUnitRequestFactory
    {
        ShipUnitRequest ConstructUnitRequest(FactionData factionData, ShipType shipType);

        SquadronUnitRequest ConstructUnitRequest(FactionData factionData, SquadronType squadronType);

        LevelUnitRequest ConstructUnitRequest(FactionData factionData, int level);

        MiningFacilityUnitRequest ConstructUnitRequest(FactionData factionData, MiningFacilityType miningFacilityType);

        DefendPlatformUnitRequest ConstructUnitRequest(FactionData factionData, DefendPlatformType platformType);

        ResearchUnitRequest ConstructUnitRequest(FactionData factionData, ResearchType researchType, int tier);

        SuperWeaponUnitRequest ConstructUnitRequest(FactionData factionData, SuperWeaponType superWeaponType);

        SecondStationUnitRequest ConstructSecondStationRequest(FactionData factionData);

        SecondStationLevelUnitRequest ConstructSecondStationLevelRequest(FactionData factionData, int level);
    }
}
