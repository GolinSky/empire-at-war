using System;
using System.Globalization;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Structures;
using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>
    /// Text of the <c>playerAction</c> rows in the battle log (<see cref="Flow.AiTelemetryLog"/>): one row per command a
    /// player sends (orders, purchases, deployments, abilities, super weapons, markers, site builds). AI orders do not
    /// pass the command sink, so these rows are player actions only.
    /// </summary>
    public static class PlayerActionTelemetry
    {
        public const string KIND = "playerAction";

        /// <param name="owned">Receivers the issuer owns; the rest were dropped by the sink.</param>
        public static string Describe(UnitOrderCommand command, int owned) => FormattableString.Invariant(
            $"action={command.Action}; ships={owned}/{command.ReceiverIds.Length}; ids={string.Join(" ", command.ReceiverIds)}; target={command.TargetId}; hardPoint={command.TargetHardPointId}; at={Point(command.Point)}; waypoints={(command.Waypoints == null ? 0 : command.Waypoints.Length)}; pace={command.Pace}");

        public static string Describe(PurchaseUnitCommand command) => FormattableString.Invariant(
            $"action=Purchase; kind={command.Kind}; unit={UnitName(command.Kind, command.Key)}; tier={command.Tier}");

        public static string Describe(CancelPurchaseCommand command) =>
            $"action=CancelPurchase; request={command.RequestId}";

        public static string Describe(DeployReinforcementCommand command) => FormattableString.Invariant(
            $"action=Deploy; kind={command.Kind}; unit={UnitName(command.Kind, command.Key)}; slots={command.Slots.Length}; at={(command.Slots.Length > 0 ? Point(command.Slots[0]) : "none")}");

        public static string Describe(BuildSiteFacilityCommand command) => FormattableString.Invariant(
            $"action=BuildSite; site={command.SiteIndex}; facility={command.FacilityType}");

        public static string Describe(ShipAbilityCommand command) => FormattableString.Invariant(
            $"action=Ability; ability={ShipAbilityKeys.Get(command.AbilityId)}; casters={string.Join(" ", command.CasterIds)}; target={command.TargetId}; cancel={command.Cancel}; automatic={command.Automatic}");

        public static string Describe(FireSuperWeaponCommand command) => FormattableString.Invariant(
            $"action=SuperWeapon; type={SuperWeaponKeys.Get(command.Type)}; target={command.TargetId}");

        public static string Describe(PlaceMarkerCommand command) => FormattableString.Invariant(
            $"action=Marker; type={command.Type}; at={Point(command.Point)}; target={command.TargetId}");

        public static string Describe(DestroyShipCommand command) => FormattableString.Invariant(
            $"action=DestroyShip; target={command.TargetId}");

        /// <summary>The unit's type name for the request kinds keyed by a type enum; the key itself otherwise.</summary>
        public static string UnitName(UnitRequestKind kind, int key) => kind switch
        {
            UnitRequestKind.Ship => UnitKeys.Get((ShipType)key),
            UnitRequestKind.Squadron => UnitKeys.Get((SquadronType)key),
            UnitRequestKind.MiningFacility => StructureKeys.Get((MiningFacilityType)key),
            UnitRequestKind.DefendPlatform => StructureKeys.Get((DefendPlatformType)key),
            UnitRequestKind.Research => ResearchKeys.Get((ResearchType)key),
            UnitRequestKind.SuperWeapon => SuperWeaponKeys.Get((SuperWeaponType)key),
            _ => key.ToString(CultureInfo.InvariantCulture)
        };

        private static string Point(Vector3 point) => FormattableString.Invariant($"({point.x:F0} {point.z:F0})");
    }
}
