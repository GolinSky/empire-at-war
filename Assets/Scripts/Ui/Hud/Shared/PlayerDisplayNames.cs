using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Networking;

namespace EmpireAtWar.Ui.Hud.Shared
{
    /// <summary>Readable player names for battle text: the online member's name, else "Faction AI" or "Player N".</summary>
    public sealed class PlayerDisplayNames
    {
        private readonly OnlineMatchService _online;
        private readonly IPlayerRoster _roster;
        private readonly FactionCatalog _factions;

        public PlayerDisplayNames(OnlineMatchService online, IPlayerRoster roster, FactionCatalog factions)
        {
            _online = online;
            _roster = roster;
            _factions = factions;
        }

        public string Get(PlayerId player)
        {
            foreach (var member in _online.Members)
                if (member.SlotIndex == player.Index) return member.Name;
            PlayerSlot slot = _roster.Get(player);
            return slot.IsAi ? $"{_factions.Get(slot.Faction).DisplayName} AI" : $"Player {player.Index + 1}";
        }
    }
}
