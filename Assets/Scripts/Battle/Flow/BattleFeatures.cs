using System;

namespace EmpireAtWar.Battle.Flow
{
    [Flags]
    public enum BattleFeatures
    {
        None = 0,
        SuperWeapons = 1,
        CaptureSites = 2,
        MiningSites = 4,
        Economy = 8,
        Fog = 16,
        DefendPlatforms = 32,
        Research = 64,
        All = SuperWeapons | CaptureSites | MiningSites | Economy | Fog | DefendPlatforms | Research
    }
}
