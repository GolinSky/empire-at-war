using EmpireAtWar.Battle.Map;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The group's hazard questions: ion risk at a point, inside an ion storm or any hazard, whether to avoid a fight in a
    /// storm, and a rest point moved out of a storm. One per <see cref="EnemyRouteSafety"/>.
    /// </summary>
    internal sealed class EnemyHazardCheck
    {
        /// <summary>
        /// The AI's own danger of an ion storm, per storm the point lies in. It was the storm's navigation path cost (8);
        /// 2026-12-07 ships stopped routing around hazards (path cost 0), which silently turned every AI storm check off.
        /// </summary>
        public const float ION_RISK = 8f;
        /// <summary>A rest point inside an ion storm moves out in steps of this length, at most <see cref="HAZARD_EXIT_STEPS"/>.</summary>
        private const float HAZARD_EXIT_STEP = 150f;
        private const int HAZARD_EXIT_STEPS = 40;

        private readonly IHazardService _hazards;
        private readonly EnemyGroupForces _group;

        internal EnemyHazardCheck(IHazardService hazards, EnemyGroupForces group)
        {
            _hazards = hazards;
            _group = group;
        }

        /// <summary><see cref="ION_RISK"/> per shield-disabling hazard (ion storm) at <paramref name="position"/>.</summary>
        internal float GetIonRisk(Vector3 position)
        {
            float risk = 0f;
            IReadOnlyList<IHazardSource> hazards = _hazards.Sources;
            for (int i = 0; i < hazards.Count; i++)
            {
                IHazardSource hazard = hazards[i];
                if (hazard.Data.DisablesShields && hazard.Contains(position, 0f, false))
                {
                    risk += ION_RISK;
                }
            }
            return risk;
        }

        internal bool IsInIonStorm(Vector3 position) => GetIonRisk(position) > 0f;

        /// <summary>Any hazard (nebula or ion storm) covers the point.</summary>
        internal bool IsInHazard(Vector3 position)
        {
            IReadOnlyList<IHazardSource> hazards = _hazards.Sources;
            for (int i = 0; i < hazards.Count; i++)
            {
                if (hazards[i].Contains(position, 0f, false))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// User 2026-12-07: a fight in an ion storm strips both sides' shields. The group avoids one only when it relies
        /// on shields more than the target does (<paramref name="targetShieldShare"/> = shields ÷ hull + shields).
        /// </summary>
        internal bool AvoidsIonFight(Vector3 position, float targetShieldShare) =>
            IsInIonStorm(position) && _group.ShieldShare > targetShieldShare;

        /// <summary>
        /// A rest point (gather, hold, defense point) inside an ion storm moves toward <paramref name="toward"/> until it
        /// leaves the storm: shields do not recover there. Unchanged when outside or when no exit is found.
        /// </summary>
        internal Vector3 MoveOutOfIonStorm(Vector3 point, Vector3 toward)
        {
            if (!IsInIonStorm(point))
            {
                return point;
            }

            Vector3 direction = toward - point;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1f)
            {
                return point;
            }

            direction.Normalize();
            for (int step = 1; step <= HAZARD_EXIT_STEPS; step++)
            {
                Vector3 candidate = point + direction * (step * HAZARD_EXIT_STEP);
                if (!IsInIonStorm(candidate))
                {
                    return candidate;
                }
            }
            return point;
        }
    }
}
