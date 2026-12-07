using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Strike and threat rules the AI task forces share: strike targets, readiness, focus-fire limit, armadas.</summary>
    public static class EnemyStrikeRules
    {
        /// <summary>A lone ship is a defender or a raider, never an armada: a single zone guard must not switch on late-game rules.</summary>
        public const int MIN_SHIPS = 2;
        /// <summary>A group with this many capital-class ships is an armada whatever the own fleet (W37).</summary>
        public const int MIN_CAPITAL_SHIPS = 2;
        /// <summary>A group the own fleet does not beat by this ratio is an armada (W37).</summary>
        public const float OUTMATCH_RATIO = 2f;

        /// <summary>Hit-and-run is for hostile big ships; smaller ships and strikecraft are fought normally.</summary>
        public static bool IsStrikeTargetClass(ShipClass shipClass) =>
            shipClass is ShipClass.HeavyCruiser or ShipClass.Capital or ShipClass.BattleCruiser or ShipClass.Dreadnought;

        public static bool IsReady(ForceComposition force, ForceComposition defenders,
            ShipClass targetClass, float targetHull, float targetShields, float requiredAdvantage,
            StructureKind? targetKind = null) =>
            !force.IsEmpty &&
            CombatMatchup.TimeToDestroyTarget(force, targetClass, targetHull, targetShields, targetKind) < CombatMatchup.MAX_TIME &&
            CombatMatchup.Advantage(force, defenders) >= requiredAdvantage;

        /// <summary>
        /// How many of <paramref name="ships"/> (the first <paramref name="count"/>) may hold <paramref name="target"/> as
        /// main target: the focus fire ship cap scaled by difficulty (rounded up, at least 1), never more than the
        /// team's free slots plus the slots these ships already hold. <see cref="int.MaxValue"/> for unlimited targets.
        /// </summary>
        public static int GetStrikeLimit(IFocusFireSlots focusFire, EnemyStrategicContext context, GameEntity target,
            IReadOnlyList<IShipEntity> ships, int count)
        {
            int cap = focusFire.GetCap(target, isSquadron: false);
            if (cap == FocusFireCaps.UNLIMITED || count == 0)
            {
                return int.MaxValue;
            }

            float scale = EnemyAiDifficultyProfile.Get(context.Snapshot.Difficulty).FocusFireScale;
            PlayerId team = ships[0].Owner;
            int free = focusFire.FreeSlots(team, target, isSquadron: false);
            // P4: the team's cap grows with its fleet (FocusFireSlots.FLEET_SHARE); holders + free slots is that cap.
            int teamCap = Math.Max(cap, focusFire.CountHolders(team, target, isSquadron: false) + free);
            int scaled = Math.Max(1, Mathf.CeilToInt(teamCap * scale));
            int held = 0;
            for (int i = 0; i < count; i++)
            {
                if (focusFire.Holds(context.Receivers[ships[i]], target))
                {
                    held++;
                }
            }
            // User 2026-12-07: never the whole fleet on one ship: only as many as kill it in KILL_SECONDS, nearest
            // first, within the caps; the rest attack-move on and take the next targets.
            return Math.Max(1, Math.Min(Math.Min(scaled, held + free), ShipsToKill(context, target, ships, count)));
        }

        /// <summary>Seconds in which a target's attackers should kill it; more attackers than that only overkill.</summary>
        public const float KILL_SECONDS = 25f;
        private static readonly ForceComposition _killForce = new ForceComposition();
        private static readonly List<IShipEntity> _byDistance = new List<IShipEntity>();

        /// <summary>
        /// The number of <paramref name="ships"/> (the first <paramref name="count"/>), nearest the target first,
        /// whose summed damage kills it within <see cref="KILL_SECONDS"/>; <paramref name="count"/> when even all of
        /// them need longer.
        /// </summary>
        internal static int ShipsToKill(EnemyStrategicContext context, GameEntity target, IReadOnlyList<IShipEntity> ships,
            int count)
        {
            if (!target.TryGetFacade(out IEntityTransformFacade transform) ||
                !target.TryGetFacade(out IHealthObserverFacade healthFacade))
            {
                return count;
            }

            Vector3 position = transform.Transform.position;
            IHealthModelObserver health = healthFacade.Health;
            _byDistance.Clear();
            for (int i = 0; i < count; i++)
            {
                _byDistance.Add(ships[i]);
            }

            _byDistance.Sort((first, second) => EnemyZoneGeometry.PlanarDistanceSquared(first.WorldPosition, position)
                .CompareTo(EnemyZoneGeometry.PlanarDistanceSquared(second.WorldPosition, position)));
            _killForce.Clear();
            for (int i = 0; i < _byDistance.Count; i++)
            {
                if (!context.ShipForces.TryGetValue(_byDistance[i], out ForceComposition force))
                {
                    continue;
                }

                _killForce.Add(force);
                if (CombatMatchup.TimeToDestroyTarget(_killForce, health.ShipClass, health.Hull, health.Shields, null) <=
                    KILL_SECONDS)
                {
                    return i + 1;
                }
            }
            return count;
        }

        /// <summary>
        /// A group of at least <see cref="MIN_SHIPS"/> ships is an armada by strength, not by count: it holds
        /// <see cref="MIN_CAPITAL_SHIPS"/> capital-class ships, or the own fleet's advantage over it is below
        /// <see cref="OUTMATCH_RATIO"/>. Human fleets of 4–5 capitals were never armadas under the old six-ship count.
        /// </summary>
        public static bool IsArmada(HostileArmada group, float fleetAdvantage) =>
            group.Strength.UnitCount >= MIN_SHIPS &&
            (group.CapitalShips >= MIN_CAPITAL_SHIPS || fleetAdvantage < OUTMATCH_RATIO);

        /// <summary>
        /// P1b: whether an armada answer intercepts (or holds at the asset). The answer flips only past
        /// <see cref="EnemyTargetCommitment.SWITCH_MARGIN"/> around <paramref name="requiredRatio"/>: battle 132426
        /// flipped intercept ↔ hold every few seconds at mobile 1.06–2.09 around the attack ratio.
        /// </summary>
        public static bool KeepsIntercept(bool intercepting, float mobile, float requiredRatio) =>
            intercepting
                ? mobile >= requiredRatio * (1f - EnemyTargetCommitment.SWITCH_MARGIN)
                : mobile >= requiredRatio * (1f + EnemyTargetCommitment.SWITCH_MARGIN);

        /// <summary>
        /// P1c F-d: the straight route from <paramref name="from"/> to <paramref name="to"/> passes within
        /// <paramref name="reach"/> of <paramref name="blocker"/> (ground plane). Battle 145834: a group flew to an
        /// armada point through the hostile fleet in between.
        /// </summary>
        public static bool IsRouteBlocked(Vector3 from, Vector3 to, Vector3 blocker, float reach)
        {
            Vector2 start = new Vector2(from.x, from.z);
            Vector2 route = new Vector2(to.x, to.z) - start;
            Vector2 point = new Vector2(blocker.x, blocker.z) - start;
            float length = route.sqrMagnitude;
            float along = length <= Mathf.Epsilon ? 0f : Mathf.Clamp01(Vector2.Dot(point, route) / length);
            return (point - route * along).sqrMagnitude <= reach * reach;
        }
    }
}
