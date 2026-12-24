using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    /// <summary>
    /// One hangar bay in saves and the network spawn payload: plain numbers, apart from the asset data
    /// (<see cref="HangarBay"/>). Field names and order are the saved format; do not change them.
    /// </summary>
    [Serializable]
    public struct HangarBaySave
    {
        [SerializeField] private int squadronType;
        [SerializeField] private int reserve;
        [SerializeField] private int maxActive;

        public static HangarBaySave From(HangarBay bay) => new HangarBaySave
        {
            squadronType = (int)bay.SquadronType,
            reserve = bay.Reserve,
            maxActive = bay.MaxActive
        };

        public HangarBay ToBay() => new HangarBay((SquadronType)squadronType, reserve, maxActive);
    }
}
