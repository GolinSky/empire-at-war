using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Entities.Game;
using EmpireAtWar.Entities.SuperWeapons;

namespace EmpireAtWar.Models.Factions
{
    /// <summary>What one player's faction can build, with the shared structures resolved to purchase data.</summary>
    public sealed class FactionRoster
    {
        public FactionDefinition Definition { get; }
        public FactionType FactionType => Definition.FactionType;
        public Dictionary<ShipType, FactionData> Ships => Definition.Ships;
        public Dictionary<SquadronType, FactionData> Squadrons => Definition.Squadrons;
        public Dictionary<ResearchType, ResearchLineData> ResearchLines => Definition.ResearchLines;
        public Dictionary<MiningFacilityType, FactionData> MiningFacilities { get; } = new();
        public Dictionary<DefendPlatformType, FactionData> DefendPlatforms { get; } = new();
        public Dictionary<SuperWeaponType, FactionData> SuperWeapons { get; } = new();

        public FactionRoster(
            FactionDefinition definition,
            MiningFacilityCatalog miningFacilities,
            DefendPlatformCatalog defendPlatforms,
            SuperWeaponCatalog superWeapons,
            BattleFeatures features = BattleFeatures.All)
        {
            Definition = definition;
            if ((features & BattleFeatures.MiningSites) != 0)
                foreach (MiningFacilityType type in definition.MiningFacilities)
                    MiningFacilities.Add(type, miningFacilities.Get(type));
            foreach (DefendPlatformType type in definition.DefendPlatforms)
                DefendPlatforms.Add(type, defendPlatforms.Get(type));
            if ((features & BattleFeatures.SuperWeapons) != 0)
                foreach (SuperWeaponType type in definition.SuperWeapons)
                    SuperWeapons.Add(type, superWeapons.Get(type));
        }
    }
}
