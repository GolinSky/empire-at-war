using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// G5: the main force's part in a team assault on a hostile station. The lead stages on its own bearing, a flank on
    /// the opposite side (of the lead AI or of a sieging human); both hold there until the joint final leg starts.
    /// </summary>
    internal sealed class EnemyTeamAssaultStaging
    {
        /// <summary>G5: staging stand-off beyond the station's own reach.</summary>
        private const float ASSAULT_STAGE_MARGIN = 400f;
        /// <summary>Turns from the point opposite the lead a flank tries, in order (<see cref="GetFlankStaging"/>).</summary>
        private static readonly float[] FLANK_STAGING_ANGLES = { 0f, 90f, -90f, 135f, -135f };

        private readonly PlayerSlot _owner;
        private readonly TeamAiPicture _teamPicture;
        private readonly IReinforcementZoneSource _zones;
        private readonly TeamHumanAllies _humanAllies;

        public EnemyTeamAssaultStaging(PlayerSlot owner, TeamAiPicture teamPicture, IReinforcementZoneSource zones,
            TeamHumanAllies humanAllies)
        {
            _owner = owner;
            _teamPicture = teamPicture;
            _zones = zones;
            _humanAllies = humanAllies;
        }

        /// <summary>
        /// G5: joins the team assault on the context's hostile station. The lead stages on its own bearing, a flank on the
        /// opposite side (of the lead AI or of a sieging human); both hold there until the joint final leg starts.
        /// </summary>
        internal void Update(EnemyStrategicContext context, float now)
        {
            context.AssaultStaging = null;
            IEntity station = context.EnemyBaseTarget;
            if (station == null || station.Status.IsDestroyed || context.Ships.Count == 0)
            {
                Leave();
                return;
            }
            Vector3 stationPosition = station.GetFacade<IEntityTransformFacade>().Transform.position;
            Vector3 approach = ToVector(EnemyStrategicContextBuilder.CalculateFleetCenter(context.Ships));
            Vector3? humanSiegeFrom = context.Snapshot.JoinsAllyAssault && _humanAllies.SiegeStationId == station.Id
                ? _humanAllies.GetCenterNear(stationPosition) : null;
            bool humanLeadInFight = humanSiegeFrom.HasValue && _humanAllies.SiegeInFight;
            TeamAiCooperation cooperation = _teamPicture.Cooperation;
            TeamAssaultRole role = cooperation.JoinAssault(_owner.Id, station.Id, stationPosition, approach,
                humanSiegeFrom, now, out Vector3 bearing);
            EnemyAssaultGateText.TeamAssault(context, role);
            if (role == TeamAssaultRole.None)
            {
                return;
            }

            float standOff = (station.TryGetFacade(out IStationHullFacade hull) ? hull.GetHullRadius(stationPosition) : 0f) +
                GetWeaponRange(station) + ASSAULT_STAGE_MARGIN;
            Vector3 staging = role == TeamAssaultRole.Lead
                ? stationPosition + bearing * standOff
                : GetFlankStaging(stationPosition, bearing, standOff);
            // L6: a force already inside the stand-off is in the fight; it is never pulled back out to stage.
            bool staged = EnemyZoneGeometry.PlanarDistance(approach, staging) <= FleetCohesion.RADIUS ||
                EnemyZoneGeometry.PlanarDistance(approach, stationPosition) <= standOff;
            cooperation.ReportStaged(_owner.Id, station.Id, staged);
            if (!cooperation.CanStartFinalLeg(station.Id, now, humanLeadInFight))
            {
                context.AssaultStaging = staging;
            }

            EnemyAssaultGateText.Staged(context, staged, context.AssaultStaging == null, humanLeadInFight);
        }

        internal void Leave() => _teamPicture.Cooperation.LeaveAssault(_owner.Id);

        /// <summary>Weapon reach of a unit or an armed structure; 0 without weapons.</summary>
        internal static float GetWeaponRange(IEntity entity) =>
            entity.TryGetFacade(out IUnitCombatObserverFacade combat) ? combat.WeaponRange :
            entity.TryGetFacade(out IWeaponReachFacade reach) ? reach.WeaponRange : 0f;

        /// <summary>
        /// The flank's staging point: opposite the lead's bearing, unless that lies outward of the station (farther from
        /// the center zone than the station plus half the stand-off). Battle 20261207_125225: a station near the map edge
        /// put the flank 500 outside the map; the ally waited out the 60 s timeout and attacked alone. Then the sides
        /// (±90°), then ±45° from the lead's bearing; else beside the lead.
        /// </summary>
        private Vector3 GetFlankStaging(Vector3 station, Vector3 bearing, float standOff)
        {
            if (!(EnemyZoneGeometry.GetCenterPosition(_zones.Zones) is Vector3 center))
            {
                return station - bearing * standOff;
            }

            float limit = EnemyZoneGeometry.PlanarDistance(station, center) + standOff * 0.5f;
            foreach (float angle in FLANK_STAGING_ANGLES)
            {
                Vector3 staging = station + Quaternion.AngleAxis(angle, Vector3.up) * -bearing * standOff;
                if (EnemyZoneGeometry.PlanarDistance(staging, center) <= limit)
                {
                    return staging;
                }
            }
            return station + bearing * standOff;
        }
    }
}
