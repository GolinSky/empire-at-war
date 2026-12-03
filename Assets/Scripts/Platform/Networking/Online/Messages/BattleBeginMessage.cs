using Mirror;

namespace EmpireAtWar.Platform.Networking.Online.Messages
{
    /// <summary>Host → client, reliable: sent after that client's baseline spawns; its loading screen may close.</summary>
    public struct BattleBeginMessage : NetworkMessage
    {
    }
}
