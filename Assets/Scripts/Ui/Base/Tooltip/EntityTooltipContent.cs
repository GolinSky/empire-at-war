using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Ui.Base.Tooltip
{
    public sealed class EntityTooltipContent
    {
        private readonly UnitSheetCatalog _sheets;
        private readonly MatchupRules _matchups;
        private readonly DefendPlatformCatalog _platforms;
        private readonly StationLevelData _stationLevels;

        public EntityTooltipContent(UnitSheetCatalog sheets, MatchupRules matchups, DefendPlatformCatalog platforms,
            StationLevelData stationLevels)
        {
            _sheets = sheets;
            _matchups = matchups;
            _platforms = platforms;
            _stationLevels = stationLevels;
        }

        public TooltipContent Build(IEntity entity, string ownerName, string hint = null)
        {
            var stats = new List<TooltipStat>();
            string order = entity.TryGetFacade(out IUnitOrderObserverFacade orders)
                ? $" · Order: {orders.CurrentOrder}" : "";
            string status = $"Owner: {ownerName} · {UnitLabels.Of(entity.Status.ShipClass)}{order}";
            if (entity.TryGetFacade(out ICombatModifiersFacade combat))
            {
                var modifiers = combat.Modifiers;
                if (modifiers.IsDamageDealtModified()) stats.Add(new TooltipStat(label: "Damage modifier", current: modifiers.DamageMultiplier, format: "0.##'×'"));
                if (modifiers.IsFireDelayModified()) stats.Add(new TooltipStat(label: "Reload time", current: modifiers.FireDelayMultiplier, format: "0.##'×'"));
                if (modifiers.IsSpeedModified()) stats.Add(new TooltipStat(label: "Speed modifier", current: modifiers.SpeedMultiplier, format: "0.##'×'"));
                if (modifiers.IsDamageTakenModified()) stats.Add(new TooltipStat(label: "Damage taken", current: modifiers.DamageTakenMultiplier, format: "0.##'×'"));
            }

            return BuildFor(entity, stats, hint == null ? status : status + "\n" + hint);
        }

        // Rows and strings match the per-entity tooltip facades this replaced (W5-e): ships, squadrons, defense
        // platforms, mining facilities, then stations.
        private TooltipContent BuildFor(IEntity entity, List<TooltipStat> stats, string status)
        {
            if (entity.TryGetFacade(out IUnitTypeFacade unit))
            {
                UnitSheet sheet = _sheets.Get(unit.UnitTypeId);
                var rows = new List<TooltipStat>();
                UnitStatRows.Add(rows, sheet, entity.GetFacade<IHealthTooltipFacade>().Health);
                if (unit.UnitTypeId.IsSquadron)
                {
                    IReadOnlyList<IReadOnlyHardPointModel> members = entity.Health().HardPointModels;
                    rows.Add(new TooltipStat(label: "Surviving fighters", current: members.Count(member => !member.IsDestroyed),
                        max: members.Count));
                }
                rows.AddRange(stats);
                return UnitTooltipContent.Build(sheet, _matchups, rows, status: status);
            }

            if (entity.TryGetFacade(out IDefendPlatformTypeFacade platform))
            {
                if (_platforms.TryGetPurchase(platform.Type, out FactionData purchase))
                {
                    return UnitTooltipContent.Build(purchase, stats, status: status);
                }

                DefendPlatformDefinition definition = _platforms.GetDefinition(platform.Type);
                HealthTooltipStats.AddHullAndShields(stats, entity.GetFacade<IHealthTooltipFacade>().Health);
                return new TooltipContent(title: definition.DisplayName, description: definition.Description, stats: stats,
                    status: status);
            }

            if (entity.TryGetFacade(out IMiningFacilityFacade mining))
            {
                HealthTooltipStats.AddHullAndShields(stats, entity.GetFacade<IHealthTooltipFacade>().Health);
                stats.Add(new TooltipStat(label: "Base income per payment", current: mining.BaseIncome));
                return new TooltipContent(title: "Mining facility", description: "Provides recurring credits to its owner.", stats: stats, status: status);
            }

            // A station's kind facade carries its faction as the type id.
            string iconKey = _stationLevels.GetStationIconKey((FactionType)entity.GetFacade<IStructureKindFacade>().TypeId);
            return new TooltipContent(title: "Space station", description: "Produces units, research and upgrades. Select to open the station roster.",
                iconKey: iconKey, subtitle: $"Level {entity.GetFacade<IStationLevelFacade>().CurrentLevel}", stats: stats, status: status);
        }
    }
}
