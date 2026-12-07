using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Credits the focus enemy has likely put into ships nobody has seen: its estimated income since its last ship
    /// sighting (or a flat sum when its fleet was never scouted), capped by the own fleet's investment. One per context
    /// builder; reads the income of that builder's last <see cref="EnemyGroupForces.GetHostileEconomyPressure"/>.
    /// </summary>
    internal sealed class EnemyUnseenFleetEstimator
    {
        private const float HOSTILE_INCOME_TO_FLEET_SHARE = 0.5f;
        private const float UNSEEN_FLEET_WINDOW = 90f;
        private const float OPENING_UNSEEN_GRACE_SECONDS = 180f;
        private const float UNSCOUTED_FLEET_INVESTMENT = 1200f;
        /// <summary>Most of the own fleet's investment the unseen fleet is credited with; also the rating floor share.</summary>
        internal const float MAX_UNSEEN_INVESTMENT_SHARE = 0.5f;

        private readonly HostileIntelModel _intel;
        private readonly IPlayerRoster _playerRoster;
        private readonly EnemyGroupForces _group;

        public EnemyUnseenFleetEstimator(HostileIntelModel intel, IPlayerRoster playerRoster, EnemyGroupForces group)
        {
            _intel = intel;
            _playerRoster = playerRoster;
            _group = group;
        }

        public float Estimate(PlayerId enemy, float now, float ownFleetInvestment)
        {
            if (enemy.IsNone || BattleClock.CurrentElapsed <= 0f)
            {
                return 0f;
            }

            bool hasSeenHostileShip = false;
            float lastSeen = now - BattleClock.CurrentElapsed;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (sighting.UnitTypeId.IsShip && _playerRoster.IsAllied(enemy, sighting.Owner))
                {
                    hasSeenHostileShip = true;
                    lastSeen = Mathf.Max(lastSeen, sighting.SeenAt);
                }
            }
            if (!hasSeenHostileShip && BattleClock.CurrentElapsed < OPENING_UNSEEN_GRACE_SECONDS)
            {
                return 0f;
            }
            // Mine sightings carry effective income, including the last observed production modifiers.
            float unseen = _group.HostileIncome * Mathf.Clamp(now - lastSeen, 0f, UNSEEN_FLEET_WINDOW) *
                           HOSTILE_INCOME_TO_FLEET_SHARE +
                           (_group.FocusTeamForce.IsEmpty ? UNSCOUTED_FLEET_INVESTMENT : 0f);
            if (ownFleetInvestment > 0f)
            {
                unseen = Mathf.Min(unseen, ownFleetInvestment * MAX_UNSEEN_INVESTMENT_SHARE);
            }

            return unseen;
        }
    }
}
