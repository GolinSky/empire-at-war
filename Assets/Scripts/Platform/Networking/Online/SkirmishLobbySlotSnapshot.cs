using System;

namespace EmpireAtWar.Platform.Networking
{
    /// <summary>One row of <see cref="SkirmishLobbySnapshot"/>.</summary>
    [Serializable]
    public sealed class SkirmishLobbySlotSnapshot
    {
        public int occupant;
        public int faction;
        public int team;
        public int color;
        public int memberId;
        public string name;
        public bool ready;
        public ulong steamId;
    }
}
