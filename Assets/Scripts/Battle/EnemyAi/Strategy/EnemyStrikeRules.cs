using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Orders;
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
            if (cap == FocusFireCaps.UNLIMITED || count == 0) return int.MaxValue;
            float scale = EnemyAiDifficultyProfile.Get(context.Snapshot.Difficulty).FocusFireScale;
            int scaled = Math.Max(1, Mathf.CeilToInt(cap * scale));
            int held = 0;
            for (int i = 0; i < count; i++)
                if (focusFire.Holds(context.Receivers[ships[i]], target)) held++;
            return Math.Min(scaled, held + focusFire.FreeSlots(ships[0].Owner, target, isSquadron: false));
        }

        /// <summary>
        /// A group of at least <see cref="MIN_SHIPS"/> ships is an armada by strength, not by count: it holds
        /// <see cref="MIN_CAPITAL_SHIPS"/> capital-class ships, or the own fleet's advantage over it is below
        /// <see cref="OUTMATCH_RATIO"/>. Human fleets of 4–5 capitals were never armadas under the old six-ship count.
        /// </summary>
        public static bool IsArmada(HostileArmada group, float fleetAdvantage) =>
            group.Strength.UnitCount >= MIN_SHIPS &&
            (group.CapitalShips >= MIN_CAPITAL_SHIPS || fleetAdvantage < OUTMATCH_RATIO);
    }
}
