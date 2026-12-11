using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// O4 (plan Ship_Speed_Planning_SIPP): the ships planned together in one Burst batch. A ship may join only when no
    /// member's reservation can reach what its plan reads (its search window and its O1 nearby circle) on its layer;
    /// otherwise the band is planned first. So every ship sees exactly the reservations it would see planning one by
    /// one in priority order, and the batch equals the sequential managed planning.
    /// </summary>
    internal sealed class ShipPlanningBand
    {
        private readonly List<Member> _members = new List<Member>();

        public int Count => _members.Count;

        public void Clear() => _members.Clear();

        /// <summary>Whether a member's reservation reaches <paramref name="readMin"/>–<paramref name="readMax"/> on the
        /// layer <paramref name="span"/>. Group mates (<paramref name="group"/> ≠ 0) never count: their flying
        /// reservations are skipped by the planner.</summary>
        public bool Conflicts(Vector2 readMin, Vector2 readMax, ShipHullSpan span, int group)
        {
            foreach (Member member in _members)
            {
                if (group != 0 && member.Group == group) continue;
                if (!span.Overlaps(member.Span)) continue;
                if (member.Min.x <= readMax.x && member.Max.x >= readMin.x && member.Min.y <= readMax.y &&
                    member.Max.y >= readMin.y)
                    return true;
            }
            return false;
        }

        /// <summary>Adds a member reserving <paramref name="min"/>–<paramref name="max"/>.</summary>
        public void Add(Vector2 min, Vector2 max, ShipHullSpan span, int group) =>
            _members.Add(new Member(min, max, span, group));

        private readonly struct Member
        {
            public readonly Vector2 Min;
            public readonly Vector2 Max;
            public readonly ShipHullSpan Span;
            public readonly int Group;

            public Member(Vector2 min, Vector2 max, ShipHullSpan span, int group)
            {
                Min = min;
                Max = max;
                Span = span;
                Group = group;
            }
        }
    }
}
