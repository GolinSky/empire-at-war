using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Battle-scope registry of <see cref="TeamAiPicture"/> instances, one per active AI team. A simulation reset drops
    /// them with the team intel they read, so no cooperation state carries into the next simulation.
    /// </summary>
    public sealed class TeamAiPictureRegistry : IBattleResettable
    {
        private readonly TeamIntelRegistry _intelRegistry;
        private readonly IPlayerRoster _roster;
        private readonly IReinforcementZoneSource _zones;
        private readonly UnitCombatProfileCatalog _catalog;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly Dictionary<TeamId, TeamAiPicture> _pictures = new Dictionary<TeamId, TeamAiPicture>();

        public TeamAiPictureRegistry(
            TeamIntelRegistry intelRegistry,
            IPlayerRoster roster,
            IReinforcementZoneSource zones,
            UnitCombatProfileCatalog catalog,
            AiWorldSnapshot worldSnapshot)
        {
            _intelRegistry = intelRegistry;
            _roster = roster;
            _zones = zones;
            _catalog = catalog;
            _worldSnapshot = worldSnapshot;
        }

        public TeamAiPicture GetOrCreate(PlayerSlot owner)
        {
            if (!_pictures.TryGetValue(owner.Team, out TeamAiPicture picture))
            {
                picture = new TeamAiPicture(
                    owner.Team,
                    owner.Id,
                    _intelRegistry.Get(owner.Team),
                    _roster,
                    _zones,
                    _catalog,
                    _worldSnapshot);
                _pictures.Add(owner.Team, picture);
            }
            return picture;
        }

        public bool TryGet(TeamId team, out TeamAiPicture picture) =>
            _pictures.TryGetValue(team, out picture);

        public void Clear() => _pictures.Clear();

        public void ResetForSimulation() => Clear();
    }
}
