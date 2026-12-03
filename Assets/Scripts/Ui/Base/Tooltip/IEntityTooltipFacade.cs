using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Ui.Base.Tooltip
{
    public interface IEntityTooltipFacade : IEntityFacade
    {
        TooltipContent Build(List<TooltipStat> stats, string status);
    }
}
