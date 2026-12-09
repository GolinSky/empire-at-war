using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemySquadronCommander"/>'s wing tables, one shared instance: what the planners write each decision
    /// and what <c>IssueOrder</c> and <c>Release</c> read. <see cref="Squadrons"/> iteration order is behaviour: never
    /// copy or rebuild it.
    /// </summary>
    internal sealed class EnemyWingAssignments
    {
        internal Dictionary<ISquadronFacade, CommandedSquadron> Squadrons { get; } =
            new Dictionary<ISquadronFacade, CommandedSquadron>();
        internal EnemySquadronCaptureAssignments CaptureAssignments { get; } = new EnemySquadronCaptureAssignments();
        /// <summary>Wings spread over the capture targets outside their group zone; filled each capture pass.</summary>
        internal List<ISquadronFacade> CaptureSquadrons { get; } = new List<ISquadronFacade>();
        internal EnemyWingGroup CenterGroup { get; } = new EnemyWingGroup(EnemyWingRole.Center);
        // One group per outer zone, nearest home first.
        internal List<EnemyWingGroup> OuterGroups { get; } = new List<EnemyWingGroup>();
        internal HashSet<ISquadronFacade> Escorts { get; } = new HashSet<ISquadronFacade>();
        internal List<IEntity> EscortTargets { get; } = new List<IEntity>();
        internal int NextEscortTarget { get; set; }
        internal Dictionary<ISquadronFacade, HostileSighting> Raids { get; } =
            new Dictionary<ISquadronFacade, HostileSighting>();
        // Bombers without a raid attack the ship their team's ships are fighting.
        internal Dictionary<ISquadronFacade, IEntity> BomberStrikes { get; } = new Dictionary<ISquadronFacade, IEntity>();
        // Bombers without a winnable mine hold at the center of the nearest own held zone.
        internal Dictionary<ISquadronFacade, Vector3> BomberHolds { get; } = new Dictionary<ISquadronFacade, Vector3>();
        /// <summary>Zone macro: fighter wings guarding a striking bomber wing of their group; filled each raid pass.</summary>
        internal Dictionary<ISquadronFacade, ISquadronFacade> BomberEscorts { get; } =
            new Dictionary<ISquadronFacade, ISquadronFacade>();
        /// <summary>Zone macro: wings hunting a hostile squadron in their zone; filled each capture pass.</summary>
        internal Dictionary<ISquadronFacade, HostileSighting> Hunts { get; } =
            new Dictionary<ISquadronFacade, HostileSighting>();

        /// <summary>Squadron revealing fog because no build space is visible; null when none is needed.</summary>
        internal ISquadronFacade Scout { get; set; }
        internal Vector3 ScoutTarget { get; set; }
        internal ISquadronFacade PatrolWing { get; set; }
        /// <summary>P6: the wing holding a staging point near a far task; null when none.</summary>
        internal ISquadronFacade PathfinderWing { get; set; }

        internal Vector3? StationDefense { get; set; }
        internal Vector3? ZoneScoutTarget { get; set; }
        internal int OuterWingCount { get; set; } = 1;
        internal bool WingPatrolEnabled { get; set; }

        /// <summary>
        /// A wing takes commander orders unless it is a hangar wing still guarding its carrier. Carrier bombers are
        /// always free: they join group A's strikes and stay with the carrier only while they have nothing to strike
        /// (battle 20261207_152659: carrier bombers stood beside their carriers the whole battle).
        /// </summary>
        internal static bool IsFree(CommandedSquadron commanded) =>
            !commanded.IsHangarLaunched || commanded.Orders.CurrentOrder != UnitOrderType.Guard ||
            commanded.Profile.ShipClass == ShipClass.Bomber;

        /// <summary>
        /// P5 (user 2026-12-09): a hero wing (combat profile <see cref="ShipClass.HeroStrikecraft"/>) never captures: it
        /// joins no wing group, so it gets no capture target, raid, escort or scout seat there.
        /// </summary>
        internal static bool IsHeroWing(CommandedSquadron commanded) =>
            commanded.Profile.ShipClass == ShipClass.HeroStrikecraft;

        /// <summary>A hangar wing that still guards its carrier.</summary>
        internal bool IsGuardingCarrier(ISquadronFacade wing)
        {
            CommandedSquadron commanded = Squadrons[wing];
            return commanded.IsHangarLaunched && commanded.Orders.CurrentOrder == UnitOrderType.Guard;
        }

        internal bool IsGrouped(ISquadronFacade wing)
        {
            if (CenterGroup.Members.Contains(wing))
            {
                return true;
            }

            foreach (EnemyWingGroup group in OuterGroups)
            {
                if (group.Members.Contains(wing))
                {
                    return true;
                }
            }

            return false;
        }

        internal Vector3 GetHome(AiWorldSnapshot worldSnapshot, PlayerId owner)
        {
            Vector3 fallback = default;
            foreach (ISquadronFacade wing in Squadrons.Keys)
            {
                fallback = wing.WorldPosition;
                break;
            }
            return EnemyZoneGeometry.GetOpeningHome(worldSnapshot, owner, fallback);
        }
    }
}
