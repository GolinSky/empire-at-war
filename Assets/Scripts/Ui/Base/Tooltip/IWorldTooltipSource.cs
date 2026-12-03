using UnityEngine;

namespace EmpireAtWar.Ui.Base.Tooltip
{
    public interface IWorldTooltipSource
    {
        bool TryGetTooltip(Ray ray, out ITooltipContentProvider provider);
    }
}
