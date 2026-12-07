using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities.Ships;
using System;
using System.Collections.Generic;
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

namespace EmpireAtWar.Battle.EnemyAi
{
    public sealed class EnemyStrategicContext
    {
        public EnemyStrategicSnapshot Snapshot { get; internal set; }
        public float StateHeldSeconds { get; internal set; }
        /// <summary>
        /// The ships the state orders. While a hit-and-run cycle runs these are the group ships without
        /// <see cref="Strikers"/>; <see cref="Receivers"/> and <see cref="ShipForces"/> keep every ship.
        /// </summary>
        public IReadOnlyList<IShipEntity> Ships { get; private set; }
        public EnemyStrikePhase StrikePhase { get; private set; }
        /// <summary>Ships the hit-and-run cycle orders instead of the state; empty while the cycle is idle.</summary>
        public IReadOnlyList<IShipEntity> Strikers { get; private set; } = Array.Empty<IShipEntity>();
        public GameEntity StrikeTarget { get; private set; }
        /// <summary>Where the strike ships pull back to and recover.</summary>
        public Vector3? StrikeFallbackPoint { get; private set; }
        public IReadOnlyList<IShipEntity> AssaultCapitals { get; }
        public Vector3 CaptureTarget { get; }
        public GameEntity EnemyFleetTarget { get; private set; }
        public GameEntity EnemyBaseTarget { get; private set; }
        public GameEntity OwnBase { get; private set; }
        /// <summary>Closest known hostile near the fleet, ships before squadrons; null when none.</summary>
        public GameEntity LocalThreatTarget { get; private set; }
        /// <summary>Closest known undefended hostile structure; null when none.</summary>
        public GameEntity RaidTarget { get; private set; }
        public EnemyCaptureObjective CaptureObjective { get; }
        public GameEntity CaptureBlockingFacility { get; private set; }
        public GameEntity DefenseTarget { get; private set; }
        public string StationPressureReason { get; }
        public EnemyStationPressureTracker StationPressure { get; }
        public Func<Vector3, float, bool> IsDefensePointClear { get; }
        public Vector3? OrderDestination { get; set; }
        public string DefensePointReason { get; set; } = "";
        public Vector3? RetreatAnchor { get; }
        public Vector3? GuardPosition { get; }
        public string RecoveryReason { get; }
        public IReadOnlyDictionary<IShipEntity, GameEntity> Receivers { get; }
        public IReadOnlyDictionary<IShipEntity, ForceComposition> ShipForces { get; }
        public IReadOnlyDictionary<GameEntity, ForceComposition> TargetForces { get; }
        public float VisibleAdvantage { get; }
        public float UnseenInvestment { get; }
        public float EconomyPressure { get; }
        public int HeldShips { get; }
        public int TeamHeldZones { get; }
        /// <summary>The group was sent to one zone by the allocator, which already sized it: it commits every ship.</summary>
        public bool IsZoneForce { get; set; }
        /// <summary>
        /// Zone macro for ships (user 2026-12-07): the known hostile squadron near a zone force's capture objective
        /// its anti-strikecraft escorts attack, one attacking team strikecraft first, else the nearest; null when none.
        /// </summary>
        public GameEntity ZoneStrikecraftTarget { get; set; }
        /// <summary>
        /// Multi-target focus fire: the local fight's next hostile ships after <see cref="LocalThreatTarget"/>, in pick
        /// order; ships past the first kill group take these before any attack-moves (<c>EnemyStrikeOrders</c>).
        /// </summary>
        public IReadOnlyList<GameEntity> LocalFocusQueue { get; set; } = Array.Empty<GameEntity>();
        /// <summary>
        /// What an assault attacks now (S1a, S1b): a hostile ship fighting near the fleet (on the way or at the base),
        /// else a known hostile ship at the base, else a visible armed platform there, else the station itself.
        /// </summary>
        public GameEntity AssaultTarget { get; set; }
        /// <summary>
        /// The allied station or platform the defense answers when only it, not the own station, is threatened
        /// (W53 threats); null when the own station is the one to defend.
        /// </summary>
        public GameEntity DefendedAsset { get; set; }
        /// <summary>
        /// P3: last known center of the enemy fleet the hunt goes for when none of its ships is visible
        /// (<see cref="EnemyFleetTarget"/> is null then). The group attack-moves there.
        /// </summary>
        public Vector3? HuntPoint { get; set; }
        /// <summary><c>canAssault</c> parts of this build (W43 telemetry).</summary>
        public string AssaultGate { get; set; } = "";
        /// <summary>Where the local fight was rated: <c>body</c>, <c>all</c> or <c>death</c> (W43 telemetry).</summary>
        public string LocalOrigin { get; set; } = "all";
        /// <summary>
        /// G6.3: the first leg of a transfer from a point to a destination: a detour waypoint round known hostile forces,
        /// hostile relays and static defense, or the destination itself when the straight route is safe or no detour is.
        /// </summary>
        public Func<Vector3, Vector3, Vector3> RouteVia { get; set; } = (from, to) => to;
        /// <summary>G5: where the team assault holds this force before the joint final leg; null to attack now.</summary>
        public Vector3? AssaultStaging { get; set; }

