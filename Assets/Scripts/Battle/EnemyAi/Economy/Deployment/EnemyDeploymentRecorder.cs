using System;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Telemetry rows of finished builds and ship landings (<see cref="EnemyDeploymentService"/>,
    /// <see cref="EnemyShipLandingPicker"/>): deployments, blocked and held landings, spawn attempts, flank rejections
    /// and stationless-capital refunds. Each user builds its own instance; the refund report interval and count live in
    /// the deployment service's instance.
    /// </summary>
    internal sealed class EnemyDeploymentRecorder
    {
        private readonly PlayerSlot _owner;
        private int _capitalRefundsSinceReport;
        private float _nextCapitalRefundReport = float.NegativeInfinity;

        internal EnemyDeploymentRecorder(PlayerSlot owner)
        {
            _owner = owner;
        }

        /// <summary>A station-defense ship found no landing point.</summary>
        internal void DefenseLandingBlocked(ShipUnitRequest ship, Vector3 rally, string tier, float heldSeconds) =>
            Record("deploymentBlocked",
                FormattableString.Invariant(
                    $"unit={ship.Id};homeDefense=True;rally={rally};tier={tier};heldSeconds={heldSeconds:F1}"));

        internal void DefenseWaveHeld(int ships, float rating, bool critical, string criticalFields) =>
            Record("defenseWaveHeld", FormattableString.Invariant(
                $"ships={ships};rating={rating:F2};critical={critical};{criticalFields}"));

        internal void BuildCompleted(UnitRequest unitRequest) =>
            Record("buildCompleted", $"unit={unitRequest.Id}");

        internal void LandingBlocked(ShipUnitRequest ship, EnemyShipRally rally, EnemyShipLanding landing, float heldSeconds) =>
            Record("deploymentBlocked",
                FormattableString.Invariant(
                    $"unit={ship.Id};homeDefense={rally.DefendHome};rally={rally.Point};tier={landing.Tier};heldSeconds={heldSeconds:F1}"));

        /// <param name="sincePurchase">Battle seconds from the purchase to this landing.</param>
        /// <param name="strongestFirst">The reserve landed strongest first (after the opening), else smallest first.</param>
        /// <param name="rotation">Landing heading; logged as yaw in degrees (0 = +Z, 90 = +X).</param>
        /// <param name="faceAt">The point the ship faces; none for the enemy-spawn heading.</param>
        internal void ShipLanded(ShipUnitRequest ship, EnemyShipRally rally, EnemyShipLanding landing, float heldSeconds,
            bool hasDropPoint, float sincePurchase, bool strongestFirst, Quaternion rotation, Vector3? faceAt)
        {
            if (landing.Emergency)
            {
                Record("deploymentEmergency",
                    FormattableString.Invariant(
                        $"unit={ship.Id};rally={rally.Point};spawn={landing.Position};tier={landing.Tier};heldSeconds={heldSeconds:F1}"));
            }
            else if (landing.Forced)
            {
                Record("deploymentForced",
                    FormattableString.Invariant(
                        $"unit={ship.Id};rally={rally.Point};spawn={landing.Position};tier={landing.Tier};heldSeconds={heldSeconds:F1}"));
            }
            float yaw = Mathf.DeltaAngle(0f, rotation.eulerAngles.y);
            string faceAtText = faceAt is Vector3 point
                ? FormattableString.Invariant($"({point.x:F0} {point.z:F0})")
                : "none";
            Record("deployment",
                FormattableString.Invariant(
                    $"unit={ship.Id};homeDefense={rally.DefendHome};rally={rally.Point};spawn={landing.Position};tier={landing.Tier};anchor={landing.Anchor};anchorContested={landing.AnchorContested};heldSeconds={heldSeconds:F1};plannedWave={rally.PlannedWave};drop={hasDropPoint};sincePurchase={sincePurchase:F1};order={(strongestFirst ? "strongest" : "smallest")};facing={yaw:F0};faceAt={faceAtText}"));
        }

        /// <summary>A unit that fits the free live capacity waits: the capacity is kept for a stronger held ship.</summary>
        internal void LandingHeldForStronger(UnitRequest held, UnitRequest waitedFor, int freeCapacity, float holdSeconds,
            bool flagship, int missingCapacity) =>
            Record("landingHeldForStronger", FormattableString.Invariant(
                $"unit={held.Id};waitingFor={waitedFor.Id};freeCapacity={freeCapacity};neededCapacity={waitedFor.FactionData.UnitCapacity};holdSeconds={holdSeconds:F1};flagship={flagship};missingCapacity={missingCapacity}"));

        internal void SquadronLaunched(UnitRequest request) =>
            Record("deployment",
                $"unit={request.Id};source=station");

        /// <summary>
        /// Reports stationless-capital refunds at most once per
        /// <see cref="EnemyDeploymentRules.CAPITAL_REFUND_REPORT_SECONDS"/>; the row counts every refund since the
        /// previous row.
        /// </summary>
        internal void CapitalRefunded(ShipUnitRequest shipUnitRequest, float heldSeconds)
        {
            _capitalRefundsSinceReport++;
            if (BattleClock.CurrentElapsed < _nextCapitalRefundReport)
            {
                return;
            }

            Record("capitalRefunded",
                FormattableString.Invariant(
                    $"unit={shipUnitRequest.Id};reason=noStationNoBody;heldSeconds={heldSeconds:F1};refunds={_capitalRefundsSinceReport}"));
            _capitalRefundsSinceReport = 0;
            _nextCapitalRefundReport = BattleClock.CurrentElapsed + EnemyDeploymentRules.CAPITAL_REFUND_REPORT_SECONDS;
        }

        /// <summary>No forward anchor was collected for the ship.</summary>
        internal void NoForwardAnchor(ShipUnitRequest ship) =>
            Record("spawnAttempt",
                $"unit={ship.Id};units=0;points=0;notOpen=0;notClear=0;found=False");

        internal void ForwardSpawnAttempt(ShipUnitRequest ship, int anchors, int points, int notOpen, int notClear,
            bool found, string anchor) =>
            Record("spawnAttempt",
                $"unit={ship.Id};units={anchors};points={points};notOpen={notOpen};notClear={notClear};found={found};anchor={anchor}");

        internal void FlankRejected(int wave, float hold, Vector3 enemyCenter) =>
            Record("flankRejected", FormattableString.Invariant(
                $"wave={wave};holdSeconds={hold:F1};enemyAt=({enemyCenter.x:F0} {enemyCenter.z:F0})"));

        internal void FlankSpawn(ShipUnitRequest ship, int fighters, int waveShips, Vector3 enemyCenter) =>
            Record("spawnAttempt", FormattableString.Invariant(
                $"unit={ship.Id};units={fighters};wave={waveShips};found=True;anchor=flank;enemyAt=({enemyCenter.x:F0} {enemyCenter.z:F0})"));

        private void Record(string kind, string details) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, kind, details);
    }
}
