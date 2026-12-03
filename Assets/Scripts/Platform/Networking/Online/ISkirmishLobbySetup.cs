using System.Collections.Generic;

namespace EmpireAtWar.Platform.Networking
{
    /// <summary>The host's Skirmish lobby setup, kept as the JSON every lobby client receives.</summary>
    public interface ISkirmishLobbySetup
    {
        /// <summary>
        /// Seats <paramref name="members"/> into <paramref name="setupJson"/> (empty: a new host lobby) and returns the
        /// setup as JSON.
        /// </summary>
        string Seat(string setupJson, int hostMemberId, string hostName, IReadOnlyList<SkirmishLobbySeat> members);
    }
}
