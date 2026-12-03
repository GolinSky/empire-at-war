using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Entities.SuperWeapons;
using EmpireAtWar.Models.Factions;

namespace EmpireAtWar.Controllers.Factions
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

    public class UnitRequestFactory : IUnitRequestFactory
    {
        private readonly bool _superWeaponsEnabled;

        public UnitRequestFactory(bool superWeaponsEnabled = true) => _superWeaponsEnabled = superWeaponsEnabled;

        public ShipUnitRequest ConstructUnitRequest(FactionData factionData, ShipType shipType)
        {
            return new ShipUnitRequest(factionData, shipType);
        }

        public SquadronUnitRequest ConstructUnitRequest(FactionData factionData, SquadronType squadronType)
        {
            return new SquadronUnitRequest(factionData, squadronType);
        }

        public LevelUnitRequest ConstructUnitRequest(FactionData factionData, int level)
        {
            return new LevelUnitRequest(factionData, level);
        }

        public MiningFacilityUnitRequest ConstructUnitRequest(FactionData factionData, MiningFacilityType miningFacilityType)
        {
            return new MiningFacilityUnitRequest(factionData, miningFacilityType);
        }

        public DefendPlatformUnitRequest ConstructUnitRequest(FactionData factionData, DefendPlatformType platformType)
        {
            return new DefendPlatformUnitRequest(factionData, platformType);
        }

        public ResearchUnitRequest ConstructUnitRequest(FactionData factionData, ResearchType researchType, int tier)
        {
            return new ResearchUnitRequest(factionData, researchType, tier);
        }

        public SuperWeaponUnitRequest ConstructUnitRequest(FactionData factionData, SuperWeaponType superWeaponType)
        {
            if (!_superWeaponsEnabled) throw new System.InvalidOperationException("Super weapons are disabled for this player.");
            return new SuperWeaponUnitRequest(factionData, superWeaponType);
        }

        public SecondStationUnitRequest ConstructSecondStationRequest(FactionData factionData) =>
            new SecondStationUnitRequest(factionData);

        public SecondStationLevelUnitRequest ConstructSecondStationLevelRequest(FactionData factionData, int level) =>
            new SecondStationLevelUnitRequest(factionData, level);
    }
}
