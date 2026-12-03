using System.Collections.Generic;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public interface IHangarData
    {
        IReadOnlyList<HangarBay> HangarBays { get; }
        int HangarMaxActive { get; }
        float HangarInitialDelay { get; }
        float HangarLaunchInterval { get; }
    }
}
