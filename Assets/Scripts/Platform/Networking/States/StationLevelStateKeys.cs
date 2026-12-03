using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Platform.Networking
{
    /// <summary>Replication key of a player's station level, shared by the human and AI level states.</summary>
    public static class StationLevelStateKeys
    {
        public static string KeyFor(PlayerId player) => $"player-{player.Index}-level";
    }
}
