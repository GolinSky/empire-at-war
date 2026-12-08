using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Platform places (a held zone, the station ring) where no structure can ever stand: every candidate of the
    /// <see cref="EnemyPlacementSearch.RING_COUNT"/> placement rings is outside the map, inside a hazard that blocks
    /// reinforcements or inside a structure-exclusion area. Such a place is no platform target and is not searched. Fog,
    /// hostiles in reach and occupied spots are temporary and never close a place. One per
    /// <see cref="EnemyStructurePlacementService"/>.
    /// </summary>
    internal sealed class EnemyClosedPlatformPlaces
    {
        /// <summary>
        /// Hazards and map bounds stay for the battle; exclusion areas change when capture sites are built, so a
        /// verdict is checked again after this long.
        /// </summary>
        internal const float CLOSED_PLACE_RECHECK_SECONDS = 30f;

        private struct Verdict
        {
            public bool Closed;
            public float CheckedAt;
            public Vector3 Anchor;
        }

        private readonly PlayerSlot _owner;
        private readonly EnemyPlacementSearch _search;
        private readonly IMapModelObserver _mapModel;
        private readonly IHazardService _hazards;
        private readonly IBattleAreaService _areas;
        private readonly float _structureClearance;
        private readonly Dictionary<object, Verdict> _verdicts = new Dictionary<object, Verdict>();

        internal EnemyClosedPlatformPlaces(PlayerSlot owner, EnemyPlacementSearch search, IMapModelObserver mapModel,
            IHazardService hazards, IBattleAreaService areas, float structureClearance)
        {
            _owner = owner;
            _search = search;
            _mapModel = mapModel;
            _hazards = hazards;
            _areas = areas;
            _structureClearance = structureClearance;
        }

        /// <summary>
        /// True when no structure can ever stand on the rings around <paramref name="anchor"/>. The verdict of
        /// <paramref name="place"/> is kept for <see cref="CLOSED_PLACE_RECHECK_SECONDS"/> while its anchor stays.
        /// </summary>
        internal bool IsClosed(object place, Vector3 anchor, float anchorRadius, string kind)
        {
            float now = BattleClock.CurrentElapsed;
            bool known = _verdicts.TryGetValue(place, out Verdict verdict);
            if (known && verdict.Anchor == anchor && now >= verdict.CheckedAt &&
                now - verdict.CheckedAt < CLOSED_PLACE_RECHECK_SECONDS)
            {
                return verdict.Closed;
            }

            bool closed = CheckClosed(anchor, anchorRadius, out int outOfBounds, out int hazard, out int exclusionArea);
            if (closed && (!known || !verdict.Closed))
            {
                RecordDropped(kind, anchor, outOfBounds, hazard, exclusionArea);
            }

            _verdicts[place] = new Verdict { Closed = closed, CheckedAt = now, Anchor = anchor };
            return closed;
        }

        internal void Clear() => _verdicts.Clear();

        /// <summary>Stops at the first candidate a structure could use some time; counts causes only for a closed place.</summary>
        private bool CheckClosed(Vector3 anchor, float anchorRadius, out int outOfBounds, out int hazard,
            out int exclusionArea)
        {
            outOfBounds = 0;
            hazard = 0;
            exclusionArea = 0;
            float firstRadius = _search.GetFirstRingRadius(anchorRadius);
            for (int ring = 0; ring < EnemyPlacementSearch.RING_COUNT; ring++)
            {
                float radius = firstRadius + ring * EnemyPlacementSearch.RING_SPACING;
                for (int index = 0; index < EnemyPlacementSearch.POSITIONS_PER_RING; index++)
                {
                    float angle = index * (2f * Mathf.PI / EnemyPlacementSearch.POSITIONS_PER_RING);
                    Vector3 candidate = new Vector3(anchor.x + Mathf.Cos(angle) * radius, 0f,
                        anchor.z + Mathf.Sin(angle) * radius);
                    if (!_search.InBounds(candidate, _mapModel.SizeRange))
                    {
                        outOfBounds++;
                    }
                    else if (_hazards.BlocksReinforcement(candidate))
                    {
                        hazard++;
                    }
                    else if (_areas.IsStructureExcluded(candidate, _structureClearance))
                    {
                        exclusionArea++;
                    }
                    else
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private void RecordDropped(string kind, Vector3 anchor, int outOfBounds, int hazard, int exclusionArea)
        {
            int candidates = EnemyPlacementSearch.RING_COUNT * EnemyPlacementSearch.POSITIONS_PER_RING;
            string cause = hazard == candidates ? "hazard" : outOfBounds == candidates ? "outOfBounds" :
                exclusionArea == candidates ? "exclusionArea" : "mixed";
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "platformPlaceDropped",
                FormattableString.Invariant(
                    $"place={kind};at=({anchor.x:F1} {anchor.z:F1});cause={cause};candidates={candidates};outOfBounds={outOfBounds};hazard={hazard};exclusionArea={exclusionArea}"));
        }
    }
}
