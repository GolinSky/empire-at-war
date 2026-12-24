using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Assets;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>What one player's faction can build, with the shared structures resolved to purchase data.</summary>
    public sealed class FactionRoster
    {
        public FactionDefinition Definition { get; }
        public FactionType FactionType => Definition.FactionType;
        /// <summary>The definition's ships without the classes the battle's rules ban.</summary>
        public Dictionary<ShipType, FactionData> Ships { get; }
        public Dictionary<SquadronType, FactionData> Squadrons => Definition.Squadrons;
        /// <summary>The definition's lines without the tiers the battle's rules drop (<see cref="ResearchLineData.TrimFor"/>).</summary>
        public Dictionary<ResearchType, ResearchLineData> ResearchLines { get; }
        public Dictionary<MiningFacilityType, FactionData> MiningFacilities { get; } = new();
        public Dictionary<DefendPlatformType, FactionData> DefendPlatforms { get; } = new();
        public Dictionary<SuperWeaponType, FactionData> SuperWeapons { get; } = new();

        public FactionRoster(
            FactionDefinition definition,
            MiningFacilityCatalog miningFacilities,
            DefendPlatformCatalog defendPlatforms,
            SuperWeaponCatalog superWeapons,
            BattleRules rules,
            IAssetService assets,
            UnitCatalog units,
            BattleFeatures features = BattleFeatures.All)
        {
            Definition = definition;
            Ships = rules.BansShips ? GetAllowedShips(definition, rules, assets, units) : definition.Ships;
            if ((features & BattleFeatures.Research) == 0)
                ResearchLines = new Dictionary<ResearchType, ResearchLineData>();
            else
                ResearchLines = rules.TrimsResearch
                    ? definition.ResearchLines.ToDictionary(line => line.Key, line => line.Value.TrimFor(line.Key, rules))
                    : definition.ResearchLines;
            if ((features & BattleFeatures.MiningSites) != 0)
                foreach (MiningFacilityType type in definition.MiningFacilities)
                    MiningFacilities.Add(type, miningFacilities.Get(type));
            if ((features & BattleFeatures.DefendPlatforms) != 0)
                foreach (DefendPlatformType type in definition.DefendPlatforms)
                    DefendPlatforms.Add(type, defendPlatforms.Get(type));
            if ((features & BattleFeatures.SuperWeapons) != 0)
                foreach (SuperWeaponType type in definition.SuperWeapons)
                    SuperWeapons.Add(type, superWeapons.Get(type));
        }

        /// <summary>True for a ship the Merchant Space Dock sells.</summary>
        public bool IsDockShip(ShipType ship) => Definition.DockShips.Contains(ship);

        /// <summary>A new dictionary: the definition's own is shared asset data.</summary>
        private static Dictionary<ShipType, FactionData> GetAllowedShips(FactionDefinition definition, BattleRules rules,
            IAssetService assets, UnitCatalog units)
        {
            var allowed = new Dictionary<ShipType, FactionData>();
            foreach (KeyValuePair<ShipType, FactionData> ship in definition.Ships)
            {
                if (rules.Allows(assets.Load<ShipData>(units.GetShip(ship.Key).Data.AssetGUID).ShipClass))
                {
                    allowed.Add(ship.Key, ship.Value);
                }
            }

            return allowed;
        }
    }
}
