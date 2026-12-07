using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Scene-wide intel per team, so allied AIs read and write the same hostile records.</summary>
    public sealed class TeamIntelRegistry : IBattleResettable
    {
        private readonly Dictionary<TeamId, HostileIntelModel> _teams = new Dictionary<TeamId, HostileIntelModel>();
        private readonly Dictionary<TeamId, EnemyPatrolMemory> _patrols = new Dictionary<TeamId, EnemyPatrolMemory>();
        public void Clear()
        {
            _teams.Clear();
            _patrols.Clear();
        }

        public void ResetForSimulation() => Clear();

        public EnemyPatrolMemory GetPatrol(TeamId team)
        {
            if (!_patrols.TryGetValue(team, out EnemyPatrolMemory memory))
            {
                memory = new EnemyPatrolMemory();
                _patrols.Add(team, memory);
            }
            return memory;
        }

        public HostileIntelModel Get(TeamId team)
        {
            if (!_teams.TryGetValue(team, out HostileIntelModel intel))
            {
                intel = new HostileIntelModel();
                _teams.Add(team, intel);
            }

            return intel;
        }
    }
}
