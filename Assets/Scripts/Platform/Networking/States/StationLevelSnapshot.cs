using System;

namespace EmpireAtWar.Platform.Networking
{
    [Serializable]
    public sealed class StationLevelSnapshot
    {
        public int Level;
        public int SecondStationLevel = 1;
    }
}
