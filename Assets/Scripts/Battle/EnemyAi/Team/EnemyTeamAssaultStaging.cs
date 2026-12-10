using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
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
        /// <summary>
        /// G3: a staging point keeps this far inside the map edge, so the fleet body (<see cref="FleetCohesion.RADIUS"/>)
        /// fits. Battle 20261210_134157: a flank staging point lay 160+ outside the map.
        /// </summary>
        internal const float MAP_EDGE_MARGIN = FleetCohesion.RADIUS;

        private readonly PlayerSlot _owner;
        private readonly TeamAiPicture _teamPicture;
        private readonly IReinforcementZoneSource _zones;
        private readonly TeamHumanAllies _humanAllies;
        private readonly IMapModelObserver _map;

        public EnemyTeamAssaultStaging(PlayerSlot owner, TeamAiPicture teamPicture, IReinforcementZoneSource zones,
            TeamHumanAllies humanAllies, IMapModelObserver map)
        {
            _owner = owner;
            _teamPicture = teamPicture;
            _zones = zones;
            _humanAllies = humanAllies;
            _map = map;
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

            float standOff = GetStationReach(station, stationPosition) + ASSAULT_STAGE_MARGIN;
            Vector3 staging = role == TeamAssaultRole.Lead
                ? ClampToMap(stationPosition + bearing * standOff)
                : GetFlankStaging(stationPosition, bearing, standOff);
            // L6: a force already inside the stand-off is in the fight; it is never pulled back out to stage. G2 (battle
            // 20261210_134157: both fleets sent back to staging while they fired on the station): it gets no staging
            // point, so the state attacks, and it counts as staged.
            bool inStandOff = EnemyZoneGeometry.PlanarDistance(approach, stationPosition) <= standOff;
            bool staged = inStandOff || EnemyZoneGeometry.PlanarDistance(approach, staging) <= FleetCohesion.RADIUS;
            cooperation.ReportStaged(_owner.Id, station.Id, staged);
            bool finalLeg = cooperation.CanStartFinalLeg(station.Id, now, humanLeadInFight);
            if (!finalLeg && !inStandOff)
            {
                context.AssaultStaging = staging;
            }

            string stageStart = cooperation.GetStageStart(station.Id, now, out float stageAge);
            EnemyAssaultGateText.Staged(context, staged, finalLeg, humanLeadInFight, inStandOff, stageStart, stageAge);
        }

        internal void Leave() => _teamPicture.Cooperation.LeaveAssault(_owner.Id);

        /// <summary>Weapon reach of a unit or an armed structure; 0 without weapons.</summary>
        internal static float GetWeaponRange(IEntity entity) =>
            entity.TryGetFacade(out IUnitCombatObserverFacade combat) ? combat.WeaponRange :
            entity.TryGetFacade(out IWeaponReachFacade reach) ? reach.WeaponRange : 0f;

        /// <summary>How far from its center a station's guns reach: hull radius + weapon range.</summary>
        internal static float GetStationReach(IEntity station, Vector3 stationPosition) =>
            (station.TryGetFacade(out IStationHullFacade hull) ? hull.GetHullRadius(stationPosition) : 0f) +
            GetWeaponRange(station);

        /// <summary>
        /// The flank's staging point: opposite the lead's bearing, unless that lies outward of the station (farther from
        /// the center zone than the station plus half the stand-off). Battle 20261207_125225: a station near the map edge
        /// put the flank 500 outside the map; the ally waited out the 60 s timeout and attacked alone. Then the sides
        /// (±90°), then ±45° from the lead's bearing; else beside the lead. G3 (battle 20261210_134157: a point 160+
        /// outside the map passed the center test): every candidate must also lie <see cref="MAP_EDGE_MARGIN"/> inside
        /// the map; the fallback beside the lead is clamped into it.
        /// </summary>
        private Vector3 GetFlankStaging(Vector3 station, Vector3 bearing, float standOff)
        {
            Vector3? center = EnemyZoneGeometry.GetCenterPosition(_zones.Zones);
            float limit = center.HasValue
                ? EnemyZoneGeometry.PlanarDistance(station, center.Value) + standOff * 0.5f
                : float.PositiveInfinity;
            foreach (float angle in FLANK_STAGING_ANGLES)
            {
                Vector3 staging = station + Quaternion.AngleAxis(angle, Vector3.up) * -bearing * standOff;
                if (IsInsideMap(staging) &&
                    (!center.HasValue || EnemyZoneGeometry.PlanarDistance(staging, center.Value) <= limit))
                {
                    return staging;
                }
            }
            return ClampToMap(station + bearing * standOff);
        }

        /// <summary>G3: <paramref name="point"/> lies at least <see cref="MAP_EDGE_MARGIN"/> inside the map edge.</summary>
        private bool IsInsideMap(Vector3 point)
        {
            Vector3 clamped = ClampToMap(point);
            return Mathf.Approximately(clamped.x, point.x) && Mathf.Approximately(clamped.z, point.z);
        }

        private Vector3 ClampToMap(Vector3 point) =>
            ShipAvoidancePlanner.ClampToMap(point, _map.SizeRange, MAP_EDGE_MARGIN);
    }
}
