using System.Collections.Generic;
using EmpireAtWar.Platform.Networking;
using UnityEngine;

namespace EmpireAtWar.Ui.Menu.Skirmish
{
    /// <summary>Seats lobby members with the Skirmish setup screen's rules, without a visible screen.</summary>
    public sealed class SkirmishLobbySetup : ISkirmishLobbySetup
    {
        public string Seat(string setupJson, int hostMemberId, string hostName, IReadOnlyList<SkirmishLobbySeat> members)
        {
            SkirmishModel setup = new SkirmishModel();
            if (setupJson.Length == 0)
                setup.BeginHostLobby(hostMemberId, hostName);
            else
                setup.ApplyLobby(JsonUtility.FromJson<SkirmishLobbySnapshot>(setupJson), hostMemberId);
            setup.SeatMembers(members);
            return JsonUtility.ToJson(setup.CaptureLobby());
        }
    }
}
