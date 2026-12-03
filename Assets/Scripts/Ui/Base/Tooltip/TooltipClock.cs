using UnityEngine;

namespace EmpireAtWar.Ui.Base.Tooltip
{
    public sealed class TooltipClock : ITooltipClock { public float DeltaTime => Time.unscaledDeltaTime; }
}