        public EnemyStrategicContext(
            IReadOnlyList<IShipEntity> ships,
            GameEntity enemyFleetTarget,
            GameEntity enemyBaseTarget,
            GameEntity ownBase,
            EnemyStrategicSnapshot snapshot,
            Vector3 captureTarget,
            IReadOnlyDictionary<IShipEntity, ForceComposition> shipForces,
            IReadOnlyDictionary<GameEntity, ForceComposition> targetForces,
            IReadOnlyDictionary<IShipEntity, GameEntity> receivers = null,
            GameEntity localThreatTarget = null,
            GameEntity raidTarget = null,
            EnemyCaptureObjective captureObjective = null,
            GameEntity defenseTarget = null,
            string stationPressureReason = "",
            Vector3? retreatAnchor = null,
            string recoveryReason = "",
            EnemyStationPressureTracker stationPressure = null,
            Func<Vector3, float, bool> isDefensePointClear = null,
            GameEntity captureBlockingFacility = null,
            Vector3? guardPosition = null,
            IReadOnlyList<IShipEntity> assaultCapitals = null,
            float visibleAdvantage = 0f,
            float unseenInvestment = 0f,
            float economyPressure = 1f,
            int heldShips = 0,
            int teamHeldZones = 0)
        {
            Snapshot = snapshot;
            Ships = ships;
            AssaultCapitals = assaultCapitals;
            CaptureTarget = captureTarget;
            EnemyFleetTarget = enemyFleetTarget;
            EnemyBaseTarget = enemyBaseTarget;
            OwnBase = ownBase;
            Receivers = receivers;
            ShipForces = shipForces;
            TargetForces = targetForces;
            LocalThreatTarget = localThreatTarget;
            RaidTarget = raidTarget;
            CaptureObjective = captureObjective;
            CaptureBlockingFacility = captureBlockingFacility;
            DefenseTarget = defenseTarget;
            StationPressureReason = stationPressureReason;
            RetreatAnchor = retreatAnchor;
            GuardPosition = guardPosition;
            RecoveryReason = recoveryReason;
            StationPressure = stationPressure;
            IsDefensePointClear = isDefensePointClear;
            VisibleAdvantage = visibleAdvantage;
            UnseenInvestment = unseenInvestment;
            EconomyPressure = economyPressure;
            HeldShips = heldShips;
            TeamHeldZones = teamHeldZones;
        }

        /// <summary>Hands <paramref name="strikers"/> to the hit-and-run cycle; the state orders <paramref name="stateShips"/>.</summary>
        public void SetStrikeCycle(EnemyStrikePhase phase, GameEntity target, IReadOnlyList<IShipEntity> strikers,
            Vector3? fallbackPoint, IReadOnlyList<IShipEntity> stateShips)
        {
            StrikePhase = phase;
            StrikeTarget = target;
            Strikers = strikers;
            StrikeFallbackPoint = fallbackPoint;
            Ships = stateShips;
        }

        /// <summary>
        /// Drops ships and targets destroyed or despawned since the context was built: a group is evaluated frames
        /// before its cycle publishes, so telemetry and markers must not read a destroyed view. A gone target becomes
        /// null; the ship list is copied only when a ship is gone.
        /// </summary>
        public void ForgetGone(Predicate<long> isGone)
        {
            List<IShipEntity> live = null;
            for (int i = 0; i < Ships.Count; i++)
            {
                if (isGone(Ships[i].EntityId))
                {
                    if (live != null)
                    {
                        continue;
                    }

                    live = new List<IShipEntity>(Ships.Count);
                    for (int j = 0; j < i; j++)
                    {
                        live.Add(Ships[j]);
                    }
                }
                else if (live != null)
                {
                    live.Add(Ships[i]);
                }
            }
            if (live != null)
            {
                Ships = live;
            }

            StrikeTarget = Live(StrikeTarget, isGone);
            EnemyFleetTarget = Live(EnemyFleetTarget, isGone);
            EnemyBaseTarget = Live(EnemyBaseTarget, isGone);
            OwnBase = Live(OwnBase, isGone);
            LocalThreatTarget = Live(LocalThreatTarget, isGone);
            RaidTarget = Live(RaidTarget, isGone);
            CaptureBlockingFacility = Live(CaptureBlockingFacility, isGone);
            DefenseTarget = Live(DefenseTarget, isGone);
            AssaultTarget = Live(AssaultTarget, isGone);
            DefendedAsset = Live(DefendedAsset, isGone);
        }

        private static GameEntity Live(GameEntity entity, Predicate<long> isGone) =>
            entity == null || isGone(entity.Id) ? null : entity;
    }
}
