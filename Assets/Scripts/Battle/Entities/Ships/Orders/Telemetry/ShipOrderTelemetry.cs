using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Abilities;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Platform.Diagnostics;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public static class ShipOrderTelemetry
    {
        // The AI part issuing orders right now (executor, dedup, commander, patrol); empty for anyone else.
        private static string _issuer = "";

        /// <summary>Tags the order rows written inside the scope with <paramref name="issuer"/>.</summary>
        public static IssuerScope Issue(string issuer) => new IssuerScope(issuer);

        public readonly struct IssuerScope : System.IDisposable
        {
            private readonly string _previous;

            public IssuerScope(string issuer)
            {
                _previous = _issuer;
                _issuer = issuer;
            }

            public void Dispose() => _issuer = _previous;
        }

        // Why the AI part issues this order (for example "retarget=dead"); empty when it gives none.
        private static string _detail = "";

        /// <summary>Adds <paramref name="detail"/> to the order rows written inside the scope.</summary>
        public static DetailScope Detail(string detail) => new DetailScope(detail);

        public readonly struct DetailScope : System.IDisposable
        {
            private readonly string _previous;

            public DetailScope(string detail)
            {
                _previous = _detail;
                _detail = detail;
            }

            public void Dispose() => _detail = _previous;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private const float SAMPLE_INTERVAL = 5f;
        // W57: a ship hit for this long without firing writes one idleUnderFire row per spell.
        private const float IDLE_UNDER_FIRE_SECONDS = 10f;
        private const string HEADER = "timeScaledSinceStartup,timeUnscaledSinceStartup,kind,player,entityId," +
            "order,state,targetId,destinationX,destinationZ,x,z,moving,contacts,preferredContactId," +
            "preferredDistance,preferredInRange,trackedContactId,radarRange,weaponRange,visionMultiplier," +
            "ionDisabled,cloaked,facingDot,hull,shields,reason,movement,attack,shipType,attackTargetInReach,issuer,detail," +
            // Hull yaw in degrees (0 = +Z, 90 = +X): turn angles and turn sides are measured from it.
            // y: live world height; overlap audits test real hull spans (Tools/BattleAudit/ship_overlap.py).
            "heading,y";
        private static readonly Dictionary<UnitOrderModel, float> _nextSample = new Dictionary<UnitOrderModel, float>();
        private static readonly TelemetryLog _log = new TelemetryLog("_ai_orders.csv", HEADER, _nextSample.Clear);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install() => _log.Install();

        /// <summary>
        /// True when <see cref="Sample"/> would write a row. Callers check it before formatting diagnostic strings,
        /// which otherwise ran for every ship every tick and were discarded by the 5 s sample interval.
        /// </summary>
        public static bool IsSampleDue(ShipOrderTelemetrySource source, UnitOrderModel orders) =>
            Application.isPlaying &&
            ((source.IdleUnderFireSeconds > IDLE_UNDER_FIRE_SECONDS && !source.IsIdleUnderFireReported) ||
             !_nextSample.TryGetValue(orders, out float next) || Time.time >= next);
#endif

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Sample(ShipOrderTelemetrySource source, IAbilityCasterFacade caster, UnitOrderModel orders, IShipMovement movement,
            IWeaponComponent weapon, IRadarComponent radar, string state, string attack = "",
            IEntity attackMoveTarget = null, bool? heldInReach = null)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Application.isPlaying) return;
            float idleUnderFire = source.IdleUnderFireSeconds;
            if (idleUnderFire > IDLE_UNDER_FIRE_SECONDS && !source.IsIdleUnderFireReported)
            {
                source.IsIdleUnderFireReported = true;
                Record(source, caster, orders, movement, weapon, radar, "idleUnderFire",
                    string.Format(CultureInfo.InvariantCulture, "Hit for {0:F1} s without firing.", idleUnderFire),
                    state, attack, attackMoveTarget, heldInReach);
                return;
            }
            if (_nextSample.TryGetValue(orders, out float next) && Time.time < next) return;
            Record(source, caster, orders, movement, weapon, radar, "sample", "Periodic order/contact state.",
                state, attack, attackMoveTarget, heldInReach);
#endif
        }

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Record(ShipOrderTelemetrySource source, IAbilityCasterFacade caster, UnitOrderModel orders, IShipMovement movement,
            IWeaponComponent weapon, IRadarComponent radar, string kind, string reason, string state, string attack = "",
            IEntity attackMoveTarget = null, bool? heldInReach = null)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Application.isPlaying) return;
            _nextSample[orders] = Time.time + SAMPLE_INTERVAL;
            IEntity preferred = ShipEngagement.FindNearestEnemy(radar, movement, weapon, inRangeOnly: false);
            IEntity tracked = null;
            for (int i = 0; i < radar.Enemies.Count; i++)
            {
                IEntity contact = radar.Enemies[i];
                if (!contact.Status.IsDestroyed && contact.Status.HasUnits &&
                    weapon.HasTarget(contact.GetFacade<IDamageableFacade>()))
                {
                    tracked = contact;
                    break;
                }
            }
            Vector3 position = movement.CurrentPosition;
            Vector3 destination = ToVector(orders.Destination);
            IEntity attackTarget = state == nameof(AttackTargetState) ? orders.Target : attackMoveTarget;
            bool attackTargetInReach = attackTarget != null &&
                (heldInReach ?? ShipEngagement.CanEngage(attackTarget, movement, weapon));
            // A destroyed target's view is gone ("complete" rows record the kill), so it has no facing.
            IEntity liveAttackTarget = attackTarget != null && !attackTarget.Status.IsDestroyed ? attackTarget : null;
            IEntity facingTarget = liveAttackTarget ?? tracked ?? preferred;
            float facingDot = 0f;
            if (facingTarget != null)
            {
                Vector3 direction = facingTarget.GetFacade<IEntityTransformFacade>().Transform.position - position;
                direction.y = 0f;
                facingDot = Vector3.Dot(source.Forward, direction.normalized);
            }
            float distance = preferred == null ? -1f :
                movement.GetRange(preferred.GetFacade<IEntityTransformFacade>().Transform.position);
            _log.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0:F2},{1:F2},{2},{3},{4},{5},{6},{7},{8:F1},{9:F1},{10:F1},{11:F1},{12},{13},{14}," +
                "{15:F1},{16},{17},{18:F1},{19:F1},{20:F2},{21},{22},{23:F3},{24:F1},{25:F1},\"{26}\",{27},\"{28}\",{29},{30},{31},{32},{33:F0},{34:F1}",
                Time.time, Time.unscaledTime, kind, source.Owner, source.EntityId, orders.Current, state,
                (attackTarget ?? orders.Target)?.Id ?? 0L, destination.x, destination.z, position.x, position.z,
                movement.IsMoving ? 1 : 0, radar.Enemies.Count, preferred == null ? 0L : preferred.Id,
                distance, preferred != null && ShipEngagement.IsInRange(movement, weapon, preferred,
                    preferred.GetFacade<IEntityTransformFacade>().Transform.position) ? 1 : 0,
                tracked == null ? 0L : tracked.Id, source.RadarRange, weapon.AttackDistance,
                caster.Modifiers.VisionMultiplier, caster.Modifiers.IsIonDisabled ? 1 : 0,
                caster.Modifiers.IsCloaked ? 1 : 0, facingDot, caster.Health.Hull, caster.Health.Shields,
                reason.Replace("\"", "\"\""),
                movement is IShipMovementDiagnostics diagnostics ? diagnostics.MovementDiagnostics : "",
                attack, UnitKeys.Get(source.ShipType), attackTargetInReach ? 1 : 0, _issuer, _detail,
                Mathf.Atan2(source.Forward.x, source.Forward.z) * Mathf.Rad2Deg, position.y));
            if (kind == "release") _nextSample.Remove(orders);
#endif
        }

    }
}
