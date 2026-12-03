using EmpireAtWar.Battle.Health;
using Mirror;

namespace EmpireAtWar.Platform.Networking.Messages
{
    /// <summary>Host → all, reliable: a unit's health changed (<see cref="EmpireAtWar.Platform.Saves.UnitHealthSave"/> JSON).</summary>
    public struct EntityHealthMessage : NetworkMessage
    {
        public ushort Index;
        public string HealthJson;
    }
}
