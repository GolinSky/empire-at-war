using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using System.Collections.Generic;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The zones as this AI's team sees them: how many it holds and whether that is a majority, whether an enemy team
    /// holds more, the held zone near a point and whether a point lies in a hostile zone. One per context builder.
    /// </summary>
    internal sealed class EnemyTeamZones
    {
        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly IReinforcementZoneSource _zones;
        private readonly Dictionary<TeamId, int> _enemyTeamZones = new Dictionary<TeamId, int>();
        private readonly HashSet<TeamId> _rosterTeams = new HashSet<TeamId>();

        public EnemyTeamZones(PlayerSlot owner, IPlayerRoster playerRoster, IReinforcementZoneSource zones)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _zones = zones;
        }

        /// <summary>
        /// Uncontested capturable zones held by this AI's team (allies included). Two teams: a majority means more
        /// than half. Three or more: more than every enemy team and at least an even share.
        /// </summary>
        public int CountTeamHeldZones(out bool hasZoneMajority)
        {
            PlayerId self = _owner.Id;
            _enemyTeamZones.Clear();
            _rosterTeams.Clear();
            foreach (PlayerSlot player in _playerRoster.Players)
            {
                _rosterTeams.Add(player.Team);
            }

            int capturableZones = 0;
            int teamHeld = 0;
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (!zone.IsCapturable)
                {
                    continue;
                }

                capturableZones++;
                if (zone.IsContested || zone.Owner.IsNone)
                {
                    continue;
                }

                if (_playerRoster.IsAllied(self, zone.Owner))
                {
                    teamHeld++;
                    continue;
                }
                TeamId team = _playerRoster.Get(zone.Owner).Team;
                _enemyTeamZones.TryGetValue(team, out int held);
                _enemyTeamZones[team] = held + 1;
            }
            if (_rosterTeams.Count <= 2)
            {
                hasZoneMajority = 2 * teamHeld > capturableZones;
                return teamHeld;
            }
            int strongestEnemy = 0;
            foreach (int held in _enemyTeamZones.Values)
            {
                strongestEnemy = Mathf.Max(strongestEnemy, held);
            }

            hasZoneMajority = teamHeld > strongestEnemy && teamHeld * _rosterTeams.Count >= capturableZones;
            return teamHeld;
        }

        /// <summary>Some enemy team holds more uncontested zones than this AI's team.</summary>
        public bool IsBehindOnZones() => IsBehindOnZones(CountTeamHeldZones(out _));

        /// <summary>Some enemy team holds more uncontested zones than this team; reads the last zone count.</summary>
        public bool IsBehindOnZones(int teamHeld)
        {
            foreach (int held in _enemyTeamZones.Values)
            {
                if (held > teamHeld)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The uncontested team zone nearest <paramref name="origin"/> within the local engagement radius.</summary>
        public Vector3? FindNearbyHeldZone(Vector3 origin)
        {
            Vector3? closest = null;
            float distance = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (zone.IsContested || !_playerRoster.IsAllied(_owner.Id, zone.Owner))
                {
                    continue;
                }

                Vector3 position = ToVector(ToPoint(zone.Center));
                float candidate = EnemyZoneGeometry.PlanarDistance(origin, position);
                if (candidate > distance)
                {
                    continue;
                }

                closest = position;
                distance = candidate;
            }
            return closest;
        }

        /// <summary>The point lies in a zone (outer or center) a hostile team owns.</summary>
        public bool IsInHostileZone(Vector3 position)
        {
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (!zone.Owner.IsNone && _playerRoster.IsHostile(_owner.Id, zone.Owner) &&
                    EnemyZoneGeometry.IsInZone(zone, position))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
